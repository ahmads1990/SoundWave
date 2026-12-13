export type UserRole = 'Listener' | 'Artist' | 'Admin';

export interface User {
  id: string;
  email: string;
  userName: string;
  role: UserRole;
  isEmailVerified: boolean;
  profilePicUrl?: string;
  coverImageUrl?: string;
}

export interface UserTokensDto {
  jwtToken: string;
  refreshToken: string;
  userId?: string;
}

export interface AuthResponse {
  jwtToken?: string;
  accessToken?: string;
  refreshToken: string;
  expiresIn?: number;
  user?: User;
}

export interface LoginRequest {
  email: string;
  passwordHash?: string;
  password?: string;
}

export interface RegisterRequest {
  email: string;
  password: string;
  firstName: string;
  lastName: string;
  displayName: string;
  dateOfBirth?: string;
  gender: number;
  countryId: number;
}

export interface ForgotPasswordRequest {
  email: string;
}

export interface ResetPasswordRequest {
  email: string;
  token: string;
  newPassword: string;
}

export interface RefreshTokenRequest {
  userId: string;
  refreshToken: string;
}
