import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnDestroy,
  computed,
  effect,
  inject,
  input,
  signal
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { SelectModule } from 'primeng/select';
import { TabsModule } from 'primeng/tabs';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem-details.util';
import { KOLKATA_DEFAULT_COORDINATES } from '../../core/models/auth.models';
import { BatchDetail } from '../../core/models/batch-detail.models';
import {
  FOOD_CATEGORY_LABELS,
  FOOD_CATEGORY_OPTIONS,
  FoodCategory,
  LiveFeedSort,
  LiveListingDto,
  NgoReservationDto
} from '../../core/models/listing.models';
import { ListingsService } from '../../core/services/listings.service';
import { ReservationsService } from '../../core/services/reservations.service';
import { SignalRService } from '../../core/services/signalr.service';
import { BatchDetailDrawerComponent } from '../../shared/components/batch-detail-drawer/batch-detail-drawer.component';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import { hygieneOutOfFive, hygieneTone } from '../../shared/utils/hygiene.util';
import { ClaimBatchDialogComponent } from './claim-batch-dialog.component';
import { NgoLiveMapComponent } from './ngo-live-map.component';
import { NgoReservationsComponent } from './ngo-reservations.component';

type FeedView = 'list' | 'map';
type CategoryFilter = FoodCategory | 'all';

interface GeoOrigin {
  latitude: number;
  longitude: number;
}

/**
 * Verified-NGO workspace. The live feed is fetched once and then kept current purely by
 * SignalR events (no polling); filters re-query with the exact `category` and `sortBy`
 * values accepted by GET /api/listings/live.
 */
