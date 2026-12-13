import { Routes } from '@angular/router';
import { authGuard, guestGuard, roleGuard, verifiedGuard } from './core/auth/guards';

export const routes: Routes = [
  {
    path: '',
    pathMatch: 'full',
    loadComponent: () =>
      import('./features/explore/public-explore.component').then(
        (m) => m.PublicExploreComponent
      ),
    title: 'Live surplus food across India · Food Rescue India'
  },
  {
    path: 'login',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/login/login.component').then((m) => m.LoginComponent),
    title: 'Sign in · Food Rescue India'
  },
  {
    path: 'register',
    canActivate: [guestGuard],
    loadComponent: () =>
      import('./features/auth/register/register.component').then((m) => m.RegisterComponent),
    title: 'Create account · Food Rescue India'
  },
  {
    path: 'verification-status',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/auth/verification-status/verification-status.component').then(
        (m) => m.VerificationStatusComponent
      ),
    title: 'Verification status · Food Rescue India'
  },
  {
    path: 'profile',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/profile/profile.component').then((m) => m.ProfileComponent),
    title: 'My profile & KYC · Food Rescue India'
  },
  {
    path: 'listings/:id',
    canActivate: [authGuard],
    loadComponent: () =>
      import('./features/listings/listing-detail-page.component').then(
        (m) => m.ListingDetailPageComponent
      ),
    title: 'Surplus batch · Food Rescue India'
  },
  {
    path: 'pickups/:id',
    canActivate: [authGuard, roleGuard],
    data: { roles: ['VerifiedNGO'] },
    loadComponent: () =>
      import('./features/pickups/pickup-detail-page.component').then(
        (m) => m.PickupDetailPageComponent
      ),
    title: 'Pickup details · Food Rescue India'
  },

  /* --------------------------------------------------------------- NGO */
  {
    path: 'ngo',
    pathMatch: 'full',
    redirectTo: 'ngo/live'
  },
  {
    path: 'ngo/live',
    canActivate: [authGuard, roleGuard, verifiedGuard],
    data: { roles: ['VerifiedNGO'], section: 'live' },
    loadComponent: () =>
      import('./features/ngo/ngo-dashboard.component').then((m) => m.NgoDashboardComponent),
    title: 'All live surplus · Food Rescue India'
  },
  {
    path: 'ngo/pickups',
    canActivate: [authGuard, roleGuard, verifiedGuard],
    data: { roles: ['VerifiedNGO'], section: 'pickups' },
    loadComponent: () =>
      import('./features/ngo/ngo-dashboard.component').then((m) => m.NgoDashboardComponent),
    title: 'My pickups · Food Rescue India'
  },

  /* ------------------------------------------------------------- Donor */
  {
    path: 'donor',
    pathMatch: 'full',
    redirectTo: 'donor/batches'
  },
  {
    path: 'donor/batches',
    canActivate: [authGuard, roleGuard, verifiedGuard],
    data: { roles: ['FoodDonor'], section: 'batches' },
    loadComponent: () =>
      import('./features/donor/donor-dashboard.component').then(
        (m) => m.DonorDashboardComponent
      ),
    title: 'My batches · Food Rescue India'
  },
  {
    path: 'donor/handovers',
    canActivate: [authGuard, roleGuard, verifiedGuard],
    data: { roles: ['FoodDonor'], section: 'handovers' },
    loadComponent: () =>
      import('./features/donor/donor-dashboard.component').then(
        (m) => m.DonorDashboardComponent
      ),
    title: 'Pending handovers · Food Rescue India'
  },

  /* ------------------------------------------------------------- Admin */
  {
    path: 'admin',
    pathMatch: 'full',
    redirectTo: 'admin/analytics'
  },
  {
    path: 'admin/analytics',
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Admin'], section: 'analytics' },
    loadComponent: () =>
      import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
    title: 'Analytics · Food Rescue India'
  },
  {
    path: 'admin/listings',
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Admin'], section: 'listings' },
    loadComponent: () =>
      import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
    title: 'All listings · Food Rescue India'
  },
  {
    path: 'admin/accounts',
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Admin'], section: 'accounts' },
    loadComponent: () =>
      import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
    title: 'KYC & accounts · Food Rescue India'
  },
  {
    path: 'admin/audit-logs',
    canActivate: [authGuard, roleGuard],
    data: { roles: ['Admin'], section: 'audit' },
    loadComponent: () =>
      import('./features/admin/admin-dashboard.component').then((m) => m.AdminDashboardComponent),
    title: 'Audit logs · Food Rescue India'
  },

  {
    path: 'unauthorized',
    canActivate: [authGuard],
    loadComponent: () => import('./features/errors/unauthorized.component').then((m) => m.UnauthorizedComponent),
    title: 'Unauthorized · Food Rescue India'
  },
  {
    path: '**',
    loadComponent: () =>
      import('./features/errors/not-found.component').then((m) => m.NotFoundComponent),
    title: 'Page not found · Food Rescue India'
  }
];
