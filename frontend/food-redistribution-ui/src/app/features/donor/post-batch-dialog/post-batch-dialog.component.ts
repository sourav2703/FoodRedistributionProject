import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  OnDestroy,
  ViewChild,
  inject,
  model,
  output,
  signal
} from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators
} from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { CheckboxModule } from 'primeng/checkbox';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TextareaModule } from 'primeng/textarea';
import { Observable, Subject, catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import * as L from 'leaflet';
import { AuthService } from '../../../core/auth/auth.service';
import { problemMessage, validationErrors } from '../../../core/http/problem-details.util';
import { KOLKATA_DEFAULT_COORDINATES } from '../../../core/models/auth.models';
import {
  CreateListingRequest,
  DonorListingDto,
  FOOD_CATEGORY_OPTIONS,
  FoodCategory,
  STORAGE_CONDITION_OPTIONS,
  StorageCondition
} from '../../../core/models/listing.models';
import { ListingsService } from '../../../core/services/listings.service';

const MAX_SHELF_LIFE_MS = 12 * 60 * 60 * 1000;
const NOMINATIM_SEARCH_URL = 'https://nominatim.openstreetmap.org/search';

interface NominatimResult {
  place_id: number;
  display_name: string;
  lat: string;
  lon: string;
}

/** Mirrors CreateListingRequestValidator: expiry after preparation, future, and <= 12 h. */
const validateShelfLife: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const preparedRaw = control.get('preparedAt')?.value as string | null;
  const expiresRaw = control.get('expiresAt')?.value as string | null;

  if (!preparedRaw || !expiresRaw) {
    return null;
  }

  const prepared = new Date(preparedRaw).getTime();
  const expires = new Date(expiresRaw).getTime();

  if (!Number.isFinite(prepared) || !Number.isFinite(expires)) {
    return null;
  }

  if (expires <= prepared) {
    return { expiryBeforePrepared: true };
  }

  if (expires - prepared > MAX_SHELF_LIFE_MS) {
    return { shelfLifeTooLong: true };
  }

  if (expires <= Date.now()) {
    return { expiryInPast: true };
  }

  return null;
};

