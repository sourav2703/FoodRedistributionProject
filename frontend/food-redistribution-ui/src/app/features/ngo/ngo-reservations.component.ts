import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { problemMessage } from '../../core/http/problem-details.util';
import { BatchDetail } from '../../core/models/batch-detail.models';
import { NgoReservationDto } from '../../core/models/listing.models';
import { ReservationsService } from '../../core/services/reservations.service';
import { BatchDetailDrawerComponent } from '../../shared/components/batch-detail-drawer/batch-detail-drawer.component';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';

type PickupFilter = 'all' | 'active' | 'completed' | 'cancelled';

/**
 * The NGO's claims: live OTPs, completed rescues and stale/cancelled history, with instant
 * search, status chips and a shared detail drawer.
 */
@Component({
  selector: 'app-ngo-reservations',
  standalone: true,
  imports: [
    FormsModule,
    DatePipe,
    ButtonModule,
    InputTextModule,
    BatchDetailDrawerComponent,
    CountdownTimerComponent,
    StatusBadgeComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ngo-reservations.component.html',
  styleUrl: './ngo-reservations.component.css'
})
export class NgoReservationsComponent {
  readonly reservations = input.required<NgoReservationDto[]>();
  readonly loading = input(false);
  /** Route query (`/ngo/pickups?filter=active|completed|cancelled`) seeds the chip state. */
  readonly initialFilter = input<string>('all');
  readonly changed = output<void>();

  private readonly reservationService = inject(ReservationsService);
  private readonly messages = inject(MessageService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly cancellingId = signal<string | null>(null);
  protected readonly statusFilter = signal<PickupFilter>('all');
  protected readonly searchTerm = signal('');
  protected readonly detailVisible = signal(false);
  protected readonly detailTarget = signal<NgoReservationDto | null>(null);

  protected readonly active = computed(() =>
    this.reservations().filter((reservation) => reservation.status === 'Reserved')
  );

  protected readonly history = computed(() =>
    this.reservations().filter((reservation) => reservation.status !== 'Reserved')
  );

  protected readonly filteredActive = computed(() => this.applySearch(this.active()));
  protected readonly filteredHistory = computed(() => this.applySearch(this.history()));

  protected readonly counts = computed(() => {
    const reservations = this.reservations();

    return {
      all: reservations.length,
      active: reservations.filter((reservation) => reservation.status === 'Reserved').length,
      completed: reservations.filter((reservation) => reservation.status === 'PickedUp').length,
      cancelled: reservations.filter(
        (reservation) =>
          reservation.status === 'Cancelled' || reservation.status === 'RejectedStale'
      ).length
    };
  });

  protected readonly showActive = computed(
    () => this.statusFilter() === 'all' || this.statusFilter() === 'active'
  );

  protected readonly showHistory = computed(() => this.statusFilter() !== 'active');

  protected readonly completedOnly = computed(() => this.statusFilter() === 'completed');
  protected readonly cancelledOnly = computed(() => this.statusFilter() === 'cancelled');

  protected readonly visibleHistory = computed(() => {
    const history = this.filteredHistory();

    if (this.completedOnly()) {
      return history.filter((reservation) => reservation.status === 'PickedUp');
    }

    if (this.cancelledOnly()) {
      return history.filter(
        (reservation) =>
          reservation.status === 'Cancelled' || reservation.status === 'RejectedStale'
      );
    }

    return history;
  });

  protected readonly detailView = computed<BatchDetail | null>(() => {
    const reservation = this.detailTarget();

    if (!reservation) {
      return null;
    }

    return {
      id: reservation.id,
      title: reservation.listingTitle,
      description: reservation.listingDescription,
      foodCategory: reservation.listingFoodCategory,
      storageCondition: reservation.listingStorageCondition,
      status: reservation.status,
      statusKind: 'reservation',
      expiresAtUtc: reservation.listingExpiresAtUtc,
      preparedAtUtc: reservation.listingPreparedAtUtc,
      donorName: reservation.donorName,
      donorHygieneScore: reservation.donorHygieneScore,
      hygieneConfirmed: reservation.listingHygieneConfirmed,
      totalServings: reservation.listingTotalServings,
      remainingServings: reservation.listingRemainingServings,
      pickupAddress: reservation.pickupAddress,
      latitude: reservation.latitude,
      longitude: reservation.longitude,
      otpCode: reservation.pickupOtpCode,
      volunteerName: reservation.assignedVolunteerName,
      claimedServings: reservation.claimedServings,
      reservationCount: 1
    };
  });

  constructor() {
    effect(
      () => {
        const requested = this.initialFilter();

        if (requested === 'active' || requested === 'completed' || requested === 'cancelled') {
          this.statusFilter.set(requested);
        } else {
          this.statusFilter.set('all');
        }
      },
      { allowSignalWrites: true }
    );
  }

  protected setStatusFilter(filter: PickupFilter): void {
    this.statusFilter.set(filter);
  }

  protected clearSearch(): void {
    this.searchTerm.set('');
  }

  protected openDetail(reservation: NgoReservationDto): void {
    this.detailTarget.set(reservation);
    this.detailVisible.set(true);
  }

  protected copyOtp(reservation: NgoReservationDto): void {
    void this.writeClipboard(reservation.pickupOtpCode).then((copied) => {
      this.messages.add(
        copied
          ? {
              severity: 'success',
              summary: 'OTP copied',
              detail: `Pickup OTP ${reservation.pickupOtpCode} is on your clipboard.`,
              life: 3500
            }
          : {
              severity: 'warn',
              summary: 'Copy unavailable',
              detail: `Read the OTP aloud: ${reservation.pickupOtpCode}.`,
              life: 6000
            }
      );
    });
  }

  protected openDirections(reservation: NgoReservationDto): void {
    const url = `https://www.google.com/maps/dir/?api=1&destination=${reservation.latitude},${reservation.longitude}`;
    window.open(url, '_blank', 'noopener,noreferrer');
  }

  protected confirmCancel(reservation: NgoReservationDto): void {
    if (this.cancellingId()) {
      return;
    }

    this.confirmation.confirm({
      header: 'Cancel this claim?',
      message: `Release ${reservation.claimedServings} servings of “${reservation.listingTitle}”? The portions return to the live feed while the batch is still safe, and the donor is notified.`,
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: 'Cancel claim',
      rejectLabel: 'Keep claim',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.cancel(reservation)
    });
  }

  protected cancelFromDetail(): void {
    const reservation = this.detailTarget();
    this.detailVisible.set(false);

    if (reservation) {
      this.confirmCancel(reservation);
    }
  }

  protected freshnessLabel(reservation: NgoReservationDto): string {
    if (reservation.status === 'PickedUp') {
      return 'Freshness verified';
    }
    if (reservation.freshnessVerified === false) {
      return 'Rejected as stale';
    }
    return 'Not verified';
  }

  protected freshnessTone(reservation: NgoReservationDto): string {
    if (reservation.status === 'PickedUp') {
      return 'fresh';
    }
    if (reservation.freshnessVerified === false) {
      return 'stale';
    }
    return 'neutral';
  }

  private applySearch(reservations: NgoReservationDto[]): NgoReservationDto[] {
    const term = this.searchTerm().trim().toLowerCase();

    if (!term) {
      return reservations;
    }

    return reservations.filter(
      (reservation) =>
        reservation.listingTitle.toLowerCase().includes(term) ||
        reservation.donorName.toLowerCase().includes(term) ||
        reservation.pickupAddress.toLowerCase().includes(term) ||
        (reservation.distributingAgencyName ?? '').toLowerCase().includes(term)
    );
  }

  private cancel(reservation: NgoReservationDto): void {
    this.cancellingId.set(reservation.id);

    this.reservationService
      .cancelReservation(reservation.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.cancellingId.set(null);
          this.messages.add({
            severity: 'success',
            summary: 'Claim cancelled',
            detail: `${reservation.claimedServings} servings were released back to the donor's batch.`,
            life: 4500
          });
          this.changed.emit();
        },
        error: (error: unknown) => {
          this.cancellingId.set(null);
          this.messages.add({
            severity: 'error',
            summary: 'Could not cancel',
            detail: problemMessage(error, 'The claim could not be cancelled. Refresh and retry.'),
            life: 6000
          });
          this.changed.emit();
        }
      });
  }

  private async writeClipboard(text: string): Promise<boolean> {
    try {
      if (navigator.clipboard?.writeText) {
        await navigator.clipboard.writeText(text);
        return true;
      }
    } catch {
      /* fall through to the legacy copy path */
    }

    try {
      const area = document.createElement('textarea');
      area.value = text;
      area.setAttribute('readonly', '');
      area.style.position = 'fixed';
      area.style.opacity = '0';
      document.body.appendChild(area);
      area.select();
      const copied = document.execCommand('copy');
      area.remove();
      return copied;
    } catch {
      return false;
    }
  }
}
