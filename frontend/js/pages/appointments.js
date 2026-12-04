// appointments.js — Appointments (docs/en/SCREENS.md §4 #10). Wave 3 of phase 4.
// Design: "Wave 3 · Appointments" boards (desktop and phone) in the Diclin prototype canvas.
// API: GET /dentists, GET /dentists/{id}/working-hours, GET /appointments (paged, by dentist and dates,
//      or status=Pending for requests), POST /appointments/{id}/status (approve / reject),
//      booking, moving and the other status changes go through ui/appointments.js.
//
// Rules shown in the UI:
//   - secretary, admin and head dentist pick a dentist above the calendar; a normal dentist sees
//     only their own appointments (no picker; the backend refuses the others)
//   - weeks start on Saturday (BookingRules.WeekStartDay)
//   - the grid shows the dentist's working hours in their slot length; days off say "Off",
//     hours outside that day's working hours and past times are grey
//   - cancelled and rejected appointments free the time, so they are not drawn
//   - Requests = pending requests from the patient app, from today on, for all dentists the user may see
//   - under 640px the calendar becomes one day as a list with a strip of the week's days
//
// ─ Value reference ─
// state.tab        = 'schedule' | 'requests' (kept in the URL hash)
// state.dentistId  = whose calendar is shown
// state.weekStart  = Saturday of the shown week, "yyyy-MM-dd"
// state.view       = 'week' | 'day' (the phone layout always shows one day)
// state.day        = the shown day in day view / on the phone, "yyyy-MM-dd"
// HOLDS_TIME       = statuses that take a place in the calendar
// REQUESTS_AHEAD   = how many days ahead Requests looks (the backend books up to 90 days ahead)

import { requireRole } from '../core/auth.js';
import { formatRelative, formatShortDate, formatTime, initials, todayIso } from '../core/format.js';
import { api } from '../core/api.js';
import { renderStaffShell, setNavCounter } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { reasonDialog } from '../ui/dialog.js';
import { showToast } from '../ui/toast.js';
import { emptyState, showLoadError } from '../ui/states.js';
import {
  addDays, fetchAllPages, isPast, loadDentists, loadWorkingHours, openAppointmentDrawer, openBookingDrawer,
  toMinutes, toTime, weekdayOf,
} from '../ui/appointments.js';

const user = await requireRole(['Secretary', 'Dentist', 'Admin']);
renderStaffShell({ user, active: 'appointments' });

const HOLDS_TIME = ['Pending', 'Approved', 'Completed'];
const REQUESTS_AHEAD = 90;
const canPickDentist = user.role !== 'Dentist' || user.isHeadDentist;
const phoneQuery = window.matchMedia('(max-width: 639px)');

/** Saturday on or before the date. */
function weekStartOf(isoDate) {
  const [year, month, day] = isoDate.split('-').map(Number);
  const back = (new Date(year, month - 1, day).getDay() + 1) % 7; // Sat → 0, Sun → 1, … Fri → 6
  return addDays(isoDate, -back);
}

const state = {
  tab: location.hash === '#requests' ? 'requests' : 'schedule',
  dentistId: null,
  weekStart: weekStartOf(todayIso()),
  view: 'week',
  day: todayIso(),
};
let dentists = [];
let requests = [];
let weekAppointments = [];
let hours = null;

const scheduleArea = document.getElementById('schedule-area');
const requestsArea = document.getElementById('requests-area');

if (!canPickDentist) {
  document.getElementById('page-subtitle').textContent = 'Your appointments. Click a free time to book it.';
}
document.getElementById('page-actions').append(
  h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openBookingDrawer({ dentistId: state.dentistId, onSaved: showSaved }) },
    icon('calendar-plus'), 'Book appointment'));

