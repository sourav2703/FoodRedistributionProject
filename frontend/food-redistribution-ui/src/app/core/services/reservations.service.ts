import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ClaimListingRequest,
  NgoReservationDto,
  VerifyHandoverRequest
} from '../models/listing.models';
import { DonorReservationDto } from '../models/listing.models';

/** Typed HTTP access to the reservation endpoints (ReservationsController). */
@Injectable({ providedIn: 'root' })
export class ReservationsService {
  private readonly http = inject(HttpClient);

  /** POST /api/reservations/{id}/verify-handover — donor verifies OTP + freshness. */
  verifyHandover(
    reservationId: string,
    request: VerifyHandoverRequest
  ): Observable<DonorReservationDto> {
    return this.http.post<DonorReservationDto>(
      `/api/reservations/${reservationId}/verify-handover`,
      request
    );
  }

  /** POST /api/listings/{listingId}/claim — atomically claims capacity-split servings. */
  claimListing(
    listingId: string,
    request: ClaimListingRequest
  ): Observable<NgoReservationDto> {
    return this.http.post<NgoReservationDto>(`/api/listings/${listingId}/claim`, request);
  }

  /** POST /api/reservations/{id}/cancel — releases an active NGO claim and restores servings. */
  cancelReservation(reservationId: string): Observable<NgoReservationDto> {
    return this.http.post<NgoReservationDto>(`/api/reservations/${reservationId}/cancel`, {});
  }

  /** GET /api/reservations/mine — the signed-in NGO's claims, including pickup OTPs. */
  getMyReservations(): Observable<NgoReservationDto[]> {
    return this.http.get<NgoReservationDto[]>('/api/reservations/mine');
  }

  /** GET /api/reservations/{id} — single pickup for the dedicated /pickups/:id page. */
  getById(reservationId: string): Observable<NgoReservationDto> {
    return this.http.get<NgoReservationDto>(`/api/reservations/${reservationId}`);
  }
}
