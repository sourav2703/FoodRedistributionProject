import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AdminAccountDto,
  AdminAccountFilters,
  AdminAnalyticsDto,
  AdminListingDto,
  AdminListingFilters,
  AuditLogQuery,
  PagedAuditLogsDto
} from '../models/admin.models';

/**
 * Typed HTTP access to the admin endpoints (FoodRedistribution.API AdminController).
 * The functional JwtInterceptor attaches the bearer token to every relative /api call, so
 * private KYC documents are fetched as authenticated blobs and never opened as bare URLs.
 */
@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);

  /** GET /api/admin/accounts?verificationStatus=&role= */
  getAccounts(filters: AdminAccountFilters = {}): Observable<AdminAccountDto[]> {
    let params = new HttpParams();

    if (filters.verificationStatus) {
      params = params.set('verificationStatus', filters.verificationStatus);
    }
    if (filters.role) {
      params = params.set('role', filters.role);
    }
    if (filters.isActive !== undefined) {
      params = params.set('isActive', filters.isActive);
    }

    return this.http.get<AdminAccountDto[]>('/api/admin/accounts', { params });
  }

  /** GET /api/admin/listings?status=&category=&search= — newest-first listing directory. */
  getListings(filters: AdminListingFilters = {}): Observable<AdminListingDto[]> {
    let params = new HttpParams();

    if (filters.status) {
      params = params.set('status', filters.status);
    }
    if (filters.category) {
      params = params.set('category', filters.category);
    }
    if (filters.search) {
      params = params.set('search', filters.search);
    }

    return this.http.get<AdminListingDto[]>('/api/admin/listings', { params });
  }

  /**
   * GET /api/admin/accounts/{userId}/documents/{docId} as an authenticated blob.
   * Callers must create and revoke an Object URL locally.
   */
  getDocumentBlob(userId: string, docId: string): Observable<Blob> {
    return this.http.get('/api/admin/accounts/' + userId + '/documents/' + docId, {
      responseType: 'blob'
    });
  }

  /** POST /api/admin/accounts/{userId}/approve */
  approveAccount(userId: string): Observable<AdminAccountDto> {
    return this.http.post<AdminAccountDto>('/api/admin/accounts/' + userId + '/approve', null);
  }

  /** POST /api/admin/accounts/{userId}/reject */
  rejectAccount(userId: string, reason: string): Observable<AdminAccountDto> {
    return this.http.post<AdminAccountDto>('/api/admin/accounts/' + userId + '/reject', {
      reason
    });
  }

  /** POST /api/admin/accounts/{userId}/toggle-active */
  toggleActive(userId: string): Observable<AdminAccountDto> {
    return this.http.post<AdminAccountDto>(
      '/api/admin/accounts/' + userId + '/toggle-active',
      null
    );
  }

  /** GET /api/admin/analytics */
  getAnalytics(): Observable<AdminAnalyticsDto> {
    return this.http.get<AdminAnalyticsDto>('/api/admin/analytics');
  }

  /** GET /api/admin/audit-logs?action=&entityType=&search=&page=&pageSize= */
  getAuditLogs(query: AuditLogQuery): Observable<PagedAuditLogsDto> {
    let params = new HttpParams()
      .set('page', query.page)
      .set('pageSize', query.pageSize);

    if (query.action) {
      params = params.set('action', query.action);
    }
    if (query.entityType) {
      params = params.set('entityType', query.entityType);
    }
    if (query.search) {
      params = params.set('search', query.search);
    }

    return this.http.get<PagedAuditLogsDto>('/api/admin/audit-logs', { params });
  }

  /** GET /api/admin/analytics/export-excel — styled multi-sheet workbook (authenticated blob). */
  getAnalyticsExcel(): Observable<Blob> {
    return this.http.get('/api/admin/analytics/export-excel', { responseType: 'blob' });
  }

  /** GET /api/admin/audit-logs/export-excel — filtered audit workbook (authenticated blob). */
  getAuditLogsExcel(filters: {
    action?: string;
    entityType?: string;
    search?: string;
  } = {}): Observable<Blob> {
    let params = new HttpParams();

    if (filters.action) {
      params = params.set('action', filters.action);
    }
    if (filters.entityType) {
      params = params.set('entityType', filters.entityType);
    }
    if (filters.search) {
      params = params.set('search', filters.search);
    }

    return this.http.get('/api/admin/audit-logs/export-excel', {
      params,
      responseType: 'blob'
    });
  }
}
