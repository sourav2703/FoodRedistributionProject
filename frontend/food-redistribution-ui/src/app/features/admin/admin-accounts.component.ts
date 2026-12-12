import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ConfirmationService, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { ConfirmDialogModule } from 'primeng/confirmdialog';
import { DialogModule } from 'primeng/dialog';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TextareaModule } from 'primeng/textarea';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem-details.util';
import { UserRole, VerificationStatus } from '../../core/models/auth.models';
import {
  AdminAccountDto,
  KycDocumentMetaDto
} from '../../core/models/admin.models';
import { AdminService } from '../../core/services/admin.service';
import { toHundredScale } from '../../shared/utils/hygiene.util';
import { KycPreviewDialogComponent } from './kyc-preview-dialog.component';

type StatusFilter = VerificationStatus | 'All';
type RoleFilter = UserRole | 'All';
type AccessFilter = 'All' | 'Active' | 'Deactivated';
type TagSeverity = 'success' | 'info' | 'warn' | 'danger' | 'secondary' | 'contrast';

interface StatusOption {
  label: string;
  value: StatusFilter;
}

interface RoleOption {
  label: string;
  value: RoleFilter;
}

interface StatusRequest {
  status: StatusFilter;
  nonce: number;
}

/**
 * Account & KYC governance: server-filtered account list, authenticated document preview,
 * inline approve/reject decisions and an activation toggle guarded by a confirm dialog.
 */
