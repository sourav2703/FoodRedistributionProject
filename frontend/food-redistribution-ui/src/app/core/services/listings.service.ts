import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CreateListingRequest,
  DonorListingDto,
  FoodCategory,
  ListingDetailDto,
  LiveFeedSort,
  LiveListingDto,
  PublicImpactDto,
  PublicListingDto,
  UpdateListingRequest
} from '../models/listing.models';

export interface LiveFeedQuery {
  lat?: number;
  lng?: number;
  category?: FoodCategory;
  sortBy?: LiveFeedSort;
}

export interface PublicListingQuery {
  lat?: number;
  lng?: number;
  category?: FoodCategory;
  search?: string;
  sortBy?: LiveFeedSort;
}

/** Typed HTTP access to the listing endpoints (FoodRedistribution.API ListingsController). */
@Injectable({ providedIn: 'root' })
export class ListingsService {
  private readonly http = inject(HttpClient);

  /** POST /api/listings — creates a surplus batch for the signed-in donor. */
  create(request: CreateListingRequest): Observable<DonorListingDto> {
    return this.http.post<DonorListingDto>('/api/listings', request);
  }

  /** GET /api/listings/mine — donor listings with nested, OTP-free reservations. */
  getMine(): Observable<DonorListingDto[]> {
    return this.http.get<DonorListingDto[]>('/api/listings/mine');
  }

  /** GET /api/listings/{id} — full detail for the dedicated listing page (all roles). */
  getById(id: string): Observable<ListingDetailDto> {
    return this.http.get<ListingDetailDto>(`/api/listings/${id}`);
  }

  /** POST /api/listings/{id}/cancel — donor cancels a completely unclaimed batch. */
  cancel(id: string): Observable<DonorListingDto> {
    return this.http.post<DonorListingDto>(`/api/listings/${id}/cancel`, {});
  }

  /**
   * GET /api/listings/live — NGO feed with Haversine distance, category filter and sort.
   * `lat`/`lng` must be supplied together; when omitted the API falls back to the NGO's
   * saved coordinates.
   */
  getLiveListings(query: LiveFeedQuery = {}): Observable<LiveListingDto[]> {
    let params = new HttpParams();

    if (query.lat !== undefined) {
      params = params.set('lat', query.lat);
    }
    if (query.lng !== undefined) {
      params = params.set('lng', query.lng);
    }
    if (query.category !== undefined) {
      params = params.set('category', query.category);
    }
    if (query.sortBy !== undefined) {
      params = params.set('sortBy', query.sortBy);
    }

    return this.http.get<LiveListingDto[]>('/api/listings/live', { params });
  }

  /** PUT /api/listings/{id} — edit a fully unclaimed batch owned by the donor. */
  update(id: string, request: UpdateListingRequest): Observable<DonorListingDto> {
    return this.http.put<DonorListingDto>(`/api/listings/${id}`, request);
  }

  /** POST /api/listings/{id}/photo — multipart food photo upload/replacement. */
  uploadPhoto(id: string, file: File): Observable<DonorListingDto> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.http.post<DonorListingDto>(`/api/listings/${id}/photo`, formData);
  }

  /** GET /api/listings/public/impact — anonymous CO2/kg impact counters. */
  getPublicImpact(): Observable<PublicImpactDto> {
    return this.http.get<PublicImpactDto>('/api/listings/public/impact');
  }

  /** GET /api/listings/public — anonymous Pan-India feed; never exposes donor contact data. */
  getPublicListings(query: PublicListingQuery = {}): Observable<PublicListingDto[]> {
    let params = new HttpParams();

    if (query.lat !== undefined) {
      params = params.set('lat', query.lat);
    }
    if (query.lng !== undefined) {
      params = params.set('lng', query.lng);
    }
    if (query.category !== undefined) {
      params = params.set('category', query.category);
    }
    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.sortBy !== undefined) {
      params = params.set('sortBy', query.sortBy);
    }

    return this.http.get<PublicListingDto[]>('/api/listings/public', { params });
  }

  /** @deprecated Use getLiveListings(). */
  getLive(query: LiveFeedQuery = {}): Observable<LiveListingDto[]> {
    return this.getLiveListings(query);
  }
}
