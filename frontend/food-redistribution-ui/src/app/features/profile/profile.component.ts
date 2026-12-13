import {
  AfterViewChecked,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  OnDestroy,
  OnInit,
  ViewChild,
  computed,
  inject,
  signal
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { DecimalPipe } from '@angular/common';
import { Subject, catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators
} from '@angular/forms';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { TagModule } from 'primeng/tag';
import { TextareaModule } from 'primeng/textarea';
import * as L from 'leaflet';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage, validationErrors } from '../../core/http/problem-details.util';
import {
  INDIA_DEFAULT_COORDINATES,
  UserProfileDto,
  VerificationDocumentDto
} from '../../core/models/auth.models';
import {
  LocationSearchService,
  LocationSuggestion
} from '../../core/services/location-search.service';
import { LocationMiniMapComponent } from '../../shared/components/location-mini-map/location-mini-map.component';
import { formatIst } from '../../shared/utils/date.util';
import { hygieneOutOfFive, toHundredScale } from '../../shared/utils/hygiene.util';

type TagSeverity = 'success' | 'warn' | 'danger' | 'secondary' | 'info';

const PASSWORD_PATTERN = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,128}$/;

const passwordsMatch: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const password = control.get('newPassword')?.value as string | null;
  const confirm = control.get('confirmPassword')?.value as string | null;
  return password && confirm && password !== confirm ? { passwordMismatch: true } : null;
};

/**
 * Readable profile + KYC screen shared by every role, now editable: profile/address/NGO
 * capacity modal with a Leaflet pin picker, password change and sign-out-everywhere.
 */
@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [
    RouterLink,
    DecimalPipe,
    ReactiveFormsModule,
    ButtonModule,
    ConfirmDialogModule,
    DialogModule,
    InputNumberModule,
    InputTextModule,
    TagModule,
    TextareaModule,
    LocationMiniMapComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './profile.component.html',
  styleUrl: './profile.component.css'
})
export class ProfileComponent implements OnInit, OnDestroy, AfterViewChecked {
  protected readonly auth = inject(AuthService);

