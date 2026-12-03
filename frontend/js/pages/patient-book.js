// patient-book.js — Book appointment (docs/SCREENS.md §3 #2). Wave 5 of phase 4.
// Design: "Wave 5 · Book appointment (patient, phone)" board in the Diclin prototype canvas.
// Page address: patient/book.html[?dentistId=3&patientId=12]  ("Change time" passes both)
// API: GET /patients/me/family, GET /dentists, GET /dentists/{id}/working-hours,
//      GET /dentists/{id}/available-slots?date=, GET /appointments/mine (last dentist), POST /appointments/requests.
//
// Rules shown in the UI (the backend checks them again):
//   - the request is "Waiting for approval" until the clinic confirms it (the patient gets a message)
//   - only free times are offered: working hours minus bookings minus past times
//   - days the dentist doesn't work are greyed out; a fully booked day offers the next free day
//   - 409 "time was just booked" → message + the free times reload
//
// ─ Value reference ─
// DAYS_OFFERED     = how many days the strip shows (the backend allows up to 90 days ahead)
// NEXT_FREE_DAYS   = how far "Next free" looks forward
// state.forId      = patient the request is for (me or a dependent)
// state.day        = picked "yyyy-MM-dd"; state.time = picked "HH:mm:ss" or null

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatShortDate, formatTime, todayIso } from '../core/format.js';
import { renderPatientShell } from '../shell/patient-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { showLoadError } from '../ui/states.js';
import { showToast } from '../ui/toast.js';
import { addDays, loadDentists, loadWorkingHours, weekdayOf } from '../ui/appointments.js';
import { loadFamily } from '../ui/patient.js';

const user = await requireRole(['Patient']);
renderPatientShell({ user, active: 'book' });

const DAYS_OFFERED = 28;
const NEXT_FREE_DAYS = 21;
const params = new URLSearchParams(location.search);
const box = document.getElementById('book');
const state = { forId: null, dentistId: null, day: null, time: null };
let family = [];
let dentists = [];
let workingDays = new Set();
let slotsRequest = 0;
let autoAdvance = true; // the first day the page picks by itself moves on to the next free day when it is full

const firstName = (fullName) => fullName.split(/\s+/)[0];
const dayText = (isoDate) => (isoDate === todayIso() ? `Today, ${formatShortDate(isoDate)}` : formatShortDate(isoDate));
const fetchSlots = (date) => api.get(`/dentists/${state.dentistId}/available-slots`, { date });

async function start() {
  replaceChildren(box, h('div', { class: 'skeleton', style: 'height: 360px' }));
  let lastDentistId = null;
  try {
    const [familyResult, dentistsResult, lastPage] = await Promise.all([
      loadFamily(),
      loadDentists(),
      api.get('/appointments/mine', { pageNumber: 1, pageSize: 1, sortBy: 'date', sortDescending: true }).catch(() => ({ items: [] })),
    ]);
    family = familyResult;
    dentists = dentistsResult.filter((dentist) => dentist.isActive !== false);
    if (lastPage.items[0]) lastDentistId = lastPage.items[0].dentistId;
  } catch (error) {
    showLoadError(box, error, start);
    return;
  }
  if (!dentists.length) {
    replaceChildren(box, h('div', { class: 'banner banner-info' }, icon('info-circle'), h('span', { class: 'banner-text' }, 'Online booking is not open yet. Please call the clinic.')));
    return;
  }
  const wantedPatient = Number(params.get('patientId'));
  state.forId = family.some((member) => member.patientId === wantedPatient) ? wantedPatient : family[0].patientId;
  const wantedDentist = Number(params.get('dentistId')) || lastDentistId;
  state.dentistId = dentists.some((dentist) => dentist.id === wantedDentist) ? wantedDentist : dentists[0].id;
  buildForm(lastDentistId);
}

