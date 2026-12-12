import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CreateListingRequest,
  DonorListingDto,
  FoodCategory,
  ListingFeedItemDto
} from '../models/listing.models';

export interface LiveFeedQuery {
  lat?: number;
  lng?: number;
  category?: FoodCategory;
  sortBy?: 'nearest' | 'expiringSoonest';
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

  /** GET /api/listings/live — NGO feed with optional distance/category filters (Sprint 7). */
  getLive(query: LiveFeedQuery = {}): Observable<ListingFeedItemDto[]> {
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

    return this.http.get<ListingFeedItemDto[]>('/api/listings/live', { params });
  }
}
