// auth.js — sign in, sign out, and the role guard every page runs first.
// Used by: login.html, both shells, every page.   API: POST /auth/login, POST /auth/logout, GET /auth/me.
//
// How a page starts (docs/en/SCREENS.md §1–2):
//   const user = await requireRole(['Secretary', 'Admin']);
//   → not signed in        : sign-in page (comes back here after)
//   → signed in, wrong role: the user's own home page (no error page)
//   → allowed              : returns the user
//
// ─ Value reference ─
// user            = { userId, fullName, role, dentistId, isHeadDentist, secretaryId, patientId }
// allowedRoles    = roles that may open the page: 'Patient' | 'Secretary' | 'Dentist' | 'Admin'
// HEAD_DENTIST    = pseudo role for pages only a head dentist (or admin) may open

import { api } from './api.js';
import { HOME_BY_ROLE, appUrl } from './config.js';
import { getSession, saveTokens, clearSession } from './session.js';

export const HEAD_DENTIST = 'HeadDentist';

export function currentUser() {
  const session = getSession();
  return session ? session.user : null;
}

export function homeUrlFor(user) {
  return appUrl(HOME_BY_ROLE[user.role] || 'login.html');
}

/** Signs in and returns the user. Throws ApiError (401 wrong details, 429 too many tries). */
export async function signIn(phoneNumber, password, remember) {
  const response = await api.post('/auth/login', { phoneNumber, password }, { anonymous: true });
  saveTokens(response, remember);
  return response.user;
}

export async function signOut() {
  const session = getSession();
  try {
    if (session && session.refreshToken) {
      await api.post('/auth/logout', { refreshToken: session.refreshToken }, { anonymous: true });
    }
  } catch {
    // Signing out locally is enough if the server can't be reached.
  }
  clearSession();
  location.href = appUrl('login.html');
}

function isAllowed(user, allowedRoles) {
  if (allowedRoles.includes(user.role)) return true;
  if (allowedRoles.includes(HEAD_DENTIST) && user.role === 'Dentist' && user.isHeadDentist) return true;
  return false;
}

/**
 * Runs at the top of every protected page. Refreshes the user from GET /auth/me
 * (so a role or head-dentist change shows up), then checks the role.
 */
export async function requireRole(allowedRoles) {
  if (!currentUser()) {
    const back = encodeURIComponent(location.pathname + location.search);
    location.replace(appUrl(`login.html?back=${back}`));
    return new Promise(() => {}); // stop the page while the browser leaves
  }

  try {
    const freshUser = await api.get('/auth/me');
    const session = getSession();
    saveTokens({ ...session, user: freshUser });
  } catch (error) {
    // Offline: keep going with the saved user; the page shows the offline banner.
    if (error.status !== 0) throw error;
  }

  const user = currentUser();
  if (!isAllowed(user, allowedRoles)) {
    location.replace(homeUrlFor(user));
    return new Promise(() => {});
  }
  return user;
}