// ---------- Tabs ----------
const tabsBox = document.getElementById('tabs');
function renderTabs() {
  replaceChildren(tabsBox, [['schedule', 'Schedule'], ['requests', 'Requests']].map(([key, label]) => h('button', {
    class: 'tab', role: 'tab', type: 'button', id: `tab-${key}`, 'aria-selected': String(state.tab === key),
    onclick: () => {
      state.tab = key;
      history.replaceState(null, '', key === 'requests' ? '#requests' : location.pathname + location.search);
      renderTabs();
    },
  }, label, key === 'requests' && requests.length ? h('span', { class: 'tab-count' }, requests.length) : null)));
  document.getElementById('schedule-panel').hidden = state.tab !== 'schedule';
  document.getElementById('requests-panel').hidden = state.tab !== 'requests';
}

// ---------- Toolbar ----------
document.getElementById('go-prev').append(icon('chevron-left'));
document.getElementById('go-next').append(icon('chevron-right'));
const dayMode = () => state.view === 'day' || phoneQuery.matches;

function step(direction) {
  if (dayMode()) {
    state.day = addDays(state.day, direction);
    const start = weekStartOf(state.day);
    if (start !== state.weekStart) { state.weekStart = start; loadWeek(); return; }
    renderSchedule();
    return;
  }
  state.weekStart = addDays(state.weekStart, 7 * direction);
  state.day = state.weekStart === weekStartOf(todayIso()) ? todayIso() : state.weekStart;
  loadWeek();
}
document.getElementById('go-prev').addEventListener('click', () => step(-1));
document.getElementById('go-next').addEventListener('click', () => step(1));
document.getElementById('go-today').addEventListener('click', () => {
  state.day = todayIso();
  const start = weekStartOf(state.day);
  if (start !== state.weekStart) { state.weekStart = start; loadWeek(); } else renderSchedule();
});
document.getElementById('view-switch').addEventListener('click', (event) => {
  const button = event.target.closest('button[data-view]');
  if (!button) return;
  state.view = button.dataset.view;
  if (state.view === 'day' && weekStartOf(state.day) !== state.weekStart) state.day = state.weekStart;
  renderSchedule();
});

function renderToolbar() {
  const chips = document.getElementById('dentist-chips');
  chips.hidden = !canPickDentist;
  if (canPickDentist) {
    replaceChildren(chips, dentists.map((dentist) => h('button', {
      class: 'chip chip-filter chip-dentist', type: 'button', 'aria-pressed': String(dentist.id === state.dentistId),
      onclick: () => { if (state.dentistId !== dentist.id) { state.dentistId = dentist.id; loadWeek(); } },
    }, h('span', { class: 'avatar avatar-xs' }, initials(dentist.fullName.replace(/^Dr\.?\s*/i, ''))), dentist.fullName)));
  }
  const prev = document.getElementById('go-prev');
  const next = document.getElementById('go-next');
  prev.setAttribute('aria-label', dayMode() ? 'Previous day' : 'Previous week');
  next.setAttribute('aria-label', dayMode() ? 'Next day' : 'Next week');
  const last = addDays(state.weekStart, 6);
  document.getElementById('range-label').textContent = dayMode()
    ? `${formatShortDate(state.day)} ${state.day.slice(0, 4)}`
    : `${formatShortDate(state.weekStart).replace(/^\w+ /, '')} – ${formatShortDate(last).replace(/^\w+ /, '')} ${last.slice(0, 4)}`;
  document.querySelectorAll('#view-switch button').forEach((button) => button.setAttribute('aria-pressed', String(button.dataset.view === state.view)));
}

// ---------- Calendar ----------
const dentistName = () => (dentists.find((dentist) => dentist.id === state.dentistId) || {}).fullName || '';
const workingDayOf = (isoDate) => hours.workingDays.find((day) => day.dayOfWeek === weekdayOf(isoDate));
const appointmentClass = (status) => ({ Pending: 'appt appt-pending', Completed: 'appt appt-done' }[status] || 'appt appt-approved');

