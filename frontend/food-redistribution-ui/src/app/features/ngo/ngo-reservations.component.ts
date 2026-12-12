import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  output,
  signal
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { problemMessage } from '../../core/http/problem-details.util';
import { NgoReservationDto } from '../../core/models/listing.models';
import { ReservationsService } from '../../core/services/reservations.service';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';

/** The NGO's claims: active pickups with OTP + cancel first, completed history below. */
@Component({
  selector: 'app-ngo-reservations',
  standalone: true,
  imports: [DatePipe, ButtonModule, CountdownTimerComponent, StatusBadgeComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ngo-reservations.component.html',
  styleUrl: './ngo-reservations.component.css'
})
export class NgoReservationsComponent {
  readonly reservations = input.required<NgoReservationDto[]>();
  readonly loading = input(false);
  readonly changed = output<void>();

  private readonly reservationService = inject(ReservationsService);
  private readonly messages = inject(MessageService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly cancellingId = signal<string | null>(null);

  protected readonly active = computed(() =>
    this.reservations().filter((reservation) => reservation.status === 'Reserved')
  );

  protected readonly history = computed(() =>
    this.reservations().filter((reservation) => reservation.status !== 'Reserved')
  );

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
