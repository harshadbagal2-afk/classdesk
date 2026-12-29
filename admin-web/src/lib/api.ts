import type { ApiError, ApiResponse, AuthTokenResponse } from '../types/api';
import { tr } from './i18n';
import { translateServerMessage } from './serverMessages';

const REFRESH_KEY = 'classdesk_refresh_token';
const ACCESS_KEY = 'cd_access_token';
const ACCESS_EXP_KEY = 'cd_access_exp';
const USER_KEY = 'classdesk_user_hint';
const TENANT_ID_KEY = 'cd_impersonated_tenant_id';

/**
 * Resolves the REST API base URL.
 * - Local Vite dev: falls back to `/api/v1` (proxied by vite.config.ts to localhost:5000).
 * - Vercel / production: reads `VITE_API_BASE_URL` (accepts either `https://api.example.com` or `https://api.example.com/api/v1`).
 */
export const API_BASE_URL: string = (() => {
  const raw = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.trim();
  if (!raw) return '/api/v1';
  const clean = raw.replace(/\/+$/, '');
  return clean.endsWith('/api/v1') ? clean : `${clean}/api/v1`;
})();

export function apiUrl(path: string): string {
  return `${API_BASE_URL}${path.startsWith('/') ? path : `/${path}`}`;
}

function readStoredAccessToken(): string | null {
  try {
    const token = sessionStorage.getItem(ACCESS_KEY);
    const expRaw = sessionStorage.getItem(ACCESS_EXP_KEY);
    if (!token) return null;
    if (expRaw) {
      const expMs = Date.parse(expRaw);
      // Treat tokens expiring within 20s as stale so we refresh cleanly before calling protected endpoints.
      if (!Number.isNaN(expMs) && expMs <= Date.now() + 20_000) {
        sessionStorage.removeItem(ACCESS_KEY);
        sessionStorage.removeItem(ACCESS_EXP_KEY);
        return null;
      }
    }
    return token;
  } catch {
    return null;
  }
}

let accessToken: string | null = typeof window !== 'undefined' ? readStoredAccessToken() : null;
let lastRefreshedUser: AuthTokenResponse['user'] | null = null;
let refreshPromise: Promise<string | null> | null = null;
let onUnauthorized: (() => void) | null = null;
let onModuleDisabled: (() => void) | null = null;

export function getImpersonatedTenantId(): string | null {
  return sessionStorage.getItem(TENANT_ID_KEY);
}

export function setImpersonatedTenantId(tenantId: string | null) {
  if (tenantId) sessionStorage.setItem(TENANT_ID_KEY, tenantId);
  else sessionStorage.removeItem(TENANT_ID_KEY);
}

/** Messages that say a request failed without saying why (older servers, bare status codes). */
const NO_REASON = /^(Please fix the highlighted validation errors\.?|Request failed \(\d+\)\.?( Please try again\.?)?)$/i;

/** What went wrong, in plain words, when the server didn't say (no connection, an empty 403, a proxy error…). */
function statusReason(status: number): string {
  if (status === 0) return tr('Could not connect to the server. Check your internet connection and try again.');
  if (status === 400 || status === 422) return tr('Some details are missing or not valid. Please check and try again.');
  if (status === 401) return tr('Your session has expired. Please sign in again.');
  if (status === 403) return tr('You do not have permission to do this.');
  if (status === 404) return tr('This item could not be found. It may have been removed. Refresh the page and try again.');
  if (status === 409) return tr('This clashes with something already saved. Refresh the page and try again.');
  if (status === 413) return tr('This file is too large to upload.');
  if (status === 429) return tr('Too many attempts. Please wait a minute and try again.');
  if (status >= 502 && status <= 504) return tr('The server is not responding right now. Please try again in a minute.');
  return tr('Something went wrong on the server. Please try again.');
}

/** "EndTime" → "endTime", "Records[0].Status" → "records[0].status" (to match form state names). */
function fieldKey(field?: string | null): string | null {
  if (!field) return null;
  return field.split('.').map((part) => part.charAt(0).toLowerCase() + part.slice(1)).join('.');
}

/**
 * A request the server refused, or that couldn't reach it.
 * `message` (and `reasons`) always say exactly what is wrong, in the user's language, so pages can show
 * them as they are: "End time must be after start time." rather than "Please fix the errors".
 */
export class ApiClientError extends Error {
  status: number;
  errors: ApiError[];
  /** Every reason, one per entry (several when more than one field is wrong). Never empty. */
  reasons: string[];
  /** Validation messages by field ("endTime"), for showing next to the matching input. */
  fieldErrors: Record<string, string>;

