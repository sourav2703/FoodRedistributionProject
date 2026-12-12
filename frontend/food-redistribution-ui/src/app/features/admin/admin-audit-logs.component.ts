import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  OnDestroy,
  computed,
  effect,
  inject,
  input,
  signal
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableLazyLoadEvent, TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { problemMessage } from '../../core/http/problem-details.util';
import { AuditLogItemDto } from '../../core/models/admin.models';
import { AdminService } from '../../core/services/admin.service';

type TagSeverity = 'success' | 'info' | 'warn' | 'danger' | 'secondary' | 'contrast';

interface FilterOption {
  label: string;
  value: string;
}

const SEARCH_DEBOUNCE_MS = 350;

/** Read-only, server-paged audit trail with debounced search and JSON row expansion. */
@Component({
  selector: 'app-admin-audit-logs',
  standalone: true,
  imports: [
    FormsModule,
    DatePipe,
    ButtonModule,
    InputTextModule,
    SelectModule,
    TableModule,
    TagModule
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-audit-logs.component.html',
  styleUrl: './admin-audit-logs.component.css'
})
export class AdminAuditLogsComponent implements OnDestroy {
  readonly refreshTick = input(0);

  private readonly admin = inject(AdminService);
  private readonly messages = inject(MessageService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);

  protected readonly logs = signal<AuditLogItemDto[]>([]);
  protected readonly totalCount = signal(0);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly page = signal(1);
  protected readonly pageSize = signal(20);
  protected readonly searchTerm = signal('');
  protected readonly action = signal('All');
  protected readonly entityType = signal('All');

  protected readonly first = computed(() => (this.page() - 1) * this.pageSize());

  protected readonly actionOptions: FilterOption[] = [
    { label: 'All actions', value: 'All' },
    { label: 'User registered', value: 'UserRegistered' },
    { label: 'User approved', value: 'UserApproved' },
    { label: 'User rejected', value: 'UserRejected' },
    { label: 'User activated', value: 'UserActivated' },
    { label: 'User deactivated', value: 'UserDeactivated' },
    { label: 'KYC resubmitted', value: 'KycResubmitted' },
    { label: 'Listing created', value: 'ListingCreated' },
    { label: 'Listing expired', value: 'ListingExpired' },
    { label: 'Reservation claimed', value: 'ReservationClaimed' },
    { label: 'Reservation cancelled', value: 'ReservationCancelled' },
    { label: 'Reservation picked up', value: 'ReservationPickedUp' },
    { label: 'Quality alert', value: 'QualityAlert' }
  ];

  protected readonly entityOptions: FilterOption[] = [
    { label: 'All entities', value: 'All' },
    { label: 'User', value: 'User' },
    { label: 'FoodListing', value: 'FoodListing' },
    { label: 'Reservation', value: 'Reservation' },
    { label: 'VerificationDocument', value: 'VerificationDocument' }
  ];

  private requestId = 0;
  private lastTick = 0;
  private searchTimer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    const requestedAction = this.route.snapshot.queryParamMap.get('action');

    if (requestedAction) {
      this.action.set(requestedAction);
    }

    const requestedEntity = this.route.snapshot.queryParamMap.get('entityType');

    if (requestedEntity) {
      this.entityType.set(requestedEntity);
    }

    this.loadLogs();

    effect(
      () => {
        const tick = this.refreshTick();
        if (tick !== this.lastTick) {
          this.lastTick = tick;
          this.loadLogs();
        }
      },
      { allowSignalWrites: true }
    );
  }

  ngOnDestroy(): void {
    this.clearSearchTimer();
  }

  protected loadLogs(): void {
    this.loading.set(true);
    this.error.set(null);

    const requestId = ++this.requestId;
    const action = this.action();
    const entityType = this.entityType();
    const search = this.searchTerm().trim();

    this.admin
      .getAuditLogs({
        action: action === 'All' ? undefined : action,
        entityType: entityType === 'All' ? undefined : entityType,
        search: search || undefined,
        page: this.page(),
        pageSize: this.pageSize()
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          if (requestId !== this.requestId) {
            return;
          }
          this.logs.set(result.items);
          this.totalCount.set(result.totalCount);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          if (requestId !== this.requestId) {
            return;
          }
          const message = problemMessage(error, 'The audit trail could not be loaded.');
          this.error.set(message);
          this.loading.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Audit logs unavailable',
            detail: message,
            life: 6000
          });
        }
      });
  }

  protected onSearchInput(value: string): void {
    this.searchTerm.set(value ?? '');
    this.clearSearchTimer();

    this.searchTimer = setTimeout(() => {
      this.searchTimer = null;
      this.page.set(1);
      this.loadLogs();
    }, SEARCH_DEBOUNCE_MS);
  }

  protected onActionChange(value: string): void {
    this.action.set(value);
    this.page.set(1);
    this.loadLogs();
  }

  protected onEntityChange(value: string): void {
    this.entityType.set(value);
    this.page.set(1);
    this.loadLogs();
  }

  protected onLazyLoad(event: TableLazyLoadEvent): void {
    const rows = event.rows ?? this.pageSize();
    const first = event.first ?? 0;
    const nextPage = Math.floor(first / Math.max(1, rows)) + 1;

    if (rows === this.pageSize() && nextPage === this.page()) {
      return;
    }

    if (rows !== this.pageSize()) {
      this.pageSize.set(rows);
      this.page.set(1);
    } else {
      this.page.set(nextPage);
    }

    this.loadLogs();
  }

  protected reset(): void {
    this.clearSearchTimer();
    this.searchTerm.set('');
    this.action.set('All');
    this.entityType.set('All');
    this.page.set(1);
    this.loadLogs();
  }

  protected actionLabel(action: string): string {
    return action
      .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
      .replace(/^./, (character) => character.toUpperCase());
  }

  protected actionSeverity(action: string): TagSeverity {
    if (action === 'QualityAlert' || action.includes('Reject')) {
      return 'danger';
    }
    if (action.includes('Deactivate')) {
      return 'warn';
    }
    if (action.includes('Approved') || action === 'ReservationPickedUp') {
      return 'success';
    }
    return 'secondary';
  }

  protected actorSeverity(role: string | null): TagSeverity {
    switch (role) {
      case 'Admin':
        return 'danger';
      case 'FoodDonor':
        return 'info';
      case 'VerifiedNGO':
        return 'success';
      default:
        return 'secondary';
    }
  }

  protected entitySeverity(entityType: string): TagSeverity {
    switch (entityType) {
      case 'User':
        return 'info';
      case 'FoodListing':
        return 'success';
      case 'Reservation':
        return 'warn';
      case 'VerificationDocument':
        return 'contrast';
      default:
        return 'secondary';
    }
  }

  protected actorLabel(role: string | null): string {
    return role ?? 'System';
  }

  protected shortId(id: string | null): string {
    if (!id) {
      return '—';
    }
    return id.length > 12 ? `${id.slice(0, 8)}…` : id;
  }

  protected detailsPreview(detailsJson: string | null): string {
    if (!detailsJson) {
      return 'No structured details';
    }

    const compact = this.formatDetails(detailsJson).replace(/\s+/g, ' ').trim();
    return compact.length > 72 ? `${compact.slice(0, 72)}…` : compact;
  }

  protected formatDetails(detailsJson: string | null): string {
    if (!detailsJson) {
      return 'No structured details were recorded for this entry.';
    }

    try {
      return JSON.stringify(JSON.parse(detailsJson) as unknown, null, 2);
    } catch {
      return detailsJson;
    }
  }

  private clearSearchTimer(): void {
    if (this.searchTimer) {
      clearTimeout(this.searchTimer);
      this.searchTimer = null;
    }
  }
}
