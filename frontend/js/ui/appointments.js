// appointments.js — the two appointment side panels (docs/en/SCREENS.md §5 #1 and #2)
// and the small helpers every appointment screen shares.
// Design: "Wave 3 · Appointments" board in the Diclin prototype canvas.
// Used by: appointments.html (calendar and requests), patient.html (Book appointment).
// API: GET /dentists, GET /dentists/{id}/working-hours, GET /dentists/{id}/available-slots?date=,
//      GET /patients (search), POST /appointments, PUT /appointments/{id},
//      POST /appointments/{id}/status.
//
//   openBookingDrawer({ dentistId, date, startTime, onSaved })   → new booking (calendar "Free" cell)
//   openBookingDrawer({ patient, onSaved })                      → new booking from a patient record
//   openBookingDrawer({ appointment, onSaved })                  → move an appointment
//   openAppointmentDrawer(appointment, { onChanged, onMove })    → details + approve / reject / cancel / complete
//
// Rules shown in the UI (the backend checks them again):
//   - staff bookings are saved as Approved; the patient gets reminders 24 h and 1 h before
//   - only free times are offered: working hours minus bookings minus past times
//   - a longer visit needs back-to-back free slots
//   - reject and cancel need a reason (the patient sees it)
//   - "Mark completed" works from the appointment's day on
//   - 409 "time was just booked" → message + the free times reload
//
// ─ Value reference ─
// STATUS            = appointment status → [label, badge class]
// slot              = the dentist's appointment length in minutes (DentistDto.appointmentSlotMinutes)
// lengthSlots       = how many slots the visit takes (1, 2 or 3)
// DAYS_OFFERED      = how many days the Day menu lists (the backend allows up to 90 days ahead)
// NEXT_FREE_LOOKAHEAD = how many days "Next free" searches forward

import { api } from '../core/api.js';
import { formatDateTime, formatShortDate, formatTime, initials, todayIso } from '../core/format.js';
import { h, replaceChildren } from './dom.js';
import { icon } from './icons.js';
import { openDrawer } from './drawer.js';
import { reasonDialog } from './dialog.js';
import { showToast } from './toast.js';

export const STATUS = {
  Pending: ['Pending', 'badge-warning'],
  Approved: ['Approved', 'badge-info'],
  Completed: ['Completed', 'badge-neutral'],
  Cancelled: ['Cancelled', 'badge-neutral'],
  Rejected: ['Rejected', 'badge-neutral'],
};
const DAYS_OFFERED = 28;
const NEXT_FREE_LOOKAHEAD = 21;
const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

// ---------- Small shared helpers ----------
export const toMinutes = (time) => { const [hours, minutes] = time.split(':').map(Number); return hours * 60 + minutes; };
export const toTime = (minutes) => `${String(Math.floor(minutes / 60)).padStart(2, '0')}:${String(minutes % 60).padStart(2, '0')}:00`;

/** "yyyy-MM-dd" ± days, in the local calendar. */
export function addDays(isoDate, days) {
  const [year, month, day] = isoDate.split('-').map(Number);
  const date = new Date(year, month - 1, day + days);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}
/** "Saturday" … for a "yyyy-MM-dd" date (matches WorkingDayDto.dayOfWeek). */
export function weekdayOf(isoDate) {
  const [year, month, day] = isoDate.split('-').map(Number);
  return WEEKDAYS[new Date(year, month - 1, day).getDay()];
}
/** Minutes since midnight now, and whether a date/time has already started. */
export function isPast(isoDate, minutes) {
  const today = todayIso();
  if (isoDate !== today) return isoDate < today;
  const now = new Date();
  return minutes < now.getHours() * 60 + now.getMinutes();
}
export const statusBadge = (status) => {
  const [label, cls] = STATUS[status] || [status, 'badge-neutral'];
  return h('span', { class: `badge ${cls}` }, label);
};
export const whenText = (appointment) =>
  `${formatShortDate(appointment.date)} · ${formatTime(appointment.startTime)}–${formatTime(appointment.endTime)}`;

