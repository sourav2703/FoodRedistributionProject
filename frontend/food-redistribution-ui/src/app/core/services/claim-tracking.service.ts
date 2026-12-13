import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ClaimMessageDto,
  ClaimVolunteerRequest,
  NgoReservationDto
} from '../models/listing.models';

/** REST access to the claim live-tracking endpoints (ClaimsController). */
@Injectable({ providedIn: 'root' })
export class ClaimTrackingService {
  private readonly http = inject(HttpClient);

  /** PUT /api/claims/{id}/volunteer — assign/replace the delivering volunteer. */
  assignVolunteer(
    claimId: string,
    request: ClaimVolunteerRequest
  ): Observable<NgoReservationDto> {
    return this.http.put<NgoReservationDto>(`/api/claims/${claimId}/volunteer`, request);
  }

  /** PUT /api/claims/{id}/on-the-way — start the delivery timeline. */
  markOnTheWay(claimId: string): Observable<NgoReservationDto> {
    return this.http.put<NgoReservationDto>(`/api/claims/${claimId}/on-the-way`, {});
  }

  /** POST /api/claims/{id}/pickup-proof — multipart proof photo upload/replacement. */
  uploadPickupProof(claimId: string, file: File): Observable<NgoReservationDto> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.http.post<NgoReservationDto>(
      `/api/claims/${claimId}/pickup-proof`,
      formData
    );
  }

  /** GET /api/claims/{id}/messages — chronological donor↔NGO chat history. */
  getMessages(claimId: string): Observable<ClaimMessageDto[]> {
    return this.http.get<ClaimMessageDto[]>(`/api/claims/${claimId}/messages`);
  }
}
