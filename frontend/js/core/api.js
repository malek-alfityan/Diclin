// api.js — the ONLY place that talks to the backend. Pages call api.get/post/put/del
// and never use fetch() themselves (same idea as Controller → Service in the backend).
// Used by: every page and core/auth.js.   API: everything under /api/v1.
//
// What it does for every call:
//   1. adds "Authorization: Bearer <access token>"
//   2. on 401: refreshes the tokens ONCE (POST /auth/refresh) and repeats the call;
//      if the refresh fails too → session over → sign-in page with "Your session expired"
//   3. turns the backend error body { title, status, detail, errorCode, errors? }
//      into an ApiError the page can show (field errors go under their fields)
//   4. a network failure becomes an ApiError with status 0 and fires "diclin:offline"
//
// ─ Value reference ─
// session            = { accessToken, refreshToken, user } kept by core/session.js
// refreshInFlight    = the one running refresh request; parallel 401s wait for it
//                      instead of each starting their own (the backend rotates the
//                      refresh token, so a second refresh with the old one would fail)
// ApiError.status    = HTTP status, 0 when the server could not be reached
// ApiError.fields    = { phoneNumber: "Enter a 10-digit phone number.", … } from "errors"
// ApiError.code      = backend errorCode, for the rare page that reacts to one case

import { API_BASE_URL, appUrl } from './config.js';
import { getSession, saveTokens, clearSession } from './session.js';

export class ApiError extends Error {
  constructor({ status, title, detail, code, fields, traceId }) {
    super(detail || title || 'Something went wrong.');
    this.name = 'ApiError';
    this.status = status;
    this.title = title || '';
    this.code = code || '';
    this.fields = fields || {};
    this.traceId = traceId || '';
  }
}

let refreshInFlight = null;

/** Builds "…/patients?pageNumber=1&searchTerm=ali", skipping empty values. */
function buildUrl(path, query) {
  const url = new URL(API_BASE_URL.replace(/\/$/, '') + path);
  if (query) {
    Object.entries(query).forEach(([key, value]) => {
      if (value !== undefined && value !== null && value !== '') {
        url.searchParams.set(key, value);
      }
    });
  }
  return url;
}

/** Backend "errors" come as { PhoneNumber: ["msg"] } → { phoneNumber: "msg" } (camelCase, first message). */
function toFieldErrors(errors) {
  const fields = {};
  if (!errors) return fields;
  Object.entries(errors).forEach(([key, messages]) => {
    const camel = key.charAt(0).toLowerCase() + key.slice(1);
    fields[camel] = Array.isArray(messages) ? messages[0] : String(messages);
  });
  return fields;
}

async function toApiError(response) {
  let body = {};
  try {
    body = await response.json();
  } catch {
    // Non-JSON error (proxy, crash page): keep the status only.
  }
  return new ApiError({
    status: response.status,
    title: body.title,
    detail: body.detail,
    code: body.errorCode,
    fields: toFieldErrors(body.errors),
    traceId: body.traceId,
  });
}

async function refreshTokens() {
  const session = getSession();
  if (!session || !session.refreshToken) return false;
  if (!refreshInFlight) {
    refreshInFlight = fetch(buildUrl('/auth/refresh'), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ refreshToken: session.refreshToken }),
    })
      .then(async (response) => {
        if (!response.ok) return false;
        saveTokens(await response.json());
        return true;
      })
      .catch(() => false)
      .finally(() => {
        refreshInFlight = null;
      });
  }
  return refreshInFlight;
}

function goToSignIn(reason) {
  clearSession();
  const back = encodeURIComponent(location.pathname + location.search);
  location.href = appUrl(`login.html?reason=${reason}&back=${back}`);
}

/**
 * One API call. Returns the parsed JSON (or null for 204 No Content).
 * options.query = query string values, options.body = JSON body,
 * options.anonymous = true for sign-in and public endpoints (no token, no refresh).
 */
async function request(method, path, options = {}) {
  const { query, body, anonymous = false } = options;

  const send = () => {
    const headers = { Accept: 'application/json' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const session = getSession();
    if (!anonymous && session && session.accessToken) {
      headers.Authorization = `Bearer ${session.accessToken}`;
    }
    return fetch(buildUrl(path, query), {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  };

  let response;
  try {
    response = await send();
    if (response.status === 401 && !anonymous) {
      const refreshed = await refreshTokens();
      if (!refreshed) {
        goToSignIn('expired');
        throw new ApiError({ status: 401, detail: 'Your session expired. Sign in again.' });
      }
      response = await send();
    }
  } catch (error) {
    if (error instanceof ApiError) throw error;
    window.dispatchEvent(new CustomEvent('diclin:offline'));
    throw new ApiError({ status: 0, detail: "Can't reach the server. Check the connection and try again." });
  }

  window.dispatchEvent(new CustomEvent('diclin:online'));
  if (!response.ok) throw await toApiError(response);
  if (response.status === 204) return null;
  const text = await response.text();
  return text ? JSON.parse(text) : null;
}

export const api = {
  get: (path, query, options) => request('GET', path, { ...options, query }),
  post: (path, body, options) => request('POST', path, { ...options, body }),
  put: (path, body, options) => request('PUT', path, { ...options, body }),
  del: (path, options) => request('DELETE', path, options),
};
