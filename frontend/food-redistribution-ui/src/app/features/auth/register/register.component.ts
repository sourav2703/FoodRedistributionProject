import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  OnInit,
  inject,
  signal
} from '@angular/core';
import {
  AbstractControl,
  FormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators
} from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { InputTextModule } from 'primeng/inputtext';
import { PasswordModule } from 'primeng/password';
import { AuthService } from '../../../core/auth/auth.service';
import { problemMessage, validationErrors } from '../../../core/http/problem-details.util';
import { KYC_FILE_RULES, INDIA_DEFAULT_COORDINATES } from '../../../core/models/auth.models';

type RegistrationRole = 'FoodDonor' | 'VerifiedNGO';

type RegisterFormValue = {
  role: RegistrationRole;
  fullName: string;
  email: string;
  emailOtpCode: string;
  phoneNumber: string;
  password: string;
  confirmPassword: string;
  fssaiLicenseNumber: string;
  tradeOrGstNumber: string;
  ngoRegistrationNumber: string;
  distributingAgencyName: string;
  maxServingCapacity: number;
  latitude: number;
  longitude: number;
};

type RegisterControlName = keyof RegisterFormValue;

@Component({
  selector: 'app-register',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, ButtonModule, CardModule, InputTextModule, PasswordModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './register.component.html',
  styleUrl: './register.component.css'
})
export class RegisterComponent implements OnInit, OnDestroy {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messages = inject(MessageService);

  protected readonly india = INDIA_DEFAULT_COORDINATES;
  protected readonly maxFiles = KYC_FILE_RULES.maxDocumentCount;
  protected readonly allowedExtensions = KYC_FILE_RULES.allowedExtensions.join(', ');

