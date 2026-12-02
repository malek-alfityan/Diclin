// config.js — settings shared by every page: where the API lives, the clinic's
// currency label, and the home page of each role.
// Used by: core/api.js, core/auth.js, core/format.js, shells.
//
// ─ Value reference ─
// API_BASE_URL   = root of the backend API including the version, e.g. "http://localhost:5009/api/v1".
//                  A page may override it with <meta name="diclin-api" content="https://…/api/v1">
//                  (handy for staging) — no code change needed.
// CURRENCY       = label printed after every amount ("1,250.00 JD").
// HOME_BY_ROLE   = the first page after sign-in for each role (docs/SCREENS.md §2).
// ROLE_LABEL     = how a role is written in the UI ("Secretary").

const metaApi = document.querySelector('meta[name="diclin-api"]');

export const API_BASE_URL = (metaApi && metaApi.content) || 'http://localhost:5009/api/v1';

export const CURRENCY = 'JD';

// Paths are relative to the frontend root (the folder that holds index.html).
export const HOME_BY_ROLE = {
  Patient: 'patient/appointments.html',
  Secretary: 'queue.html',
  Dentist: 'my-day.html',
  Admin: 'dashboard.html',
};

export const ROLE_LABEL = {
  Patient: 'Patient',
  Secretary: 'Secretary',
  Dentist: 'Dentist',
  Admin: 'Admin',
};

// The frontend root as a full URL, worked out from this file's own location
// (js/core/config.js → two folders up). Lets pages in sub-folders (patient/,
// design/) build correct links without hard-coding "../".
export const APP_ROOT = new URL('../../', import.meta.url);

/** Full URL of a page or asset inside the frontend, e.g. appUrl('login.html'). */
export function appUrl(path) {
  return new URL(path, APP_ROOT).href;
}
