import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { ToastModule } from 'primeng/toast';
import { AuthService } from './core/auth/auth.service';
import { NavbarComponent } from './shared/components/navbar/navbar.component';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, ToastModule, NavbarComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p-toast position="top-right" />

    <div class="page-shell">
      @if (auth.isAuthenticated() && auth.currentUser()) {
        <app-navbar />
      }

      <main id="main-content" class="page-main">
        <router-outlet />
      </main>
    </div>
  `
})
export class AppComponent {
  protected readonly auth = inject(AuthService);
}
