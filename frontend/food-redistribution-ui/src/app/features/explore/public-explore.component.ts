import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  ViewChild,
  computed,
  inject,
  signal
} from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import * as L from 'leaflet';
import { AuthService } from '../../core/auth/auth.service';
import { assetUrl } from '../../core/http/api-url.util';
import { problemMessage } from '../../core/http/problem-details.util';
import { INDIA_DEFAULT_COORDINATES } from '../../core/models/auth.models';
import {
  FOOD_CATEGORY_LABELS,
  FOOD_CATEGORY_OPTIONS,
  FoodCategory,
  LiveFeedSort,
  PublicImpactDto,
  PublicListingDto
} from '../../core/models/listing.models';
import { ListingsService } from '../../core/services/listings.service';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';

type ExploreView = 'list' | 'map';
type CategoryFilter = FoodCategory | 'all';

interface GeoOrigin {
  latitude: number;
  longitude: number;
}

const SEARCH_DEBOUNCE_MS = 350;

/**
 * Anonymous Pan-India landing page. Shows the live public surplus feed, lets guests search and
 * filter without an account, and defers sign-in until they claim portions or post food.
 */
@Component({
  selector: 'app-public-explore',
  standalone: true,
  imports: [
    DecimalPipe,
    FormsModule,
    ButtonModule,
    InputTextModule,
    SelectModule,
    CountdownTimerComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './public-explore.component.html',
  styleUrl: './public-explore.component.css'
})
export class PublicExploreComponent implements AfterViewInit, OnDestroy {
  protected readonly auth = inject(AuthService);

  private readonly listingsService = inject(ListingsService);
  private readonly router = inject(Router);

  protected readonly listings = signal<PublicListingDto[]>([]);
  protected readonly impact = signal<PublicImpactDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly viewMode = signal<ExploreView>('list');
  protected readonly category = signal<CategoryFilter>('all');
  protected readonly sortBy = signal<LiveFeedSort>('expiringSoonest');
  protected readonly searchTerm = signal('');
  protected readonly origin = signal<GeoOrigin | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly selectedId = signal<string | null>(null);

  protected readonly selectedListing = computed(
    () => this.listings().find((listing) => listing.id === this.selectedId()) ?? null
  );

  protected readonly totalRemainingServings = computed(() =>
    this.listings().reduce((total, listing) => total + listing.remainingServings, 0)
  );

  protected readonly categoryOptions: { label: string; value: CategoryFilter }[] = [
    { label: 'All categories', value: 'all' },
    ...FOOD_CATEGORY_OPTIONS.map((option) => ({
      label: option.label,
      value: option.value as CategoryFilter
    }))
  ];

  protected readonly sortOptions: { label: string; value: LiveFeedSort }[] = [
    { label: 'Expiring soonest', value: 'expiringSoonest' },
    { label: 'Nearest to me', value: 'nearest' }
  ];

  @ViewChild('publicMapHost') private mapHost?: ElementRef<HTMLDivElement>;

  private map: L.Map | null = null;
  private markerLayer: L.LayerGroup | null = null;
  private searchTimer: ReturnType<typeof setTimeout> | null = null;
  private requestId = 0;

  constructor() {
    this.load();
    this.loadImpact();
  }

  ngAfterViewInit(): void {
    if (this.viewMode() === 'map') {
      window.setTimeout(() => this.initMap(), 80);
    }
  }

  ngOnDestroy(): void {
    this.clearSearchTimer();
    this.destroyMap();
  }

  protected setView(view: ExploreView): void {
    this.viewMode.set(view);

    if (view === 'map') {
      window.setTimeout(() => this.initMap(), 60);
    } else {
      this.destroyMap();
    }
  }

  protected onSearchInput(event: Event): void {
    this.searchTerm.set((event.target as HTMLInputElement).value);
    this.clearSearchTimer();
    this.searchTimer = setTimeout(() => {
      this.searchTimer = null;
      this.load();
    }, SEARCH_DEBOUNCE_MS);
  }

  protected onCategoryChange(value: CategoryFilter): void {
    this.category.set(value);
    this.load();
  }

  protected onSortChange(value: LiveFeedSort): void {
    if (value === 'nearest') {
      this.requestGpsThenSort();
      return;
    }

    this.sortBy.set('expiringSoonest');
    this.origin.set(null);
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set(null);
    const requestId = ++this.requestId;
    const category = this.category();
    const origin = this.origin();

    this.listingsService
      .getPublicListings({
        lat: origin?.latitude,
        lng: origin?.longitude,
        category: category === 'all' ? undefined : category,
        search: this.searchTerm().trim() || undefined,
        sortBy: this.sortBy()
      })
      .subscribe({
        next: (listings) => {
          if (requestId !== this.requestId) {
            return;
          }
          this.listings.set(listings);
          this.loading.set(false);
          this.selectedId.set(null);
          this.renderMarkers();
        },
        error: (error: unknown) => {
          if (requestId !== this.requestId) {
            return;
          }
          this.loading.set(false);
          this.error.set(problemMessage(error, 'Live surplus could not be loaded.'));
          this.renderMarkers();
        }
      });
  }

  protected claimPortions(): void {
    if (!this.auth.isAuthenticated()) {
      void this.router.navigate(['/login'], { queryParams: { returnUrl: '/ngo/live' } });
      return;
    }

    const destination =
      this.auth.userRole() === 'VerifiedNGO' ? '/ngo/live' : this.auth.defaultRouteFor();
    void this.router.navigateByUrl(destination);
  }

  protected postSurplus(): void {
    if (!this.auth.isAuthenticated()) {
      void this.router.navigate(['/login'], { queryParams: { returnUrl: '/donor/batches' } });
      return;
    }

    const destination =
      this.auth.userRole() === 'FoodDonor' ? '/donor/batches' : this.auth.defaultRouteFor();
    void this.router.navigateByUrl(destination);
  }

  protected categoryLabel(category: FoodCategory): string {
    return FOOD_CATEGORY_LABELS[category];
  }

  protected photoUrl(url: string | null): string | null {
    return assetUrl(url);
  }

  protected categoryIcon(category: FoodCategory): string {
    switch (category) {
      case 'Bakery':
        return 'pi pi-star-fill';
      case 'RawProduce':
        return 'pi pi-sun';
      case 'Packaged':
        return 'pi pi-box';
      default:
        return 'pi pi-heart-fill';
    }
  }

  private loadImpact(): void {
    this.listingsService.getPublicImpact().subscribe({
      next: (impact) => this.impact.set(impact),
      error: () => undefined
    });
  }

  protected selectListing(listing: PublicListingDto): void {
    this.selectedId.set(listing.id);
  }

  protected closeSelected(): void {
    this.selectedId.set(null);
  }

  private requestGpsThenSort(): void {
    if (!('geolocation' in navigator)) {
      this.notice.set('This browser cannot access GPS. Showing the soonest-expiring batches.');
      this.sortBy.set('expiringSoonest');
      this.origin.set(null);
      this.load();
      return;
    }

    navigator.geolocation.getCurrentPosition(
      (position) => {
        this.notice.set(null);
        this.origin.set({
          latitude: Number(position.coords.latitude.toFixed(6)),
          longitude: Number(position.coords.longitude.toFixed(6))
        });
        this.sortBy.set('nearest');
        this.load();
      },
      () => {
        this.notice.set('GPS permission was denied. Showing the soonest-expiring batches.');
        this.sortBy.set('expiringSoonest');
        this.origin.set(null);
        this.load();
      },
      { enableHighAccuracy: false, timeout: 8_000, maximumAge: 300_000 }
    );
  }

  private initMap(): void {
    const host = this.mapHost?.nativeElement;

    if (!host) {
      return;
    }

    this.destroyMap();

    const map = L.map(host, {
      center: [INDIA_DEFAULT_COORDINATES.latitude, INDIA_DEFAULT_COORDINATES.longitude],
      zoom: 5,
      zoomControl: true
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors'
    }).addTo(map);

    this.map = map;
    this.markerLayer = L.layerGroup().addTo(map);

    this.renderMarkers();
    window.setTimeout(() => map.invalidateSize(), 80);
  }

  private renderMarkers(): void {
    const map = this.map;
    const layer = this.markerLayer;

    if (!map || !layer) {
      return;
    }

    layer.clearLayers();

    for (const listing of this.listings()) {
      const marker = L.marker([listing.latitude, listing.longitude], {
        icon: this.pinIcon(),
        title: listing.title
      });

      marker.on('click', () => this.selectListing(listing));
      layer.addLayer(marker);
    }

    if (this.listings().length === 0) {
      map.setView(
        [INDIA_DEFAULT_COORDINATES.latitude, INDIA_DEFAULT_COORDINATES.longitude],
        5
      );
      return;
    }

    const bounds = L.latLngBounds(
      this.listings().map(
        (listing) => [listing.latitude, listing.longitude] as [number, number]
      )
    );
    map.fitBounds(bounds.pad(0.2), { maxZoom: 11 });
  }

  private destroyMap(): void {
    this.map?.remove();
    this.map = null;
    this.markerLayer = null;
  }

  private clearSearchTimer(): void {
    if (this.searchTimer) {
      clearTimeout(this.searchTimer);
      this.searchTimer = null;
    }
  }

  private pinIcon(): L.DivIcon {
    const svg = `
      <svg xmlns="http://www.w3.org/2000/svg" width="32" height="44" viewBox="0 0 32 44" fill="none">
        <path d="M16 42.5s12.5-15.7 12.5-25A12.5 12.5 0 1 0 3.5 17.5c0 9.3 12.5 25 12.5 25Z"
              fill="#059669" stroke="#047857" stroke-width="1.5"/>
        <circle cx="16" cy="16.5" r="5" fill="#ecfdf5"/>
      </svg>`;

    return L.divIcon({
      className: 'public-map__pin',
      html: svg,
      iconSize: [32, 44],
      iconAnchor: [16, 42]
    });
  }
}
