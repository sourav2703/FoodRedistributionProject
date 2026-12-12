import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../../core/auth/auth.service';
import { problemMessage } from '../../../core/http/problem-details.util';
import { KYC_FILE_RULES } from '../../../core/models/auth.models';

@Component({
  selector: 'app-verification-status',
  standalone: true,
  imports: [DatePipe, RouterLink, ButtonModule, CardModule, TagModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './verification-status.component.html',
  styleUrl: './verification-status.component.css'
})
export class VerificationStatusComponent implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messages = inject(MessageService);

  protected readonly user = this.auth.currentUser;
  protected readonly status = this.auth.verificationStatus;
  protected readonly refreshing = signal(false);
  protected readonly submitting = signal(false);
  protected readonly resubmitted = signal(false);
  protected readonly documents = signal<File[]>([]);
  protected readonly documentError = signal<string | null>(null);
  protected readonly formError = signal<string | null>(null);

  protected readonly allowedExtensions = KYC_FILE_RULES.allowedExtensions.join(', ');
  protected readonly maxFiles = KYC_FILE_RULES.maxDocumentCount;
  protected readonly isAdmin = computed(() => this.auth.userRole() === 'Admin');

  protected readonly severity = computed<'success' | 'warn' | 'danger' | 'secondary'>(() => {
    switch (this.status()) {
      case 'Approved':
        return 'success';
      case 'Pending':
        return 'warn';
      case 'Rejected':
        return 'danger';
      default:
        return 'secondary';
    }
  });

  ngOnInit(): void {
    this.refresh();
  }

  protected refresh(): void {
    if (this.refreshing()) {
      return;
    }

    this.refreshing.set(true);
    this.auth.fetchMe().subscribe({
      next: () => {
        this.refreshing.set(false);
        const status = this.status();
        if (status === 'Approved' || this.isAdmin()) {
          this.messages.add({
            severity: 'success',
            summary: 'Verified',
            detail: 'Your account is approved. Opening your dashboard.'
          });
          void this.router.navigateByUrl(this.auth.defaultRouteFor());
        } else {
          this.messages.add({
            severity: 'info',
            summary: 'Status refreshed',
            detail:
              status === 'Rejected'
                ? 'Your account is still rejected. Resubmit updated documents below.'
                : 'Your KYC review is still in progress.'
          });
        }
      },
      error: (error: unknown) => {
        this.refreshing.set(false);
        this.messages.add({
          severity: 'error',
          summary: 'Could not refresh',
          detail: problemMessage(error)
        });
      }
    });
  }

  protected goToDashboard(): void {
    void this.router.navigateByUrl(this.auth.defaultRouteFor());
  }

  protected onFilesSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const picked = Array.from(input.files ?? []);
    input.value = '';

    if (picked.length === 0) {
      return;
    }

    const allowedExtensions: readonly string[] = KYC_FILE_RULES.allowedExtensions;
    const allowedMimeTypes: readonly string[] = KYC_FILE_RULES.allowedMimeTypes;
    const accepted: File[] = [];
    const errors: string[] = [];

    for (const file of picked) {
      const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();

      if (!allowedExtensions.includes(extension) && !allowedMimeTypes.includes(file.type)) {
        errors.push(`${file.name}: only PDF, JPG or PNG files are allowed.`);
        continue;
      }

      if (file.size <= 0 || file.size > KYC_FILE_RULES.maxFileSizeBytes) {
        errors.push(`${file.name}: each file must be 5 MB or smaller.`);
        continue;
      }

      if (this.documents().concat(accepted).some((entry) => entry.name === file.name && entry.size === file.size)) {
        errors.push(`${file.name}: already added.`);
        continue;
      }

      if (this.documents().length + accepted.length >= KYC_FILE_RULES.maxDocumentCount) {
        errors.push('You can upload a maximum of 3 KYC documents.');
        break;
      }

      accepted.push(file);
    }

    this.documents.set(this.documents().concat(accepted));
    this.documentError.set(errors.length > 0 ? errors[0] : null);
  }

  protected removeDocument(index: number): void {
    this.documents.set(this.documents().filter((_, position) => position !== index));
    this.documentError.set(null);
    this.resubmitted.set(false);
  }

  protected fileSizeLabel(bytes: number): string {
    if (bytes >= 1024 * 1024) {
      return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    }
    return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  }

  protected resubmit(): void {
    if (this.submitting()) {
      return;
    }

    this.formError.set(null);

    if (this.documents().length < KYC_FILE_RULES.minDocumentCount) {
      this.documentError.set('Upload at least one replacement KYC document.');
      return;
    }

    const formData = new FormData();
    for (const file of this.documents()) {
      formData.append('Documents', file, file.name);
    }

    this.submitting.set(true);
    this.auth.resubmitDocuments(formData).subscribe({
      next: (profile) => {
        this.submitting.set(false);
        this.documents.set([]);
        this.documentError.set(null);
        this.resubmitted.set(true);
        this.messages.add({
          severity: 'success',
          summary: 'Documents resubmitted',
          detail: `Your account is back in the review queue with ${profile.documents.length} document(s).`
        });
      },
      error: (error: unknown) => {
        this.submitting.set(false);
        const message = problemMessage(error, 'Could not resubmit documents.');
        this.formError.set(message);
        this.messages.add({ severity: 'error', summary: 'Resubmission failed', detail: message });
      }
    });
  }
}
