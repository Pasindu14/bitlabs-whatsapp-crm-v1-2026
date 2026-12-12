import NextAuth, { CredentialsSignin } from "next-auth";
import authConfig from "./auth.config";
import Credentials from "next-auth/providers/credentials";
import axios from "axios";
import { env } from "@/lib/env";
import https from "https";

// Create axios instance that ignores SSL errors for local development
const apiClient = axios.create({
  httpsAgent: new https.Agent({
    rejectUnauthorized: false,
  }),
});

// How many seconds before expiry to proactively refresh the access token
const REFRESH_BUFFER_SECONDS = 60;

// Sign-in failures that are NOT a wrong password. The `code` reaches the login form via signIn()'s result,
// so it can tell the user to wait or retry instead of blaming their password.
class RateLimitedSignin extends CredentialsSignin {
  code = "rate_limited";
}
class ServiceUnavailableSignin extends CredentialsSignin {
  code = "unavailable";
}

// The API rate-limits sign-ins per client IP, but it's THIS server that calls it, so without help every
// user would share our IP and one bucket. Pass the browser's IP on (Caddy sets X-Forwarded-For in front of
// us and drops any value the browser sent). The API trusts it only on the internal Docker network; through
// the public Caddy it's replaced, so it can't be spoofed from outside.
function clientIpHeader(request: Request | undefined): Record<string, string> {
  const ip = request?.headers.get("x-forwarded-for")?.split(",")[0]?.trim();
  return ip ? { "X-Forwarded-For": ip } : {};
}

type RefreshedTokens = {
  accessToken: string;
  accessTokenExpiry: number;
  refreshToken: string;
  refreshTokenExpiry: number;
};

// The API rotates refresh tokens: each one works once. Several server renders can hit an expired access
// token at the same moment, and a render that can't write cookies loses the rotated token, so the old one
// gets sent again. Share one in-flight refresh per token, and remember its result briefly, so those
// callers reuse it instead of replaying a spent token (401) and ending the session.
const REFRESH_RESULT_TTL_MS = 2 * 60 * 1000;
const refreshInFlight = new Map<string, Promise<RefreshedTokens>>();

function refreshTokens(refreshToken: string): Promise<RefreshedTokens> {
  const existing = refreshInFlight.get(refreshToken);
  if (existing) return existing;

  const promise = (async () => {
    // POST /api/v1/auth/refresh → new access token + rotated refresh token
    const response = await apiClient.post(
      `${env.API_URL}/api/v1/auth/refresh`,
      { refreshToken },
      { headers: { "Content-Type": "application/json" } },
    );

    if (!response.data?.success || !response.data?.data) {
      throw new Error("Unexpected response shape from /auth/refresh");
    }

    const data = response.data.data;
    return {
      accessToken: data.accessToken,
      accessTokenExpiry: data.expiresAt
        ? new Date(data.expiresAt).getTime()
        : Date.now() + 8 * 60 * 60 * 1000,
      refreshToken: data.refreshToken,
      refreshTokenExpiry: data.refreshTokenExpiresAt
        ? new Date(data.refreshTokenExpiresAt).getTime()
        : Date.now() + 30 * 24 * 60 * 60 * 1000,
    };
  })();

  refreshInFlight.set(refreshToken, promise);
  promise.then(
    () => setTimeout(() => refreshInFlight.delete(refreshToken), REFRESH_RESULT_TTL_MS),
    () => refreshInFlight.delete(refreshToken),
  );
  return promise;
}

declare module "next-auth" {
  interface User {
    id: string;
    role: string;
    name: string | null;
    email?: string | null;
    companyId?: string | null; // null for SuperAdmin; set for tenant users
    permissions?: string[]; // capability grants (Agents only); empty for SuperAdmin/CompanyAdmin
    accessToken?: string; // JWT token from wa_api
    accessTokenExpiry?: number; // Unix timestamp (ms)
    refreshToken?: string; // opaque refresh token from wa_api
    refreshTokenExpiry?: number; // Unix timestamp (ms)
  }
  interface Session {
    user: {
      id: string;
      name: string | null;
      email?: string | null;
      role: string;
      companyId?: string | null;
      permissions?: string[];
      accessToken?: string; // JWT token from wa_api
    };
    accessToken?: string; // JWT token from wa_api
    accessTokenExpiry?: number; // Unix timestamp (ms)
    error?: "RefreshAccessTokenError";
  }
  interface JWT {
    accessToken?: string; // JWT token from wa_api
    refreshToken?: string; // opaque refresh token from wa_api
  }
}

