import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CreateListingRequest,
  DonorListingDto,
  FoodCategory,
  LiveFeedSort,
  LiveListingDto
} from '../models/listing.models';

export interface LiveFeedQuery {
  lat?: number;
  lng?: number;
  category?: FoodCategory;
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

  /** @deprecated Use getLiveListings(). */
  getLive(query: LiveFeedQuery = {}): Observable<LiveListingDto[]> {
    return this.getLiveListings(query);
  }
}
