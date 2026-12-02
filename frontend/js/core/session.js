// session.js — keeps the signed-in user's tokens in the browser.
// Used by: core/api.js (tokens on every call), core/auth.js (sign in / out).
//
// Where tokens live:
//   - sessionStorage by default: gone when the tab or browser closes.
//   - localStorage when "Remember this device" was ticked at sign-in.
//   The backend uses no cookies; the refresh token lives 1 hour and rotates on
//   every refresh, so a stolen old one stops working quickly.
//
// ─ Value reference ─
// STORAGE_KEY = name of the saved entry ("diclin.session")
// session     = { accessToken, accessTokenExpiresAt, refreshToken, refreshTokenExpiresAt,
//                 user: { userId, fullName, role, dentistId, isHeadDentist, secretaryId, patientId },
//                 remember }
// cached      = the session read once per page load, so we don't parse JSON on every call

const STORAGE_KEY = 'diclin.session';
let cached;

function store(remember) {
  return remember ? window.localStorage : window.sessionStorage;
}

function read() {
  try {
    const raw = window.sessionStorage.getItem(STORAGE_KEY) || window.localStorage.getItem(STORAGE_KEY);
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null; // private mode or blocked storage: behave as signed out
  }
}

function write(session) {
  try {
    window.sessionStorage.removeItem(STORAGE_KEY);
    window.localStorage.removeItem(STORAGE_KEY);
    if (session) store(session.remember).setItem(STORAGE_KEY, JSON.stringify(session));
  } catch {
    // Storage blocked: the session still works until the page is closed.
  }
  cached = session;
}

export function getSession() {
  if (cached === undefined) cached = read();
  return cached;
}

/** Saves the answer of POST /auth/login or /auth/refresh (keeps the "remember" choice). */
export function saveTokens(authResponse, remember) {
  const previous = getSession();
  write({
    accessToken: authResponse.accessToken,
    accessTokenExpiresAt: authResponse.accessTokenExpiresAt,
    refreshToken: authResponse.refreshToken,
    refreshTokenExpiresAt: authResponse.refreshTokenExpiresAt,
    user: authResponse.user || (previous && previous.user) || null,
    remember: remember ?? (previous ? previous.remember : false),
  });
}

export function clearSession() {
  write(null);
}
