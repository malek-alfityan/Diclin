// schedule.js — the public schedule (docs/en/SCREENS.md §4 #2). No sign-in. Wave 3 of phase 4.
// Design: "Wave 3 · Public schedule" board in the Diclin prototype canvas.
// API: GET /schedule?fromDate=&toDate= (anonymous) → every slot of every active dentist, booked or free.
//
// Rules shown in the UI:
//   - only dentist names and times; booked slots say "Booked", never who
//   - the week shown starts today; past days never show, past times today are grey
//   - at most 31 days ahead (BookingRules.PublicScheduleMaxDays) → this week and the next 3
//   - a day with no slots for the dentist is "Off"
//   - a free time links to sign-in: booking happens in the patient app
//   - the dentist list comes from the slots themselves (GET /dentists needs a sign-in)
//
// ─ Value reference ─
// state.week      = 0 … MAX_WEEK, weeks after today
// state.dentistId = whose times are shown
// slots           = PublicScheduleSlotDto[] for the shown 7 days { dentistId, dentistName, date, startTime, endTime, isBooked }
// MAX_WEEK        = last week inside the 31-day window (days 21–27)

import { api } from '../core/api.js';
import { formatShortDate, formatTime, initials, todayIso } from '../core/format.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { emptyState, showLoadError } from '../ui/states.js';
import { addDays, isPast, toMinutes, toTime } from '../ui/appointments.js';
import { languageSwitch } from '../ui/language.js';

// English / العربية beside Sign in, for visitors who are not signed in.
document.querySelector('.public-header-inner .btn-primary').before(languageSwitch({ extraClass: 'public-lang' }));

const MAX_WEEK = 3;
const state = { week: 0, dentistId: null };
let slots = [];
let dentists = [];
const area = document.getElementById('schedule-area');
const prev = document.getElementById('go-prev');
const next = document.getElementById('go-next');
prev.append(icon('chevron-left'));
next.append(icon('chevron-right'));

const firstDay = () => addDays(todayIso(), state.week * 7);
const days = () => Array.from({ length: 7 }, (_, k) => addDays(firstDay(), k));
const signInUrl = 'login.html';

function renderToolbar() {
  const last = addDays(firstDay(), 6);
  document.getElementById('range-label').textContent =
    `${formatShortDate(firstDay()).replace(/^\w+ /, '')} – ${formatShortDate(last).replace(/^\w+ /, '')} ${last.slice(0, 4)}`;
  prev.disabled = state.week === 0;
  next.disabled = state.week === MAX_WEEK;
  replaceChildren(document.getElementById('dentist-chips'), dentists.map((dentist) => h('button', {
    class: 'chip chip-filter chip-dentist', type: 'button', 'aria-pressed': String(dentist.id === state.dentistId),
    onclick: () => { state.dentistId = dentist.id; render(); },
  }, h('span', { class: 'avatar avatar-xs' }, initials(dentist.name.replace(/^Dr\.?\s*/i, ''))), dentist.name)));
}

function render() {
  renderToolbar();
  if (!dentists.length) {
    replaceChildren(area, h('div', { class: 'card' }, emptyState({ icon: 'calendar', title: 'No free times this week', text: 'Try a later week, or call reception.' })));
    return;
  }
  const mine = slots.filter((slot) => slot.dentistId === state.dentistId);
  const starts = [...new Set(mine.map((slot) => toMinutes(slot.startTime)))].sort((a, b) => a - b);
  const shownDays = days();
  const columns = '64px repeat(7, minmax(100px, 1fr))';
  const today = todayIso();

  const heads = shownDays.map((isoDate) => {
    const daySlots = mine.filter((slot) => slot.date === isoDate);
    const free = daySlots.filter((slot) => !slot.isBooked && !isPast(isoDate, toMinutes(slot.startTime))).length;
    return h('div', { class: `cal-day${isoDate === today ? ' is-today' : ''}`, style: 'cursor: default' },
      h('span', {}, isoDate === today ? 'Today' : formatShortDate(isoDate).split(' ')[0]),
      h('span', { class: 'cal-day-num' }, Number(isoDate.slice(8))),
      h('span', { class: daySlots.length ? (free ? 'day-free' : 'day-full') : 'text-muted' }, daySlots.length ? (free ? `${free} free` : 'Full') : 'Day off'));
  });

  const cells = starts.map((t, i) => h('div', { class: 'cal-time', style: `grid-row: ${i + 1}` }, formatTime(toTime(t))));
  shownDays.forEach((isoDate, k) => {
    const column = k + 2;
    const daySlots = mine.filter((slot) => slot.date === isoDate);
    if (!daySlots.length) {
      cells.push(h('div', { class: 'cal-off', style: `grid-column: ${column}; grid-row: 1 / span ${Math.max(starts.length, 1)}` }, 'Off'));
      return;
    }
    starts.forEach((t, i) => {
      const position = `grid-column: ${column}; grid-row: ${i + 1}`;
      const slot = daySlots.find((item) => toMinutes(item.startTime) === t);
      if (!slot || isPast(isoDate, t)) cells.push(h('div', { class: 'cal-cell cal-past', style: position }));
      else if (slot.isBooked) cells.push(h('div', { class: 'cal-cell', style: position }, h('span', { class: 'cal-booked' }, 'Booked')));
      else {
        cells.push(h('div', { class: 'cal-cell', style: position },
          h('a', { class: 'cal-open', href: signInUrl, 'aria-label': `${formatShortDate(isoDate)}, ${formatTime(slot.startTime)} with ${slot.dentistName}: free. Sign in to book.` }, formatTime(slot.startTime))));
      }
    });
  });

  replaceChildren(area, h('div', { class: 'table-wrap' },
    h('div', { class: 'cal-scroll', style: 'min-width: 820px' },
      h('div', { class: 'cal-head', style: `grid-template-columns: ${columns}` }, h('span'), heads),
      h('div', { class: 'cal-grid cal-grid-public', style: `grid-template-columns: ${columns}` }, cells))));
}

async function load() {
  renderToolbar();
  replaceChildren(area, h('div', { class: 'skeleton', style: 'height: 420px; border-radius: var(--radius-lg)' }));
  try {
    slots = await api.get('/schedule', { fromDate: firstDay(), toDate: addDays(firstDay(), 6) }, { anonymous: true });
  } catch (error) {
    showLoadError(area, error, load);
    return;
  }
  const names = new Map();
  slots.forEach((slot) => names.set(slot.dentistId, slot.dentistName));
  dentists = [...names].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
  if (!dentists.some((dentist) => dentist.id === state.dentistId)) state.dentistId = dentists.length ? dentists[0].id : null;
  render();
}

prev.addEventListener('click', () => { if (state.week > 0) { state.week -= 1; load(); } });
next.addEventListener('click', () => { if (state.week < MAX_WEEK) { state.week += 1; load(); } });
load();