@Component({
  selector: 'app-post-batch-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    ButtonModule,
    CheckboxModule,
    DialogModule,
    InputNumberModule,
    InputTextModule,
    SelectModule,
    TextareaModule
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './post-batch-dialog.component.html',
  styleUrl: './post-batch-dialog.component.css'
})
export class PostBatchDialogComponent implements OnDestroy {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly listings = inject(ListingsService);
  private readonly http = inject(HttpClient);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);

  readonly visible = model.required<boolean>();
  readonly created = output<DonorListingDto>();

  protected readonly foodCategories = [...FOOD_CATEGORY_OPTIONS];
  protected readonly storageConditions = [...STORAGE_CONDITION_OPTIONS];

  protected readonly submitting = signal(false);
  protected readonly locating = signal(false);
  protected readonly searching = signal(false);
  protected readonly suggestions = signal<NominatimResult[]>([]);
  protected readonly searchError = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<Record<string, string>>({});

  private readonly defaultLatitude =
    this.auth.currentUser()?.latitude ?? KOLKATA_DEFAULT_COORDINATES.latitude;
  private readonly defaultLongitude =
    this.auth.currentUser()?.longitude ?? KOLKATA_DEFAULT_COORDINATES.longitude;

  protected readonly form = this.fb.nonNullable.group(
    {
      title: ['', [Validators.required, Validators.maxLength(200)]],
      description: ['', [Validators.required, Validators.maxLength(2000)]],
      foodCategory: ['CookedMeals' as FoodCategory, [Validators.required]],
      totalServings: [25, [Validators.required, Validators.min(1)]],
      storageCondition: ['HotPacked' as StorageCondition, [Validators.required]],
      preparedAt: [this.toLocalInput(new Date()), [Validators.required]],
      expiresAt: [this.toLocalInput(new Date(Date.now() + 3 * 60 * 60 * 1000)), [Validators.required]],
      pickupAddress: ['', [Validators.required, Validators.maxLength(500)]],
      latitude: [
        this.defaultLatitude,
        [Validators.required, Validators.min(-90), Validators.max(90)]
      ],
      longitude: [
        this.defaultLongitude,
        [Validators.required, Validators.min(-180), Validators.max(180)]
      ],
      hygieneConfirmed: [false, [Validators.requiredTrue]]
    },
    { validators: [validateShelfLife] }
  );

  private readonly searchTerms = new Subject<string>();
  private map: L.Map | null = null;
  private marker: L.Marker | null = null;

  @ViewChild('mapHost') private mapHost?: ElementRef<HTMLDivElement>;

  constructor() {
    this.searchTerms
      .pipe(
        debounceTime(500),
        distinctUntilChanged(),
        switchMap((term) =>
          this.requestSuggestions(term).pipe(
            catchError(() => {
              this.searchError.set('Address search is unavailable. Drop a pin on the map instead.');
              return of([] as NominatimResult[]);
            })
          )
        ),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((results) => {
        this.searching.set(false);
        this.suggestions.set(results);
      });
  }

  ngOnDestroy(): void {
    this.destroyMap();
  }

  protected onShow(): void {
    window.setTimeout(() => this.initMap(), 120);
  }

  protected onHide(): void {
    this.destroyMap();
    this.suggestions.set([]);
    this.searchError.set(null);
  }

  protected applyShelfLife(hours: number): void {
    const preparedRaw = this.form.controls.preparedAt.value;
    const prepared = preparedRaw ? new Date(preparedRaw).getTime() : Date.now();
    const base = Number.isFinite(prepared) ? prepared : Date.now();

    this.form.controls.expiresAt.setValue(
      this.toLocalInput(new Date(base + hours * 60 * 60 * 1000))
    );
    this.form.controls.expiresAt.markAsDirty();
    this.form.updateValueAndValidity();
  }

  protected onSearchInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value.trim();
    this.searchError.set(null);
    this.searchTerms.next(value);
  }

  protected selectSuggestion(result: NominatimResult): void {
    const latitude = Number(result.lat);
    const longitude = Number(result.lon);

    if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) {
      return;
    }

    this.form.patchValue({
      latitude,
      longitude,
      pickupAddress: result.display_name.slice(0, 500)
    });
    this.form.controls.latitude.markAsDirty();
    this.form.controls.longitude.markAsDirty();
    this.focusOn(latitude, longitude);
    this.suggestions.set([]);
  }

  protected useGps(): void {
    if (!('geolocation' in navigator)) {
      this.messages.add({
        severity: 'warn',
        summary: 'GPS unavailable',
        detail: 'This browser cannot access your location. Drop the pin on the map instead.'
      });
      return;
    }

    this.locating.set(true);

    navigator.geolocation.getCurrentPosition(
      (position) => {
        this.locating.set(false);
        const { latitude, longitude, accuracy } = position.coords;

        this.form.patchValue({ latitude, longitude });
        this.form.controls.latitude.markAsDirty();
        this.form.controls.longitude.markAsDirty();
        this.focusOn(latitude, longitude);

        this.messages.add({
          severity: 'success',
          summary: 'Location captured',
          detail: `Pin placed within about ${Math.round(accuracy)} m of your position.`
        });
      },
      () => {
        this.locating.set(false);
        this.messages.add({
          severity: 'warn',
          summary: 'Location denied',
          detail: 'GPS permission was denied. Pick your pickup point directly on the map.'
        });
      },
      { enableHighAccuracy: true, timeout: 10_000, maximumAge: 60_000 }
    );
  }

  protected submit(): void {
    if (this.submitting()) {
      return;
    }

    this.form.markAllAsTouched();

    if (this.form.invalid) {
      return;
    }

    const raw = this.form.getRawValue();
    const prepared = new Date(raw.preparedAt);
    const expires = new Date(raw.expiresAt);

    if (Number.isNaN(prepared.getTime()) || Number.isNaN(expires.getTime())) {
      this.formError.set('Enter valid preparation and expiry times.');
      return;
    }

    const request: CreateListingRequest = {
      title: raw.title.trim(),
      description: raw.description.trim(),
      foodCategory: raw.foodCategory,
      totalServings: raw.totalServings,
      storageCondition: raw.storageCondition,
      hygieneConfirmed: raw.hygieneConfirmed,
      preparedAtUtc: prepared.toISOString(),
      expiresAtUtc: expires.toISOString(),
      pickupAddress: raw.pickupAddress.trim(),
      latitude: raw.latitude,
      longitude: raw.longitude
    };

    this.submitting.set(true);
    this.formError.set(null);
    this.serverErrors.set({});

    this.listings.create(request).subscribe({
      next: (listing) => {
        this.submitting.set(false);
        this.messages.add({
          severity: 'success',
          summary: 'Batch published',
          detail: `"${listing.title}" is now live for nearby NGOs.`
        });
        this.created.emit(listing);
        this.visible.set(false);
        this.resetForm();
      },
      error: (error: unknown) => {
        this.submitting.set(false);
        const fieldErrors = validationErrors(error);
        this.serverErrors.set(fieldErrors);
        const message = problemMessage(error, 'The batch could not be published. Please retry.');
        this.formError.set(message);
        this.messages.add({
          severity: 'error',
          summary: 'Publish failed',
          detail: message,
          life: 6000
        });
      }
    });
  }

  protected serverError(field: string): string | null {
    return this.serverErrors()[field] ?? null;
  }

  private resetForm(): void {
    this.form.reset({
      title: '',
      description: '',
      foodCategory: 'CookedMeals',
      totalServings: 25,
      storageCondition: 'HotPacked',
      preparedAt: this.toLocalInput(new Date()),
      expiresAt: this.toLocalInput(new Date(Date.now() + 3 * 60 * 60 * 1000)),
      pickupAddress: '',
      latitude: this.defaultLatitude,
      longitude: this.defaultLongitude,
      hygieneConfirmed: false
    });
    this.form.markAsPristine();
    this.form.markAsUntouched();
    this.formError.set(null);
    this.serverErrors.set({});
  }

  private requestSuggestions(term: string): Observable<NominatimResult[]> {
    if (term.length < 3) {
      return of([]);
    }

    this.searching.set(true);
    this.searchError.set(null);

    return this.http.get<NominatimResult[]>(NOMINATIM_SEARCH_URL, {
      params: { format: 'json', limit: 5, q: term }
    });
  }

  private initMap(): void {
    const host = this.mapHost?.nativeElement;

    if (!this.visible() || !host) {
      return;
    }

    this.destroyMap();

    const latitude = this.form.controls.latitude.value;
    const longitude = this.form.controls.longitude.value;

    const map = L.map(host, {
      center: [latitude, longitude],
      zoom: 15,
      zoomControl: true
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors'
    }).addTo(map);

    const marker = L.marker([latitude, longitude], {
      icon: this.pinIcon(),
      draggable: true
    }).addTo(map);

    marker.on('dragend', () => {
      const position = marker.getLatLng();
      this.patchCoordinates(position.lat, position.lng);
    });

    map.on('click', (event: L.LeafletMouseEvent) => {
      marker.setLatLng(event.latlng);
      this.patchCoordinates(event.latlng.lat, event.latlng.lng);
    });

    this.map = map;
    this.marker = marker;

    window.setTimeout(() => this.map?.invalidateSize(), 80);
  }

  private patchCoordinates(latitude: number, longitude: number): void {
    this.form.patchValue({
      latitude: Number(latitude.toFixed(6)),
      longitude: Number(longitude.toFixed(6))
    });
    this.form.controls.latitude.markAsDirty();
    this.form.controls.longitude.markAsDirty();
  }

  private focusOn(latitude: number, longitude: number): void {
    this.map?.setView([latitude, longitude], 16);
    this.marker?.setLatLng([latitude, longitude]);
  }

  private destroyMap(): void {
    this.map?.remove();
    this.map = null;
    this.marker = null;
  }

  private pinIcon(): L.DivIcon {
    const svg = `
      <svg xmlns="http://www.w3.org/2000/svg" width="32" height="44" viewBox="0 0 32 44" fill="none">
        <path d="M16 42.5s12.5-15.7 12.5-25A12.5 12.5 0 1 0 3.5 17.5c0 9.3 12.5 25 12.5 25Z"
              fill="#059669" stroke="#047857" stroke-width="1.5"/>
        <circle cx="16" cy="16.5" r="5" fill="#ecfdf5"/>
      </svg>`;

    return L.divIcon({
      className: 'map-picker__pin',
      html: svg,
      iconSize: [32, 44],
      iconAnchor: [16, 42]
    });
  }

  private toLocalInput(date: Date): string {
    const pad = (value: number): string => value.toString().padStart(2, '0');

    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(
      date.getHours()
    )}:${pad(date.getMinutes())}`;
  }
}