function openDetails(appointment) {
  openAppointmentDrawer(appointment, {
    onChanged: refreshAll,
    onMove: (moving) => openBookingDrawer({ appointment: moving, onSaved: showSaved }),
  });
}
function book(isoDate, minutes) {
  openBookingDrawer({ dentistId: state.dentistId, date: isoDate, startTime: toTime(minutes), onSaved: showSaved });
}

function hoursNote() {
  if (!hours.workingDays.length) return '';
  const order = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];
  const days = hours.workingDays.map((day) => day.dayOfWeek).sort((a, b) => order.indexOf(a) - order.indexOf(b)).map((day) => day.slice(0, 3)).join(', ');
  const starts = [...new Set(hours.workingDays.map((day) => `${formatTime(day.startTime)}–${formatTime(day.endTime)}`))];
  return `${dentistName()} works ${days} · ${starts.length === 1 ? starts[0] : 'hours vary by day'} · ${hours.appointmentSlotMinutes}-minute slots`;
}

/** Rows of the grid: from the earliest start to the latest end of the week, one per slot. */
function gridRows() {
  const slot = hours.appointmentSlotMinutes;
  const start = Math.min(...hours.workingDays.map((day) => toMinutes(day.startTime)));
  const end = Math.max(...hours.workingDays.map((day) => toMinutes(day.endTime)));
  const rows = [];
  for (let t = start; t + slot <= end; t += slot) rows.push(t);
  return rows;
}

/** One column's cells: appointment blocks, free buttons, grey for closed / past. */
function dayCells(isoDate, column, rows, showReason) {
  const slot = hours.appointmentSlotMinutes;
  const workingDay = workingDayOf(isoDate);
  if (!workingDay) {
    return [h('div', { class: 'cal-off', style: `grid-column: ${column}; grid-row: 1 / span ${rows.length}` }, 'Off')];
  }
  const open = toMinutes(workingDay.startTime);
  const close = toMinutes(workingDay.endTime);
  const dayAppointments = weekAppointments.filter((appointment) => appointment.date === isoDate);
  const cells = [];
  for (let i = 0; i < rows.length;) {
    const t = rows[i];
    const appointment = dayAppointments.find((item) => {
      const start = toMinutes(item.startTime);
      return start >= t && start < t + slot;
    });
    if (appointment) {
      const span = Math.max(1, Math.min(rows.length - i, Math.ceil((toMinutes(appointment.endTime) - t) / slot)));
      const time = `${formatTime(appointment.startTime)}–${formatTime(appointment.endTime)}`;
      cells.push(h('div', { class: 'cal-cell', style: `grid-column: ${column}; grid-row: ${i + 1} / span ${span}` },
        h('button', {
          class: appointmentClass(appointment.status), type: 'button',
          'aria-label': `${appointment.patientName}, ${formatShortDate(isoDate)} ${time}, ${appointment.status}`,
          onclick: () => openDetails(appointment),
        },
        h('strong', {}, appointment.patientName),
        h('span', {}, time),
        appointment.status === 'Pending' ? h('span', { class: 'appt-flag' }, 'Pending') : null,
        showReason && appointment.reason ? h('span', { class: 'appt-reason' }, appointment.reason) : null)));
      i += span;
      continue;
    }
    const position = `grid-column: ${column}; grid-row: ${i + 1}`;
    if (t < open || t + slot > close) cells.push(h('div', { class: 'cal-cell cal-closed', style: position }));
    else if (isPast(isoDate, t)) cells.push(h('div', { class: 'cal-cell cal-past', style: position }));
    else {
      cells.push(h('div', { class: 'cal-cell', style: position },
        h('button', { class: 'cal-free', type: 'button', 'aria-label': `Book ${dentistName()}, ${formatShortDate(isoDate)}, ${formatTime(toTime(t))}`, onclick: () => book(isoDate, t) },
          icon('plus', { size: 'sm' }), 'Free')));
    }
    i += 1;
  }
  return cells;
}

