import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnDestroy,
  computed,
  inject,
  signal
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { DomSanitizer, SafeResourceUrl } from '@angular/platform-browser';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { problemMessage } from '../../core/http/problem-details.util';
import { AdminAccountDto, KycDocumentMetaDto } from '../../core/models/admin.models';
import { AdminService } from '../../core/services/admin.service';

/**
 * Inline KYC preview. The document is fetched through HttpClient (the JWT interceptor adds the
 * bearer token), rendered from a temporary Object URL, and every URL is revoked on hide or
 * destroy. Protected endpoints are never placed in a bare href/new tab.
 */
@Component({
  selector: 'app-kyc-preview-dialog',
  standalone: true,
  imports: [DatePipe, ButtonModule, DialogModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './kyc-preview-dialog.component.html',
  styleUrl: './kyc-preview-dialog.component.css'
})
export class KycPreviewDialogComponent implements OnDestroy {
  private readonly admin = inject(AdminService);
  private readonly sanitizer = inject(DomSanitizer);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly visible = signal(false);
  protected readonly account = signal<AdminAccountDto | null>(null);
  protected readonly document = signal<KycDocumentMetaDto | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly objectUrl = signal<string | null>(null);
  protected readonly mimeType = signal('');

  protected readonly isPdf = computed(() => this.mimeType().toLowerCase().includes('pdf'));
  protected readonly isImage = computed(() =>
    this.mimeType().toLowerCase().startsWith('image/')
  );

  protected readonly safeUrl = computed<SafeResourceUrl | null>(() => {
    const url = this.objectUrl();
    return url && this.isPdf()
      ? this.sanitizer.bypassSecurityTrustResourceUrl(url)
      : null;
  });

  private loadToken = 0;

  /** Called by the accounts table for a specific KYC chip. */
  open(account: AdminAccountDto, document: KycDocumentMetaDto): void {
    this.cleanup();
    this.account.set(account);
    this.document.set(document);
    this.visible.set(true);
    this.load(account.id, document);
  }

  protected close(): void {
    this.visible.set(false);
  }

  protected onHide(): void {
    this.cleanup();
  }

  protected retry(): void {
    const account = this.account();
    const document = this.document();

    if (account && document) {
      this.load(account.id, document);
    }
  }

  protected download(): void {
    const document = this.document();
    const url = this.objectUrl();

    if (!document || !url) {
      return;
    }

    const anchor = window.document.createElement('a');
    anchor.href = url;
    anchor.download = document.originalFileName;
    anchor.rel = 'noopener';
    window.document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
  }

  protected formatBytes(bytes: number): string {
    if (!Number.isFinite(bytes) || bytes <= 0) {
      return '0 KB';
    }
    if (bytes >= 1024 * 1024) {
      return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    }
    return `${Math.max(1, Math.round(bytes / 1024))} KB`;
  }

  ngOnDestroy(): void {
    this.cleanup();
  }

  private load(userId: string, document: KycDocumentMetaDto): void {
    const token = ++this.loadToken;

    this.loading.set(true);
    this.error.set(null);

    this.admin
      .getDocumentBlob(userId, document.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          if (token !== this.loadToken) {
            return;
          }

          this.mimeType.set(blob.type || document.contentType);
          this.objectUrl.set(URL.createObjectURL(blob));
          this.loading.set(false);
        },
        error: (error: unknown) => {
          if (token !== this.loadToken) {
            return;
          }

          this.error.set(
            problemMessage(error, 'The private KYC document could not be loaded.')
          );
          this.loading.set(false);
        }
      });
  }

  private cleanup(): void {
    this.loadToken += 1;

    const url = this.objectUrl();
    if (url) {
      URL.revokeObjectURL(url);
    }

    this.objectUrl.set(null);
    this.mimeType.set('');
    this.loading.set(false);
    this.error.set(null);
  }
}
