import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-ngo-dashboard',
  standalone: true,
  imports: [RouterLink, TagModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="container placeholder">
      <header class="placeholder__head">
        <div>
          <p class="text-xs muted placeholder__eyebrow">NGO workspace</p>
          <h1>Namaskar, {{ auth.currentUser()?.fullName }}</h1>
          <p class="muted">
            Welcome to the NGO dashboard. Live surplus alerts across Kolkata will appear here.
          </p>
        </div>
        <p-tag value="Verified NGO" severity="info" icon="pi pi-heart" />
      </header>

      <div class="placeholder__grid">
        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-bolt" aria-hidden="true"></i></span>
          <h2>Live surplus feed</h2>
          <p class="muted text-sm">SignalR-driven listings with distance, countdown and category filters.</p>
          <span class="placeholder__soon">Sprint 7</span>
        </article>

        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-map" aria-hidden="true"></i></span>
          <h2>Kolkata map view</h2>
          <p class="muted text-sm">See available pickups around your kitchen on an OpenStreetMap view.</p>
          <span class="placeholder__soon">Sprint 7</span>
        </article>

        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-key" aria-hidden="true"></i></span>
          <h2>Claimed pickups</h2>
          <p class="muted text-sm">Track reservations and the OTP you share at handover.</p>
          <span class="placeholder__soon">Sprint 7</span>
        </article>
      </div>

      <p class="text-sm muted">
        <a routerLink="/verification-status">View your verification status</a> ·
        Serving capacity {{ auth.currentUser()?.maxServingCapacity ?? '—' }}
      </p>
      <p class="text-sm muted">Sprint 7 NGO module coming next.</p>
    </section>
  `,
  styleUrl: '../../shared/placeholder.css'
})
export class NgoDashboardComponent {
  protected readonly auth = inject(AuthService);
}
