// config.js — settings shared by every page: where the API lives, the clinic's
// currency label, and the home page of each role.
// Used by: core/api.js, core/auth.js, core/format.js, shells.
//
// ─ Value reference ─
// API_BASE_URL   = root of the backend API including the version.
//                  Normally "/api/v1" on the same address as the pages: the API serves the front end
//                  itself (http://localhost:5009/). When the pages come from VS Code Live Server
//                  (port 5500, development), the API is still at http://localhost:5009/api/v1.
//                  A page may override it with <meta name="diclin-api" content="https://…/api/v1">
//                  (handy for staging) — no code change needed.
// LIVE_SERVER_PORT = the port of the separate development server (Live Server).
// CURRENCY       = label printed after every amount ("1,250.00 JD").
// HOME_BY_ROLE   = the first page after sign-in for each role (docs/en/SCREENS.md §2).
// ROLE_LABEL     = how a role is written in the UI ("Secretary").

const metaApi = document.querySelector('meta[name="diclin-api"]');

const LIVE_SERVER_PORT = '5500';

export const API_BASE_URL = (metaApi && metaApi.content)
  || (location.port === LIVE_SERVER_PORT ? 'http://localhost:5009/api/v1' : `${location.origin}/api/v1`);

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