let dentistsPromise = null;
/** Active dentists, fetched once per page. */
export function loadDentists() {
  if (!dentistsPromise) dentistsPromise = api.get('/dentists').catch((error) => { dentistsPromise = null; throw error; });
  return dentistsPromise;
}
const hoursCache = new Map();
/** A dentist's weekly schedule { appointmentSlotMinutes, workingDays: [{ dayOfWeek, startTime, endTime }] }. */
export function loadWorkingHours(dentistId) {
  if (!hoursCache.has(dentistId)) {
    hoursCache.set(dentistId, api.get(`/dentists/${dentistId}/working-hours`).catch((error) => { hoursCache.delete(dentistId); throw error; }));
  }
  return hoursCache.get(dentistId);
}

/** Every page of a paged list (the backend gives at most 50 rows per page). */
export async function fetchAllPages(path, query) {
  const items = [];
  for (let pageNumber = 1; ; pageNumber += 1) {
    const page = await api.get(path, { ...query, pageNumber, pageSize: 50 });
    items.push(...page.items);
    if (pageNumber >= page.totalPages || !page.items.length) return items;
  }
}

/** Start times where `lengthSlots` back-to-back free slots begin. */
function startsFor(freeSlots, lengthSlots) {
  const starts = new Set(freeSlots.map((slot) => toMinutes(slot.startTime)));
  const length = freeSlots.length ? toMinutes(freeSlots[0].endTime) - toMinutes(freeSlots[0].startTime) : 0;
  return [...starts].sort((a, b) => a - b).filter((start) => {
    for (let k = 1; k < lengthSlots; k += 1) if (!starts.has(start + k * length)) return false;
    return true;
  });
}