function renderGrid() {
  const rows = gridRows();
  const days = state.view === 'day' ? [state.day] : Array.from({ length: 7 }, (_, k) => addDays(state.weekStart, k));
  const columns = state.view === 'day' ? '64px minmax(0, 1fr)' : '64px repeat(7, minmax(112px, 1fr))';
  const today = todayIso();
  const heads = days.map((isoDate) => {
    const isToday = isoDate === today;
    const [, , dayNumber] = isoDate.split('-').map(Number);
    return h('button', {
      class: `cal-day${isToday ? ' is-today' : ''}`, type: 'button',
      'aria-label': `Show ${formatShortDate(isoDate)} only`, 'aria-current': isToday ? 'date' : null,
      onclick: () => { state.view = 'day'; state.day = isoDate; renderSchedule(); },
    }, h('span', {}, isToday ? 'Today' : formatShortDate(isoDate).split(' ')[0]), h('span', { class: 'cal-day-num' }, dayNumber));
  });
  const timeCells = rows.map((t, i) => h('div', { class: 'cal-time', style: `grid-row: ${i + 1}` }, formatTime(toTime(t))));
  const cells = days.flatMap((isoDate, k) => dayCells(isoDate, k + 2, rows, state.view === 'day'));

  return h('div', { class: 'table-wrap' },
    h('div', { class: 'cal-scroll', style: state.view === 'day' ? '' : 'min-width: 860px' },
      h('div', { class: 'cal-head', style: `grid-template-columns: ${columns}` }, h('span'), heads),
      h('div', { class: `cal-grid${state.view === 'day' ? ' cal-grid-day' : ''}`, style: `grid-template-columns: ${columns}` }, timeCells, cells)));
}

/** Phone: a strip of the week's days, then the chosen day as a list. */
function renderAgenda() {
  const today = todayIso();
  const strip = h('div', { class: 'day-strip', role: 'group', 'aria-label': 'Day' },
    Array.from({ length: 7 }, (_, k) => {
      const isoDate = addDays(state.weekStart, k);
      const off = !workingDayOf(isoDate);
      return h('button', {
        class: `day-strip-btn${off ? ' is-off' : ''}`, type: 'button', 'aria-pressed': String(isoDate === state.day),
        'aria-label': `${formatShortDate(isoDate)}${off ? ', day off' : ''}`,
        onclick: () => { state.day = isoDate; renderSchedule(); },
      }, h('span', {}, isoDate === today ? 'Today' : formatShortDate(isoDate).split(' ')[0]), h('b', {}, Number(isoDate.slice(8))));
    }));

  const workingDay = workingDayOf(state.day);
  if (!workingDay) {
    return h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-3)' }, strip,
      h('div', { class: 'card' }, emptyState({ icon: 'calendar', title: 'Day off', text: `${dentistName()} doesn't work on ${weekdayOf(state.day)}s.` })));
  }
  const slot = hours.appointmentSlotMinutes;
  const open = toMinutes(workingDay.startTime);
  const close = toMinutes(workingDay.endTime);
  const dayAppointments = weekAppointments.filter((appointment) => appointment.date === state.day)
    .sort((a, b) => a.startTime.localeCompare(b.startTime));
  const rows = [];
  let passed = false;
  for (let t = open; t + slot <= close;) {
    const appointment = dayAppointments.find((item) => toMinutes(item.startTime) >= t && toMinutes(item.startTime) < t + slot);
    if (appointment) {
      rows.push(h('div', { class: 'agenda-row' },
        h('span', { class: 'agenda-time' }, formatTime(appointment.startTime)),
        h('button', { class: appointmentClass(appointment.status), type: 'button', onclick: () => openDetails(appointment) },
          h('strong', {}, appointment.patientName),
          h('span', {}, [`${formatTime(appointment.startTime)}–${formatTime(appointment.endTime)}`, appointment.reason].filter(Boolean).join(' · ')),
          appointment.status === 'Pending' ? h('span', { class: 'appt-flag' }, 'Pending — tap to approve') : null)));
      t = Math.max(t + slot, toMinutes(appointment.endTime));
      continue;
    }
    if (isPast(state.day, t)) passed = true;
    else {
      const start = t;
      rows.push(h('div', { class: 'agenda-row' },
        h('span', { class: 'agenda-time' }, formatTime(toTime(t))),
        h('button', { class: 'agenda-free', type: 'button', 'aria-label': `Book ${formatShortDate(state.day)}, ${formatTime(toTime(t))}`, onclick: () => book(state.day, start) },
          icon('plus', { size: 'sm' }), 'Free · book')));
    }
    t += slot;
  }
  return h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-3)' }, strip,
    passed ? h('p', { class: 'text-caption text-muted' }, state.day < today ? 'This day has passed. Only its appointments show.' : 'Free times that have passed are hidden.') : null,
    rows.length ? h('div', { class: 'agenda' }, rows) : h('div', { class: 'card' }, emptyState({ icon: 'calendar', title: 'Nothing left today', text: 'Pick another day above.' })));
}

