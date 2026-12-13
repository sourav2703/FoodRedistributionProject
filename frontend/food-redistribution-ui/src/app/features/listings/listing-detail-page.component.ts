import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { ProgressBarModule } from 'primeng/progressbar';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../core/auth/auth.service';
import { assetUrl } from '../../core/http/api-url.util';
import { problemMessage } from '../../core/http/problem-details.util';
import {
  DonorReservationDto,
  FOOD_CATEGORY_LABELS,
  ListingDetailDto,
  LiveListingDto,
  NgoReservationDto,
  STORAGE_CONDITION_OPTIONS,
  StorageCondition
} from '../../core/models/listing.models';
import { ListingsService } from '../../core/services/listings.service';
import { ClaimTrackingPanelComponent } from '../../shared/components/claim-tracking-panel/claim-tracking-panel.component';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { LocationMiniMapComponent } from '../../shared/components/location-mini-map/location-mini-map.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import { formatIst } from '../../shared/utils/date.util';
import { hygieneOutOfFive, hygieneTone, toHundredScale } from '../../shared/utils/hygiene.util';
import { OtpHandoverDialogComponent } from '../donor/otp-handover-dialog/otp-handover-dialog.component';
import { ClaimBatchDialogComponent } from '../ngo/claim-batch-dialog.component';

type TagSeverity = 'success' | 'info' | 'warn' | 'danger' | 'secondary';

/**
 * Dedicated, deep-linkable surplus batch page for donors, NGOs and admins. Replaces the old
 * slide-over drawer: full food details, live countdown, hygiene score, large map, split
 * progress, reservation list and role-specific actions.
 */