// ---------- Booking / move panel ----------
export async function openBookingDrawer({ appointment = null, patient = null, dentistId = null, date = null, startTime = null, onSaved }) {
  const moving = Boolean(appointment);
  let dentists;
  try {
    dentists = await loadDentists();
  } catch (error) {
    showToast(error.message, { type: 'error' });
    return;
  }
  if (!dentists.length) {
    showToast('No dentist is taking appointments yet.', { type: 'error' });
    return;
  }

  const state = {
    patient: moving ? { id: appointment.patientId, fullName: appointment.patientName } : patient,
    dentistId: moving ? appointment.dentistId : (dentistId || dentists[0].id),
    date: moving ? appointment.date : (date || todayIso()),
    start: moving ? toMinutes(appointment.startTime) : (startTime ? toMinutes(startTime) : null),
    lengthSlots: 1,
    reason: moving ? (appointment.reason || '') : '',
    hours: null,
  };
  let dirty = false;
  const markDirty = () => { dirty = true; };

  // --- patient ---
  const patientBox = h('div', { class: 'field', dataset: { field: 'patientId' } });
  const renderPatient = () => {
    if (state.patient) {
      const sub = [`#${state.patient.id}`, state.patient.phoneNumber || (state.patient.guardianName ? `Through ${state.patient.guardianName}` : '')].filter(Boolean).join(' · ');
      replaceChildren(patientBox,
        h('span', { class: 'field-label' }, 'Patient'),
        h('div', { class: 'pick-row', style: 'border-color: var(--color-border); background: var(--color-surface-muted); cursor: default' },
          h('span', { class: 'avatar' }, initials(state.patient.fullName)),
          h('span', { style: 'flex: 1; min-width: 0' },
            h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, state.patient.fullName),
            h('span', { class: 'text-caption text-muted' }, sub)),
          !moving && !patient ? h('button', { class: 'btn-link', type: 'button', onclick: () => { state.patient = null; renderPatient(); } }, 'Change') : null));
      return;
    }
    const results = h('div', { style: 'display: flex; flex-direction: column; max-height: 220px; overflow-y: auto' });
    const search = h('input', { class: 'input', type: 'search', id: 'booking-patient', placeholder: 'Name or phone', autocomplete: 'off' });
    let timer;
    const find = async () => {
      try {
        const page = await api.get('/patients', { searchTerm: search.value.trim(), pageNumber: 1, pageSize: 6 });
        replaceChildren(results, page.items.length ? page.items.map((candidate) => h('button', {
          class: 'pick-row', type: 'button',
          onclick: () => { state.patient = candidate; markDirty(); renderPatient(); },
        }, h('span', { class: 'avatar' }, initials(candidate.fullName)),
          h('span', { style: 'flex: 1; min-width: 0; text-align: start' },
            h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, candidate.fullName),
            h('span', { class: 'text-caption text-muted' }, `#${candidate.id} · ${candidate.phoneNumber || `Through ${candidate.guardianName || 'the guardian'}`}`))))
          : h('p', { class: 'text-small text-secondary', style: 'padding: var(--space-2) 0' }, 'No patient matches.'));
      } catch (error) {
        replaceChildren(results, h('p', { class: 'text-small text-secondary' }, error.message));
      }
    };
    search.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(find, 300); });
    search.addEventListener('keydown', (event) => { if (event.key === 'Enter') event.preventDefault(); });
    replaceChildren(patientBox,
      h('label', { class: 'field-label', for: 'booking-patient' }, 'Patient', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
      search, results,
      h('p', { class: 'field-help' }, 'Not registered yet? ', h('a', { href: 'patient-form.html' }, 'Register a new patient')));
    find();
  };

  // --- dentist, length, day ---
  const dentistSelect = h('select', { class: 'select', id: 'booking-dentist' },
    dentists.map((dentist) => h('option', { value: dentist.id, selected: dentist.id === state.dentistId }, dentist.fullName)));
  const lengthSelect = h('select', { class: 'select', id: 'booking-length' });
  const daySelect = h('select', { class: 'select', id: 'booking-day' });
  const timesBox = h('div', { class: 'field', dataset: { field: 'startTime' } });
  const reasonInput = h('textarea', { class: 'textarea', id: 'booking-reason', rows: 3, maxlength: 500, placeholder: 'For example: check-up, tooth pain' }, state.reason);
  reasonInput.addEventListener('input', markDirty);
  const formError = h('div', { role: 'alert' });

  const slotMinutes = () => (state.hours && state.hours.appointmentSlotMinutes) || 30;
  const worksOn = (isoDate) => state.hours && state.hours.workingDays.some((day) => day.dayOfWeek === weekdayOf(isoDate));

  function renderLength() {
    const slot = slotMinutes();
    replaceChildren(lengthSelect, [1, 2, 3].map((n) => {
      const minutes = n * slot;
      const label = minutes < 60 ? `${minutes} min` : minutes % 60 ? `${Math.floor(minutes / 60)} h ${minutes % 60}` : `${minutes / 60} hour${minutes > 60 ? 's' : ''}`;
      return h('option', { value: n, selected: n === state.lengthSlots }, label);
    }));
  }
  function renderDays() {
    const today = todayIso();
    const options = [];
    // keep the appointment's own day in the list when moving one that is far ahead
    const first = today;
    for (let k = 0; k < DAYS_OFFERED; k += 1) {
      const day = addDays(first, k);
      const off = !worksOn(day);
      options.push(h('option', { value: day, selected: day === state.date, disabled: off },
        `${formatShortDate(day)}${day === today ? ' · today' : ''}${off ? ' · off' : ''}`));
    }
    if (state.date >= addDays(first, DAYS_OFFERED)) {
      options.push(h('option', { value: state.date, selected: true }, formatShortDate(state.date)));
    }
    replaceChildren(daySelect, options);
  }

  let timesRequest = 0;
  async function renderTimes() {
    const request = ++timesRequest;
    replaceChildren(timesBox, h('span', { class: 'field-label' }, 'Free times', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
      h('div', { class: 'skeleton', style: 'height: 36px; width: 60%' }));
    let free;
    try {
      free = worksOn(state.date) ? await api.get(`/dentists/${state.dentistId}/available-slots`, { date: state.date }) : [];
    } catch (error) {
      if (request !== timesRequest) return;
      replaceChildren(timesBox, h('span', { class: 'field-label' }, 'Free times'), h('p', { class: 'field-help' }, error.message));
      return;
    }
    if (request !== timesRequest) return;
    // when moving, the appointment's own time counts as free
    if (moving && state.dentistId === appointment.dentistId && state.date === appointment.date) {
      const slot = slotMinutes();
      for (let t = toMinutes(appointment.startTime); t < toMinutes(appointment.endTime); t += slot) {
        if (!isPast(state.date, t)) free.push({ startTime: toTime(t), endTime: toTime(t + slot) });
      }
    }
    const starts = startsFor(free, state.lengthSlots);
    if (state.start !== null && !starts.includes(state.start)) state.start = null;

    const label = h('span', { class: 'field-label', id: 'booking-times-label' }, 'Free times', h('span', { class: 'required', 'aria-hidden': 'true' }, '*'));
    if (starts.length) {
      replaceChildren(timesBox, label, h('div', { class: 'chip-row', role: 'group', 'aria-labelledby': 'booking-times-label' },
        starts.map((start) => h('button', {
          class: 'chip chip-time', type: 'button', 'aria-pressed': String(start === state.start),
          onclick: (event) => {
            state.start = start;
            markDirty();
            timesBox.querySelectorAll('.chip-time').forEach((chip) => chip.setAttribute('aria-pressed', 'false'));
            event.currentTarget.setAttribute('aria-pressed', 'true');
            timesBox.classList.remove('has-error');
            timesBox.querySelector('.field-error')?.remove();
          },
        }, formatTime(toTime(start))))));
      return;
    }
    const banner = h('div', { class: 'banner banner-neutral' }, h('span', { class: 'banner-text' },
      worksOn(state.date) ? `No free times on ${formatShortDate(state.date)}.` : `${dentistName()} doesn't work on ${weekdayOf(state.date)}s.`));
    replaceChildren(timesBox, label, banner);
    const next = await findNextFree(request);
    if (next && request === timesRequest) {
      banner.append(h('button', { class: 'btn-link', type: 'button', onclick: () => { state.date = next; renderDays(); renderTimes(); } }, `Next free: ${formatShortDate(next)}`));
    }
  }
  async function findNextFree(request) {
    for (let k = 1; k <= NEXT_FREE_LOOKAHEAD; k += 1) {
      const day = addDays(state.date, k);
      if (!worksOn(day)) continue;
      try {
        const free = await api.get(`/dentists/${state.dentistId}/available-slots`, { date: day });
        if (request !== timesRequest) return null;
        if (startsFor(free, state.lengthSlots).length) return day;
      } catch {
        return null;
      }
    }
    return null;
  }
  const dentistName = () => (dentists.find((dentist) => dentist.id === state.dentistId) || {}).fullName || 'The dentist';

  async function loadDentistHours() {
    try {
      state.hours = await loadWorkingHours(state.dentistId);
    } catch (error) {
      state.hours = { appointmentSlotMinutes: 30, workingDays: [] };
      showToast(error.message, { type: 'error' });
    }
    if (!state.hours.workingDays.length) {
      replaceChildren(timesBox, h('div', { class: 'banner banner-warning' }, h('span', { class: 'banner-text' }, `${dentistName()} hasn't set working hours yet.`)));
    }
    renderLength();
    renderDays();
    if (state.hours.workingDays.length) renderTimes();
  }

  dentistSelect.addEventListener('change', () => { state.dentistId = Number(dentistSelect.value); state.start = null; markDirty(); loadDentistHours(); });
  lengthSelect.addEventListener('change', () => { state.lengthSlots = Number(lengthSelect.value); markDirty(); renderTimes(); });
  daySelect.addEventListener('change', () => { state.date = daySelect.value; state.start = null; markDirty(); renderTimes(); });

  const labelled = (id, text, control, required = false) => h('div', { class: 'field' },
    h('label', { class: 'field-label', for: id }, text, required ? h('span', { class: 'required', 'aria-hidden': 'true' }, '*') : null), control);

  const form = h('form', { novalidate: true, style: 'display: flex; flex-direction: column; gap: var(--space-5)' },
    h('p', { class: 'text-small text-secondary', style: 'margin-top: calc(-1 * var(--space-2))' },
      moving ? 'Pick the new day and time. The patient gets a message.' : 'Booked by reception, so it is approved straight away.'),
    formError,
    patientBox,
    h('div', { class: 'form-grid', style: 'display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: var(--space-3)' },
      labelled('booking-dentist', 'Dentist', dentistSelect, true),
      labelled('booking-length', 'Length', lengthSelect)),
    labelled('booking-day', 'Day', daySelect, true),
    timesBox,
    labelled('booking-reason', 'Reason', reasonInput),
    h('p', { class: 'text-small text-secondary' },
      moving ? 'Reminders move with it: 24 hours and 1 hour before the new time.' : 'The patient gets a reminder 24 hours and 1 hour before.'));

  const saveButton = h('button', { class: 'btn btn-primary', type: 'submit' }, moving ? 'Move appointment' : 'Book');
  saveButton.setAttribute('form', 'booking-form');
  form.id = 'booking-form';

  const drawer = openDrawer({
    title: moving ? `Move ${appointment.patientName}'s appointment` : 'Book appointment',
    body: [form],
    isDirty: () => dirty,
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'), saveButton],
  });

  const showError = (box, message) => {
    box.classList.add('has-error');
    box.querySelector('.field-error')?.remove();
    box.append(h('p', { class: 'field-error', role: 'alert' }, icon('alert-circle', { size: 'sm' }), message));
  };

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    replaceChildren(formError);
    let missing = false;
    if (!state.patient) { showError(patientBox, 'Pick the patient.'); missing = true; }
    if (state.start === null) { showError(timesBox, 'Pick a time.'); missing = true; }
    if (missing) return;

    const body = {
      dentistId: state.dentistId,
      date: state.date,
      startTime: toTime(state.start),
      endTime: toTime(state.start + state.lengthSlots * slotMinutes()),
      reason: reasonInput.value.trim() || null,
    };
    saveButton.classList.add('is-loading');
    saveButton.disabled = true;
    try {
      const saved = moving
        ? await api.put(`/appointments/${appointment.id}`, body)
        : await api.post('/appointments', { ...body, patientId: state.patient.id, status: 'Approved' });
      dirty = false;
      drawer.close();
      showToast(moving
        ? `Moved to ${formatShortDate(saved.date)}, ${formatTime(saved.startTime)}`
        : `${saved.patientName} booked for ${formatShortDate(saved.date)}, ${formatTime(saved.startTime)}`);
      onSaved && onSaved(saved);
    } catch (error) {
      if (error.status === 409) {
        replaceChildren(formError, h('div', { class: 'banner banner-warning' }, icon('alert-triangle'), h('span', { class: 'banner-text' }, 'This time was just booked. Pick another one.')));
        state.start = null;
        renderTimes();
      } else {
        replaceChildren(formError, h('div', { class: 'banner banner-danger' }, icon('alert-circle'), h('span', { class: 'banner-text' }, error.message)));
      }
    } finally {
      saveButton.classList.remove('is-loading');
      saveButton.disabled = false;
    }
  });

  renderPatient();
  loadDentistHours();
}