function renderSchedule() {
  renderToolbar();
  if (!hours) return;
  document.getElementById('hours-note').textContent = hoursNote();
  document.getElementById('view-switch').hidden = phoneQuery.matches;
  if (!hours.workingDays.length) {
    replaceChildren(scheduleArea, h('div', { class: 'card' }, emptyState({
      icon: 'clock', title: `${dentistName()} hasn't set working hours yet`,
      text: 'Bookings open once the dentist saves their weekly hours in Working hours.',
    })));
    return;
  }
  replaceChildren(scheduleArea, phoneQuery.matches ? renderAgenda() : renderGrid());
}
phoneQuery.addEventListener('change', () => renderSchedule());

// ---------- Loading ----------
let weekRequest = 0;
async function loadWeek() {
  const request = ++weekRequest;
  renderToolbar();
  replaceChildren(scheduleArea, h('div', { class: 'skeleton', style: 'height: 480px; border-radius: var(--radius-lg)' }));
  try {
    const [weekHours, list] = await Promise.all([
      loadWorkingHours(state.dentistId),
      fetchAllPages('/appointments', { dentistId: state.dentistId, fromDate: state.weekStart, toDate: addDays(state.weekStart, 6), sortBy: 'date' }),
    ]);
    if (request !== weekRequest) return;
    hours = weekHours;
    weekAppointments = list.filter((appointment) => HOLDS_TIME.includes(appointment.status));
    renderSchedule();
  } catch (error) {
    if (request === weekRequest) showLoadError(scheduleArea, error, loadWeek);
  }
}

async function loadRequests() {
  try {
    const today = todayIso();
    const list = await fetchAllPages('/appointments', { status: 'Pending', fromDate: today, toDate: addDays(today, REQUESTS_AHEAD), sortBy: 'date' });
    requests = list.filter((appointment) => !isPast(appointment.date, toMinutes(appointment.startTime)));
  } catch (error) {
    showLoadError(requestsArea, error, loadRequests);
    return;
  }
  setNavCounter('appointments', requests.length);
  renderTabs();
  renderRequests();
}

