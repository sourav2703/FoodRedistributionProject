import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  input,
  signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem-details.util';
import { VerificationStatus } from '../../core/models/auth.models';
import { AdminAnalyticsDto } from '../../core/models/admin.models';
import { AdminService } from '../../core/services/admin.service';
import { AdminAccountsComponent } from './admin-accounts.component';
import { AdminAnalyticsComponent } from './admin-analytics.component';
import { AdminAuditLogsComponent } from './admin-audit-logs.component';
import { AdminListingsComponent } from './admin-listings.component';

type AdminSection = 'analytics' | 'listings' | 'accounts' | 'audit';

interface AccountsRequest {
  status: VerificationStatus | 'All';
  nonce: number;
}

/**
 * Admin console shell. Navigation lives exclusively in the top navbar, so each route renders
 * exactly one section here instead of a second, duplicate tab strip.
 */
@Component({
  selector: 'app-admin-dashboard',
  standalone: true,
  imports: [
    ButtonModule,
    TagModule,
    AdminAnalyticsComponent,
    AdminListingsComponent,
    AdminAccountsComponent,
    AdminAuditLogsComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-dashboard.component.html',
  styleUrl: './admin-dashboard.component.css'
})
export class AdminDashboardComponent {
  readonly section = input<string>('analytics');

  protected readonly auth = inject(AuthService);

  private readonly admin = inject(AdminService);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly activeSection = computed<AdminSection>(() => {
    switch (this.section()) {
      case 'listings':
        return 'listings';
      case 'accounts':
        return 'accounts';
      case 'audit':
        return 'audit';
      default:
        return 'analytics';
    }
  });

  protected readonly analytics = signal<AdminAnalyticsDto | null>(null);
  protected readonly loadingAnalytics = signal(true);
  protected readonly analyticsError = signal<string | null>(null);
  protected readonly refreshing = signal(false);
  protected readonly refreshTick = signal(0);
  protected readonly accountsRequest = signal<AccountsRequest>({ status: 'All', nonce: 0 });

  constructor() {
    this.loadAnalytics();
  }

  protected loadAnalytics(background = false): void {
    if (!background) {
      this.loadingAnalytics.set(true);
    }

    this.admin
      .getAnalytics()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (analytics) => {
          this.analytics.set(analytics);
          this.analyticsError.set(null);
          this.loadingAnalytics.set(false);
        },
        error: (error: unknown) => {
          const message = problemMessage(error, 'Waste analytics could not be loaded.');
          this.analyticsError.set(message);
          this.loadingAnalytics.set(false);

          if (!background) {
            this.messages.add({
              severity: 'error',
              summary: 'Analytics unavailable',
              detail: message,
              life: 6000
            });
          }
        }
      });
  }

  /** Header quick refresh: reload the KPI snapshot and re-query the active paged section. */
  protected refreshAll(): void {
    if (this.refreshing()) {
      return;
    }

    this.refreshing.set(true);
    this.loadAnalytics(true);
    this.refreshTick.update((tick) => tick + 1);

    window.setTimeout(() => {
      this.refreshing.set(false);
      this.messages.add({
        severity: 'info',
        summary: 'Console refreshed',
        detail: 'Analytics, accounts, listings and audit logs have been reloaded.',
        life: 3000
      });
    }, 400);
  }

  /** An account action changes pending/KYC counters, so refresh the KPI snapshot. */
  protected onAccountsChanged(): void {
    this.loadAnalytics(true);
  }
}
