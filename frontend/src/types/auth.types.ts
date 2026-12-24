// הערכים תואמים בכוונה ל-enum UserRole בבקאנד (byte, מתחיל מ-1)
export const UserRole = {
  User: 1,
  Admin: 2,
  SiteAdmin: 3,
} as const;

export type UserRole = (typeof UserRole)[keyof typeof UserRole];

// תואם ל-ICurrentUserProvider.IsAdminOrAbove בבקאנד - SiteAdmin שומר על כל
// ההרשאות שיש ל-Admin (ולא רק על אלה החוצות-לקוחות), כדי שהעלאת תפקיד
// לא "תוריד" בטעות גישה שכבר הייתה קיימת
export const isAdminOrAbove = (role: UserRole): boolean =>
  role === UserRole.Admin || role === UserRole.SiteAdmin;

export interface AuthUser {
  id: number;
  fullName: string;
  email: string;
  role: UserRole;
  restrictedToAiBooklet: boolean;
  // חסר אצל מי שהתחבר לפני שהשרת התחיל לשלוח אותו
  tenantId?: string;
}

export interface AuthResponse {
  token: string;
  expiresAt: string;
  user: AuthUser;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface AcceptInvitationRequest {
  token: string;
  fullName: string;
  password: string;
}

export interface Invitation {
  id: number;
  email: string;
  createdAt: string;
  expiresAt: string;
}

// GET /api/Users - חוצה-לקוחות, זמין רק ל-SiteAdmin (ה-API מחזיר 403 לכל מי שאינו)
export interface UserSummary {
  id: number;
  fullName: string;
  email: string;
  role: UserRole;
  tenantId: string;
}
