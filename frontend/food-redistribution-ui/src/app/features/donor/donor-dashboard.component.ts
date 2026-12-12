import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-donor-dashboard',
  standalone: true,
  imports: [RouterLink, TagModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="container placeholder">
      <header class="placeholder__head">
        <div>
          <p class="text-xs muted placeholder__eyebrow">Food donor workspace</p>
          <h1>Namaskar, {{ auth.currentUser()?.fullName }}</h1>
          <p class="muted">
            Welcome to the donor dashboard. Your surplus batches and live claims will live here.
          </p>
        </div>
        <p-tag value="Food donor" severity="success" icon="pi pi-shop" />
      </header>

      <div class="placeholder__grid">
        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-plus-circle" aria-hidden="true"></i></span>
          <h2>Post a surplus batch</h2>
          <p class="muted text-sm">Publish cooked meals, bakery or produce with expiry countdowns.</p>
          <span class="placeholder__soon">Sprint 6</span>
        </article>

        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-list" aria-hidden="true"></i></span>
          <h2>Track live claims</h2>
          <p class="muted text-sm">Watch NGO reservations, split servings and pickup progress in real time.</p>
          <span class="placeholder__soon">Sprint 6</span>
        </article>

        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-shield" aria-hidden="true"></i></span>
          <h2>OTP handover</h2>
          <p class="muted text-sm">Verify pickups with fresh handover codes and quality notes.</p>
          <span class="placeholder__soon">Sprint 6</span>
        </article>
      </div>

      <p class="text-sm muted">
        <a routerLink="/verification-status">View your verification status</a> ·
        Hygiene score {{ auth.currentUser()?.hygieneScore ?? 100 }} / 100
      </p>
      <p class="text-sm muted">Sprint 6 donor module coming next.</p>
    </section>
  `,
  styleUrl: '../../shared/placeholder.css'
})
export class DonorDashboardComponent {
  protected readonly auth = inject(AuthService);
}
