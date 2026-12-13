import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { UserRole } from '../models/auth.models';
import { AuthService } from './auth.service';

/** Blocks anonymous visitors from authenticated areas. */
export const authGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (auth.isAuthenticated()) {
    return true;
  }

  return router.createUrlTree(['/login'], { queryParams: { returnUrl: router.url } });
};

/** Checks route.data['roles'] (a UserRole[]); wrong role lands on /unauthorized. */
export const roleGuard: CanActivateFn = (route) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/login']);
  }

  const roles = route.data['roles'] as UserRole[] | undefined;
  const currentRole = auth.userRole();

  if (!roles || roles.length === 0 || (currentRole !== null && roles.includes(currentRole))) {
    return true;
  }

  return router.createUrlTree(['/unauthorized']);
};

/**
 * Keeps Pending/Rejected accounts out of role dashboards. Admins bypass KYC gating because they
 * review it; a not-yet-loaded profile (token present, /me still in flight) is allowed through so
 * a cold load does not bounce the user.
 */
export const verifiedGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/login']);
  }

  const user = auth.currentUser();
  if (user && user.role !== 'Admin' && user.verificationStatus !== 'Approved') {
    return router.createUrlTree(['/verification-status']);
  }

  return true;
};

/** Sends already-signed-in users away from /login and /register to their role dashboard. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return true;
  }

  // A token without a loaded profile (bootstrap edge case) still counts as signed in; the
  // verification screen fetches /me and routes onward once the profile is known.
  const destination = auth.currentUser() ? auth.defaultRouteFor() : '/verification-status';
  return router.createUrlTree([destination]);
};