  constructor(message: string, status: number, errors: ApiError[] = []) {
    const list = Array.isArray(errors) ? errors.filter((e) => e && typeof e.message === 'string' && e.message.trim()) : [];
    const validation = list.filter((e) => e.code === 'VALIDATION_ERROR');
    // Each validation message on its own, so each can be translated; otherwise the server's message.
    let reasons = [...new Set(validation.map((e) => translateServerMessage(e.message)))];
    if (reasons.length === 0) {
      const text = (message ?? '').trim();
      // A crash report from a development server ("Unexpected error: …") is for developers, not users.
      const technical = status >= 500 && /^Unexpected error/i.test(text);
      reasons = [text && !technical && !NO_REASON.test(text) ? translateServerMessage(text) : statusReason(status)];
    }
    super(reasons.join('\n'));
    this.status = status;
    this.errors = list;
    this.reasons = reasons;
    this.fieldErrors = {};
    for (const e of validation) {
      const key = fieldKey(e.field);
      if (key && !(key in this.fieldErrors)) this.fieldErrors[key] = translateServerMessage(e.message);
    }
  }
}

/** Reads an error body if there is one (JSON from our server; anything else is ignored). */
function parseBody<T>(text: string): ApiResponse<T> | null {
  try {
    return text ? (JSON.parse(text) as ApiResponse<T>) : null;
  } catch {
    return null;
  }
}

/** The ApiClientError for a failed response. */
function errorFrom(status: number, json: ApiResponse<unknown> | null): ApiClientError {
  return new ApiClientError(json?.message ?? '', status, Array.isArray(json?.errors) ? json.errors : []);
}

export function setAuthTokens(access: string | null, refresh?: string | null, accessExpiresAtUtc?: string | null) {
  accessToken = access;
  try {
    if (access) {
      sessionStorage.setItem(ACCESS_KEY, access);
      if (accessExpiresAtUtc) sessionStorage.setItem(ACCESS_EXP_KEY, accessExpiresAtUtc);
    } else {
      sessionStorage.removeItem(ACCESS_KEY);
      sessionStorage.removeItem(ACCESS_EXP_KEY);
    }
  } catch {
    // Private browsing or disabled storage: keep in memory only.
  }
  if (refresh !== undefined) {
    if (refresh) localStorage.setItem(REFRESH_KEY, refresh);
    else localStorage.removeItem(REFRESH_KEY);
  }
}

export function hasActiveAccessToken(): boolean {
  return Boolean(accessToken);
}

export function consumeRefreshedUser(): AuthTokenResponse['user'] | null {
  const u = lastRefreshedUser;
  lastRefreshedUser = null;
  return u;
}

export function getStoredRefreshToken(): string | null {
  return localStorage.getItem(REFRESH_KEY);
}

export function setUnauthorizedHandler(fn: () => void) {
  onUnauthorized = fn;
}

/** Called when the server refuses a request because the feature is switched off for the institute. */
export function setModuleDisabledHandler(fn: (() => void) | null) {
  onModuleDisabled = fn;
}

export function saveUserHint(user: unknown | null) {
  if (user) localStorage.setItem(USER_KEY, JSON.stringify(user));
  else localStorage.removeItem(USER_KEY);
}

export function readUserHint<T>(): T | null {
  try {
    const raw = localStorage.getItem(USER_KEY);
    return raw ? (JSON.parse(raw) as T) : null;
  } catch {
    return null;
  }
}

async function tryRefreshToken(): Promise<string | null> {
  const refresh = getStoredRefreshToken();
  if (!refresh) return null;

  if (!refreshPromise) {
    refreshPromise = (async () => {
      try {
        const res = await fetch(apiUrl('/auth/refresh'), {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ refreshToken: refresh, deviceInfo: 'admin-web' }),
        });
        if (!res.ok) {
          setAuthTokens(null, null);
          saveUserHint(null);
          return null;
        }
        const json = (await res.json()) as ApiResponse<AuthTokenResponse>;
        if (!json.success || !json.data) return null;
        setAuthTokens(json.data.accessToken, json.data.refreshToken, json.data.accessTokenExpiresAtUtc);
        saveUserHint(json.data.user);
        lastRefreshedUser = json.data.user;
        return json.data.accessToken;
      } catch {
        return null;
      } finally {
        refreshPromise = null;
      }
    })();
  }

  return refreshPromise;
}

export async function ensureAccessToken(): Promise<string | null> {
  if (accessToken) return accessToken;
  return tryRefreshToken();
}