  protected readonly submitting = signal(false);
  protected readonly documents = signal<File[]>([]);
  protected readonly documentError = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);
  protected readonly serverErrors = signal<Record<string, string>>({});
  protected readonly shake = signal(false);

  protected readonly otpSending = signal(false);
  protected readonly otpSent = signal(false);
  protected readonly otpCooldown = signal(0);
  protected readonly otpError = signal<string | null>(null);
  private cooldownTimer: ReturnType<typeof setInterval> | null = null;

  protected readonly form = this.fb.nonNullable.group(
    {
      role: ['FoodDonor' as RegistrationRole, Validators.required],
      fullName: ['', [Validators.required, Validators.maxLength(150)]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
      emailOtpCode: ['', [Validators.required, Validators.pattern(/^[0-9]{6}$/)]],
      phoneNumber: ['', [Validators.required, Validators.maxLength(20)]],
      password: [
        '',
        [
          Validators.required,
          Validators.minLength(8),
          Validators.pattern(/[A-Z]/),
          Validators.pattern(/[a-z]/),
          Validators.pattern(/[0-9]/)
        ]
      ],
      confirmPassword: ['', [Validators.required]],
      fssaiLicenseNumber: ['', [Validators.maxLength(50)]],
      tradeOrGstNumber: ['', [Validators.maxLength(50)]],
      ngoRegistrationNumber: ['', [Validators.maxLength(50)]],
      distributingAgencyName: ['', [Validators.maxLength(200)]],
      maxServingCapacity: [100, [Validators.min(1)]],
      latitude: [INDIA_DEFAULT_COORDINATES.latitude, [Validators.min(-90), Validators.max(90)]],
      longitude: [INDIA_DEFAULT_COORDINATES.longitude, [Validators.min(-180), Validators.max(180)]]
    },
    { validators: this.passwordsMatch }
  );

  constructor() {
    this.applyRoleValidators(this.form.controls.role.value);
    this.form.controls.role.valueChanges.subscribe((role) => this.applyRoleValidators(role));

    // Editing the email invalidates the code that was sent to the previous address.
    this.form.controls.email.valueChanges.subscribe(() => {
      if (this.otpSent()) {
        this.otpSent.set(false);
        this.otpError.set(null);
        this.form.controls.emailOtpCode.reset();
      }
    });
  }

  ngOnDestroy(): void {
    this.stopCooldown();
  }

  protected sendRegisterOtp(): void {
    const email = this.form.controls.email;

    if (email.invalid) {
      email.markAsTouched();
      this.otpError.set('Enter a valid email address before requesting a code.');
      return;
    }

    if (this.otpSending() || this.otpCooldown() > 0) {
      return;
    }

    this.otpSending.set(true);
    this.otpError.set(null);

    this.auth.requestRegisterOtp(email.value.trim()).subscribe({
      next: () => {
        this.otpSending.set(false);
        this.otpSent.set(true);
        this.startCooldown(60);
        this.messages.add({
          severity: 'success',
          summary: 'Email OTP sent',
          detail: `Enter the six-digit code emailed to ${email.value.trim()}.`,
          life: 5000
        });
      },
      error: (error: unknown) => {
        this.otpSending.set(false);
        const message = problemMessage(error, 'The email verification code could not be sent.');
        this.otpError.set(message);
      }
    });
  }

  protected onOtpInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    const digits = input.value.replace(/\D/g, '').slice(0, 6);

    if (input.value !== digits) {
      input.value = digits;
    }

    this.form.controls.emailOtpCode.setValue(digits);
  }

  private startCooldown(seconds: number): void {
    this.stopCooldown();
    this.otpCooldown.set(seconds);

    this.cooldownTimer = setInterval(() => {
      const next = this.otpCooldown() - 1;
      this.otpCooldown.set(Math.max(0, next));

      if (next <= 0) {
        this.stopCooldown();
      }
    }, 1000);
  }

  private stopCooldown(): void {
    if (this.cooldownTimer) {
      clearInterval(this.cooldownTimer);
      this.cooldownTimer = null;
    }
  }

  ngOnInit(): void {
    if (this.auth.isAuthenticated()) {
      const destination = this.auth.currentUser()
        ? this.auth.defaultRouteFor()
        : '/verification-status';
      void this.router.navigateByUrl(destination);
    }
  }

  protected get isDonor(): boolean {
    return this.form.controls.role.value === 'FoodDonor';
  }

  protected control(name: RegisterControlName): AbstractControl {
    return this.form.controls[name];
  }

  protected isInvalid(name: RegisterControlName): boolean {
    const control = this.form.controls[name];
    return control.invalid && (control.touched || control.dirty);
  }

  protected fieldError(name: RegisterControlName): string | null {
    const server = this.serverErrors()[name];
    if (server) {
      return server;
    }

    const control = this.form.controls[name];
    if (!control?.invalid || !(control.touched || control.dirty)) {
      return null;
    }

    if (control.hasError('required')) {
      return 'This field is required.';
    }
    if (control.hasError('email')) {
      return 'Enter a valid email address.';
    }
    if (control.hasError('minlength')) {
      const required = control.getError('minlength')?.requiredLength;
      return `Must be at least ${required} characters.`;
    }
    if (control.hasError('maxlength')) {
      const required = control.getError('maxlength')?.requiredLength;
      return `Must be at most ${required} characters.`;
    }
    if (control.hasError('min')) {
      return `Must be at least ${control.getError('min')?.min}.`;
    }
    if (control.hasError('max')) {
      return `Must be at most ${control.getError('max')?.max}.`;
    }
    if (control.hasError('pattern')) {
      return 'Must contain an uppercase letter, a lowercase letter and a digit.';
    }
    return 'Please check this value.';
  }

  protected passwordError(): string | null {
    const password = this.form.controls.password;
    if (!password.touched && !password.dirty) {
      return null;
    }
    if (password.hasError('required')) {
      return 'Password is required.';
    }
    if (password.hasError('minlength')) {
      return 'Password must be at least 8 characters.';
    }
    if (password.hasError('pattern')) {
      return 'Password must include an uppercase letter, a lowercase letter and a digit.';
    }
    return null;
  }

  protected confirmError(): string | null {
    const confirm = this.form.controls.confirmPassword;
    if (!confirm.touched && !confirm.dirty) {
      return null;
    }
    if (confirm.hasError('required')) {
      return 'Confirm your password.';
    }
    if (this.form.hasError('passwordMismatch') || confirm.hasError('passwordMismatch')) {
      return 'Passwords do not match.';
    }
    return null;
  }

  protected onFilesSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const picked = Array.from(input.files ?? []);
    input.value = '';

    if (picked.length === 0) {
      return;
    }

    const errors: string[] = [];
    const accepted: File[] = [];
    const existing = this.documents();

    for (const file of picked) {
      const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();

      const allowedExtensions: readonly string[] = KYC_FILE_RULES.allowedExtensions;
      const allowedMimeTypes: readonly string[] = KYC_FILE_RULES.allowedMimeTypes;

      if (!allowedExtensions.includes(extension) && !allowedMimeTypes.includes(file.type)) {
        errors.push(`${file.name}: only PDF, JPG or PNG files are allowed.`);
        continue;
      }

      if (file.size <= 0 || file.size > KYC_FILE_RULES.maxFileSizeBytes) {
        errors.push(`${file.name}: each file must be 5 MB or smaller.`);
        continue;
      }

      if (existing.concat(accepted).some((entry) => entry.name === file.name && entry.size === file.size)) {
        errors.push(`${file.name}: already added.`);
        continue;
      }

      if (existing.length + accepted.length >= KYC_FILE_RULES.maxDocumentCount) {
        errors.push('You can upload a maximum of 3 KYC documents.');
        break;
      }

      accepted.push(file);
    }

    this.documents.set(existing.concat(accepted));
    this.documentError.set(errors.length > 0 ? errors[0] : null);
  }

  protected removeDocument(index: number): void {
    this.documents.set(this.documents().filter((_, position) => position !== index));
    this.documentError.set(null);
  }

  protected fileSizeLabel(bytes: number): string {
    if (bytes >= 1024 * 1024) {
      return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    }
    return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  }

  protected onSubmit(): void {
    if (this.submitting()) {
      return;
    }

    this.formError.set(null);
    this.serverErrors.set({});

    if (!this.otpSent()) {
      this.showError('Verify your email with the six-digit OTP before creating an account.');
      return;
    }

    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.showError('Please fix the highlighted fields before submitting.');
      return;
    }

    if (this.documents().length < KYC_FILE_RULES.minDocumentCount) {
      this.documentError.set('Upload at least one KYC document.');
      this.showError('Upload at least one KYC document.');
      return;
    }

    const raw = this.form.getRawValue();
    const formData = this.buildFormData(raw);
    const credentials = { email: raw.email.trim(), password: raw.password };

    this.submitting.set(true);
    this.auth.register(formData).subscribe({
      next: () => {
        this.messages.add({
          severity: 'success',
          summary: 'Registration submitted',
          detail: 'Your KYC documents are queued for admin review.'
        });

        // Pending accounts can sign in; doing it automatically lands them on the status screen.
        this.auth.login(credentials).subscribe({
          next: (response) => {
            this.submitting.set(false);
            this.form.controls.password.reset();
            this.form.controls.confirmPassword.reset();
            void this.router.navigateByUrl(this.auth.defaultRouteFor(response.user));
          },
          error: () => {
            this.submitting.set(false);
            void this.router.navigate(['/login'], {
              queryParams: { registered: '1' }
            });
          }
        });
      },
      error: (error: unknown) => {
        this.submitting.set(false);
        const fieldErrors = validationErrors(error);
        this.serverErrors.set(fieldErrors);
        const message = problemMessage(error, 'Registration failed. Please review your details.');

        if (fieldErrors['emailOtpCode']) {
          this.otpError.set(fieldErrors['emailOtpCode']);
        } else if (message.toLowerCase().includes('otp')) {
          this.otpError.set(message);
        }

        this.showError(message);
      }
    });
  }

  private buildFormData(raw: RegisterFormValue): FormData {
    const formData = new FormData();

    formData.append('FullName', raw.fullName.trim());
    formData.append('Email', raw.email.trim());
    formData.append('EmailOtpCode', raw.emailOtpCode.trim());
    formData.append('Password', raw.password);
    formData.append('PhoneNumber', raw.phoneNumber.trim());
    formData.append('Role', raw.role);

    if (raw.role === 'FoodDonor') {
      formData.append('FssaiLicenseNumber', raw.fssaiLicenseNumber.trim());
      if (raw.tradeOrGstNumber.trim()) {
        formData.append('TradeOrGstNumber', raw.tradeOrGstNumber.trim());
      }
    } else {
      formData.append('NgoRegistrationNumber', raw.ngoRegistrationNumber.trim());
      formData.append('DistributingAgencyName', raw.distributingAgencyName.trim());
      formData.append('MaxServingCapacity', String(raw.maxServingCapacity));
    }

    if (Number.isFinite(raw.latitude)) {
      formData.append('Latitude', String(raw.latitude));
    }
    if (Number.isFinite(raw.longitude)) {
      formData.append('Longitude', String(raw.longitude));
    }

    for (const file of this.documents()) {
      formData.append('Documents', file, file.name);
    }

    return formData;
  }

  private applyRoleValidators(role: RegistrationRole): void {
    const donorOnly = [
      this.form.controls.fssaiLicenseNumber,
      this.form.controls.tradeOrGstNumber
    ];
    const ngoOnly = [
      this.form.controls.ngoRegistrationNumber,
      this.form.controls.distributingAgencyName,
      this.form.controls.maxServingCapacity
    ];

    if (role === 'FoodDonor') {
      this.form.controls.fssaiLicenseNumber.setValidators([
        Validators.required,
        Validators.maxLength(50)
      ]);
      this.form.controls.tradeOrGstNumber.setValidators([Validators.maxLength(50)]);

      for (const control of ngoOnly) {
        control.clearValidators();
        control.markAsPristine();
        control.markAsUntouched();
      }
    } else {
      this.form.controls.ngoRegistrationNumber.setValidators([
        Validators.required,
        Validators.maxLength(50)
      ]);
      this.form.controls.distributingAgencyName.setValidators([
        Validators.required,
        Validators.maxLength(200)
      ]);
      this.form.controls.maxServingCapacity.setValidators([Validators.required, Validators.min(1)]);

      for (const control of donorOnly) {
        control.clearValidators();
        control.markAsPristine();
        control.markAsUntouched();
      }
    }

    for (const control of [...donorOnly, ...ngoOnly]) {
      control.updateValueAndValidity({ emitEvent: false });
    }

    this.serverErrors.set({});
    this.form.updateValueAndValidity({ emitEvent: false });
  }

  private passwordsMatch(group: AbstractControl): ValidationErrors | null {
    const password = group.get('password')?.value;
    const confirm = group.get('confirmPassword')?.value;
    if (!password || !confirm) {
      return null;
    }
    return password === confirm ? null : { passwordMismatch: true };
  }

  private showError(message: string): void {
    this.formError.set(message);
    this.messages.add({ severity: 'error', summary: 'Registration incomplete', detail: message, life: 5000 });
    this.shake.set(true);
    window.setTimeout(() => this.shake.set(false), 450);
  }
}
