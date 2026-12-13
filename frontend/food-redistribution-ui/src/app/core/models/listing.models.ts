/**
 * TypeScript mirrors of the backend listing and reservation DTOs
 * (FoodRedistribution.Application/DTOs/Listings and .../Reservations) plus the SignalR
 * event payloads. The API registers JsonStringEnumConverter globally, so every enum travels
 * as its C# name; every DateTime is an ISO 8601 UTC string.
 */

export type FoodCategory = 'CookedMeals' | 'Bakery' | 'RawProduce' | 'Packaged';

export type StorageCondition = 'HotPacked' | 'Refrigerated' | 'Ambient';

export type ListingStatus =
  | 'Available'
  | 'PartiallyReserved'
  | 'Reserved'
  | 'Completed'
  | 'Expired';

export type ReservationStatus = 'Reserved' | 'PickedUp' | 'Cancelled' | 'RejectedStale';

/** Payload for POST /api/listings. */
export interface CreateListingRequest {
  title: string;
  description: string;
  foodCategory: FoodCategory;
  totalServings: number;
  storageCondition: StorageCondition;
  hygieneConfirmed: boolean;
  preparedAtUtc: string;
  expiresAtUtc: string;
  pickupAddress: string;
  latitude: number;
  longitude: number;
}

/** Live volunteer/timeline fields shared by donor and NGO claim projections. */
export interface ClaimTrackingFields {
  id: string;
  status: ReservationStatus;
  assignedVolunteerName: string;
  claimedAtUtc: string;
  completedAtUtc: string | null;
  volunteerName: string | null;
  volunteerPhone: string | null;
  volunteerVehicleNo: string | null;
  volunteerAssignedAtUtc: string | null;
  onTheWayAtUtc: string | null;
  pickedUpAtUtc: string | null;
  pickupProofPhotoUrl: string | null;
  lastKnownLat: number | null;
  lastKnownLng: number | null;
  locationUpdatedAtUtc: string | null;
  pickupAddress: string;
  latitude: number;
  longitude: number;
}

/** Donor-visible reservation summary; the pickup OTP is never exposed to donors. */
export interface DonorReservationDto extends ClaimTrackingFields {
  ngoId: string;
  ngoName: string;
  distributingAgencyName: string | null;
  claimedServings: number;
  freshnessVerified: boolean | null;
  qualityRemarks: string | null;
}

/** Donor listing view returned by GET /api/listings/mine and POST /api/listings. */
export interface DonorListingDto {
  id: string;
  title: string;
  description: string;
  foodCategory: FoodCategory;
  totalServings: number;
  remainingServings: number;
  storageCondition: StorageCondition;
  preparedAtUtc: string;
  expiresAtUtc: string;
  pickupAddress: string;
  latitude: number;
  longitude: number;
  status: ListingStatus;
  createdAtUtc: string;
  reservations: DonorReservationDto[];
  hasPhoto: boolean;
  photoUrl: string | null;
}

/** Payload for PUT /api/listings/{id} on a fully unclaimed batch. */
export interface UpdateListingRequest {
  title: string;
  description: string;
  foodCategory: FoodCategory;
  totalServings: number;
  storageCondition: StorageCondition;
  expiresAtUtc: string;
  pickupAddress: string;
  latitude: number;
  longitude: number;
}

/** Sort values accepted by GET /api/listings/live?sortBy=. */
export type LiveFeedSort = 'nearest' | 'expiringSoonest';

/**
 * Live feed item for verified NGOs (GET /api/listings/live). Mirrors
 * ListingFeedItemDto exactly; `distanceKm` is the Haversine distance from the resolved
 * origin (query lat/lng, else the NGO's saved coordinates) and can be null when neither exists.
 */
export interface LiveListingDto {
  id: string;
  title: string;
  description: string;
  foodCategory: FoodCategory;
  totalServings: number;
  remainingServings: number;
  storageCondition: StorageCondition;
  preparedAtUtc: string;
  expiresAtUtc: string;
  pickupAddress: string;
  latitude: number;
  longitude: number;
  status: ListingStatus;
  donorId: string;
  donorName: string;
  donorHygieneScore: number;
  hygieneConfirmed: boolean;
  distanceKm: number | null;
  hasPhoto: boolean;
  photoUrl: string | null;
}

/**
 * Anonymous Pan-India explorer item (GET /api/listings/public). Deliberately excludes donor
 * contact details and reservation OTPs.
 */
export interface PublicListingDto {
  id: string;
  title: string;
  foodCategory: FoodCategory;
  status: ListingStatus;
  totalServings: number;
  remainingServings: number;
  pickupAddress: string;
  latitude: number;
  longitude: number;
  expiresAtUtc: string;
  donorId: string;
  donorName: string;
  donorHygieneScore: number;
  hygieneConfirmed: boolean;
  distanceKm: number | null;
  hasPhoto: boolean;
  photoUrl: string | null;
}

/** Backwards-compatible alias used by earlier sprints. */
export type ListingFeedItemDto = LiveListingDto;