// ---------- Details panel ----------
export function openAppointmentDrawer(appointment, { onChanged, onMove, patientLink = true } = {}) {
  const a = appointment;
  const canComplete = a.date <= todayIso();
  const note = a.rejectionReason || a.cancellationReason;

  const changeStatus = async (newStatus, reason, button, message) => {
    if (button) { button.classList.add('is-loading'); button.disabled = true; }
    try {
      await api.post(`/appointments/${a.id}/status`, { newStatus, reason });
      drawer.close();
      showToast(message);
      onChanged && onChanged();
    } catch (error) {
      showToast(error.message, { type: 'error' });
      if (button) { button.classList.remove('is-loading'); button.disabled = false; }
    }
  };
  const askReason = async (kind) => {
    const reject = kind === 'reject';
    const reason = await reasonDialog({
      title: reject ? `Reject ${a.patientName}'s request?` : `Cancel ${a.patientName}'s appointment?`,
      message: reject
        ? 'The time becomes free again and the patient gets a message with your reason.'
        : 'The time becomes free again, reminders stop, and the patient gets a message with your reason.',
      reasonLabel: 'Reason (the patient sees it)',
      placeholder: reject ? 'For example: the dentist is away that day' : 'For example: the patient called to cancel',
      confirmLabel: reject ? 'Reject request' : 'Cancel appointment',
      cancelLabel: 'Go back',
      tone: 'danger',
    });
    if (reason !== null) changeStatus(reject ? 'Rejected' : 'Cancelled', reason, null, reject ? 'Request rejected' : 'Appointment cancelled');
  };

  const actions = [];
  if (a.status === 'Pending') {
    actions.push(
      h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => askReason('reject') }, 'Reject'),
      h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => { drawer.close(); onMove && onMove(a); } }, 'Move'),
      h('button', { class: 'btn btn-approve', type: 'button', onclick: (event) => changeStatus('Approved', null, event.currentTarget, `Approved · ${a.patientName} gets a message`) }, 'Approve'));
  } else if (a.status === 'Approved') {
    actions.push(
      h('button', { class: 'btn btn-ghost-danger', type: 'button', style: 'margin-inline-end: auto', onclick: () => askReason('cancel') }, 'Cancel appointment'),
      h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => { drawer.close(); onMove && onMove(a); } }, 'Move'),
      h('button', {
        class: 'btn btn-primary', type: 'button', disabled: !canComplete,
        title: canComplete ? null : `It can be marked completed from ${formatShortDate(a.date)}.`,
        onclick: (event) => changeStatus('Completed', null, event.currentTarget, 'Marked completed'),
      }, 'Mark completed'));
  } else {
    actions.push(h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Close'));
  }

  const row = (term, value) => [h('dt', {}, term), h('dd', {}, value)];
  const drawer = openDrawer({
    title: a.status === 'Pending' ? 'Appointment request' : 'Appointment',
    actions,
    body: [h('div', { style: 'display: flex; flex-direction: column; align-items: flex-start; gap: var(--space-5)' },
      statusBadge(a.status),
      h('div', { style: 'display: flex; align-items: center; gap: var(--space-3); align-self: stretch' },
        h('span', { class: 'avatar avatar-lg' }, initials(a.patientName)),
        h('div', { style: 'flex: 1; min-width: 0' },
          patientLink
            ? h('a', { href: `patient.html?id=${a.patientId}`, style: 'font-size: var(--text-h3-size); font-weight: var(--weight-semibold); color: var(--color-text-heading); text-decoration: none' }, a.patientName)
            : h('span', { style: 'font-size: var(--text-h3-size); font-weight: var(--weight-semibold); color: var(--color-text-heading)' }, a.patientName),
          h('div', { class: 'text-small text-muted' }, `#${a.patientId}`)),
        patientLink ? h('a', { class: 'btn btn-secondary btn-sm', href: `patient.html?id=${a.patientId}` }, 'Open record') : null),
      h('dl', { class: 'details', style: 'align-self: stretch' },
        row('When', whenText(a)),
        row('Dentist', a.dentistName),
        row('Reason', a.reason || '—'),
        row('Booked', formatDateTime(a.createdAt)),
        note ? row(a.status === 'Rejected' ? 'Rejected because' : 'Cancelled because', note) : null),
      a.status === 'Pending'
        ? h('div', { class: 'banner banner-warning' }, icon('alert-triangle'), h('span', { class: 'banner-text' }, 'Requested in the patient app. The time is held until you approve or reject it.'))
        : null,
      a.status === 'Approved'
        ? h('p', { class: 'text-small text-secondary' }, canComplete
          ? 'The patient gets a reminder 24 hours and 1 hour before.'
          : `The patient gets a reminder 24 hours and 1 hour before. It can be marked completed from ${formatShortDate(a.date)}.`)
        : null)],
  });
  return drawer;
}
