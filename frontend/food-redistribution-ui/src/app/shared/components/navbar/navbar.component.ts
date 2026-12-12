import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { MenuItem, MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { MenuModule } from 'primeng/menu';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../../core/auth/auth.service';
import { UserRole } from '../../../core/models/auth.models';

interface NavLink {
  label: string;
  icon: string;
  route: string;
}

@Component({
  selector: 'app-navbar',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, ButtonModule, DrawerModule, MenuModule, TagModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './navbar.component.html',
  styleUrl: './navbar.component.css'
})
export class NavbarComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly messages = inject(MessageService);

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

    if (role === 'FoodDonor') {
      links.push({ label: 'Dashboard', icon: 'pi pi-chart-pie', route: '/donor' });
    } else if (role === 'VerifiedNGO') {
      links.push({ label: 'Dashboard', icon: 'pi pi-chart-pie', route: '/ngo' });
    } else if (role === 'Admin') {
      links.push({ label: 'Console', icon: 'pi pi-shield', route: '/admin' });
    }

    if (role !== 'Admin' && this.auth.verificationStatus() !== 'Approved') {
      links.push({ label: 'Verification', icon: 'pi pi-id-card', route: '/verification-status' });
    }

    return links;
  });

  protected readonly userMenuItems: MenuItem[] = [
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
