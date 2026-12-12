import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  ValidatorFn,
  Validators
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { AuthService } from '../../../core/auth/auth.service';
import { problemMessage } from '../../../core/http/problem-details.util';
import { AuthResponse } from '../../../core/models/auth.models';

interface DemoAccount {
  label: string;
  email: string;
  password: string;
  hint: string;
}

type LoginMode = 'password' | 'otp';

const PASSWORD_PATTERN = /^(?=.*[a-z])(?=.*[A-Z])(?=.*\d).{8,128}$/;

const passwordsMatch: ValidatorFn = (control: AbstractControl): ValidationErrors | null => {
  const password = control.get('newPassword')?.value as string | null;
  const confirm = control.get('confirmPassword')?.value as string | null;
  return password && confirm && password !== confirm ? { passwordMismatch: true } : null;
};

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    RouterLink,
    ButtonModule,
    CardModule,
    DialogModule,
    InputTextModule
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.component.html',
  styleUrl: './login.component.css'
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly messages = inject(MessageService);

  protected readonly mode = signal<LoginMode>('password');
  protected readonly submitting = signal(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly shake = signal(false);
  protected readonly showDemo = signal(false);
  protected readonly showPassword = signal(false);

  /* Login OTP state */
  protected readonly otpRequested = signal(false);
  protected readonly otpSending = signal(false);
  protected readonly loginDevOtp = signal<string | null>(null);

  /* Forgot-password state */
  protected readonly forgotVisible = signal(false);
  protected readonly forgotStep = signal<1 | 2>(1);
  protected readonly forgotSubmitting = signal(false);
  protected readonly forgotError = signal<string | null>(null);
  protected readonly forgotDevOtp = signal<string | null>(null);

  /** Mirrors DbInitializer's fixed Development passwords for the seeded accounts. */
  protected readonly demoAccounts: DemoAccount[] = [
    {
      label: 'Admin',
      email: 'admin@foodrescue.local',
      password: 'Admin@123',
      hint: 'KYC review + analytics'
    },
    {
      label: 'Donor 1',
      email: 'donor1@foodrescue.local',
      password: 'Donor@123',
      hint: 'Approved food donor'
    },
    {
      label: 'NGO 1',
      email: 'ngo1@foodrescue.local',
      password: 'Ngo@123',
      hint: 'Approved NGO'
    },
    {
      label: 'Pending',
      email: 'pendingdonor1@foodrescue.local',
      password: 'Donor@123',
      hint: 'Awaiting KYC approval'
    },
    {
      label: 'Rejected',
      email: 'rejectedngo@foodrescue.local',
      password: 'Ngo@123',
      hint: 'KYC rejected, resubmit'
    }
  ];

  protected readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    password: ['', [Validators.required]],
    otpCode: ['', [Validators.required, Validators.pattern(/^[0-9]{6}$/)]]
  });

  protected readonly forgotForm = this.fb.nonNullable.group(
    {
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
      otpCode: ['', [Validators.required, Validators.pattern(/^[0-9]{6}$/)]],
      newPassword: ['', [Validators.required, Validators.pattern(PASSWORD_PATTERN)]],
      confirmPassword: ['', [Validators.required]]
    },
    { validators: [passwordsMatch] }
  );

  protected setMode(mode: LoginMode): void {
    if (this.submitting()) {
      return;
    }

    this.mode.set(mode);
    this.errorMessage.set(null);
    this.otpRequested.set(false);
    this.loginDevOtp.set(null);
    this.form.controls.otpCode.reset();
    this.form.controls.password.reset();
  }

  protected onSubmit(): void {
    if (this.submitting() || this.otpSending()) {
      return;
    }

    if (this.mode() === 'password') {
      this.submitPassword();
    } else if (!this.otpRequested()) {
      this.requestLoginOtp();
    } else {
      this.verifyLoginOtp();
    }
  }

  protected requestLoginOtp(): void {
    const email = this.form.controls.email;

    if (email.invalid) {
      email.markAsTouched();
      this.showError('Enter a valid email address to receive a one-time code.');
      return;
    }

    this.otpSending.set(true);
    this.errorMessage.set(null);

    this.auth.requestLoginOtp(email.value.trim()).subscribe({
      next: (response) => {
        this.otpSending.set(false);
        this.otpRequested.set(true);
        this.loginDevOtp.set(response.devOtpPreview);
        this.messages.add({
          severity: 'success',
          summary: 'One-time code sent',
          detail: response.devOtpPreview
            ? 'A development code is shown below for this demo environment.'
            : `Check ${email.value.trim()} for your six-digit code.`,
          life: 5000
        });
      },
      error: (error: unknown) => {
        this.otpSending.set(false);
        this.showError(problemMessage(error, 'The one-time code could not be sent.'));
      }
    });
  }

  protected verifyLoginOtp(): void {
    const email = this.form.controls.email;
    const otp = this.form.controls.otpCode;

    if (email.invalid || otp.invalid) {
      otp.markAsTouched();
      this.showError('Enter the six-digit code from your email.');
      return;
    }

    this.submitting.set(true);
    this.errorMessage.set(null);

    this.auth.verifyLoginOtp(email.value.trim(), otp.value).subscribe({
      next: (response) => {
        this.submitting.set(false);
        this.finishLogin(response, 'Signed in with a one-time code.');
      },
      error: (error: unknown) => {
        this.submitting.set(false);
        this.showError(problemMessage(error, 'The one-time code is invalid or expired.'));
      }
    });
  }

  protected useLoginDevOtp(): void {
    const code = this.loginDevOtp();

    if (code) {
      this.form.controls.otpCode.setValue(code);
      this.form.controls.otpCode.markAsDirty();
    }
  }

  protected resetOtpRequest(): void {
    this.otpRequested.set(false);
    this.loginDevOtp.set(null);
    this.form.controls.otpCode.reset();
    this.errorMessage.set(null);
  }

  protected onOtpInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const digits = input.value.replace(/\D/g, '').slice(0, 6);

    if (input.value !== digits) {
      input.value = digits;
    }

    this.form.controls.otpCode.setValue(digits);
  }

  /* ------------------------------------------------- forgot password */

  protected openForgotPassword(): void {
    this.forgotError.set(null);
    this.forgotDevOtp.set(null);
    this.forgotStep.set(1);
    this.forgotSubmitting.set(false);
    this.forgotForm.reset({
      email: this.form.controls.email.value,
      otpCode: '',
      newPassword: '',
      confirmPassword: ''
    });
    this.forgotVisible.set(true);
  }

  protected requestResetOtp(): void {
    const email = this.forgotForm.controls.email;

    if (email.invalid) {
      email.markAsTouched();
      this.forgotError.set('Enter a valid email address.');
      return;
    }

    this.forgotSubmitting.set(true);
    this.forgotError.set(null);

    this.auth.forgotPassword(email.value.trim()).subscribe({
      next: (response) => {
        this.forgotSubmitting.set(false);
        this.forgotStep.set(2);
        this.forgotDevOtp.set(response.devOtpPreview);
        this.messages.add({
          severity: 'success',
          summary: 'Reset code sent',
          detail: response.devOtpPreview
            ? 'Use the development code shown in the dialog.'
            : `Check ${email.value.trim()} for your reset code.`,
          life: 5000
        });
      },
      error: (error: unknown) => {
        this.forgotSubmitting.set(false);
        this.forgotError.set(problemMessage(error, 'The reset code could not be sent.'));
      }
    });
  }

  protected useResetDevOtp(): void {
    const code = this.forgotDevOtp();

    if (code) {
      this.forgotForm.controls.otpCode.setValue(code);
      this.forgotForm.controls.otpCode.markAsDirty();
    }
  }

  protected submitReset(): void {
    this.forgotForm.markAllAsTouched();

    if (this.forgotSubmitting()) {
      return;
    }

    if (this.forgotForm.controls.otpCode.invalid) {
      this.forgotError.set('Enter the six-digit reset code.');
      return;
    }

    if (this.forgotForm.controls.newPassword.invalid) {
      this.forgotError.set(
        'Password must be 8-128 characters with an uppercase letter, a lowercase letter and a digit.'
      );
      return;
    }

    if (this.forgotForm.hasError('passwordMismatch')) {
      this.forgotError.set('The two password fields do not match.');
      return;
    }

    const raw = this.forgotForm.getRawValue();
    this.forgotSubmitting.set(true);
    this.forgotError.set(null);

    this.auth
      .resetPassword({
        email: raw.email.trim(),
        otpCode: raw.otpCode,
        newPassword: raw.newPassword
      })
      .subscribe({
        next: () => {
          this.forgotSubmitting.set(false);
          this.forgotVisible.set(false);
          this.mode.set('password');
          this.otpRequested.set(false);
          this.form.patchValue({ email: raw.email.trim(), password: '', otpCode: '' });
          this.messages.add({
            severity: 'success',
            summary: 'Password reset',
            detail: 'Sign in with your new password.',
            life: 6000
          });
        },
        error: (error: unknown) => {
          this.forgotSubmitting.set(false);
          this.forgotError.set(problemMessage(error, 'The password could not be reset.'));
        }
      });
  }

  protected backToEmailStep(): void {
    this.forgotStep.set(1);
    this.forgotError.set(null);
    this.forgotDevOtp.set(null);
    this.forgotForm.patchValue({ otpCode: '', newPassword: '', confirmPassword: '' });
  }

  /* ----------------------------------------------------------- demo */

  protected useDemoAccount(account: DemoAccount): void {
    this.mode.set('password');
    this.otpRequested.set(false);
    this.loginDevOtp.set(null);
    this.form.setValue({
      email: account.email,
      password: account.password,
      otpCode: ''
    });

    const { email, password } = this.form.controls;
    email.markAsDirty();
    password.markAsDirty();
    email.updateValueAndValidity();
    password.updateValueAndValidity();

    this.errorMessage.set(null);
    this.shake.set(false);
  }

  protected togglePasswordVisibility(): void {
    this.showPassword.set(!this.showPassword());
  }

  private submitPassword(): void {
    if (this.form.controls.email.invalid || this.form.controls.password.invalid) {
      this.form.markAllAsTouched();
      this.showError('Enter your email address and password to continue.');
      return;
    }

    this.submitting.set(true);
    this.errorMessage.set(null);

    this.auth
      .login({
        email: this.form.controls.email.value.trim(),
        password: this.form.controls.password.value
      })
      .subscribe({
        next: (response) => {
          this.submitting.set(false);
          this.form.controls.password.reset();
          this.finishLogin(response, `Signed in as ${response.user.fullName}.`);
        },
        error: (error: unknown) => {
          this.submitting.set(false);
          this.showError(
            problemMessage(error, 'Sign-in failed. Check your credentials and try again.')
          );
        }
      });
  }

  private finishLogin(response: AuthResponse, detail: string): void {
    this.messages.add({ severity: 'success', summary: 'Welcome back', detail });

    const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
    const destination =
      returnUrl && returnUrl.startsWith('/') && !returnUrl.startsWith('/login')
        ? returnUrl
        : this.auth.defaultRouteFor(response.user);

    void this.router.navigateByUrl(destination);
  }

  private showError(message: string): void {
    this.errorMessage.set(message);
    this.messages.add({ severity: 'error', summary: 'Sign-in failed', detail: message, life: 5000 });
    this.shake.set(true);
    window.setTimeout(() => this.shake.set(false), 450);
  }
}
