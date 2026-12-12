import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TagModule } from 'primeng/tag';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-admin-dashboard',
  standalone: true,
  imports: [TagModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="container placeholder">
      <header class="placeholder__head">
        <div>
          <p class="text-xs muted placeholder__eyebrow">Platform governance</p>
          <h1>Console, {{ auth.currentUser()?.fullName }}</h1>
          <p class="muted">KYC review, waste analytics and the immutable audit trail will sit here.</p>
        </div>
        <p-tag value="Administrator" severity="danger" icon="pi pi-shield" />
      </header>

      <div class="placeholder__grid">
        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-id-card" aria-hidden="true"></i></span>
          <h2>KYC review console</h2>
          <p class="muted text-sm">Approve, reject with a reason, or deactivate donor and NGO accounts.</p>
          <span class="placeholder__soon">Sprint 8</span>
        </article>

        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-chart-bar" aria-hidden="true"></i></span>
          <h2>Waste analytics</h2>
          <p class="muted text-sm">Servings rescued vs expired, category breakdown and mitigation rate.</p>
          <span class="placeholder__soon">Sprint 8</span>
        </article>

        <article class="surface-card placeholder__card">
          <span class="placeholder__icon"><i class="pi pi-history" aria-hidden="true"></i></span>
          <h2>Audit log</h2>
          <p class="muted text-sm">Append-only, searchable record of every governance action.</p>
          <span class="placeholder__soon">Sprint 8</span>
        </article>
      </div>

      <p class="text-sm muted">Sprint 8 admin console coming next.</p>
    </section>
  `,
  styleUrl: '../../shared/placeholder.css'
})
export class AdminDashboardComponent {
  protected readonly auth = inject(AuthService);
}