@Component({
  selector: 'app-ngo-dashboard',
  standalone: true,
  imports: [
    FormsModule,
    ButtonModule,
    ConfirmDialogModule,
    InputTextModule,
    ProgressBarModule,
    SelectModule,
    TabsModule,
    BatchDetailDrawerComponent,
    CountdownTimerComponent,
    StatusBadgeComponent,
    ClaimBatchDialogComponent,
    NgoLiveMapComponent,
    NgoReservationsComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ngo-dashboard.component.html',
  styleUrl: './ngo-dashboard.component.css'
})
export class NgoDashboardComponent implements OnDestroy {
  protected readonly auth = inject(AuthService);
  protected readonly signalR = inject(SignalRService);

  /** Route-driven section (`live` / `pickups`) and query-driven view/filter. */
  readonly section = input<string>('live');
  readonly view = input<string | undefined>(undefined);
  readonly filter = input<string | undefined>(undefined);

  private readonly listingsService = inject(ListingsService);
  private readonly reservationsService = inject(ReservationsService);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);

  private readonly savedOrigin: GeoOrigin = {
    latitude:
      this.auth.currentUser()?.latitude ?? KOLKATA_DEFAULT_COORDINATES.latitude,
    longitude:
      this.auth.currentUser()?.longitude ?? KOLKATA_DEFAULT_COORDINATES.longitude
  };

  protected readonly liveListings = signal<LiveListingDto[]>([]);
  protected readonly reservations = signal<NgoReservationDto[]>([]);
  protected readonly loadingFeed = signal(true);
  protected readonly loadingReservations = signal(true);
  protected readonly feedError = signal<string | null>(null);
  protected readonly activeTab = signal<string | number>('feed');
  protected readonly viewMode = signal<FeedView>('list');
  protected readonly category = signal<CategoryFilter>('all');
  protected readonly sortBy = signal<LiveFeedSort>('nearest');
  protected readonly origin = signal<GeoOrigin>(this.savedOrigin);
  protected readonly useGps = signal(false);
  protected readonly gpsBusy = signal(false);
  protected readonly newListingIds = signal<ReadonlySet<string>>(new Set<string>());
  protected readonly claimDialogVisible = signal(false);
  protected readonly claimTarget = signal<LiveListingDto | null>(null);
  protected readonly searchTerm = signal('');
  protected readonly detailVisible = signal(false);
  protected readonly detailTarget = signal<LiveListingDto | null>(null);

  protected readonly pickupFilter = computed(() => this.filter() ?? 'all');

  protected readonly filteredLiveListings = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const listings = this.liveListings();

    if (!term) {
      return listings;
    }

    return listings.filter(
      (listing) =>
        listing.title.toLowerCase().includes(term) ||
        listing.donorName.toLowerCase().includes(term) ||
        listing.pickupAddress.toLowerCase().includes(term)
    );
  });

  protected readonly detailView = computed<BatchDetail | null>(() => {
    const listing = this.detailTarget();

    if (!listing) {
      return null;
    }

    return {
      id: listing.id,
      title: listing.title,
      description: listing.description,
      foodCategory: listing.foodCategory,
      storageCondition: listing.storageCondition,
      status: listing.status,
      statusKind: 'listing',
      expiresAtUtc: listing.expiresAtUtc,
      preparedAtUtc: listing.preparedAtUtc,
      donorName: listing.donorName,
      donorHygieneScore: listing.donorHygieneScore,
      hygieneConfirmed: listing.hygieneConfirmed,
      totalServings: listing.totalServings,
      remainingServings: listing.remainingServings,
      pickupAddress: listing.pickupAddress,
      latitude: listing.latitude,
      longitude: listing.longitude,
      distanceKm: listing.distanceKm
    };
  });

  protected readonly ngoName = computed(
    () => this.auth.currentUser()?.fullName ?? 'NGO workspace'
  );

  protected readonly agencyName = computed(
    () => this.auth.currentUser()?.distributingAgencyName ?? 'Registered distributing agency'
  );

  protected readonly maxCapacity = computed(
    () => this.auth.currentUser()?.maxServingCapacity ?? 0
  );

  protected readonly categoryOptions: { label: string; value: CategoryFilter }[] = [
    { label: 'All categories', value: 'all' },
    ...FOOD_CATEGORY_OPTIONS.map((option) => ({
      label: option.label,
      value: option.value as CategoryFilter
    }))
  ];

  protected readonly sortOptions: { label: string; value: LiveFeedSort }[] = [
    { label: 'Nearest first', value: 'nearest' },
    { label: 'Expiring soonest', value: 'expiringSoonest' }
  ];

  protected readonly servingsAvailable = computed(() =>
    this.liveListings().reduce((total, listing) => total + listing.remainingServings, 0)
  );

  protected readonly activePickups = computed(
    () => this.reservations().filter((reservation) => reservation.status === 'Reserved').length
  );

  protected readonly completedRescues = computed(
    () => this.reservations().filter((reservation) => reservation.status === 'PickedUp').length
  );

  protected readonly connectionState = this.signalR.connectionState;

  protected readonly liveLabel = computed(() => {
    switch (this.connectionState()) {
      case 'connected':
        return 'Live updates connected';
      case 'reconnecting':
        return 'Reconnecting…';
      default:
        return 'Live updates offline';
    }
  });

  protected readonly originLabel = computed(() =>
    this.useGps() ? 'Using browser GPS' : 'Using saved Kolkata location'
  );

  private feedRequestId = 0;
  private reservationsRequestId = 0;
  private refreshTimer: ReturnType<typeof setTimeout> | null = null;
  private highlightTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    this.loadFeed();
    this.loadReservations();
    this.wireRealtime();

    effect(
      () => {
        this.activeTab.set(this.section() === 'pickups' ? 'pickups' : 'feed');
      },
      { allowSignalWrites: true }
    );

    effect(
      () => {
        this.viewMode.set(this.view() === 'map' ? 'map' : 'list');
      },
      { allowSignalWrites: true }
    );
  }

  ngOnDestroy(): void {
    this.clearRefreshTimer();
    this.clearHighlightTimer();
  }

  protected loadFeed(background = false): void {
    if (!background) {
      this.loadingFeed.set(true);
    }

    const origin = this.origin();
    const category = this.category();
    const requestId = ++this.feedRequestId;

    this.listingsService
      .getLiveListings({
        lat: origin.latitude,
        lng: origin.longitude,
        category: category === 'all' ? undefined : category,
        sortBy: this.sortBy()
      })
      .subscribe({
        next: (listings) => {
          if (requestId !== this.feedRequestId) {
            return;
          }

          this.liveListings.set(listings);
          this.loadingFeed.set(false);
          this.feedError.set(null);
          this.syncClaimTarget(listings);
          this.syncDetailTarget(listings);
        },
        error: (error: unknown) => {
          if (requestId !== this.feedRequestId) {
            return;
          }

          this.loadingFeed.set(false);
          const message = problemMessage(error, 'The live surplus feed could not be loaded.');
          this.feedError.set(message);

          if (!background) {
            this.messages.add({
              severity: 'error',
              summary: 'Live feed unavailable',
              detail: message,
              life: 6000
            });
          }
        }
      });
  }

  protected loadReservations(background = true): void {
    if (!background) {
      this.loadingReservations.set(true);
    }

    const requestId = ++this.reservationsRequestId;

    this.reservationsService.getMyReservations().subscribe({
      next: (reservations) => {
        if (requestId !== this.reservationsRequestId) {
          return;
        }

        this.reservations.set(reservations);
        this.loadingReservations.set(false);
      },
      error: (error: unknown) => {
        if (requestId !== this.reservationsRequestId) {
          return;
        }

        this.loadingReservations.set(false);

        if (!background) {
          this.messages.add({
            severity: 'error',
            summary: 'Pickups unavailable',
            detail: problemMessage(error, 'Your claims could not be loaded.'),
            life: 6000
          });
        }
      }
    });
  }

  protected refreshNow(): void {
    this.loadFeed();
    this.loadReservations(true);
  }

  protected toggleGps(): void {
    if (this.gpsBusy()) {
      return;
    }

    if (this.useGps()) {
      this.useGps.set(false);
      this.origin.set(this.savedOrigin);
      this.messages.add({
        severity: 'info',
        summary: 'Saved location restored',
        detail: 'Distances use your registered NGO coordinates.',
        life: 3500
      });
      this.loadFeed(true);
      return;
    }

    if (!('geolocation' in navigator)) {
      this.messages.add({
        severity: 'warn',
        summary: 'GPS unavailable',
        detail: 'This browser cannot access your location. Using your saved Kolkata coordinates.',
        life: 6000
      });
      return;
    }

    this.gpsBusy.set(true);

    navigator.geolocation.getCurrentPosition(
      (position) => {
        this.gpsBusy.set(false);
        this.useGps.set(true);
        this.origin.set({
          latitude: Number(position.coords.latitude.toFixed(6)),
          longitude: Number(position.coords.longitude.toFixed(6))
        });
        this.messages.add({
          severity: 'success',
          summary: 'Using your current location',
          detail: `Distances recalculated from your browser position (±${Math.round(
            position.coords.accuracy
          )} m).`,
          life: 4500
        });
        this.loadFeed(true);
      },
      () => {
        this.gpsBusy.set(false);
        this.useGps.set(false);
        this.origin.set(this.savedOrigin);
        this.messages.add({
          severity: 'warn',
          summary: 'GPS permission denied',
          detail: 'Falling back to your saved Kolkata coordinates for distances.',
          life: 6000
        });
        this.loadFeed(true);
      },
      { enableHighAccuracy: true, timeout: 10_000, maximumAge: 60_000 }
    );
  }

  protected setView(view: FeedView): void {
    this.viewMode.set(view);
  }

  /** KPI → dedicated All Live Surplus route (list or map view). */
  protected goToLive(view: FeedView = 'list'): void {
    void this.router.navigate(
      ['/ngo/live'],
      view === 'map' ? { queryParams: { view: 'map' } } : {}
    );
  }

  /** KPI → My Pickups route with the requested status filter pre-applied. */
  protected goToPickupFilter(filter: 'active' | 'completed'): void {
    void this.router.navigate(['/ngo/pickups'], { queryParams: { filter } });
  }

  protected onTabChange(value: string | number): void {
    const path = value === 'pickups' ? '/ngo/pickups' : '/ngo/live';

    if (!this.router.url.startsWith(path)) {
      void this.router.navigate([path]);
    }
  }

  protected openDetail(listing: LiveListingDto): void {
    this.detailTarget.set(listing);
    this.detailVisible.set(true);
  }

  protected claimFromDetail(): void {
    const listing = this.detailTarget();
    this.detailVisible.set(false);

    if (listing) {
      this.openClaim(listing);
    }
  }

  protected onCategoryChange(value: CategoryFilter): void {
    this.category.set(value);
    this.loadFeed();
  }

  protected onSortChange(value: LiveFeedSort): void {
    this.sortBy.set(value);
    this.loadFeed();
  }

  protected clearFilters(): void {
    this.searchTerm.set('');
    this.category.set('all');
    this.loadFeed();
  }

  protected openClaim(listing: LiveListingDto): void {
    this.claimTarget.set(listing);
    this.claimDialogVisible.set(true);
  }

  protected onClaimed(reservation: NgoReservationDto): void {
    this.messages.add({
      severity: 'success',
      summary: 'Claim confirmed',
      detail: `Pickup OTP ${reservation.pickupOtpCode} · ${reservation.claimedServings} servings for ${reservation.assignedVolunteerName}.`,
      life: 10_000
    });
    this.loadFeed(true);
    this.loadReservations(true);
  }

  protected onClaimConflict(): void {
    this.loadFeed(true);
  }

  protected goToPickups(): void {
    this.claimDialogVisible.set(false);
    this.loadReservations(true);
    void this.router.navigate(['/ngo/pickups']);
  }

  protected onReservationsChanged(): void {
    this.loadReservations(true);
    this.loadFeed(true);
  }

  protected categoryLabel(category: FoodCategory): string {
    return FOOD_CATEGORY_LABELS[category];
  }

  protected remainingPercent(listing: LiveListingDto): number {
    if (listing.totalServings <= 0) {
      return 0;
    }
    return Math.round((listing.remainingServings / listing.totalServings) * 100);
  }

  protected reservedServings(listing: LiveListingDto): number {
    return Math.max(0, listing.totalServings - listing.remainingServings);
  }

  protected distanceLabel(listing: LiveListingDto): string {
    return listing.distanceKm === null
      ? 'Distance unavailable'
      : `${listing.distanceKm.toFixed(1)} km away`;
  }

  protected claimLimit(listing: LiveListingDto): number {
    return Math.min(listing.remainingServings, this.maxCapacity());
  }

  protected hygieneOutOfFive(score: number): string {
    return hygieneOutOfFive(score);
  }

  protected hygieneTone(score: number): 'good' | 'fair' | 'poor' {
    return hygieneTone(score);
  }

  protected isNew(listingId: string): boolean {
    return this.newListingIds().has(listingId);
  }

  protected isFiltered(): boolean {
    return this.category() !== 'all' || this.searchTerm().trim().length > 0;
  }

  private wireRealtime(): void {
    this.signalR.newListing$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        this.highlightListing(event.listingId);
        this.messages.add({
          severity: 'success',
          summary: 'New surplus batch posted nearby!',
          detail: `${event.title} · ${event.remainingServings} servings · ${event.pickupAddress}`,
          life: 7000
        });
        this.scheduleRefresh();
      });

    this.signalR.listingUpdated$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        this.messages.add({
          severity: 'info',
          summary: 'Batch claimed / updated',
          detail: `Portions changed · ${event.remainingServings} servings left on this batch.`,
          life: 4500
        });
        this.scheduleRefresh();
      });

    this.signalR.listingExpired$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.messages.add({
          severity: 'warn',
          summary: 'Batch expired',
          detail: 'A surplus batch passed its safe-until time and left the live feed.',
          life: 6000
        });
        this.scheduleRefresh();
      });

    this.signalR.qualityAlert$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        this.messages.add({
          severity: 'error',
          summary: 'Quality alert logged',
          detail: `${event.qualityRemarks ?? 'Stale food was rejected at handover.'} Donor hygiene score is now ${event.hygieneScore.toFixed(0)} / 100.`,
          life: 8000
        });
        this.scheduleRefresh();
      });
  }

  private scheduleRefresh(): void {
    this.clearRefreshTimer();

    this.refreshTimer = setTimeout(() => {
      this.refreshTimer = null;
      this.loadFeed(true);
      this.loadReservations(true);
    }, 350);
  }

  private highlightListing(listingId: string): void {
    const next = new Set(this.newListingIds());
    next.add(listingId);
    this.newListingIds.set(next);

    this.clearHighlightTimer();
    this.highlightTimer = setTimeout(() => {
      this.highlightTimer = null;
      this.newListingIds.set(new Set<string>());
    }, 9000);
  }

  private syncClaimTarget(listings: LiveListingDto[]): void {
    const current = this.claimTarget();

    if (!current) {
      return;
    }

    this.claimTarget.set(listings.find((listing) => listing.id === current.id) ?? null);
  }

  private syncDetailTarget(listings: LiveListingDto[]): void {
    const current = this.detailTarget();

    if (!current) {
      return;
    }

    this.detailTarget.set(listings.find((listing) => listing.id === current.id) ?? null);
  }

  private clearRefreshTimer(): void {
    if (this.refreshTimer) {
      clearTimeout(this.refreshTimer);
      this.refreshTimer = null;
    }
  }

  private clearHighlightTimer(): void {
    if (this.highlightTimer) {
      clearTimeout(this.highlightTimer);
      this.highlightTimer = null;
    }
  }
}
