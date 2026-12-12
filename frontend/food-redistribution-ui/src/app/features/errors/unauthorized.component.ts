import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-unauthorized',
  standalone: true,
  imports: [ButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="unauthorized">
      <div class="surface-card unauthorized__card">
        <span class="unauthorized__icon" aria-hidden="true"><i class="pi pi-lock"></i></span>
        <h1>You don't have access to this area</h1>
        <p class="muted">
          Your role does not include this dashboard. Continue to the workspace that matches your
          account.
        </p>
        <button pButton type="button" icon="pi pi-arrow-right" label="Go to my dashboard" (click)="goHome()"></button>
      </div>
    </section>
  `,
  styles: [
    `
      .unauthorized {
        display: grid;
        place-items: center;
        min-height: 60vh;
      }
      .unauthorized__card {
        max-width: 480px;
        text-align: center;
        display: flex;
        flex-direction: column;
        align-items: center;
        gap: 12px;
      }
      .unauthorized__icon {
        display: grid;
        place-items: center;
        width: 56px;
        height: 56px;
        border-radius: 50%;
        background: #fef3c7;
        color: #92400e;
        font-size: 1.4rem;
      }
      h1 {
        font-size: 1.3rem;
        margin: 0;
      }
      p {
        margin: 0;
      }
    `
  ]
})
export class UnauthorizedComponent {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected goHome(): void {
    void this.router.navigateByUrl(this.auth.defaultRouteFor());
  }
}
