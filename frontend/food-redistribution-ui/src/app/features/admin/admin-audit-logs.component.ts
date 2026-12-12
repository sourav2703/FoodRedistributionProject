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
import { DialogModule } from 'primeng/dialog';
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

interface MetadataEntry {
  key: string;
  value: string;
}

const SEARCH_DEBOUNCE_MS = 350;

/**
 * Read-only, server-paged audit trail with debounced search, human-readable summaries and a
 * centered activity-detail dialog. Rows never expose raw GUIDs or JSON in the table.
 */
@Component({
  selector: 'app-admin-audit-logs',
  standalone: true,
  imports: [
    FormsModule,
    DatePipe,
    ButtonModule,
    DialogModule,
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
  protected readonly exporting = signal(false);
  protected readonly detailVisible = signal(false);
  protected readonly selectedLog = signal<AuditLogItemDto | null>(null);

  protected readonly first = computed(() => (this.page() - 1) * this.pageSize());

  protected readonly actionOptions: FilterOption[] = [
    { label: 'All actions', value: 'All' },
    { label: 'User registered', value: 'UserRegistered' },
    { label: 'User approved', value: 'UserApproved' },
    { label: 'User rejected', value: 'UserRejected' },
    { label: 'User activated', value: 'UserActivated' },
    { label: 'User deactivated', value: 'UserDeactivated' },
    { label: 'KYC resubmitted', value: 'KycResubmitted' },
    { label: 'Profile updated', value: 'ProfileUpdated' },
    { label: 'Password changed', value: 'PasswordChanged' },
    { label: 'Password reset', value: 'PasswordReset' },
    { label: 'Signed out everywhere', value: 'LoggedOutAllDevices' },
    { label: 'Listing created', value: 'ListingCreated' },
    { label: 'Listing cancelled', value: 'ListingCancelled' },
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

  protected openDetail(log: AuditLogItemDto): void {
    this.selectedLog.set(log);
    this.detailVisible.set(true);
  }

  protected actionLabel(action: string): string {
    return action
      .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
      .replace(/^./, (character) => character.toUpperCase());
  }

  protected actionSeverity(action: string): TagSeverity {
    if (action === 'QualityAlert' || action.includes('Reject') || action.includes('Cancel')) {
      return 'danger';
    }
    if (action.includes('Deactivate') || action === 'LoggedOutAllDevices') {
      return 'warn';
    }
    if (
      action.includes('Approved') ||
      action === 'ReservationPickedUp' ||
      action === 'ProfileUpdated'
    ) {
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

  protected actorRoleLabel(role: string | null): string {
    switch (role) {
      case 'FoodDonor':
        return 'Food donor';
      case 'VerifiedNGO':
        return 'Verified NGO';
      case 'Admin':
        return 'Administrator';
      default:
        return role || 'System';
    }
  }

  protected actorName(log: AuditLogItemDto): string {
    return log.actorName || log.actorEmail || 'System / automated';
  }

  protected detailsSummary(log: AuditLogItemDto): string {
    return log.summary || 'No summary recorded for this entry.';
  }

  protected metadata(log: AuditLogItemDto | null): MetadataEntry[] {
    if (!log?.detailsJson) {
      return [];
    }

    try {
      const parsed = JSON.parse(log.detailsJson) as unknown;

      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        return [{ key: 'details', value: String(parsed) }];
      }

      return Object.entries(parsed as Record<string, unknown>).map(([key, value]) => ({
        key: this.humanizeKey(key),
        value: this.formatValue(value)
      }));
    } catch {
      return [{ key: 'details', value: log.detailsJson }];
    }
  }

  protected exportCsv(): void {
    if (this.exporting()) {
      return;
    }

    this.exporting.set(true);
    const action = this.action();
    const entityType = this.entityType();
    const search = this.searchTerm().trim();

    this.admin
      .getAuditLogs({
        action: action === 'All' ? undefined : action,
        entityType: entityType === 'All' ? undefined : entityType,
        search: search || undefined,
        page: 1,
        pageSize: 100
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.exporting.set(false);
          this.downloadCsv(result.items);
          this.messages.add({
            severity: 'success',
            summary: 'Audit CSV exported',
            detail: `${result.items.length} filtered entr${result.items.length === 1 ? 'y' : 'ies'} written to audit-logs.csv.`,
            life: 4000
          });
        },
        error: (error: unknown) => {
          this.exporting.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Export failed',
            detail: problemMessage(error, 'The audit trail could not be exported.'),
            life: 6000
          });
        }
      });
  }

  private downloadCsv(logs: AuditLogItemDto[]): void {
    const header = [
      'When (UTC)',
      'Action',
      'Actor',
      'Actor email',
      'Actor role',
      'Entity type',
      'Entity id',
      'Summary',
      'IP address'
    ];

    const rows = logs.map((log) => [
      log.createdAtUtc,
      this.actionLabel(log.action),
      log.actorName ?? '',
      log.actorEmail ?? '',
      this.actorRoleLabel(log.actorRole),
      log.entityType,
      log.entityId,
      this.detailsSummary(log),
      log.ipAddress ?? ''
    ]);

    const csv = [header, ...rows]
      .map((row) => row.map((value) => this.csvCell(value)).join(','))
      .join('\r\n');

    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = 'audit-logs.csv';
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  private csvCell(value: string): string {
    return /[",\r\n]/.test(value) ? `"${value.replace(/"/g, '""')}"` : value;
  }

  private humanizeKey(key: string): string {
    return key
      .replace(/([a-z0-9])([A-Z])/g, '$1 $2')
      .replace(/_/g, ' ')
      .replace(/^./, (character) => character.toUpperCase());
  }

  private formatValue(value: unknown): string {
    if (value === null || value === undefined) {
      return '—';
    }

    if (typeof value === 'boolean') {
      return value ? 'Yes' : 'No';
    }

    if (typeof value === 'object') {
      try {
        return JSON.stringify(value);
      } catch {
        return String(value);
      }
    }

    return String(value);
  }

  private clearSearchTimer(): void {
    if (this.searchTimer) {
      clearTimeout(this.searchTimer);
      this.searchTimer = null;
    }
  }
}
