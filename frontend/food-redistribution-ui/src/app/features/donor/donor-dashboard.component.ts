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
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { TabsModule } from 'primeng/tabs';
import { AuthService } from '../../core/auth/auth.service';
import { assetUrl } from '../../core/http/api-url.util';
import { problemMessage } from '../../core/http/problem-details.util';
import {
  DonorListingDto,
  DonorReservationDto,
  LISTING_STATUS_LABELS
} from '../../core/models/listing.models';
import { ListingsService } from '../../core/services/listings.service';
import { NotificationService } from '../../core/services/notification.service';
import { SignalRService } from '../../core/services/signalr.service';
import { ClaimTrackingPanelComponent } from '../../shared/components/claim-tracking-panel/claim-tracking-panel.component';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import {
  hygieneOutOfFive,
  hygienePercent,
  hygieneTone,
  toHundredScale
} from '../../shared/utils/hygiene.util';
import { PostBatchDialogComponent } from './post-batch-dialog/post-batch-dialog.component';
import { OtpHandoverDialogComponent } from './otp-handover-dialog/otp-handover-dialog.component';

type DonorTab = 'batches' | 'handovers';
type BatchFilter = 'all' | 'active' | 'completed' | 'expired';
type FreshnessTone = 'fresh' | 'stale' | 'pending' | 'cancelled';

interface PendingHandover {
  listing: DonorListingDto;
  reservation: DonorReservationDto;
}

/**
 * Donor workspace: route-driven "My Batches" and "Pending Handovers" sections, filter chips,
 * instant search, clickable cards that open the dedicated listing page, and the existing
 * split-claim / OTP handover flow unchanged.
 */
