/**
 * TypeScript mirrors of the backend Auth DTOs
 * (FoodRedistribution.Application/DTOs/Auth). Enums travel as their C# names because the API
 * registers JsonStringEnumConverter globally, and every DateTime is an ISO 8601 UTC string.
 */

export type UserRole = 'FoodDonor' | 'VerifiedNGO' | 'Admin';

export type VerificationStatus = 'Pending' | 'Approved' | 'Rejected';

export interface VerificationDocumentDto {
  id: string;
  originalFileName: string;
  contentType: string;
  fileSizeBytes: number;
  sha256Hash: string;
  uploadedAtUtc: string;
}

export interface UserProfileDto {
  id: string;
  fullName: string;
  email: string;
  phoneNumber: string;
  address: string | null;
  role: UserRole;
  verificationStatus: VerificationStatus;
  isActive: boolean;
  rejectionReason: string | null;
  hygieneScore: number;
  fssaiLicenseNumber: string | null;
  tradeOrGstNumber: string | null;
  ngoRegistrationNumber: string | null;
  distributingAgencyName: string | null;
  maxServingCapacity: number | null;
  latitude: number | null;
  longitude: number | null;
  createdAtUtc: string;
  reviewedByAdminId: string | null;
  reviewedAtUtc: string | null;
  documents: VerificationDocumentDto[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
  user: UserProfileDto;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface RefreshTokenRequest {
  refreshToken: string;
}

export interface LogoutRequest {
  refreshToken: string;
}

/** PUT /api/auth/profile — editable contact, map pin and NGO agency details. */
export interface UpdateProfileRequest {
  phoneNumber: string;
  address: string | null;
  latitude: number | null;
  longitude: number | null;
  distributingAgencyName?: string | null;
  maxServingCapacity?: number | null;
}

/** POST /api/auth/change-password. The refresh token keeps this device signed in. */
export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
  refreshToken?: string | null;
}

/** Response from request-login-otp / forgot-password. devOtpPreview is Development-only. */
export interface OtpDispatchResponse {
  sent: boolean;
  devOtpPreview: string | null;
  expiresAtUtc: string;
}

export interface VerifyLoginOtpRequest {
  email: string;
  otpCode: string;
}

export interface ResetPasswordRequest {
  email: string;
  otpCode: string;
  newPassword: string;
}

/** Multipart registration payload for POST /api/auth/register. */
export interface RegisterRequest {
  fullName: string;
  email: string;
  password: string;
  phoneNumber: string;
  role: Extract<UserRole, 'FoodDonor' | 'VerifiedNGO'>;
  fssaiLicenseNumber?: string | null;
  tradeOrGstNumber?: string | null;
  ngoRegistrationNumber?: string | null;
  distributingAgencyName?: string | null;
  maxServingCapacity?: number | null;
  latitude?: number | null;
  longitude?: number | null;
}

/** RFC 7807 payload produced by the API's global exception middleware and validation filter. */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  code?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

/** KYC upload constraints, identical to KycFileRules on the backend. */
export const KYC_FILE_RULES = {
  allowedExtensions: ['.pdf', '.jpg', '.jpeg', '.png'],
  allowedMimeTypes: ['application/pdf', 'image/jpeg', 'image/png'],
  maxFileSizeBytes: 5 * 1024 * 1024,
  minDocumentCount: 1,
  maxDocumentCount: 3
} as const;

/** Kolkata city centre used as the default registration/listing map point. */
export const KOLKATA_DEFAULT_COORDINATES = { latitude: 22.5726, longitude: 88.3639 } as const;
