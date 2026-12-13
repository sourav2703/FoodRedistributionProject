import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { MenuItem, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { MenuModule } from 'primeng/menu';
import { PopoverModule } from 'primeng/popover';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../../core/auth/auth.service';
import { UserRole } from '../../../core/models/auth.models';
import {
  AppNotification,
  NotificationService
} from '../../../core/services/notification.service';

interface NavLink {
  label: string;
  icon: string;
  route: string;
}

@Component({
  selector: 'app-navbar',
  standalone: true,
  imports: [
    RouterLink,
    RouterLinkActive,
    ButtonModule,
    DrawerModule,
    MenuModule,
    PopoverModule,
    TagModule
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './navbar.component.html',
  styleUrl: './navbar.component.css'
})
export class NavbarComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messages = inject(MessageService);
  protected readonly notifications = inject(NotificationService);

  protected readonly user = this.auth.currentUser;
  protected readonly drawerOpen = signal(false);
  protected readonly loggingOut = signal(false);

  protected readonly roleLabel = computed(() => {
    switch (this.auth.userRole()) {
      case 'FoodDonor':
        return 'Food donor';
      case 'VerifiedNGO':
        return 'Verified NGO';
      case 'Admin':
        return 'Administrator';
      default:
        return '';
    }
  });

  protected readonly statusLabel = computed(() => {
    switch (this.auth.verificationStatus()) {
      case 'Approved':
        return 'Verified';
      case 'Pending':
        return 'KYC pending';
      case 'Rejected':
        return 'KYC rejected';
      default:
        return '';
    }
  });

  protected readonly statusSeverity = computed<'success' | 'warn' | 'danger' | 'secondary'>(() => {
    switch (this.auth.verificationStatus()) {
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

  protected readonly links = computed<NavLink[]>(() => {
    const role: UserRole | null = this.auth.userRole();
    const links: NavLink[] = [];

    if (!role) {
      return [
        { label: 'Explore Food', icon: 'pi pi-globe', route: '/' },
        { label: 'Sign In', icon: 'pi pi-sign-in', route: '/login' },
        { label: 'Register as Donor / NGO', icon: 'pi pi-user-plus', route: '/register' }
      ];
    }

    if (role === 'VerifiedNGO') {
      links.push(
        { label: 'All Live Surplus', icon: 'pi pi-bolt', route: '/ngo/live' },
        { label: 'My Pickups', icon: 'pi pi-key', route: '/ngo/pickups' },
        { label: 'My Profile', icon: 'pi pi-user', route: '/profile' }
      );
    } else if (role === 'FoodDonor') {
      links.push(
        { label: 'My Batches', icon: 'pi pi-box', route: '/donor/batches' },
        { label: 'Pending Handovers', icon: 'pi pi-hourglass', route: '/donor/handovers' },
        { label: 'My Profile', icon: 'pi pi-user', route: '/profile' }
      );
    } else if (role === 'Admin') {
      links.push(
        { label: 'Analytics', icon: 'pi pi-chart-bar', route: '/admin/analytics' },
        { label: 'All Listings', icon: 'pi pi-list', route: '/admin/listings' },
        { label: 'KYC & Accounts', icon: 'pi pi-id-card', route: '/admin/accounts' },
        { label: 'Audit Logs', icon: 'pi pi-history', route: '/admin/audit-logs' }
      );
    }

    if (role !== 'Admin' && this.auth.verificationStatus() !== 'Approved') {
      links.push({ label: 'Verification', icon: 'pi pi-id-card', route: '/verification-status' });
    }

    return links;
  });

  protected readonly userMenuItems: MenuItem[] = [
    {
      label: 'My Profile & KYC',
      icon: 'pi pi-user',
      command: () => void this.router.navigate(['/profile'])
    },
    {
      label: 'Verification status',
      icon: 'pi pi-id-card',
      command: () => void this.router.navigate(['/verification-status'])
    },
    { separator: true },
    {
      label: 'Sign out',
      icon: 'pi pi-sign-out',
      command: () => this.logout()
    }
  ];

  protected closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  protected logout(): void {
    if (this.loggingOut()) {
      return;
    }

    this.loggingOut.set(true);
    this.drawerOpen.set(false);
    this.auth.logout().subscribe({
      next: () => {
        this.loggingOut.set(false);
        this.messages.add({
          severity: 'success',
          summary: 'Signed out',
          detail: 'Your session has ended safely.'
        });
      },
      error: () => this.loggingOut.set(false)
    });
  }

  protected openNotification(notification: AppNotification): void {
    this.notifications.markRead(notification.id);
    void this.router.navigateByUrl(notification.route);
  }

  protected unreadBadge(): string {
    const count = this.notifications.unreadCount();
    return count > 9 ? '9+' : String(count);
  }

  protected notificationIcon(notification: AppNotification): string {
    switch (notification.kind) {
      case 'new-listing':
        return 'pi pi-bolt';
      case 'listing-updated':
        return 'pi pi-refresh';
      case 'listing-expired':
        return 'pi pi-clock';
      case 'quality-alert':
        return 'pi pi-exclamation-triangle';
      default:
        return 'pi pi-bell';
    }
  }

  protected relativeTime(utc: string): string {
    const then = new Date(utc).getTime();

    if (!Number.isFinite(then)) {
      return 'just now';
    }

    const seconds = Math.max(0, Math.floor((Date.now() - then) / 1000));

    if (seconds < 45) {
      return 'just now';
    }
    if (seconds < 3600) {
      return `${Math.floor(seconds / 60)}m ago`;
    }
    if (seconds < 86400) {
      return `${Math.floor(seconds / 3600)}h ago`;
    }

    return `${Math.floor(seconds / 86400)}d ago`;
  }

  protected initials(name: string | undefined): string {
    if (!name) {
      return '?';
    }
    return name
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map((part) => part.charAt(0).toUpperCase())
      .join('');
  }

  protected statusIcon(): string {
    switch (this.auth.verificationStatus()) {
      case 'Approved':
        return 'pi pi-verified';
      case 'Pending':
        return 'pi pi-clock';
      case 'Rejected':
        return 'pi pi-times-circle';
      default:
        return 'pi pi-info-circle';
    }
  }
}