/** GET /api/listings/{id} — full projection for the dedicated /listings/:id page. */
export interface ListingDetailDto {
  id: string;
  title: string;
  description: string;
  foodCategory: FoodCategory;
  totalServings: number;
  remainingServings: number;
  storageCondition: StorageCondition;
  hygieneConfirmed: boolean;
  preparedAtUtc: string;
  expiresAtUtc: string;
  pickupAddress: string;
  latitude: number;
  longitude: number;
  status: ListingStatus;
  createdAtUtc: string;
  donorId: string;
  donorName: string;
  donorPhoneNumber: string | null;
  donorHygieneScore: number;
  reservations: DonorReservationDto[];
  hasPhoto: boolean;
  photoUrl: string | null;
}

/** Anonymous environmental counters for the Public Home page. */
export interface PublicImpactDto {
  totalServingsRescued: number;
  foodSavedKg: number;
  co2PreventedKg: number;
  activeBatchesCount: number;
  verifiedPartnersCount: number;
}

/** Payload for POST /api/listings/{listingId}/claim. */
export interface ClaimListingRequest {
  requestedServings: number;
  assignedVolunteerName: string;
}

/** One live-tracking/chat claim as rendered by the shared tracking panel. */
export type ClaimTrackingView = ClaimTrackingFields;

/** NGO-facing reservation view; the only DTO that carries the pickup OTP. */
export interface NgoReservationDto extends ClaimTrackingFields {
  listingId: string;
  listingTitle: string;
  claimedServings: number;
  pickupOtpCode: string;
  freshnessVerified: boolean | null;
  qualityRemarks: string | null;
  /** Backend name for the pickup countdown deadline (ListingExpiresAtUtc). */
  listingExpiresAtUtc: string;
  donorId: string;
  donorName: string;
  donorPhoneNumber: string;
  distributingAgencyName: string | null;
  /** Listing context enriched for the pickup detail drawer. */
  listingDescription: string;
  listingFoodCategory: FoodCategory;
  listingStorageCondition: StorageCondition;
  listingPreparedAtUtc: string;
  listingTotalServings: number;
  listingRemainingServings: number;
  listingHygieneConfirmed: boolean;
  donorHygieneScore: number;
}

/** Payload for POST /api/reservations/{reservationId}/verify-handover. */
export interface VerifyHandoverRequest {
  otpCode: string;
  freshnessVerified: boolean;
  qualityRemarks: string | null;
}

/* ------------------------------------------------------------- SignalR */

export interface NewListingAvailableEvent {
  listingId: string;
  title: string;
  foodCategory: FoodCategory;
  totalServings: number;
  remainingServings: number;
  storageCondition: StorageCondition;
  expiresAtUtc: string;
  pickupAddress: string;
  latitude: number;
  longitude: number;
}

export interface ListingUpdatedEvent {
  listingId: string;
  remainingServings: number;
  status: ListingStatus;
  expiresAtUtc: string;
}

export interface ListingExpiredEvent {
  listingId: string;
  expiredAtUtc: string;
}

export interface QualityAlertLoggedEvent {
  reservationId: string;
  listingId: string;
  donorId: string;
  ngoId: string;
  hygieneScore: number;
  qualityRemarks: string | null;
  loggedAtUtc: string;
}

export interface ClaimStatusUpdatedEvent {
  claimId: string;
  listingId: string;
  status: ReservationStatus;
  volunteerName: string | null;
  volunteerPhone: string | null;
  volunteerVehicleNo: string | null;
  volunteerAssignedAtUtc: string | null;
  onTheWayAtUtc: string | null;
  pickedUpAtUtc: string | null;
  pickupProofPhotoUrl: string | null;
}

export interface VolunteerLocationUpdatedEvent {
  claimId: string;
  latitude: number;
  longitude: number;
  updatedAtUtc: string;
}

export interface ClaimMessageDto {
  id: string;
  claimId: string;
  senderUserId: string;
  senderName: string;
  senderRole: string;
  message: string;
  sentAtUtc: string;
}

export interface ClaimVolunteerRequest {
  volunteerName: string;
  volunteerPhone: string | null;
  volunteerVehicleNo: string | null;
}

/* ------------------------------------------------------------- options */

export interface EnumOption<T extends string> {
  label: string;
  value: T;
}

export const FOOD_CATEGORY_OPTIONS: ReadonlyArray<EnumOption<FoodCategory>> = [
  { label: 'Cooked meals', value: 'CookedMeals' },
  { label: 'Bakery', value: 'Bakery' },
  { label: 'Raw produce', value: 'RawProduce' },
  { label: 'Packaged', value: 'Packaged' }
];

export const STORAGE_CONDITION_OPTIONS: ReadonlyArray<EnumOption<StorageCondition>> = [
  { label: 'Hot packed', value: 'HotPacked' },
  { label: 'Refrigerated', value: 'Refrigerated' },
  { label: 'Ambient', value: 'Ambient' }
];

export const FOOD_CATEGORY_LABELS: Record<FoodCategory, string> = {
  CookedMeals: 'Cooked meals',
  Bakery: 'Bakery',
  RawProduce: 'Raw produce',
  Packaged: 'Packaged'
};

export const LISTING_STATUS_LABELS: Record<ListingStatus, string> = {
  Available: 'Available',
  PartiallyReserved: 'Partially reserved',
  Reserved: 'Fully reserved',
  Completed: 'Completed',
  Expired: 'Expired'
};