@Component({
  selector: 'app-admin-accounts',
  standalone: true,
  imports: [
    FormsModule,
    ButtonModule,
    ConfirmDialogModule,
    DialogModule,
    InputTextModule,
    SelectModule,
    TableModule,
    TagModule,
    TextareaModule,
    KycPreviewDialogComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-accounts.component.html',
  styleUrl: './admin-accounts.component.css'
})
export class AdminAccountsComponent {
  readonly refreshTick = input(0);
  readonly statusRequest = input<StatusRequest>({ status: 'All', nonce: 0 });
  readonly changed = output<void>();

  protected readonly auth = inject(AuthService);

  private readonly admin = inject(AdminService);
  private readonly messages = inject(MessageService);
  private readonly confirmation = inject(ConfirmationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly route = inject(ActivatedRoute);
  private readonly previewDialog = viewChild(KycPreviewDialogComponent);

  protected readonly accounts = signal<AdminAccountDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly status = signal<StatusFilter>('All');
  protected readonly role = signal<RoleFilter>('All');
  protected readonly access = signal<AccessFilter>('All');
  protected readonly searchTerm = signal('');
  protected readonly busyUserId = signal<string | null>(null);

  protected readonly rejectVisible = signal(false);
  protected readonly rejectTarget = signal<AdminAccountDto | null>(null);
  protected readonly rejectReason = signal('');
  protected readonly rejectError = signal<string | null>(null);
  protected readonly rejecting = signal(false);

  protected readonly statusOptions: StatusOption[] = [
    { label: 'All statuses', value: 'All' },
    { label: 'Pending', value: 'Pending' },
    { label: 'Approved', value: 'Approved' },
    { label: 'Rejected', value: 'Rejected' }
  ];

  protected readonly roleOptions: RoleOption[] = [
    { label: 'All roles', value: 'All' },
    { label: 'Food donors', value: 'FoodDonor' },
    { label: 'Verified NGOs', value: 'VerifiedNGO' }
  ];

  protected readonly accessOptions: { label: string; value: AccessFilter }[] = [
    { label: 'All access states', value: 'All' },
    { label: 'Active', value: 'Active' },
    { label: 'Deactivated', value: 'Deactivated' }
  ];

  protected readonly filteredAccounts = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const accounts = this.accounts();

    if (!term) {
      return accounts;
    }

    return accounts.filter(
      (account) =>
        account.fullName.toLowerCase().includes(term) ||
        account.email.toLowerCase().includes(term) ||
        (account.distributingAgencyName ?? '').toLowerCase().includes(term)
    );
  });

  private requestId = 0;
  private lastTick = 0;
  private lastRequestNonce = 0;

  constructor() {
    this.applyRouteFilters();
    this.loadAccounts();

    effect(
      () => {
        const tick = this.refreshTick();
        if (tick !== this.lastTick) {
          this.lastTick = tick;
          this.loadAccounts();
        }
      },
      { allowSignalWrites: true }
    );

    effect(
      () => {
        const request = this.statusRequest();
        if (request.nonce !== this.lastRequestNonce) {
          this.lastRequestNonce = request.nonce;
          this.status.set(request.status);
          this.loadAccounts();
        }
      },
      { allowSignalWrites: true }
    );
  }

  protected loadAccounts(): void {
    this.loading.set(true);
    this.error.set(null);

    const requestId = ++this.requestId;
    const status = this.status();
    const role = this.role();
    const access = this.access();

    this.admin
      .getAccounts({
        verificationStatus: status === 'All' ? undefined : status,
        role: role === 'All' ? undefined : role,
        isActive: access === 'All' ? undefined : access === 'Active'
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (accounts) => {
          if (requestId !== this.requestId) {
            return;
          }
          this.accounts.set(accounts);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          if (requestId !== this.requestId) {
            return;
          }
          const message = problemMessage(error, 'The account list could not be loaded.');
          this.error.set(message);
          this.loading.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Accounts unavailable',
            detail: message,
            life: 6000
          });
        }
      });
  }

  protected onStatusChange(value: StatusFilter): void {
    this.status.set(value);
    this.loadAccounts();
  }

  protected onRoleChange(value: RoleFilter): void {
    this.role.set(value);
    this.loadAccounts();
  }

  protected onAccessChange(value: AccessFilter): void {
    this.access.set(value);
    this.loadAccounts();
  }

  protected onSearchInput(value: string): void {
    this.searchTerm.set(value ?? '');
  }

  protected resetFilters(): void {
    this.status.set('All');
    this.role.set('All');
    this.access.set('All');
    this.searchTerm.set('');
    this.loadAccounts();
  }

  protected approve(account: AdminAccountDto): void {
    if (this.busyUserId()) {
      return;
    }

    this.busyUserId.set(account.id);

    this.admin
      .approveAccount(account.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.busyUserId.set(null);
          this.messages.add({
            severity: 'success',
            summary: 'Account approved',
            detail: `${account.fullName} is now verified and can sign in.`,
            life: 4500
          });
          this.loadAccounts();
          this.changed.emit();
        },
        error: (error: unknown) => {
          this.busyUserId.set(null);
          this.messages.add({
            severity: 'error',
            summary: 'Approval failed',
            detail: problemMessage(error, 'The account could not be approved.'),
            life: 6000
          });
        }
      });
  }

  protected openReject(account: AdminAccountDto): void {
    this.rejectTarget.set(account);
    this.rejectReason.set('');
    this.rejectError.set(null);
    this.rejectVisible.set(true);
  }

  protected closeReject(): void {
    if (this.rejecting()) {
      return;
    }
    this.rejectVisible.set(false);
    this.rejectTarget.set(null);
    this.rejectError.set(null);
  }

  protected confirmReject(): void {
    const account = this.rejectTarget();
    const reason = this.rejectReason().trim();

    if (!account || this.rejecting()) {
      return;
    }

    if (!reason) {
      this.rejectError.set('Enter a rejection reason so the applicant knows what to fix.');
      return;
    }

    this.rejecting.set(true);
    this.rejectError.set(null);

    this.admin
      .rejectAccount(account.id, reason)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.rejecting.set(false);
          this.rejectVisible.set(false);
          this.rejectTarget.set(null);
          this.messages.add({
            severity: 'success',
            summary: 'KYC rejected',
            detail: `${account.fullName} was notified with the rejection reason.`,
            life: 4500
          });
          this.loadAccounts();
          this.changed.emit();
        },
        error: (error: unknown) => {
          this.rejecting.set(false);
          const message = problemMessage(error, 'The rejection could not be saved.');
          this.rejectError.set(message);
          this.messages.add({
            severity: 'error',
            summary: 'Rejection failed',
            detail: message,
            life: 6000
          });
        }
      });
  }

  protected confirmToggleActive(account: AdminAccountDto): void {
    if (this.busyUserId() || this.isSelf(account)) {
      return;
    }

    const deactivating = account.isActive;

    this.confirmation.confirm({
      header: deactivating ? 'Deactivate this account?' : 'Reactivate this account?',
      message: deactivating
        ? `Deactivate ${account.fullName}? They are signed out immediately and cannot sign in until reactivated.`
        : `Reactivate ${account.fullName}? Their account will be able to sign in again.`,
      icon: deactivating ? 'pi pi-user-minus' : 'pi pi-user-plus',
      acceptLabel: deactivating ? 'Deactivate' : 'Reactivate',
      rejectLabel: 'Cancel',
      acceptButtonStyleClass: deactivating ? 'p-button-danger' : undefined,
      rejectButtonStyleClass: 'p-button-text',
      accept: () => this.toggleActive(account)
    });
  }

  protected isSelf(account: AdminAccountDto): boolean {
    return this.auth.currentUser()?.id === account.id;
  }

  protected openDocument(account: AdminAccountDto, document: KycDocumentMetaDto): void {
    this.previewDialog()?.open(account, document);
  }

  protected credentialLines(account: AdminAccountDto): string[] {
    if (account.role === 'FoodDonor') {
      return [
        account.fssaiLicenseNumber ? `FSSAI ${account.fssaiLicenseNumber}` : 'FSSAI not provided',
        `Hygiene ${toHundredScale(account.hygieneScore).toFixed(1)} / 100`
      ];
    }

    if (account.role === 'VerifiedNGO') {
      return [
        account.ngoRegistrationNumber ?? 'NGO registration not provided',
        account.distributingAgencyName ?? 'Distributing agency not provided',
        account.maxServingCapacity !== null
          ? `Capacity ${account.maxServingCapacity} servings`
          : 'Capacity not set'
      ];
    }

    return ['Platform administrator'];
  }

  protected docIcon(contentType: string): string {
    if (contentType.toLowerCase().includes('pdf')) {
      return 'pi pi-file-pdf';
    }
    if (contentType.toLowerCase().startsWith('image/')) {
      return 'pi pi-image';
    }
    return 'pi pi-file';
  }

  protected verificationSeverity(status: VerificationStatus): TagSeverity {
    switch (status) {
      case 'Approved':
        return 'success';
      case 'Pending':
        return 'warn';
      case 'Rejected':
        return 'danger';
      default:
        return 'secondary';
    }
  }

  protected roleSeverity(role: UserRole): TagSeverity {
    switch (role) {
      case 'FoodDonor':
        return 'info';
      case 'VerifiedNGO':
        return 'success';
      case 'Admin':
        return 'danger';
      default:
        return 'secondary';
    }
  }

  protected roleLabel(role: UserRole): string {
    switch (role) {
      case 'FoodDonor':
        return 'Food donor';
      case 'VerifiedNGO':
        return 'Verified NGO';
      case 'Admin':
        return 'Admin';
      default:
        return role;
    }
  }

  protected roleFilterLabel(): string {
    const role = this.role();
    return role === 'All' ? 'all roles' : this.roleLabel(role);
  }

  /** KPI deep links: /admin/accounts?status=Pending&role=FoodDonor&active=false */
  private applyRouteFilters(): void {
    const params = this.route.snapshot.queryParamMap;

    const status = params.get('status');
    if (status === 'Pending' || status === 'Approved' || status === 'Rejected') {
      this.status.set(status);
    }

    const role = params.get('role');
    if (role === 'FoodDonor' || role === 'VerifiedNGO' || role === 'Admin') {
      this.role.set(role);
    }

    const active = params.get('active');
    if (active === 'false') {
      this.access.set('Deactivated');
    } else if (active === 'true') {
      this.access.set('Active');
    }
  }

  private toggleActive(account: AdminAccountDto): void {
    this.busyUserId.set(account.id);

    this.admin
      .toggleActive(account.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.busyUserId.set(null);
          this.messages.add({
            severity: 'success',
            summary: updated.isActive ? 'Account reactivated' : 'Account deactivated',
            detail: updated.isActive
              ? `${updated.fullName} can sign in again.`
              : `${updated.fullName} was signed out and can no longer sign in.`,
            life: 4500
          });
          this.loadAccounts();
          this.changed.emit();
        },
        error: (error: unknown) => {
          this.busyUserId.set(null);
          this.messages.add({
            severity: 'error',
            summary: 'Update failed',
            detail: problemMessage(error, 'The activation state could not be changed.'),
            life: 6000
          });
        }
      });
  }
}
