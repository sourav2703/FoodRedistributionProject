import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { InputTextModule } from 'primeng/inputtext';
import { AuthService } from '../../../core/auth/auth.service';
import { problemMessage } from '../../../core/http/problem-details.util';

interface DemoAccount {
  label: string;
  email: string;
  password: string;
  hint: string;
}

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonModule, CardModule, InputTextModule],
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

  protected readonly submitting = signal(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly shake = signal(false);
  protected readonly showDemo = signal(false);
  protected readonly showPassword = signal(false);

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
    password: ['', [Validators.required]]
  });

  protected onSubmit(): void {
    if (this.submitting()) {
      return;
    }

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.showError('Enter your email address and password to continue.');
      return;
    }

    this.submitting.set(true);
    this.errorMessage.set(null);

    this.auth.login(this.form.getRawValue()).subscribe({
      next: (response) => {
        this.submitting.set(false);
        this.form.controls.password.reset();
        this.messages.add({
          severity: 'success',
          summary: 'Welcome back',
          detail: `Signed in as ${response.user.fullName}.`
        });

        const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
        const destination =
          returnUrl && returnUrl.startsWith('/') && !returnUrl.startsWith('/login')
            ? returnUrl
            : this.auth.defaultRouteFor(response.user);

        void this.router.navigateByUrl(destination);
      },
      error: (error: unknown) => {
        this.submitting.set(false);
        this.showError(problemMessage(error, 'Sign-in failed. Check your credentials and try again.'));
      }
    });
  }

  /** Fills both credentials in one click so the user can immediately press "Sign in". */
  protected useDemoAccount(account: DemoAccount): void {
    this.form.setValue({
      email: account.email,
      password: account.password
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

  private showError(message: string): void {
    this.errorMessage.set(message);
    this.messages.add({ severity: 'error', summary: 'Sign-in failed', detail: message, life: 5000 });
    this.shake.set(true);
    window.setTimeout(() => this.shake.set(false), 450);
  }
}
