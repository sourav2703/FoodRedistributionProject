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
import { problemMessage } from '../../core/http/problem-details.util';
import {
  FOOD_CATEGORY_LABELS,
  NgoReservationDto,
  STORAGE_CONDITION_OPTIONS
} from '../../core/models/listing.models';
import { ReservationsService } from '../../core/services/reservations.service';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { LocationMiniMapComponent } from '../../shared/components/location-mini-map/location-mini-map.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import { formatIst } from '../../shared/utils/date.util';
import { hygieneOutOfFive, hygieneTone } from '../../shared/utils/hygiene.util';

type TagSeverity = 'success' | 'warn' | 'danger' | 'secondary';

/** Dedicated NGO pickup page: large OTP, map, freshness and claim cancellation. */
@Component({
  selector: 'app-pickup-detail-page',
  standalone: true,
  imports: [
    ButtonModule,
    ConfirmDialogModule,
    ProgressBarModule,
    TagModule,
    CountdownTimerComponent,
    LocationMiniMapComponent,
    StatusBadgeComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pickup-detail-page.component.html',
  styleUrl: './pickup-detail-page.component.css'
})
export class PickupDetailPageComponent {
  readonly id = input.required<string>();

  private readonly reservations = inject(ReservationsService);
  private readonly messages = inject(MessageService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly router = inject(Router);

  protected readonly reservation = signal<NgoReservationDto | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly cancelling = signal(false);

  protected readonly remainingPercent = computed(() => {
    const reservation = this.reservation();
    if (!reservation || reservation.listingTotalServings <= 0) {
      return 0;
    }
    return Math.round(
      (reservation.listingRemainingServings / reservation.listingTotalServings) * 100
    );
  });

  protected readonly freshness = computed(() => {
    const reservation = this.reservation();

    if (!reservation) {
      return { label: 'Not verified', severity: 'secondary' as TagSeverity, icon: 'pi pi-info-circle' };
    }

    if (reservation.status === 'PickedUp') {
      return { label: 'Freshness verified', severity: 'success' as TagSeverity, icon: 'pi pi-verified' };
    }

    if (reservation.freshnessVerified === false) {
      return { label: 'Rejected as stale', severity: 'danger' as TagSeverity, icon: 'pi pi-exclamation-triangle' };
    }

    return { label: 'Awaiting handover', severity: 'warn' as TagSeverity, icon: 'pi pi-clock' };
  });

  constructor() {
    effect(
      () => {
        const reservationId = this.id();
        if (reservationId) {
          this.load(reservationId);
        }
      },
      { allowSignalWrites: true }
    );
  }

  protected load(reservationId = this.id()): void {
    this.loading.set(true);
    this.error.set(null);

    this.reservations
      .getById(reservationId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (reservation) => {
          this.reservation.set(reservation);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          this.error.set(problemMessage(error, 'This pickup could not be loaded.'));
          this.loading.set(false);
        }
      });
  }

  protected goBack(): void {
    void this.router.navigate(['/ngo/pickups']);
  }

  protected categoryLabel(reservation: NgoReservationDto): string {
    return FOOD_CATEGORY_LABELS[reservation.listingFoodCategory];
  }

  protected storageLabel(reservation: NgoReservationDto): string {
    return (
      STORAGE_CONDITION_OPTIONS.find(
        (option) => option.value === reservation.listingStorageCondition
      )?.label ?? reservation.listingStorageCondition
    );
  }

  protected hygieneFive(score: number): string {
    return hygieneOutOfFive(score);
  }

  protected hygieneTone(score: number): 'good' | 'fair' | 'poor' {
    return hygieneTone(score);
  }

  protected preparedAt(utc: string): string {
    return formatIst(utc);
  }

  protected mapsUrl(reservation: NgoReservationDto): string {
    return `https://www.google.com/maps/dir/?api=1&destination=${reservation.latitude},${reservation.longitude}`;
  }

  protected copyOtp(): void {
    const reservation = this.reservation();

    if (!reservation) {
      return;
    }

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

  protected confirmCancel(): void {
    const reservation = this.reservation();

    if (!reservation || this.cancelling()) {
      return;
    }

    this.confirmation.confirm({
      header: 'Cancel this claim?',
      message: `Release ${reservation.claimedServings} servings of “${reservation.listingTitle}”? They return to the donor's batch while it is still safe.`,
      icon: 'pi pi-exclamation-triangle',
      acceptLabel: 'Cancel claim',
      rejectLabel: 'Keep claim',
      acceptButtonStyleClass: 'p-button-danger',
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.cancel(reservation)
    });
  }

  private cancel(reservation: NgoReservationDto): void {
    this.cancelling.set(true);

    this.reservations
      .cancelReservation(reservation.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.cancelling.set(false);
          this.messages.add({
            severity: 'success',
            summary: 'Claim cancelled',
            detail: `${reservation.claimedServings} servings returned to the donor's batch.`,
            life: 4500
          });
          this.load();
        },
        error: (error: unknown) => {
          this.cancelling.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Could not cancel',
            detail: problemMessage(error, 'The claim could not be cancelled. Refresh and retry.'),
            life: 6000
          });
          this.load();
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
      /* fall through */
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
