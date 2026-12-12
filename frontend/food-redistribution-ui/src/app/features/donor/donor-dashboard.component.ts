import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnDestroy,
  computed,
  inject,
  signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ProgressBarModule } from 'primeng/progressbar';
import { TabsModule } from 'primeng/tabs';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem-details.util';
import {
  DonorListingDto,
  DonorReservationDto,
  FOOD_CATEGORY_LABELS,
  FoodCategory,
  LISTING_STATUS_LABELS
} from '../../core/models/listing.models';
import { ListingsService } from '../../core/services/listings.service';
import { SignalRService } from '../../core/services/signalr.service';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import { PostBatchDialogComponent } from './post-batch-dialog/post-batch-dialog.component';
import { OtpHandoverDialogComponent } from './otp-handover-dialog/otp-handover-dialog.component';

type HygieneTone = 'good' | 'fair' | 'poor';
type FreshnessTone = 'fresh' | 'stale' | 'pending' | 'cancelled';

@Component({
  selector: 'app-donor-dashboard',
  standalone: true,
  imports: [
    ButtonModule,
    ProgressBarModule,
    TabsModule,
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

  private readonly listingsService = inject(ListingsService);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly listings = signal<DonorListingDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly activeTab = signal<string | number>('active');
  protected readonly expandedIds = signal<ReadonlySet<string>>(new Set<string>());
  protected readonly postDialogVisible = signal(false);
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

  protected readonly pendingHandovers = computed(() =>
    this.listings().reduce(
      (total, listing) =>
        total + listing.reservations.filter((reservation) => reservation.status === 'Reserved').length,
      0
    )
  );

  protected readonly hygieneScore = computed(() => this.auth.currentUser()?.hygieneScore ?? 100);

  protected readonly hygieneOutOfFive = computed(() =>
    (this.hygieneScore() / 20).toFixed(1)
  );

  protected readonly hygienePercent = computed(() =>
    Math.max(0, Math.min(100, this.hygieneScore()))
  );

  protected readonly hygieneTone = computed<HygieneTone>(() => {
    const score = this.hygieneScore();

    if (score >= 90) {
      return 'good';
    }
    if (score >= 70) {
      return 'fair';
    }
    return 'poor';
  });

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

  protected openPostDialog(): void {
    this.postDialogVisible.set(true);
  }

  protected onBatchCreated(): void {
    this.postDialogVisible.set(false);
    this.loadListings(true);
  }

  protected openHandover(reservation: DonorReservationDto): void {
    this.selectedReservation.set(reservation);
    this.handoverVisible.set(true);
  }

  protected onHandoverCompleted(): void {
    this.handoverVisible.set(false);
    this.loadListings(true);
  }

  protected toggleExpanded(listingId: string): void {
    const next = new Set(this.expandedIds());

    if (next.has(listingId)) {
      next.delete(listingId);
    } else {
      next.add(listingId);
    }

    this.expandedIds.set(next);
  }

  protected isExpanded(listingId: string): boolean {
    return this.expandedIds().has(listingId);
  }

  protected categoryLabel(category: FoodCategory): string {
    return FOOD_CATEGORY_LABELS[category];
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
