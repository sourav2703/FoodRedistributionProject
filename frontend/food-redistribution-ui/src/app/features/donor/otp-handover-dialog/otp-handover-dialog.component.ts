import { ChangeDetectionStrategy, Component, computed, inject, input, model, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { TextareaModule } from 'primeng/textarea';
import { AuthService } from '../../../core/auth/auth.service';
import { assetUrl } from '../../../core/http/api-url.util';
import { problemMessage, toProblemDetails } from '../../../core/http/problem-details.util';
import { DonorReservationDto } from '../../../core/models/listing.models';
import { ReservationsService } from '../../../core/services/reservations.service';

/**
 * OTP + freshness handover modal. Submits POST /api/reservations/{id}/verify-handover,
 * then refreshes the donor profile so a stale rejection immediately updates the hygiene score.
 */
@Component({
  selector: 'app-otp-handover-dialog',
  standalone: true,
  imports: [ReactiveFormsModule, ButtonModule, DialogModule, InputTextModule, TextareaModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './otp-handover-dialog.component.html',
  styleUrl: './otp-handover-dialog.component.css'
})
export class OtpHandoverDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly reservations = inject(ReservationsService);
  private readonly auth = inject(AuthService);
  private readonly messages = inject(MessageService);

  readonly visible = model.required<boolean>();
  readonly reservation = input<DonorReservationDto | null>(null);
  readonly handedOver = output<void>();

  protected readonly submitting = signal(false);
  protected readonly shake = signal(false);
  protected readonly freshnessVerified = signal<boolean | null>(null);
  protected readonly otpError = signal<string | null>(null);
  protected readonly remarksError = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);

  protected readonly confirmLabel = computed(() =>
    this.freshnessVerified() === false ? 'Reject stale batch' : 'Verify & handover'
  );

  protected readonly confirmSeverity = computed<'success' | 'danger'>(() =>
    this.freshnessVerified() === false ? 'danger' : 'success'
  );

  protected readonly form = this.fb.nonNullable.group({
    otp: ['', [Validators.required, Validators.pattern(/^[0-9]{6}$/)]],
    qualityRemarks: ['', [Validators.maxLength(1000)]]
  });

  protected onShow(): void {
    this.form.reset({ otp: '', qualityRemarks: '' });
    this.freshnessVerified.set(null);
    this.otpError.set(null);
    this.remarksError.set(null);
    this.formError.set(null);
    this.shake.set(false);
  }

  protected onOtpInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const digits = input.value.replace(/\D/g, '').slice(0, 6);

    if (input.value !== digits) {
      input.value = digits;
    }

    this.form.controls.otp.setValue(digits);
    this.otpError.set(null);
  }

  protected proofSrc(): string | null {
    return assetUrl(this.reservation()?.pickupProofPhotoUrl ?? null);
  }

  protected selectFreshness(fresh: boolean): void {
    this.freshnessVerified.set(fresh);
    this.formError.set(null);

    if (fresh) {
      this.remarksError.set(null);
    }
  }

  protected submit(): void {
    if (this.submitting()) {
      return;
    }

    this.form.markAllAsTouched();
    this.otpError.set(null);
    this.remarksError.set(null);
    this.formError.set(null);

    if (this.form.controls.otp.invalid) {
      this.otpError.set('Enter the six-digit pickup code shown to the NGO volunteer.');
      return;
    }

    const freshness = this.freshnessVerified();

    if (freshness === null) {
      this.formError.set('Choose whether the food is fresh or stale before confirming.');
      return;
    }

    const remarks = this.form.controls.qualityRemarks.value.trim();

    if (!freshness && !remarks) {
      this.remarksError.set(
        'Quality remarks are required when the food is rejected as stale or spoiled.'
      );
      return;
    }

    const reservation = this.reservation();

    if (!reservation) {
      this.formError.set('No reservation is selected. Close the dialog and try again.');
      return;
    }

    this.submitting.set(true);

    this.reservations
      .verifyHandover(reservation.id, {
        otpCode: this.form.controls.otp.value,
        freshnessVerified: freshness,
        qualityRemarks: remarks || null
      })
      .subscribe({
        next: () => {
          this.submitting.set(false);
          this.messages.add(
            freshness
              ? {
                  severity: 'success',
                  summary: 'Handover verified',
                  detail: `${reservation.claimedServings} servings collected by ${reservation.ngoName}.`
                }
              : {
                  severity: 'warn',
                  summary: 'Stale food rejected',
                  detail: 'A quality alert was logged and the hygiene score has been updated.'
                }
          );

          // Reflect the recalculated hygiene score in the donor header immediately.
          this.auth.fetchMe().subscribe({ error: () => undefined });
          this.handedOver.emit();
          this.visible.set(false);
        },
        error: (error: unknown) => {
          this.submitting.set(false);
          const problem = toProblemDetails(error);
          const message = problemMessage(error, 'The handover could not be verified.');

          if (problem?.code === 'INVALID_OTP') {
            this.otpError.set(message);
            this.triggerShake();
          } else if (problem?.code === 'QUALITY_REMARKS_REQUIRED') {
            this.remarksError.set(message);
          } else {
            this.formError.set(message);
          }

          this.messages.add({
            severity: 'error',
            summary: 'Handover failed',
            detail: message,
            life: 6000
          });
        }
      });
  }

  private triggerShake(): void {
    this.shake.set(true);
    window.setTimeout(() => this.shake.set(false), 450);
  }
}