export const { handlers, signIn, signOut, auth } = NextAuth({
  ...authConfig,
  session: {
    strategy: "jwt",
    maxAge: 30 * 24 * 60 * 60, // 30 days — matches refresh token lifetime
  },
  providers: [
    Credentials({
      name: "credentials",
      credentials: {
        email: { label: "Email", type: "email" },
        password: { label: "Password", type: "password" },
      },
      async authorize(credentials, request) {
        try {
          if (!credentials?.email || !credentials?.password) return null;

          const email = (credentials.email as string).trim();
          const password = credentials.password as string;
          if (email.length < 1 || password.length < 1) return null;

          // POST /api/v1/auth/login → { success, data: { accessToken, expiresAt, refreshToken, refreshTokenExpiresAt, user } }
          const response = await apiClient.post(
            `${env.API_URL}/api/v1/auth/login`,
            { email, password },
            { headers: { "Content-Type": "application/json", ...clientIpHeader(request) } },
          );

          if (!response.data?.success || !response.data?.data) {
            console.error("Login failed: unexpected response shape");
            return null;
          }

          const data = response.data.data;
          const user = data.user;

          if (process.env.NODE_ENV === "development") {
            console.log("Login successful for user:", user.id, user.role);
          }

          return {
            id: String(user.id),
            email: user.email,
            name: user.fullName,
            role: user.role,
            companyId: user.companyId ?? null,
            permissions: user.permissions ?? [],
            accessToken: data.accessToken,
            accessTokenExpiry: data.expiresAt
              ? new Date(data.expiresAt).getTime()
              : Date.now() + 8 * 60 * 60 * 1000,
            refreshToken: data.refreshToken,
            refreshTokenExpiry: data.refreshTokenExpiresAt
              ? new Date(data.refreshTokenExpiresAt).getTime()
              : Date.now() + 30 * 24 * 60 * 60 * 1000,
          };
        } catch (error) {
          console.error("Auth error:", error);
          if (axios.isAxiosError(error)) {
            if (error.response?.data) {
              console.error("API Error Response:", JSON.stringify(error.response.data, null, 2));
            }
            const status = error.response?.status;
            // 401 = wrong email/password. Anything else is not the user's fault — say so.
            if (status === 429) throw new RateLimitedSignin();
            if (status === undefined || status >= 500) throw new ServiceUnavailableSignin();
          }
          return null;
        }
      },
    }),
  ],
  callbacks: {
    ...authConfig.callbacks,
    async jwt({ token, user }) {
      // On sign in: copy everything from the user object into the JWT.
      if (user) {
        token.id = user.id;
        token.role = user.role;
        token.name = user.name;
        token.email = user.email;
        token.companyId = user.companyId;
        token.permissions = user.permissions;
        token.accessToken = user.accessToken;
        token.accessTokenExpiry = user.accessTokenExpiry;
        token.refreshToken = user.refreshToken;
        token.refreshTokenExpiry = user.refreshTokenExpiry;
        token.error = undefined;
        return token;
      }

      // A refresh already failed for good. Don't retry on every request — that flooded the API with
      // spent tokens. SessionGuard signs the user out.
      if (token.error === "RefreshAccessTokenError") return token;

      // Access token still valid — nothing to do.
      const expiresAt = token.accessTokenExpiry as number | undefined;
      const isExpired = !expiresAt || Date.now() >= expiresAt - REFRESH_BUFFER_SECONDS * 1000;
      if (!isExpired) return token;

      // Access token is expired (or close to it) — try to refresh.
      const storedRefreshToken = token.refreshToken as string | undefined;
      if (!storedRefreshToken) {
        token.error = "RefreshAccessTokenError";
        return token;
      }

      try {
        const refreshed = await refreshTokens(storedRefreshToken);
        token.accessToken = refreshed.accessToken;
        token.accessTokenExpiry = refreshed.accessTokenExpiry;
        token.refreshToken = refreshed.refreshToken;
        token.refreshTokenExpiry = refreshed.refreshTokenExpiry;
        token.error = undefined;

        if (process.env.NODE_ENV === "development") {
          console.log("Access token refreshed successfully");
        }
      } catch (error) {
        const status = axios.isAxiosError(error) ? error.response?.status : undefined;
        console.error("Token refresh failed:", status ?? error);
        // Only a rejected token (401) is final → re-login via SessionGuard. A network blip, 429 or 5xx
        // keeps the session; the next request tries again.
        if (status === 401) token.error = "RefreshAccessTokenError";
      }

      return token;
    },
    async session({ session, token }) {
      if (token) {
        session.user.id = token.id as string;
        session.user.role = token.role as string;
        session.user.name = token.name as string;
        session.user.email = token.email as string;
        session.user.companyId = (token.companyId as string | null) ?? null;
        session.user.permissions = (token.permissions as string[] | undefined) ?? [];
        session.user.accessToken = token.accessToken as string;
        session.accessToken = token.accessToken as string;
        session.accessTokenExpiry = token.accessTokenExpiry as number | undefined;
        session.error = token.error as "RefreshAccessTokenError" | undefined;
      }
      return session;
    },
  },
});
