import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-not-found',
  standalone: true,
  imports: [RouterLink, ButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="not-found">
      <div class="not-found__card surface-card">
        <span class="not-found__code" aria-hidden="true">404</span>
        <span class="not-found__icon" aria-hidden="true">
          <i class="pi pi-compass"></i>
        </span>
        <h1>This page went off the map</h1>
        <p class="text-sm muted">
          The link may be broken, or the batch or page may no longer exist. Live surplus food is
          still waiting to be rescued.
        </p>

        <div class="not-found__actions">
          <a pButton routerLink="/" label="Explore live food" icon="pi pi-globe"></a>
          @if (auth.isAuthenticated()) {
            <a
              pButton
              [routerLink]="auth.defaultRouteFor()"
              label="Go to my dashboard"
              icon="pi pi-arrow-right"
              severity="secondary"
              [outlined]="true"></a>
          } @else {
            <a
              pButton
              routerLink="/login"
              label="Sign in"
              icon="pi pi-sign-in"
              severity="secondary"
              [outlined]="true"></a>
          }
        </div>
      </div>
    </section>
  `,
  styles: [
    `
      :host {
        display: block;
      }

      .not-found {
        display: flex;
        align-items: center;
        justify-content: center;
        min-height: min(72vh, 620px);
        padding: var(--space-6) var(--space-4);
      }

      .not-found__card {
        position: relative;
        width: min(560px, 100%);
        overflow: hidden;
        padding: clamp(28px, 6vw, 48px);
        border-radius: 22px;
        text-align: center;
      }

      .not-found__code {
        position: absolute;
        top: -24px;
        right: 10px;
        color: #ecfdf5;
        font-size: clamp(6rem, 20vw, 10rem);
        font-weight: 900;
        letter-spacing: -0.06em;
        line-height: 1;
        user-select: none;
      }

      .not-found__icon {
        position: relative;
        display: inline-flex;
        align-items: center;
        justify-content: center;
        width: 68px;
        height: 68px;
        border-radius: 20px;
        background: #ecfdf5;
        color: #047857;
        font-size: 1.8rem;
        margin-bottom: var(--space-3);
      }

      h1 {
        position: relative;
        margin: 0 0 8px;
        font-size: clamp(1.4rem, 4vw, 1.9rem);
      }

      p {
        position: relative;
        max-width: 42ch;
        margin: 0 auto var(--space-5);
        line-height: 1.6;
      }

      .not-found__actions {
        position: relative;
        display: flex;
        align-items: center;
        justify-content: center;
        gap: var(--space-2);
        flex-wrap: wrap;
      }

      .not-found__actions a {
        text-decoration: none;
      }
    `
  ]
})
export class NotFoundComponent {
  protected readonly auth = inject(AuthService);
}