export async function apiRequest<T>(
  path: string,
  options: RequestInit & { retry?: boolean } = {},
): Promise<T> {
  const { retry = true, headers, body, ...rest } = options;
  const isFormData = body instanceof FormData;
  const reqHeaders = new Headers(headers);
  if (!isFormData && !reqHeaders.has('Content-Type') && body) {
    reqHeaders.set('Content-Type', 'application/json');
  }
  if (accessToken) {
    reqHeaders.set('Authorization', `Bearer ${accessToken}`);
  }
  const impersonatedTenantId = getImpersonatedTenantId();
  // The profile is asked for from inside the institute too: it then carries that institute's switched-on features.
  if (impersonatedTenantId && !path.startsWith('/super-admin') && (!path.startsWith('/auth/') || path === '/auth/me')) {
    reqHeaders.set('X-Tenant-Id', impersonatedTenantId);
  }

  let res: Response;
  try {
    res = await fetch(apiUrl(path), {
      ...rest,
      headers: reqHeaders,
      body,
    });
  } catch (err) {
    // Cancelled on purpose: let the caller see that. Anything else means the server couldn't be reached.
    if (err instanceof DOMException && err.name === 'AbortError') throw err;
    throw new ApiClientError('', 0);
  }

  if (res.status === 401 && retry && !path.startsWith('/auth/login') && !path.startsWith('/auth/refresh')) {
    const newToken = await tryRefreshToken();
    if (newToken) {
      return apiRequest<T>(path, { ...options, retry: false });
    }
    onUnauthorized?.();
  }

  const json = parseBody<T>(await res.text());

  if (!res.ok || (json && !json.success)) {
    const error = errorFrom(res.status, json);
    // The platform owner switched a feature off while this page was open: catch up, so its menus go too.
    if (error.errors.some((e) => e.code === 'MODULE_DISABLED')) onModuleDisabled?.();
    throw error;
  }

  return (json?.data as T) ?? (undefined as T);
}

/**
 * multipart POST with upload progress and cancel (fetch can't report upload progress).
 * Used for big files such as recorded lecture videos. Rejects with an `AbortError` DOMException
 * when cancelled through `signal`.
 */
export async function uploadWithProgress<T>(
  path: string,
  body: FormData,
  opts: { onProgress?: (sentBytes: number, totalBytes: number) => void; signal?: AbortSignal } = {},
): Promise<T> {
  // Make sure the sign-in token is fresh before a long upload starts.
  let token = await ensureAccessToken();

  const send = (bearer: string | null) =>
    new Promise<{ status: number; text: string }>((resolve, reject) => {
      const xhr = new XMLHttpRequest();
      xhr.open('POST', apiUrl(path));
      if (bearer) xhr.setRequestHeader('Authorization', `Bearer ${bearer}`);
      const tenant = getImpersonatedTenantId();
      if (tenant && !path.startsWith('/super-admin') && !path.startsWith('/auth/')) xhr.setRequestHeader('X-Tenant-Id', tenant);
      xhr.upload.onprogress = (e) => {
        if (e.lengthComputable) opts.onProgress?.(e.loaded, e.total);
      };
      xhr.onload = () => resolve({ status: xhr.status, text: xhr.responseText });
      xhr.onerror = () => reject(new ApiClientError(tr('Upload failed. Check your internet connection and try again.'), 0));
      xhr.onabort = () => reject(new DOMException('Upload cancelled', 'AbortError'));
      if (opts.signal) {
        if (opts.signal.aborted) {
          reject(new DOMException('Upload cancelled', 'AbortError'));
          return;
        }
        opts.signal.addEventListener('abort', () => xhr.abort(), { once: true });
      }
      xhr.send(body);
    });

  let res = await send(token);
  if (res.status === 401) {
    token = await tryRefreshToken();
    if (!token) {
      onUnauthorized?.();
      throw new ApiClientError('', 401);
    }
    res = await send(token);
  }

  const json = parseBody<T>(res.text);
  if (res.status === 413) {
    throw new ApiClientError('', 413);
  }
  if (res.status < 200 || res.status >= 300 || (json && !json.success)) {
    throw errorFrom(res.status, json);
  }
  return (json?.data as T) ?? (undefined as T);
}

export async function downloadFile(path: string, fallbackFileName: string) {
  const token = await ensureAccessToken();
  const headers: Record<string, string> = {};
  if (token) headers.Authorization = `Bearer ${token}`;
  const impersonatedTenantId = getImpersonatedTenantId();
  if (impersonatedTenantId && !path.startsWith('/super-admin')) {
    headers['X-Tenant-Id'] = impersonatedTenantId;
  }
  let res: Response;
  try {
    res = await fetch(apiUrl(path), {
      headers: Object.keys(headers).length ? headers : undefined,
    });
  } catch {
    throw new ApiClientError('', 0);
  }
  if (!res.ok) {
    // The server explains why (e.g. "No marks have been entered yet") — show that, not a status code.
    throw errorFrom(res.status, parseBody(await res.text().catch(() => '')));
  }
  const blob = await res.blob();
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fallbackFileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}
