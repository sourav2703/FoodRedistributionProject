/**
 * TypeScript mirrors of the backend admin DTOs
 * (FoodRedistribution.Application/DTOs/Admin). The API registers JsonStringEnumConverter
 * globally, so enums travel as their C# names; every DateTime is an ISO 8601 UTC string.
 */

import {
  UserProfileDto,
  UserRole,
  VerificationDocumentDto,
  VerificationStatus
} from './auth.models';
import {
  FoodCategory,
  ListingStatus,
  ReservationStatus,
  StorageCondition
} from './listing.models';

/** GET /api/admin/accounts returns the same projection as the auth profile. */
export interface AdminAccountDto extends UserProfileDto {}

/** KYC document metadata embedded in AdminAccountDto.documents. */
export interface KycDocumentMetaDto extends VerificationDocumentDto {}

/** POST /api/admin/accounts/{userId}/reject body. */
export interface RejectAccountRequest {
  reason: string;
}

/** Per-category servings split used by the grouped bar chart. */
export interface CategoryBreakdownDto {
  category: FoodCategory;
  servingsPosted: number;
  servingsRescued: number;
  servingsExpired: number;
}

/** Listing count per lifecycle status used by the doughnut chart. */
export interface StatusBreakdownDto {
  status: ListingStatus;
  count: number;
}

/** GET /api/admin/analytics — exact mirror of AdminAnalyticsDto. */
export interface AdminAnalyticsDto {
  totalListings: number;
  activeListings: number;
  totalServingsPosted: number;
  totalServingsRescued: number;
  totalServingsExpired: number;
  wasteMitigationRatePercent: number;
  staleQualityFlagsCount: number;
  approvedDonors: number;
  approvedNgos: number;
  pendingKycCount: number;
  deactivatedAccountsCount: number;
  byCategory: CategoryBreakdownDto[];
  byListingStatus: StatusBreakdownDto[];
  foodSavedKg: number;
  co2PreventedKg: number;
}

/** GET /api/admin/audit-logs item — exact mirror of AuditLogDto. */
export interface AuditLogItemDto {
  id: number;
  actorUserId: string | null;
  actorRole: string | null;
  actorName: string | null;
  actorEmail: string | null;
  action: string;
  entityType: string;
  entityId: string;
  detailsJson: string | null;
  summary: string | null;
  ipAddress: string | null;
  createdAtUtc: string;
}

/** Paged envelope returned by GET /api/admin/audit-logs. */
export interface PagedAuditLogsDto {
  items: AuditLogItemDto[];
  totalCount: number;
  page: number;
  pageSize: number;
}

/** Query accepted by GET /api/admin/accounts. */
export interface AdminAccountFilters {
  verificationStatus?: VerificationStatus;
  role?: UserRole;
  isActive?: boolean;
}

/** Reservation line embedded in an admin listing. */
export interface AdminListingReservationDto {
  id: string;
  ngoName: string;
  claimedServings: number;
  status: ReservationStatus;
  assignedVolunteerName: string;
  claimedAtUtc: string;
}

/** GET /api/admin/listings item — exact mirror of AdminListingDto. */
export interface AdminListingDto {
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
  donorHygieneScore: number;
  reservationCount: number;
  reservations: AdminListingReservationDto[];
}

/** Query accepted by GET /api/admin/listings. */
export interface AdminListingFilters {
  status?: ListingStatus;
  category?: FoodCategory;
  search?: string;
}

/** Query accepted by GET /api/admin/audit-logs. */
export interface AuditLogQuery {
  action?: string;
  entityType?: string;
  search?: string;
  page: number;
  pageSize: number;
}
