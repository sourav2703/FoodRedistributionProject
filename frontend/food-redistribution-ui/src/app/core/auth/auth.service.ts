import { Injectable, computed, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, catchError, of, tap, throwError } from 'rxjs';
import {
  AuthResponse,
  LoginRequest,
  LogoutRequest,
  RefreshTokenRequest,
  UserProfileDto
} from '../models/auth.models';

const ACCESS_TOKEN_KEY = 'fr.accessToken';
const REFRESH_TOKEN_KEY = 'fr.refreshToken';
const USER_KEY = 'fr.user';

/**
 * Signal-backed authentication state. The token pair and the last known profile are persisted
 * to localStorage so a reload stays signed in; the interceptor transparently refreshes them.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly _currentUser = signal<UserProfileDto | null>(this.readStoredUser());
  private readonly _accessToken = signal<string | null>(this.read(ACCESS_TOKEN_KEY));
  private readonly _refreshToken = signal<string | null>(this.read(REFRESH_TOKEN_KEY));

  readonly currentUser = this._currentUser.asReadonly();
  readonly accessToken = this._accessToken.asReadonly();
  readonly refreshToken = this._refreshToken.asReadonly();
  readonly isAuthenticated = computed(() => !!this._accessToken());
  readonly userRole = computed(() => this._currentUser()?.role ?? null);
  readonly verificationStatus = computed(() => this._currentUser()?.verificationStatus ?? null);
  readonly isAdmin = computed(() => this.userRole() === 'Admin');
  readonly isApproved = computed(() => this.verificationStatus() === 'Approved');

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/login', request)
      .pipe(tap((response) => this.applySession(response)));
  }

  /** POST /api/auth/register (multipart/form-data). The API returns the created profile. */
  register(formData: FormData): Observable<UserProfileDto> {
    return this.http.post<UserProfileDto>('/api/auth/register', formData);
  }

  /**
   * Rotates the refresh token. Deliberately does not share the request here: callers that need
   * single-flight behaviour (the interceptor) wrap the returned observable with shareReplay.
   */
  refresh(): Observable<AuthResponse> {
    const refreshToken = this._refreshToken();
    if (!refreshToken) {
      return throwError(() => new Error('No refresh token available.'));
    }

    const request: RefreshTokenRequest = { refreshToken };
    return this.http
      .post<AuthResponse>('/api/auth/refresh', request)
      .pipe(
        tap((response) => this.applySession(response)),
        catchError((error: HttpErrorResponse) => {
          if (error.status === 401 || error.status === 403) {
            this.clearSession();
          }
          return throwError(() => error);
        })
      );
  }

  /** Revokes the refresh token server-side, then clears local state and returns to /login. */
  logout(): Observable<void> {
    const refreshToken = this._refreshToken();
    const revoke$ = refreshToken
      ? this.http
          .post<void>('/api/auth/logout', { refreshToken } satisfies LogoutRequest)
          .pipe(catchError(() => of(void 0)))
      : of(void 0);

    return revoke$.pipe(
      tap(() => {
        this.clearSession();
        void this.router.navigate(['/login']);
      })
    );
  }

  /** GET /api/auth/me — refreshes the cached profile (used by the verification-status screen). */
  fetchMe(): Observable<UserProfileDto> {
    return this.http
      .get<UserProfileDto>('/api/auth/me')
      .pipe(tap((profile) => this.updateUser(profile)));
  }

  /** POST /api/auth/resubmit-documents (multipart/form-data) for Rejected accounts. */
  resubmitDocuments(formData: FormData): Observable<UserProfileDto> {
    return this.http
      .post<UserProfileDto>('/api/auth/resubmit-documents', formData)
      .pipe(tap((profile) => this.updateUser(profile)));
  }

  /** Replaces the cached profile, e.g. after an admin decision is picked up by fetchMe(). */
  updateUser(profile: UserProfileDto): void {
    this._currentUser.set(profile);
    this.write(USER_KEY, JSON.stringify(profile));
  }

  clearSession(): void {
    this._accessToken.set(null);
    this._refreshToken.set(null);
    this._currentUser.set(null);
    this.remove(ACCESS_TOKEN_KEY);
    this.remove(REFRESH_TOKEN_KEY);
    this.remove(USER_KEY);
  }

  /**
   * Called once at application start. If a persisted refresh token exists, exchange it for a
   * fresh access token; network failures keep the stored session so a backend outage does not
   * sign the user out, while rejected tokens are cleared by refresh().
   */
  bootstrapSession(): Promise<void> {
    if (!this._refreshToken()) {
      return Promise.resolve();
    }

    return new Promise<void>((resolve) => {
      this.refresh().subscribe({
        next: () => resolve(),
        error: () => resolve()
      });
    });
  }

  /** Role/verification-aware landing route after login (Admin bypasses KYC gating). */
  defaultRouteFor(profile: UserProfileDto | null = this._currentUser()): string {
    if (!profile) {
      return '/login';
    }
    if (profile.role !== 'Admin' && profile.verificationStatus !== 'Approved') {
      return '/verification-status';
    }
    switch (profile.role) {
      case 'FoodDonor':
        return '/donor';
      case 'VerifiedNGO':
        return '/ngo';
      case 'Admin':
        return '/admin';
      default:
        return '/login';
    }
  }

  private applySession(response: AuthResponse): void {
    this._accessToken.set(response.accessToken);
    this._refreshToken.set(response.refreshToken);
    this._currentUser.set(response.user);
    this.write(ACCESS_TOKEN_KEY, response.accessToken);
    this.write(REFRESH_TOKEN_KEY, response.refreshToken);
    this.write(USER_KEY, JSON.stringify(response.user));
  }

  private readStoredUser(): UserProfileDto | null {
    const raw = this.read(USER_KEY);
    if (!raw) {
      return null;
    }
    try {
      return JSON.parse(raw) as UserProfileDto;
    } catch {
      return null;
    }
  }

  private read(key: string): string | null {
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  }

  private write(key: string, value: string): void {
    try {
      localStorage.setItem(key, value);
    } catch {
      /* storage can be unavailable (private mode); state still lives in memory */
    }
  }

  private remove(key: string): void {
    try {
      localStorage.removeItem(key);
    } catch {
      /* ignore */
    }
  }
}
