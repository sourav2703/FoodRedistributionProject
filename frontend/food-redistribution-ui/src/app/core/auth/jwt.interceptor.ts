import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, shareReplay, switchMap, throwError } from 'rxjs';
import { withApiBase } from '../http/api-url.util';
import { AuthResponse } from '../models/auth.models';
import { AuthService } from './auth.service';

const ANONYMOUS_ENDPOINTS = ['/api/auth/login', '/api/auth/refresh', '/api/auth/register'];

/** One shared refresh request; every 401 arriving mid-refresh waits for the same rotation. */
let refreshInFlight$: Observable<AuthResponse> | null = null;

function isApiRequest(url: string): boolean {
  return url.startsWith('/api/') || /https?:\/\/[^/]+\/api\//.test(url);
}

function isAnonymousEndpoint(url: string): boolean {
  return ANONYMOUS_ENDPOINTS.some((endpoint) => url.includes(endpoint));
}

/**
 * Attaches the bearer token to /api calls and, on a 401 from a protected endpoint, performs a
 * single guarded refresh and retries the original request once. A failed refresh signs out.
 */
export const jwtInterceptor: HttpInterceptorFn = (request, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  const resolvedUrl = withApiBase(request.url);

  if (!isApiRequest(resolvedUrl)) {
    return next(request);
  }

  const baseRequest = resolvedUrl === request.url ? request : request.clone({ url: resolvedUrl });
  const token = auth.accessToken();
  const outbound =
    token && !isAnonymousEndpoint(resolvedUrl)
      ? baseRequest.clone({ setHeaders: { Authorization: `Bearer ${token}` } })
      : baseRequest;

  return next(outbound).pipe(
    catchError((error: unknown) => {
      if (
        !(error instanceof HttpErrorResponse) ||
        error.status !== 401 ||
        isAnonymousEndpoint(resolvedUrl) ||
        !auth.refreshToken()
      ) {
        return throwError(() => error);
      }

      if (!refreshInFlight$) {
        refreshInFlight$ = auth.refresh().pipe(
          finalize(() => {
            refreshInFlight$ = null;
          }),
          shareReplay({ bufferSize: 1, refCount: false })
        );
      }

      return refreshInFlight$.pipe(
        catchError((refreshError: unknown) => {
          auth.clearSession();
          void router.navigate(['/login']);
          return throwError(() => refreshError);
        }),
        switchMap(() => {
          const renewed = auth.accessToken();
          const retried = baseRequest.clone({
            setHeaders: renewed ? { Authorization: `Bearer ${renewed}` } : {}
          });
          return next(retried);
        })
      );
    })
  );
};
