// format.js — how numbers, money, dates and times are written in the UI.
// One place, so "1,250.00 JD" and "Tue 2 Dec" look the same on every screen.
// Used by: every page.
//
// Backend formats (README "Using the API from the front end"):
//   dates   "2026-12-02"            → formatDate      → "2 Dec 2026"
//   times   "10:30:00" / "10:30"    → formatTime      → "10:30"
//   moments "2026-12-02T08:14:34Z"  → formatDateTime  → "2 Dec 2026, 10:14" (local clock)
//
// ─ Value reference ─
// LOCALE  = "en-GB": English text with day-month order (2 Dec 2026), 24-hour clock

import { CURRENCY } from './config.js';

const LOCALE = 'en-GB';

const moneyFormat = new Intl.NumberFormat(LOCALE, { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const numberFormat = new Intl.NumberFormat(LOCALE);
const dateFormat = new Intl.DateTimeFormat(LOCALE, { day: 'numeric', month: 'short', year: 'numeric' });
const shortDateFormat = new Intl.DateTimeFormat(LOCALE, { weekday: 'short', day: 'numeric', month: 'short' });
const timeFormat = new Intl.DateTimeFormat(LOCALE, { hour: '2-digit', minute: '2-digit', hour12: false });

/** 1250 → "1,250.00 JD"; negative (refunds) → "−35.00 JD". */
export function formatMoney(amount) {
  const value = Number(amount) || 0;
  const text = moneyFormat.format(Math.abs(value));
  return `${value < 0 ? '−' : ''}${text} ${CURRENCY}`;
}

export function formatNumber(value) {
  return numberFormat.format(Number(value) || 0);
}

/** "2026-12-02" (DateOnly) → "2 Dec 2026". Parsed as a calendar day, never shifted by time zones. */
export function formatDate(isoDate) {
  if (!isoDate) return '';
  const [year, month, day] = isoDate.slice(0, 10).split('-').map(Number);
  return dateFormat.format(new Date(year, month - 1, day));
}

/** "2026-12-02" → "Wed 2 Dec" (headers, appointment grid). */
export function formatShortDate(isoDate) {
  if (!isoDate) return '';
  const [year, month, day] = isoDate.slice(0, 10).split('-').map(Number);
  return shortDateFormat.format(new Date(year, month - 1, day));
}

/** "10:30:00" → "10:30". */
export function formatTime(time) {
  return time ? time.slice(0, 5) : '';
}

/** UTC moment "…Z" → local "2 Dec 2026, 10:14". */
export function formatDateTime(isoMoment) {
  if (!isoMoment) return '';
  const date = new Date(isoMoment);
  return `${dateFormat.format(date)}, ${timeFormat.format(date)}`;
}

/** UTC moment → "just now", "5 min ago", "2 h ago", or the date. */
export function formatRelative(isoMomentOrDate) {
  const then = isoMomentOrDate instanceof Date ? isoMomentOrDate : new Date(isoMomentOrDate);
  const minutes = Math.round((Date.now() - then.getTime()) / 60000);
  if (minutes < 1) return 'just now';
  if (minutes < 60) return `${minutes} min ago`;
  if (minutes < 24 * 60) return `${Math.round(minutes / 60)} h ago`;
  return dateFormat.format(then);
}

/** Today as "yyyy-MM-dd" in the user's local calendar (for API date filters). */
export function todayIso() {
  const now = new Date();
  const month = String(now.getMonth() + 1).padStart(2, '0');
  const day = String(now.getDate()).padStart(2, '0');
  return `${now.getFullYear()}-${month}-${day}`;
}

/** "Sara Mohammad" → "SM" for avatars. */
export function initials(fullName) {
  return (fullName || '')
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0].toUpperCase())
    .join('');
}