  private readonly fb = inject(FormBuilder);
  private readonly messages = inject(MessageService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly locationSearch = inject(LocationSearchService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly profile = signal<UserProfileDto | null>(this.auth.currentUser());
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly editVisible = signal(false);
  protected readonly savingProfile = signal(false);
  protected readonly editError = signal<string | null>(null);
  protected readonly editServerErrors = signal<Record<string, string>>({});
  protected readonly editSearching = signal(false);
  protected readonly editSuggestions = signal<LocationSuggestion[]>([]);

  protected readonly passwordVisible = signal(false);
  protected readonly savingPassword = signal(false);
  protected readonly passwordError = signal<string | null>(null);

  protected readonly signingOutAll = signal(false);

  protected readonly hasCoordinates = computed(() => {
    const profile = this.profile();
    return (
      profile?.latitude !== null &&
      profile?.latitude !== undefined &&
      profile.longitude !== null &&
      profile.longitude !== undefined
    );
  });

  protected readonly hygiene = computed(() =>
    toHundredScale(this.profile()?.hygieneScore ?? 100)
  );

  protected readonly hygieneFive = computed(() => hygieneOutOfFive(this.profile()?.hygieneScore));

  protected readonly isNgo = computed(() => this.profile()?.role === 'VerifiedNGO');

  protected readonly editForm = this.fb.nonNullable.group({
    phoneNumber: ['', [Validators.required, Validators.maxLength(20)]],
    address: ['', [Validators.maxLength(500)]],
    latitude: [INDIA_DEFAULT_COORDINATES.latitude as number, [Validators.required]],
    longitude: [INDIA_DEFAULT_COORDINATES.longitude as number, [Validators.required]],
    distributingAgencyName: ['', [Validators.maxLength(200)]],
    maxServingCapacity: [0, [Validators.min(1)]]
  });

  protected readonly passwordForm = this.fb.nonNullable.group(
    {
      currentPassword: ['', [Validators.required]],
      newPassword: ['', [Validators.required, Validators.pattern(PASSWORD_PATTERN)]],
      confirmPassword: ['', [Validators.required]]
    },
    { validators: [passwordsMatch] }
  );

  @ViewChild('editMapHost') private editMapHost?: ElementRef<HTMLDivElement>;

  private editMap: L.Map | null = null;
  private editMarker: L.Marker | null = null;
  private mapInitialised = false;
  private editMapUsesCountryDefault = false;
  private readonly addressTerms = new Subject<string>();

  constructor() {
    this.addressTerms
      .pipe(
        debounceTime(450),
        distinctUntilChanged(),
        switchMap((term) =>
          this.locationSearch.search(term).pipe(catchError(() => of([] as LocationSuggestion[])))
        ),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((results) => {
        this.editSearching.set(false);
        this.editSuggestions.set(results);
      });
  }

  ngOnInit(): void {
    this.refresh();
  }

  ngAfterViewChecked(): void {
    if (this.editVisible() && this.editMapHost?.nativeElement && !this.mapInitialised) {
      this.initMap();
    }
  }

  ngOnDestroy(): void {
    this.destroyMap();
  }

  protected refresh(): void {
    this.loading.set(true);

    this.auth.fetchMe().subscribe({
      next: (profile) => {
        this.profile.set(profile);
        this.loading.set(false);
        this.error.set(null);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(problemMessage(error, 'Your profile could not be refreshed.'));
      }
    });
  }

  protected roleLabel(role: string | undefined): string {
    switch (role) {
      case 'FoodDonor':
        return 'Food donor';
      case 'VerifiedNGO':
        return 'Verified NGO';
      case 'Admin':
        return 'Platform administrator';
      default:
        return role ?? 'Account';
    }
  }

  protected statusSeverity(status: string | undefined): TagSeverity {
    switch (status) {
      case 'Approved':
        return 'success';
      case 'Pending':
        return 'warn';
      case 'Rejected':
        return 'danger';
      default:
        return 'secondary';
    }
  }

  protected statusIcon(status: string | undefined): string {
    switch (status) {
      case 'Approved':
        return 'pi pi-verified';
      case 'Pending':
        return 'pi pi-clock';
      case 'Rejected':
        return 'pi pi-times-circle';
      default:
        return 'pi pi-info-circle';
    }
  }

  protected coordinates(profile: UserProfileDto): string {
    return `${Number(profile.latitude).toFixed(5)}, ${Number(profile.longitude).toFixed(5)}`;
  }

  protected uploadedAt(document: VerificationDocumentDto): string {
    return formatIst(document.uploadedAtUtc);
  }

  protected memberSince(utc: string): string {
    return formatIst(utc, { day: '2-digit', month: 'short', year: 'numeric' });
  }

  protected fileSize(bytes: number): string {
    if (bytes < 1024) {
      return `${bytes} B`;
    }
    if (bytes < 1024 * 1024) {
      return `${(bytes / 1024).toFixed(1)} KB`;
    }
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }

  protected shortHash(hash: string): string {
    return hash.length > 16 ? `${hash.slice(0, 16)}…` : hash;
  }

  /* --------------------------------------------------------- edit profile */

  protected openEditProfile(): void {
    const profile = this.profile();

    if (!profile) {
      return;
    }

    this.editError.set(null);
    this.editServerErrors.set({});
    this.savingProfile.set(false);
    this.mapInitialised = false;
    this.editMapUsesCountryDefault = profile.latitude == null;
    this.editSearching.set(false);
    this.editSuggestions.set([]);
    this.editForm.reset({
      phoneNumber: profile.phoneNumber ?? '',
      address: profile.address ?? '',
      latitude: profile.latitude ?? INDIA_DEFAULT_COORDINATES.latitude,
      longitude: profile.longitude ?? INDIA_DEFAULT_COORDINATES.longitude,
      distributingAgencyName: profile.distributingAgencyName ?? '',
      maxServingCapacity: profile.maxServingCapacity ?? 0
    });
    this.editVisible.set(true);
  }

  protected onEditHide(): void {
    this.destroyMap();
    this.mapInitialised = false;
    this.editSearching.set(false);
    this.editSuggestions.set([]);
  }

  /** Debounced Photon/Nominatim address search for the edit dialog. */
  protected onEditAddressSearch(event: Event): void {
    const value = (event.target as HTMLInputElement).value.trim();
    this.editSearching.set(value.length >= 3);
    this.addressTerms.next(value);
  }

  protected selectEditSuggestion(suggestion: LocationSuggestion): void {
    const latitude = Number(suggestion.latitude.toFixed(6));
    const longitude = Number(suggestion.longitude.toFixed(6));

    this.editForm.patchValue({
      address: suggestion.address.slice(0, 500),
      latitude,
      longitude
    });
    this.editForm.controls.address.markAsDirty();
    this.editForm.controls.latitude.markAsDirty();
    this.editForm.controls.longitude.markAsDirty();
    this.editMapUsesCountryDefault = false;
    this.editSuggestions.set([]);
    this.editSearching.set(false);
    this.focusMap(latitude, longitude);
  }

  protected useEditGps(): void {
    if (!('geolocation' in navigator)) {
      this.messages.add({
        severity: 'warn',
        summary: 'GPS unavailable',
        detail: 'This browser cannot access your location. Drop the pin on the map instead.'
      });
      return;
    }

    navigator.geolocation.getCurrentPosition(
      (position) => {
        const latitude = Number(position.coords.latitude.toFixed(6));
        const longitude = Number(position.coords.longitude.toFixed(6));
        this.editForm.patchValue({ latitude, longitude });
        this.editMapUsesCountryDefault = false;
        this.focusMap(latitude, longitude);

        this.messages.add({
          severity: 'success',
          summary: 'Location captured',
          detail: `Pin placed within about ${Math.round(position.coords.accuracy)} m.`
        });
      },
      () => {
        this.messages.add({
          severity: 'warn',
          summary: 'Location denied',
          detail: 'GPS permission was denied. Pick your location directly on the map.'
        });
      },
      { enableHighAccuracy: true, timeout: 10_000, maximumAge: 60_000 }
    );
  }

  protected saveProfile(): void {
    this.editForm.markAllAsTouched();

    if (this.savingProfile() || this.editForm.invalid) {
      return;
    }

    const raw = this.editForm.getRawValue();
    const profile = this.profile();

    this.savingProfile.set(true);
    this.editError.set(null);
    this.editServerErrors.set({});

    this.auth
      .updateProfile({
        phoneNumber: raw.phoneNumber.trim(),
        address: raw.address.trim() || null,
        latitude: raw.latitude,
        longitude: raw.longitude,
        distributingAgencyName:
          profile?.role === 'VerifiedNGO' ? raw.distributingAgencyName.trim() || null : null,
        maxServingCapacity:
          profile?.role === 'VerifiedNGO' && raw.maxServingCapacity > 0
            ? raw.maxServingCapacity
            : null
      })
      .subscribe({
        next: (updated) => {
          this.savingProfile.set(false);
          this.profile.set(updated);
          this.editVisible.set(false);
          this.messages.add({
            severity: 'success',
            summary: 'Profile updated',
            detail: 'Your contact, address and pickup location were saved.',
            life: 4500
          });
        },
        error: (error: unknown) => {
          this.savingProfile.set(false);
          this.editServerErrors.set(validationErrors(error));
          this.editError.set(problemMessage(error, 'Your profile could not be saved.'));
        }
      });
  }

  protected editServerError(field: string): string | null {
    return this.editServerErrors()[field] ?? null;
  }

  /* ------------------------------------------------------- change password */

  protected openChangePassword(): void {
    this.passwordForm.reset({ currentPassword: '', newPassword: '', confirmPassword: '' });
    this.passwordError.set(null);
    this.savingPassword.set(false);
    this.passwordVisible.set(true);
  }

  protected submitPasswordChange(): void {
    this.passwordForm.markAllAsTouched();

    if (this.savingPassword()) {
      return;
    }

    if (this.passwordForm.controls.currentPassword.invalid) {
      this.passwordError.set('Enter your current password.');
      return;
    }

    if (this.passwordForm.controls.newPassword.invalid) {
      this.passwordError.set(
        'Use 8+ characters with an uppercase letter, a lowercase letter and a digit.'
      );
      return;
    }

    if (this.passwordForm.hasError('passwordMismatch')) {
      this.passwordError.set('The new password and confirmation do not match.');
      return;
    }

    const raw = this.passwordForm.getRawValue();
    this.savingPassword.set(true);
    this.passwordError.set(null);

    this.auth
      .changePassword({
        currentPassword: raw.currentPassword,
        newPassword: raw.newPassword,
        refreshToken: this.auth.refreshToken()
      })
      .subscribe({
        next: () => {
          this.savingPassword.set(false);
          this.passwordVisible.set(false);
          this.passwordForm.reset();
          this.messages.add({
            severity: 'success',
            summary: 'Password changed',
            detail: 'All other devices were signed out. This session stays active.',
            life: 6000
          });
        },
        error: (error: unknown) => {
          this.savingPassword.set(false);
          this.passwordError.set(problemMessage(error, 'The password could not be changed.'));
        }
      });
  }

  protected confirmSignOutAll(): void {
    if (this.signingOutAll()) {
      return;
    }

    this.confirmation.confirm({
      header: 'Sign out all other devices?',
      message:
        'Every other refresh token for this account will be revoked. This browser stays signed in until the current session ends.',
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: 'Sign out everywhere',
      rejectLabel: 'Cancel',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.signOutAll()
    });
  }

  private signOutAll(): void {
    this.signingOutAll.set(true);

    this.auth.logoutAll().subscribe({
      next: () => {
        this.signingOutAll.set(false);
        this.messages.add({
          severity: 'success',
          summary: 'All other devices signed out',
          detail: 'Every other refresh token has been revoked.',
          life: 5000
        });
      },
      error: (error: unknown) => {
        this.signingOutAll.set(false);
        this.messages.add({
          severity: 'error',
          summary: 'Could not sign out other devices',
          detail: problemMessage(error, 'Please retry in a moment.'),
          life: 6000
        });
      }
    });
  }

  /* ------------------------------------------------------------- map */

  private initMap(): void {
    const host = this.editMapHost?.nativeElement;

    if (!host) {
      return;
    }

    this.destroyMap();

    const latitude = this.editForm.controls.latitude.value;
    const longitude = this.editForm.controls.longitude.value;

    const map = L.map(host, {
      center: [latitude, longitude],
      zoom: this.editMapUsesCountryDefault ? 5 : 15,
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

    this.editMap = map;
    this.editMarker = marker;
    this.mapInitialised = true;

    window.setTimeout(() => map.invalidateSize(), 120);
  }

  private patchCoordinates(latitude: number, longitude: number): void {
    this.editForm.patchValue({
      latitude: Number(latitude.toFixed(6)),
      longitude: Number(longitude.toFixed(6))
    });
    this.editForm.controls.latitude.markAsDirty();
    this.editForm.controls.longitude.markAsDirty();
  }

  private focusMap(latitude: number, longitude: number): void {
    this.editMap?.setView([latitude, longitude], 16);
    this.editMarker?.setLatLng([latitude, longitude]);
  }

  private destroyMap(): void {
    this.editMap?.remove();
    this.editMap = null;
    this.editMarker = null;
  }

  private pinIcon(): L.DivIcon {
    const svg = `
      <svg xmlns="http://www.w3.org/2000/svg" width="32" height="44" viewBox="0 0 32 44" fill="none">
        <path d="M16 42.5s12.5-15.7 12.5-25A12.5 12.5 0 1 0 3.5 17.5c0 9.3 12.5 25 12.5 25Z"
              fill="#059669" stroke="#047857" stroke-width="1.5"/>
        <circle cx="16" cy="16.5" r="5" fill="#ecfdf5"/>
      </svg>`;

    return L.divIcon({
      className: 'profile-map__pin',
      html: svg,
      iconSize: [32, 44],
      iconAnchor: [16, 42]
    });
  }
}