@Component({
  selector: 'app-listing-detail-page',
  standalone: true,
  imports: [
    ButtonModule,
    ConfirmDialogModule,
    ProgressBarModule,
    TagModule,
    ClaimTrackingPanelComponent,
    CountdownTimerComponent,
    LocationMiniMapComponent,
    StatusBadgeComponent,
    ClaimBatchDialogComponent,
    OtpHandoverDialogComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './listing-detail-page.component.html',
  styleUrl: './listing-detail-page.component.css'
})
export class ListingDetailPageComponent {
  readonly id = input.required<string>();

  protected readonly auth = inject(AuthService);

  private readonly listings = inject(ListingsService);
  private readonly messages = inject(MessageService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);

  protected readonly listing = signal<ListingDetailDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly cancelling = signal(false);
  protected readonly claimVisible = signal(false);
  protected readonly handoverVisible = signal(false);
  protected readonly selectedReservation = signal<DonorReservationDto | null>(null);

  protected readonly role = this.auth.userRole;
  protected readonly isDonor = computed(() => this.role() === 'FoodDonor');
  protected readonly isNgo = computed(() => this.role() === 'VerifiedNGO');
  protected readonly isAdmin = computed(() => this.role() === 'Admin');

  protected readonly remainingPercent = computed(() => {
    const detail = this.listing();
    if (!detail || detail.totalServings <= 0) {
      return 0;
    }
    return Math.round((detail.remainingServings / detail.totalServings) * 100);
  });

  protected readonly reservedServings = computed(() => {
    const detail = this.listing();
    return detail ? Math.max(0, detail.totalServings - detail.remainingServings) : 0;
  });

  protected readonly hygieneScore = computed(() =>
    toHundredScale(this.listing()?.donorHygieneScore ?? 100)
  );

  protected readonly visibleReservations = computed<DonorReservationDto[]>(() => {
    const detail = this.listing();
    const userId = this.auth.currentUser()?.id;

    if (!detail) {
      return [];
    }

    if (this.isDonor() || this.isAdmin()) {
      return detail.reservations;
    }

    if (!userId) {
      return [];
    }

    return detail.reservations.filter((reservation) => reservation.ngoId === userId);
  });

  protected readonly myReservation = computed<DonorReservationDto | null>(() => {
    const detail = this.listing();
    const userId = this.auth.currentUser()?.id;

    if (!detail || !userId || !this.isNgo()) {
      return null;
    }

    return (
      detail.reservations.find(
        (reservation) => reservation.ngoId === userId && reservation.status === 'Reserved'
      ) ?? null
    );
  });

  protected readonly canClaim = computed(() => {
    const detail = this.listing();
    return (
      !!detail &&
      this.isNgo() &&
      detail.remainingServings > 0 &&
      (detail.status === 'Available' || detail.status === 'PartiallyReserved') &&
      !this.myReservation()
    );
  });

  protected readonly canCancel = computed(() => {
    const detail = this.listing();
    const userId = this.auth.currentUser()?.id;
    return (
      !!detail &&
      this.isDonor() &&
      detail.donorId === userId &&
      detail.status === 'Available' &&
      detail.remainingServings === detail.totalServings &&
      !detail.reservations.some((reservation) => reservation.status === 'Reserved')
    );
  });

  /** The claim dialog consumes the live-feed shape; distance is unknown on this page. */
  protected readonly claimListing = computed<LiveListingDto | null>(() => {
    const detail = this.listing();

    if (!detail) {
      return null;
    }

    return {
      id: detail.id,
      title: detail.title,
      description: detail.description,
      foodCategory: detail.foodCategory,
      totalServings: detail.totalServings,
      remainingServings: detail.remainingServings,
      storageCondition: detail.storageCondition,
      preparedAtUtc: detail.preparedAtUtc,
      expiresAtUtc: detail.expiresAtUtc,
      pickupAddress: detail.pickupAddress,
      latitude: detail.latitude,
      longitude: detail.longitude,
      status: detail.status,
      donorId: detail.donorId,
      donorName: detail.donorName,
      donorHygieneScore: detail.donorHygieneScore,
      hygieneConfirmed: detail.hygieneConfirmed,
      distanceKm: null,
      hasPhoto: detail.hasPhoto,
      photoUrl: detail.photoUrl
    };
  });

  constructor() {
    effect(
      () => {
        const listingId = this.id();
        if (listingId) {
          this.load(listingId);
        }
      },
      { allowSignalWrites: true }
    );
  }

  protected load(listingId = this.id()): void {
    this.loading.set(true);
    this.error.set(null);

    this.listings
      .getById(listingId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (listing) => {
          this.listing.set(listing);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          const message = problemMessage(error, 'This surplus batch could not be loaded.');
          this.error.set(message);
          this.loading.set(false);
        }
      });
  }

  protected goBack(): void {
    const destination = this.isNgo()
      ? '/ngo/live'
      : this.isAdmin()
        ? '/admin/listings'
        : '/donor/batches';

    void this.router.navigateByUrl(destination);
  }

  protected categoryLabel(detail: ListingDetailDto): string {
    return FOOD_CATEGORY_LABELS[detail.foodCategory];
  }

  protected storageLabel(storage: StorageCondition): string {
    return STORAGE_CONDITION_OPTIONS.find((option) => option.value === storage)?.label ?? storage;
  }

  protected photoUrl(url: string | null): string | null {
    return assetUrl(url);
  }

  protected categoryIcon(category: ListingDetailDto['foodCategory']): string {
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

  protected hygieneFive(): string {
    return hygieneOutOfFive(this.hygieneScore());
  }

  protected hygieneToneClass(): 'good' | 'fair' | 'poor' {
    return hygieneTone(this.hygieneScore());
  }

  protected preparedAt(utc: string): string {
    return formatIst(utc);
  }

  protected mapsUrl(detail: ListingDetailDto): string {
    return `https://www.google.com/maps/dir/?api=1&destination=${detail.latitude},${detail.longitude}`;
  }

  protected reservationStatusSeverity(status: string): TagSeverity {
    switch (status) {
      case 'PickedUp':
        return 'success';
      case 'Reserved':
        return 'info';
      case 'RejectedStale':
        return 'danger';
      default:
        return 'secondary';
    }
  }

  protected openClaim(): void {
    this.claimVisible.set(true);
  }

  protected onClaimed(reservation: NgoReservationDto): void {
    this.claimVisible.set(false);
    this.messages.add({
      severity: 'success',
      summary: 'Claim confirmed',
      detail: `Pickup OTP ${reservation.pickupOtpCode} · ${reservation.claimedServings} servings.`,
      life: 8000
    });
    void this.router.navigate(['/pickups', reservation.id]);
  }

  protected openHandover(reservation: DonorReservationDto): void {
    this.selectedReservation.set(reservation);
    this.handoverVisible.set(true);
  }

  protected onHandoverCompleted(): void {
    this.handoverVisible.set(false);
    this.load();
  }

  protected openPickup(reservationId: string): void {
    void this.router.navigate(['/pickups', reservationId]);
  }

  protected confirmCancel(): void {
    const detail = this.listing();

    if (!detail || this.cancelling()) {
      return;
    }

    this.confirmation.confirm({
      header: 'Cancel this unclaimed batch?',
      message: `“${detail.title}” will leave the NGO live feed immediately. This cannot be undone.`,
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: 'Cancel batch',
      rejectLabel: 'Keep batch',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.cancel(detail)
    });
  }

  private cancel(detail: ListingDetailDto): void {
    this.cancelling.set(true);

    this.listings
      .cancel(detail.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.cancelling.set(false);
          this.messages.add({
            severity: 'success',
            summary: 'Batch cancelled',
            detail: `“${detail.title}” was removed from the live feed.`,
            life: 4500
          });
          this.load();
        },
        error: (error: unknown) => {
          this.cancelling.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Could not cancel',
            detail: problemMessage(
              error,
              'The batch changed before it could be cancelled. Refresh and retry.'
            ),
            life: 7000
          });
          this.load();
        }
      });
  }
}