@Component({
  selector: 'app-donor-dashboard',
  standalone: true,
  imports: [
    FormsModule,
    ButtonModule,
    InputTextModule,
    ProgressBarModule,
    TabsModule,
    ClaimTrackingPanelComponent,
    CountdownTimerComponent,
    StatusBadgeComponent,
    PostBatchDialogComponent,
    OtpHandoverDialogComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './donor-dashboard.component.html',
  styleUrl: './donor-dashboard.component.css'
})
export class DonorDashboardComponent implements OnDestroy {
  protected readonly auth = inject(AuthService);
  protected readonly signalR = inject(SignalRService);

  readonly section = input<string>('batches');
  readonly filter = input<string | undefined>(undefined);

  private readonly listingsService = inject(ListingsService);
  private readonly notificationService = inject(NotificationService);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);

  protected readonly listings = signal<DonorListingDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly activeTab = signal<DonorTab>('batches');
  protected readonly batchFilter = signal<BatchFilter>('all');
  protected readonly searchTerm = signal('');
  protected readonly postDialogVisible = signal(false);
  protected readonly editingListing = signal<DonorListingDto | null>(null);
  protected readonly repostListing = signal<DonorListingDto | null>(null);
  protected readonly handoverVisible = signal(false);
  protected readonly selectedReservation = signal<DonorReservationDto | null>(null);

  protected readonly activeListings = computed(() =>
    this.listings().filter(
      (listing) =>
        listing.status === 'Available' ||
        listing.status === 'PartiallyReserved' ||
        listing.status === 'Reserved'
    )
  );

  protected readonly historyListings = computed(() =>
    this.listings().filter(
      (listing) => listing.status === 'Completed' || listing.status === 'Expired'
    )
  );

  protected readonly filteredBatches = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const filter = this.batchFilter();
    const listings = this.listings();

    return listings.filter((listing) => {
      const matchesStatus =
        filter === 'all' ||
        (filter === 'active' &&
          (listing.status === 'Available' ||
            listing.status === 'PartiallyReserved' ||
            listing.status === 'Reserved')) ||
        (filter === 'completed' && listing.status === 'Completed') ||
        (filter === 'expired' && listing.status === 'Expired');

      if (!matchesStatus) {
        return false;
      }

      if (!term) {
        return true;
      }

      return (
        listing.title.toLowerCase().includes(term) ||
        listing.description.toLowerCase().includes(term) ||
        listing.pickupAddress.toLowerCase().includes(term)
      );
    });
  });

  protected readonly pendingHandoverList = computed<PendingHandover[]>(() =>
    this.listings().flatMap((listing) =>
      listing.reservations
        .filter((reservation) => reservation.status === 'Reserved')
        .map((reservation) => ({ listing, reservation }))
    )
  );

  protected readonly filteredHandovers = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const handovers = this.pendingHandoverList();

    if (!term) {
      return handovers;
    }

    return handovers.filter(
      (handover) =>
        handover.listing.title.toLowerCase().includes(term) ||
        handover.listing.pickupAddress.toLowerCase().includes(term) ||
        handover.reservation.ngoName.toLowerCase().includes(term)
    );
  });

  protected readonly activeBatches = computed(() => this.activeListings().length);

  protected readonly servingsRemaining = computed(() =>
    this.activeListings().reduce((total, listing) => total + listing.remainingServings, 0)
  );

  protected readonly servingsRescued = computed(() =>
    this.listings().reduce(
      (total, listing) =>
        total +
        listing.reservations
          .filter((reservation) => reservation.status === 'PickedUp')
          .reduce((sum, reservation) => sum + reservation.claimedServings, 0),
      0
    )
  );

  protected readonly pendingHandovers = computed(() => this.pendingHandoverList().length);

  protected readonly hygieneScore = computed(() =>
    toHundredScale(this.auth.currentUser()?.hygieneScore ?? 100)
  );

  protected readonly hygieneOutOfFive = computed(() => hygieneOutOfFive(this.hygieneScore()));
  protected readonly hygienePercent = computed(() => hygienePercent(this.hygieneScore()));
  protected readonly hygieneTone = computed(() => hygieneTone(this.hygieneScore()));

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

  private refreshTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    this.loadListings();

    effect(
      () => {
        const section = this.section();
        this.activeTab.set(section === 'handovers' ? 'handovers' : 'batches');
      },
      { allowSignalWrites: true }
    );

    effect(
      () => {
        const requested = this.filter();

        if (requested === 'active' || requested === 'completed' || requested === 'expired') {
          this.batchFilter.set(requested);
        } else if (requested === 'history') {
          this.batchFilter.set('completed');
        } else {
          this.batchFilter.set('all');
        }
      },
      { allowSignalWrites: true }
    );

    this.signalR.listingUpdated$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        this.messages.add({
          severity: 'info',
          summary: 'Batch updated',
          detail: `Reservations changed · ${LISTING_STATUS_LABELS[event.status]} · ${event.remainingServings} servings left.`,
          life: 4000
        });
        this.scheduleRefresh();
      });

    this.signalR.listingExpired$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        const listing = this.listings().find((item) => item.id === event.listingId);

        this.messages.add({
          severity: 'warn',
          summary: 'Batch expired',
          detail: listing
            ? `"${listing.title}" passed its safe-until time and left the live feed.`
            : 'A surplus batch expired and left the live feed.',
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
          detail: `${event.qualityRemarks ?? 'Stale food was rejected.'} Hygiene score is now ${event.hygieneScore.toFixed(0)} / 100.`,
          life: 8000
        });
        this.auth.fetchMe().subscribe({ error: () => undefined });
        this.scheduleRefresh();
      });
  }

  ngOnDestroy(): void {
    if (this.refreshTimer) {
      clearTimeout(this.refreshTimer);
      this.refreshTimer = null;
    }
  }

  protected loadListings(background = false): void {
    if (!background) {
      this.loading.set(true);
    }

    this.listingsService.getMine().subscribe({
      next: (listings) => {
        this.listings.set(listings);
        this.loading.set(false);
        this.loadError.set(null);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        const message = problemMessage(error, 'Your batches could not be loaded.');
        this.loadError.set(message);

        if (!background) {
          this.messages.add({
            severity: 'error',
            summary: 'Could not load batches',
            detail: message,
            life: 6000
          });
        }
      }
    });
  }

  protected onTabChange(value: string | number): void {
    const path = value === 'handovers' ? '/donor/handovers' : '/donor/batches';

    if (!this.router.url.startsWith(path)) {
      void this.router.navigate([path]);
    }
  }

  protected goToBatchFilter(filter: BatchFilter): void {
    void this.router.navigate(['/donor/batches'], {
      queryParams: filter === 'all' ? {} : { filter }
    });
  }

  protected goToHandovers(): void {
    void this.router.navigate(['/donor/handovers']);
  }

  protected setBatchFilter(filter: BatchFilter): void {
    this.batchFilter.set(filter);
  }

  protected openDetail(listing: DonorListingDto): void {
    void this.router.navigate(['/listings', listing.id]);
  }

  protected openPostDialog(): void {
    this.editingListing.set(null);
    this.repostListing.set(null);
    this.postDialogVisible.set(true);
  }

  protected canEdit(listing: DonorListingDto): boolean {
    return (
      listing.status === 'Available' &&
      listing.remainingServings === listing.totalServings &&
      this.reservedCount(listing) === 0
    );
  }

  protected canRepost(listing: DonorListingDto): boolean {
    return listing.status === 'Completed' || listing.status === 'Expired';
  }

  protected openEditDialog(listing: DonorListingDto, event?: Event): void {
    event?.stopPropagation();

    if (!this.canEdit(listing)) {
      return;
    }

    this.repostListing.set(null);
    this.editingListing.set(listing);
    this.postDialogVisible.set(true);
  }

  protected openRepostDialog(listing: DonorListingDto, event?: Event): void {
    event?.stopPropagation();

    this.editingListing.set(null);
    this.repostListing.set(listing);
    this.postDialogVisible.set(true);
  }

  protected onBatchCreated(listing: DonorListingDto): void {
    this.notificationService.addLocal(
      'Batch published',
      `"${listing.title}" is live for verified NGOs.`,
      '/donor/batches'
    );
    this.postDialogVisible.set(false);
    this.editingListing.set(null);
    this.repostListing.set(null);
    this.loadListings(true);
  }

  protected onBatchUpdated(listing: DonorListingDto): void {
    this.notificationService.addLocal(
      'Batch updated',
      `"${listing.title}" was edited.`,
      '/donor/batches'
    );
    this.postDialogVisible.set(false);
    this.editingListing.set(null);
    this.repostListing.set(null);
    this.loadListings(true);
  }

  protected photoUrl(url: string | null): string | null {
    return assetUrl(url);
  }

  protected categoryIcon(category: DonorListingDto['foodCategory']): string {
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

  protected openHandover(reservation: DonorReservationDto): void {
    this.selectedReservation.set(reservation);
    this.handoverVisible.set(true);
  }

  protected onHandoverCompleted(): void {
    this.handoverVisible.set(false);
    this.loadListings(true);
  }

  protected remainingPercent(listing: DonorListingDto): number {
    if (listing.totalServings <= 0) {
      return 0;
    }

    return Math.round((listing.remainingServings / listing.totalServings) * 100);
  }

  protected rescuedPercent(listing: DonorListingDto): number {
    return 100 - this.remainingPercent(listing);
  }

  protected reservedCount(listing: DonorListingDto): number {
    return listing.reservations.filter((reservation) => reservation.status === 'Reserved').length;
  }

  protected freshnessText(reservation: DonorReservationDto): string {
    switch (reservation.status) {
      case 'PickedUp':
        return 'Freshness verified at handover';
      case 'RejectedStale':
        return 'Rejected as stale / spoiled';
      case 'Cancelled':
        return 'Claim cancelled by the NGO';
      default:
        return 'Awaiting OTP handover';
    }
  }

  protected freshnessTone(reservation: DonorReservationDto): FreshnessTone {
    switch (reservation.status) {
      case 'PickedUp':
        return 'fresh';
      case 'RejectedStale':
        return 'stale';
      case 'Cancelled':
        return 'cancelled';
      default:
        return 'pending';
    }
  }

  protected batchFilterLabel(filter: BatchFilter): string {
    switch (filter) {
      case 'active':
        return 'Active';
      case 'completed':
        return 'Completed';
      case 'expired':
        return 'Expired';
      default:
        return 'All';
    }
  }

  protected countForFilter(filter: BatchFilter): number {
    switch (filter) {
      case 'active':
        return this.activeListings().length;
      case 'completed':
        return this.listings().filter((listing) => listing.status === 'Completed').length;
      case 'expired':
        return this.listings().filter((listing) => listing.status === 'Expired').length;
      default:
        return this.listings().length;
    }
  }

  private scheduleRefresh(): void {
    if (this.refreshTimer) {
      clearTimeout(this.refreshTimer);
    }

    this.refreshTimer = setTimeout(() => {
      this.refreshTimer = null;
      this.loadListings(true);
    }, 350);
  }
}
