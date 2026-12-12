import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard, verifiedGuard } from './core/auth/guards';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    redirectTo: 'login'
  },
  {
    path: 'login',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/login/login.component').then((m) => m.LoginComponent),
    title: 'Sign in · Food Rescue Kolkata'
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
    title: 'Create account · Food Rescue Kolkata'
  },
  {
    path: 'verification-status',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/auth/verification-status/verification-status.component').then(
        (m) => m.VerificationStatusComponent
      ),
    title: 'Verification status · Food Rescue Kolkata'
  },
  {
    path: 'donor',
    canActivate: [authGuard, roleGuard, verifiedGuard],
    data: { roles: ['FoodDonor'] },
    loadComponent: () =>
      import('./features/donor/donor-dashboard.component').then((m) => m.DonorDashboardComponent),
    title: 'Donor dashboard · Food Rescue Kolkata'
  },
  {
    path: 'ngo',
    canActivate: [authGuard, roleGuard, verifiedGuard],
    data: { roles: ['VerifiedNGO'] },
    loadComponent: () =>
      import('./features/ngo/ngo-dashboard.component').then((m) => m.NgoDashboardComponent),
    title: 'NGO dashboard · Food Rescue Kolkata'
  },
  {
    path: 'admin',
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Admin'] },
    loadComponent: () =>
      import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
    title: 'Admin console · Food Rescue Kolkata'
  },
  {
    path: 'unauthorized',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/errors/unauthorized.component').then((m) => m.UnauthorizedComponent),
    title: 'Unauthorized · Food Rescue Kolkata'
  },
  {
    path: '**',
    redirectTo: 'login'
  }
];