function renderRequests() {
  if (!requests.length) {
    replaceChildren(requestsArea, h('div', { class: 'card' }, emptyState({ icon: 'circle-check', title: 'No requests waiting', text: 'New requests from the patient app show here.' })));
    return;
  }
  const approve = async (appointment, button) => {
    button.classList.add('is-loading');
    try {
      await api.post(`/appointments/${appointment.id}/status`, { newStatus: 'Approved' });
      showToast(`Approved · ${appointment.patientName} gets a message`);
      refreshAll();
    } catch (error) {
      button.classList.remove('is-loading');
      showToast(error.message, { type: 'error' });
    }
  };
  const reject = async (appointment) => {
    const reason = await reasonDialog({
      title: `Reject ${appointment.patientName}'s request?`,
      message: 'The time becomes free again and the patient gets a message with your reason.',
      reasonLabel: 'Reason (the patient sees it)',
      placeholder: 'For example: the dentist is away that day',
      confirmLabel: 'Reject request', cancelLabel: 'Go back', tone: 'danger',
    });
    if (reason === null) return;
    try {
      await api.post(`/appointments/${appointment.id}/status`, { newStatus: 'Rejected', reason });
      showToast('Request rejected');
      refreshAll();
    } catch (error) {
      showToast(error.message, { type: 'error' });
    }
  };
  const actions = (appointment) => h('div', { class: 'table-actions' },
    h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => reject(appointment) }, 'Reject'),
    h('button', { class: 'btn btn-approve btn-sm', type: 'button', onclick: (event) => approve(appointment, event.currentTarget) }, 'Approve'));
  const when = (appointment) => `${formatShortDate(appointment.date)} · ${formatTime(appointment.startTime)}`;

  if (phoneQuery.matches) {
    replaceChildren(requestsArea, h('div', { class: 'list-cards' }, requests.map((appointment) => h('div', { class: 'list-card' },
      h('div', { class: 'list-card-top' }, h('button', { class: 'btn-link', type: 'button', onclick: () => openDetails(appointment) }, appointment.patientName)),
      h('div', { class: 'list-card-sub' }, `${when(appointment)} · ${appointment.dentistName}`),
      appointment.reason ? h('div', { class: 'text-small text-secondary' }, appointment.reason) : null,
      h('div', { style: 'margin-top: var(--space-2)' }, actions(appointment))))));
    return;
  }
  replaceChildren(requestsArea, h('div', { class: 'table-wrap' }, h('table', { class: 'table' },
    h('thead', {}, h('tr', {}, ['Patient', 'Requested time', 'Dentist', 'Reason', 'Sent'].map((label) => h('th', { scope: 'col' }, label)),
      h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
    h('tbody', {}, requests.map((appointment) => h('tr', {},
      h('td', {}, h('div', { style: 'display: flex; align-items: center; gap: var(--space-3)' },
        h('span', { class: 'avatar' }, initials(appointment.patientName)),
        h('div', {},
          h('button', { class: 'btn-link', type: 'button', style: 'font-weight: var(--weight-medium)', onclick: () => openDetails(appointment) }, appointment.patientName),
          h('div', { class: 'text-caption text-muted' }, `#${appointment.patientId}`)))),
      h('td', { class: 'tabular', style: 'white-space: nowrap' }, when(appointment)),
      h('td', {}, appointment.dentistName),
      h('td', { class: 'text-secondary' }, appointment.reason || '—'),
      h('td', { class: 'text-secondary', style: 'white-space: nowrap' }, formatRelative(appointment.createdAt)),
      h('td', {}, actions(appointment))))))));
}

/** After booking or moving: show that dentist's week with the appointment in it. */
function showSaved(saved) {
  if (canPickDentist) state.dentistId = saved.dentistId;
  state.weekStart = weekStartOf(saved.date);
  state.day = saved.date;
  refreshAll();
}

function refreshAll() {
  loadWeek();
  loadRequests();
}

async function start() {
  renderTabs();
  try {
    dentists = await loadDentists();
  } catch (error) {
    showLoadError(scheduleArea, error, start);
    return;
  }
  if (!canPickDentist) state.dentistId = user.dentistId;
  else state.dentistId = (dentists[0] || {}).id || null;
  if (!state.dentistId) {
    document.getElementById('legend').hidden = true;
    replaceChildren(scheduleArea, h('div', { class: 'card' }, emptyState({ icon: 'stethoscope', title: 'No dentists yet', text: 'Add a dentist in Staff to start booking.' })));
    loadRequests();
    return;
  }
  refreshAll();
}
start();