function buildForm(lastDentistId) {
  // --- For (only with dependents) ---
  const forGroup = family.length > 1
    ? h('div', { class: 'field' }, h('span', { class: 'field-label' }, 'For'),
      h('div', { class: 'chip-row', role: 'group', 'aria-label': 'For' }, family.map((member) => {
        const chip = h('button', { class: 'chip chip-person', type: 'button', 'aria-pressed': String(member.patientId === state.forId) },
          member.isSelf ? 'Me' : `${firstName(member.fullName)} (${member.age})`);
        chip.addEventListener('click', () => {
          state.forId = member.patientId;
          chip.parentElement.querySelectorAll('.chip').forEach((other) => other.setAttribute('aria-pressed', String(other === chip)));
          updateSummary();
        });
        return chip;
      })))
    : null;

  // --- Dentist ---
  const dentistSelect = h('select', { class: 'select', id: 'book-dentist', name: 'dentistId' },
    dentists.map((dentist) => h('option', { value: dentist.id, selected: dentist.id === state.dentistId },
      `${dentist.fullName}${dentist.id === lastDentistId ? ' · you saw them last' : dentist.specialization ? ` · ${dentist.specialization}` : ''}`)));
  dentistSelect.addEventListener('change', () => { state.dentistId = Number(dentistSelect.value); state.time = null; state.day = null; autoAdvance = true; loadDays(); });

  const daysStrip = h('div', { class: 'day-strip day-strip-scroll', role: 'group', 'aria-label': 'Day' });
  const timesTitle = h('span', { class: 'field-label', id: 'times-title' }, 'Free times');
  const timesBox = h('div', { 'aria-labelledby': 'times-title' });
  const reason = h('textarea', { class: 'textarea', id: 'book-reason', name: 'reason', rows: 2, maxlength: 500, placeholder: 'For example: tooth pain, check-up' });
  const summary = h('div', { class: 'book-summary', 'aria-live': 'polite' });
  const sendButton = h('button', { class: 'btn btn-primary btn-block', type: 'submit' }, 'Send request');

  const form = h('form', { novalidate: true, class: 'section', style: 'gap: var(--space-4)' },
    forGroup,
    h('div', { class: 'field', dataset: { field: 'dentistId' } }, h('label', { class: 'field-label', for: 'book-dentist' }, 'Dentist'), dentistSelect),
    h('div', { class: 'field', dataset: { field: 'date' } },
      h('div', { style: 'display: flex; justify-content: space-between; align-items: baseline' },
        h('span', { class: 'field-label' }, 'Day'), h('span', { class: 'text-caption text-muted' }, 'Next 4 weeks')),
      daysStrip),
    h('div', { class: 'field', dataset: { field: 'startTime' } }, timesTitle, timesBox),
    h('div', { class: 'field', dataset: { field: 'reason' } }, h('label', { class: 'field-label', for: 'book-reason' }, 'Reason (optional)'), reason),
    summary,
    sendButton);
  form.addEventListener('input', () => clearFieldErrors(form));
  replaceChildren(box, form);

  function updateSummary() {
    const dentist = dentists.find((item) => item.id === state.dentistId);
    const person = family.find((member) => member.patientId === state.forId);
    const forText = !person || person.isSelf ? 'you' : firstName(person.fullName);
    summary.textContent = state.time
      ? `${dentist.fullName} · ${dayText(state.day)} at ${formatTime(state.time)} · for ${forText}. The clinic confirms it.`
      : 'Pick a time to send the request.';
  }

  async function loadDays() {
    replaceChildren(daysStrip, h('div', { class: 'skeleton', style: 'height: 52px; width: 100%' }));
    try {
      const hours = await loadWorkingHours(state.dentistId);
      workingDays = new Set((hours.workingDays || []).map((day) => day.dayOfWeek));
    } catch (error) {
      showLoadError(daysStrip, error, loadDays);
      return;
    }
    const today = todayIso();
    const days = Array.from({ length: DAYS_OFFERED }, (_, index) => addDays(today, index));
    if (!state.day || !workingDays.has(weekdayOf(state.day))) state.day = days.find((day) => workingDays.has(weekdayOf(day))) || today;
    replaceChildren(daysStrip, days.map((day) => {
      const off = !workingDays.has(weekdayOf(day));
      const [, , dayNumber] = day.split('-');
      return h('button', {
        class: `day-strip-btn${off ? ' is-off' : ''}`, type: 'button', disabled: off,
        'aria-pressed': String(day === state.day), 'aria-label': `${formatShortDate(day)}${off ? ', closed' : ''}`, dataset: { day },
        onclick: () => { autoAdvance = false; pickDay(day); },
      }, h('span', {}, day === today ? 'Today' : weekdayOf(day).slice(0, 3)), h('b', {}, String(Number(dayNumber))));
    }));
    if (!workingDays.size) {
      replaceChildren(timesBox, h('p', { class: 'text-small text-secondary' }, 'This dentist has no working hours yet. Pick another dentist.'));
      updateSummary();
      return;
    }
    pickDay(state.day);
  }

  function pickDay(day) {
    state.day = day;
    state.time = null;
    daysStrip.querySelectorAll('.day-strip-btn').forEach((button) => button.setAttribute('aria-pressed', String(button.dataset.day === day)));
    const current = daysStrip.querySelector(`[data-day="${day}"]`);
    if (current) current.scrollIntoView({ block: 'nearest', inline: 'nearest' });
    loadTimes();
  }

  async function loadTimes() {
    const request = ++slotsRequest;
    timesTitle.textContent = `Free times · ${dayText(state.day)}`;
    replaceChildren(timesBox, h('div', { class: 'skeleton', style: 'height: 88px' }));
    updateSummary();
    let slots;
    try {
      slots = await fetchSlots(state.day);
    } catch (error) {
      if (request === slotsRequest) showLoadError(timesBox, error, loadTimes);
      return;
    }
    if (request !== slotsRequest) return;
    if (slots.length) {
      replaceChildren(timesBox, h('div', { class: 'time-grid' }, slots.map((slot) => h('button', {
        class: 'chip chip-time', type: 'button', 'aria-pressed': 'false', dataset: { time: slot.startTime },
        onclick: (event) => {
          state.time = slot.startTime;
          timesBox.querySelectorAll('.chip-time').forEach((chip) => chip.setAttribute('aria-pressed', String(chip === event.currentTarget)));
          clearFieldErrors(form);
          updateSummary();
        },
      }, formatTime(slot.startTime)))));
      return;
    }
    if (autoAdvance) {
      autoAdvance = false;
      const free = await findNextFree(state.day, request);
      if (request !== slotsRequest) return;
      if (free) { pickDay(free); return; }
    }
    const next = h('span', {}, 'Looking for the next free day…');
    replaceChildren(timesBox, h('div', { class: 'card', style: 'text-align: center' },
      h('div', { style: 'font-weight: var(--weight-semibold); color: var(--color-text-heading)' }, 'Fully booked'),
      h('div', { class: 'text-small text-secondary', style: 'margin-top: var(--space-1)' }, 'Try another day. ', next)));
    const free = await findNextFree(state.day, request);
    if (request !== slotsRequest) return;
    replaceChildren(next, free
      ? ['Next free: ', h('button', { class: 'btn-link', type: 'button', onclick: () => pickDay(free) }, formatShortDate(free))]
      : 'No free time in the next three weeks. Please call the clinic.');
  }

  async function findNextFree(fromDay, request) {
    const last = addDays(todayIso(), DAYS_OFFERED - 1);
    for (let index = 1; index <= NEXT_FREE_DAYS; index += 1) {
      const day = addDays(fromDay, index);
      if (day > last || request !== slotsRequest) return null;
      if (!workingDays.has(weekdayOf(day))) continue;
      try {
        if ((await fetchSlots(day)).length) return day;
      } catch { return null; }
    }
    return null;
  }

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    if (!state.time) { showFieldErrors(form, { startTime: 'Pick a time.' }); return; }
    const person = family.find((member) => member.patientId === state.forId);
    try {
      const saved = await withLoading(sendButton, () => api.post('/appointments/requests', {
        patientId: person && !person.isSelf ? person.patientId : null,
        dentistId: state.dentistId,
        date: state.day,
        startTime: state.time,
        reason: reason.value.trim() || null,
      }));
      const forText = !person || person.isSelf ? 'you' : firstName(person.fullName);
      replaceChildren(box, h('div', { class: 'card success-card', role: 'status' },
        h('strong', { style: 'font-weight: var(--weight-semibold)' }, 'Request sent'),
        h('span', { class: 'text-small' }, `${saved.dentistName}, ${dayText(saved.date)} at ${formatTime(saved.startTime)}, for ${forText}. The clinic confirms it and you get a message. Until then it shows as "Waiting for approval".`),
        h('a', { class: 'btn btn-secondary', href: 'appointments.html' }, 'See my appointments')));
      showToast('Request sent');
    } catch (error) {
      if (error.status === 409) {
        showToast(error.message || 'That time was just booked. Pick another one.', { type: 'error' });
        loadTimes();
        return;
      }
      if (!showFieldErrors(form, error.fields || {})) showFieldErrors(form, { _form: error.message });
    }
  });

  loadDays();
}

start();
