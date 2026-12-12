import { FoodCategory, ReservationStatus, StorageCondition } from './listing.models';

export type BatchDetailStatusKind = 'listing' | 'reservation';

/** One claim line inside the split-reservation breakdown. */
export interface BatchDetailReservation {
  id: string;
  label: string;
  servings: number;
  status: ReservationStatus;
  note?: string | null;
}

/**
 * Normalised shape rendered by the shared detail drawer. Every role (NGO live feed,
 * NGO pickups, donor batches, admin listings) maps its own DTO into this view.
 */
export interface BatchDetail {
  id: string;
  title: string;
  description: string;
  foodCategory: FoodCategory;
  storageCondition: StorageCondition;
  status: string;
  statusKind: BatchDetailStatusKind;
  expiresAtUtc: string;
  preparedAtUtc: string;
  donorName: string;
  donorHygieneScore: number | null;
  hygieneConfirmed: boolean;
  totalServings: number;
  remainingServings: number;
  pickupAddress: string;
  latitude: number;
  longitude: number;
  distanceKm?: number | null;
  reservations?: BatchDetailReservation[];
  otpCode?: string | null;
  volunteerName?: string | null;
  claimedServings?: number | null;
  reservationCount?: number | null;
}
