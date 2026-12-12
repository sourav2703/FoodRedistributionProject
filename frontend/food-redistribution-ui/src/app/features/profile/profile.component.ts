import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../core/auth/auth.service';
import { problemMessage } from '../../core/http/problem-details.util';
import { UserProfileDto, VerificationDocumentDto } from '../../core/models/auth.models';
import { LocationMiniMapComponent } from '../../shared/components/location-mini-map/location-mini-map.component';
import { formatIst } from '../../shared/utils/date.util';
import { hygieneOutOfFive, toHundredScale } from '../../shared/utils/hygiene.util';

type TagSeverity = 'success' | 'warn' | 'danger' | 'secondary' | 'info';

/** Read-only profile & KYC screen shared by every authenticated role. */
@Component({
  selector: 'app-profile',
  standalone: true,
  imports: [RouterLink, ButtonModule, TagModule, LocationMiniMapComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './profile.component.html',
  styleUrl: './profile.component.css'
})
export class ProfileComponent implements OnInit {
  protected readonly auth = inject(AuthService);

  protected readonly profile = signal<UserProfileDto | null>(this.auth.currentUser());
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly hasCoordinates = computed(() => {
    const profile = this.profile();
    return (
      profile?.latitude !== null &&
      profile?.latitude !== undefined &&
      profile.longitude !== null &&
      profile.longitude !== undefined
    );
  });

  protected readonly hygiene = computed(() =>
    toHundredScale(this.profile()?.hygieneScore ?? 100)
  );

  protected readonly hygieneFive = computed(() => hygieneOutOfFive(this.profile()?.hygieneScore));

  ngOnInit(): void {
    this.loading.set(true);

    this.auth.fetchMe().subscribe({
      next: (profile) => {
        this.profile.set(profile);
        this.loading.set(false);
      },
      error: (error: unknown) => {
        this.loading.set(false);
        this.error.set(problemMessage(error, 'Your profile could not be refreshed.'));
      }
    });
  }

  protected refresh(): void {
    this.ngOnInit();
  }

  protected roleLabel(role: string | undefined): string {
    switch (role) {
      case 'FoodDonor':
        return 'Food donor';
      case 'VerifiedNGO':
        return 'Verified NGO';
      case 'Admin':
        return 'Platform administrator';
      default:
        return role ?? 'Account';
    }
  }

  protected statusSeverity(status: string | undefined): TagSeverity {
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

  protected statusIcon(status: string | undefined): string {
    switch (status) {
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

  protected coordinates(profile: UserProfileDto): string {
    return `${Number(profile.latitude).toFixed(5)}, ${Number(profile.longitude).toFixed(5)}`;
  }

  protected uploadedAt(document: VerificationDocumentDto): string {
    return formatIst(document.uploadedAtUtc);
  }

  protected memberSince(utc: string): string {
    return formatIst(utc, { day: '2-digit', month: 'short', year: 'numeric' });
  }

  protected fileSize(bytes: number): string {
    if (bytes < 1024) {
      return `${bytes} B`;
    }
    if (bytes < 1024 * 1024) {
      return `${(bytes / 1024).toFixed(1)} KB`;
    }
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }

  protected shortHash(hash: string): string {
    return hash.length > 16 ? `${hash.slice(0, 16)}…` : hash;
  }
}
