import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  output,
  signal
} from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators
} from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage, validationErrors } from '../../core/http/problem-details.util';
import {
  FOOD_CATEGORY_LABELS,
  LiveListingDto,
  NgoReservationDto,
  StorageCondition
} from '../../core/models/listing.models';
import { ReservationsService } from '../../core/services/reservations.service';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';

const STORAGE_LABELS: Record<StorageCondition, string> = {
  HotPacked: 'Hot packed',
  Refrigerated: 'Refrigerated',
  Ambient: 'Ambient'
};

/**
 * Capacity-aware split claim dialog. Caps the requested servings at
 * min(remainingServings, NGO maxServingCapacity), surfaces HTTP 409 conflicts with a
 * visible shake + refresh request, and keeps the generated pickup OTP on screen afterwards.
 */
@Component({
  selector: 'app-claim-batch-dialog',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    ButtonModule,
    DialogModule,
    InputNumberModule,
    InputTextModule,
    ProgressBarModule,
    CountdownTimerComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './claim-batch-dialog.component.html',
  styleUrl: './claim-batch-dialog.component.css'
})
export class ClaimBatchDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly reservations = inject(ReservationsService);
  private readonly messages = inject(MessageService);

  readonly visible = model.required<boolean>();
  readonly listing = input<LiveListingDto | null>(null);

  readonly claimed = output<NgoReservationDto>();
  readonly conflict = output<void>();
  readonly goToPickups = output<void>();

  protected readonly maxCapacity = computed(
    () => this.auth.currentUser()?.maxServingCapacity ?? 0
  );

  protected readonly maxClaimable = computed(() =>
    Math.min(this.listing()?.remainingServings ?? 0, this.maxCapacity())
  );

  protected readonly submitting = signal(false);
  protected readonly formError = signal<string | null>(null);
  protected readonly conflictMessage = signal<string | null>(null);
  protected readonly successReservation = signal<NgoReservationDto | null>(null);
  protected readonly serverErrors = signal<Record<string, string>>({});
  protected readonly shake = signal(false);

  /** Validates against the live cap so a refreshed listing cannot be over-claimed. */
  private readonly claimLimitValidator: ValidatorFn = (
    control: AbstractControl
  ): ValidationErrors | null => {
    const value = Number(control.value);
    if (!Number.isFinite(value)) {
      return null;
    }
    return value > this.maxClaimable() ? { overCapacity: true } : null;
  };

  protected readonly form = this.fb.nonNullable.group({
    requestedServings: [
      1,
      [Validators.required, Validators.min(1), this.claimLimitValidator]
    ],
    assignedVolunteerName: ['', [Validators.required, Validators.maxLength(200)]]
  });

  constructor() {
    // Keep the numeric control legal whenever the parent feed refreshes the batch.
    effect(() => {
      const max = this.maxClaimable();
      const control = this.form.controls.requestedServings;
      const current = Number(control.value);

      if (!Number.isFinite(current) || current > max) {
        control.setValue(max > 0 ? max : 1, { emitEvent: false });
      }
      control.updateValueAndValidity({ emitEvent: false });
    });
  }

  protected percentage(percent: number): number {
    const max = this.maxClaimable();
    if (max <= 0) {
      return 1;
    }
    return Math.min(max, Math.max(1, Math.floor((max * percent) / 100)));
  }

  protected categoryLabel(listing: LiveListingDto): string {
    return FOOD_CATEGORY_LABELS[listing.foodCategory];
  }

  protected storageLabel(listing: LiveListingDto): string {
    return STORAGE_LABELS[listing.storageCondition];
  }

  protected remainingPercent(listing: LiveListingDto): number {
    if (listing.totalServings <= 0) {
      return 0;
    }
    return Math.round((listing.remainingServings / listing.totalServings) * 100);
  }

  protected onShow(): void {
    const max = this.maxClaimable();
    const suggested = this.percentage(25);

    this.successReservation.set(null);
    this.formError.set(null);
    this.conflictMessage.set(null);
    this.serverErrors.set({});
    this.shake.set(false);
    this.submitting.set(false);

    this.form.reset({
      requestedServings: max > 0 ? suggested : 1,
      assignedVolunteerName: ''
    });
    this.form.controls.requestedServings.updateValueAndValidity({ emitEvent: false });
  }

  protected applyServings(value: number): void {
    this.form.controls.requestedServings.setValue(value);
    this.form.controls.requestedServings.markAsDirty();
    this.form.controls.requestedServings.markAsTouched();
  }

  protected serverError(field: string): string | null {
    return this.serverErrors()[field] ?? null;
  }

  protected close(): void {
    this.visible.set(false);
  }

  protected viewPickups(): void {
    this.goToPickups.emit();
  }

  protected submit(): void {
    const listing = this.listing();

    this.form.markAllAsTouched();

    if (!listing || this.submitting()) {
      return;
    }

    if (this.maxClaimable() < 1) {
      this.formError.set('This batch no longer has available portions. Refresh the feed.');
      return;
    }

    if (this.form.invalid) {
      return;
    }

    const raw = this.form.getRawValue();
    const requestedValue = Math.trunc(Number(raw.requestedServings));
    const volunteerName = raw.assignedVolunteerName.trim();

    if (!Number.isFinite(requestedValue) || requestedValue < 1) {
      this.formError.set('Enter a whole number of servings between 1 and ' + this.maxClaimable() + '.');
      return;
    }

    if (!volunteerName) {
      this.formError.set('Enter the volunteer collecting this batch.');
      return;
    }

    const requested = Math.min(requestedValue, this.maxClaimable());

    this.submitting.set(true);
    this.formError.set(null);
    this.conflictMessage.set(null);
    this.serverErrors.set({});

    this.reservations
      .claimListing(listing.id, {
        requestedServings: requested,
        assignedVolunteerName: volunteerName
      })
      .subscribe({
        next: (reservation) => {
          this.submitting.set(false);
          this.successReservation.set(reservation);
          this.claimed.emit(reservation);
        },
        error: (error: unknown) => {
          this.submitting.set(false);
          const status = error instanceof HttpErrorResponse ? error.status : 0;
          const message = problemMessage(
            error,
            'The claim could not be placed. The batch may have just changed.'
          );

          if (status === 409) {
            this.conflictMessage.set(message);
            this.retriggerShake();
            this.messages.add({
              severity: 'warn',
              summary: 'Portions just changed',
              detail: message,
              life: 9000
            });
            this.conflict.emit();
            return;
          }

          this.serverErrors.set(validationErrors(error));
          this.formError.set(message);
          this.messages.add({
            severity: 'error',
            summary: 'Claim failed',
            detail: message,
            life: 6000
          });
        }
      });
  }

  private retriggerShake(): void {
    this.shake.set(false);
    window.setTimeout(() => this.shake.set(true), 30);
  }
}
