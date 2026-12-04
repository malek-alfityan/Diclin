// working-hours.js — "My working hours" (docs/en/SCREENS.md §4 #15). Dentists (head dentists too).
// Opened from the avatar menu, not the sidebar (set once, changed rarely).
// API: GET /dentists/me/working-hours, PUT /dentists/me/working-hours.
//
// Rules from the backend (DentistScheduleService, BookingRules):
//   - one row per working day; a day that isn't sent is a day off
//   - appointment length 10–240 minutes
//   - the week starts on Saturday
//   - the save replaces the whole week
//
// ─ Value reference ─
// DAYS        = the week in the clinic's order, Saturday first (backend DayOfWeek names)
// saved       = the schedule as last loaded / saved (for "Undo changes" and the unsaved warning)
// dayRows     = per day: { works checkbox, start input, end input, row element }
// dirty       = true after any edit until the next save → warns before leaving the page

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { field, showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { showLoadError } from '../ui/states.js';

const user = await requireRole(['Dentist']);
renderStaffShell({ user, active: null });

const DAYS = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];
const DEFAULT_START = '09:00';
const DEFAULT_END = '17:00';
const form = document.getElementById('hours-form');
const slotCard = document.getElementById('slot-card');
const daysCard = document.getElementById('days-card');
const saveButton = document.getElementById('save-button');
const dayRows = {};
let saved = null;
let dirty = false;

const toHHmm = (time) => (time ? time.slice(0, 5) : '');

function buildForm() {
  replaceChildren(slotCard,
    field({ name: 'appointmentSlotMinutes', label: 'Appointment length (minutes)', type: 'number', required: true,
      help: 'Between 10 and 240. Free times are offered in steps of this length.' }));
  const slotInput = slotCard.querySelector('input');
  slotInput.min = '10'; slotInput.max = '240'; slotInput.step = '5';
  slotInput.style.maxWidth = '160px';

  replaceChildren(daysCard, DAYS.map((day) => {
    const works = h('input', { type: 'checkbox', 'aria-label': `Works on ${day}` });
    const start = h('input', { class: 'input', type: 'time', step: '300', 'aria-label': `${day} start` });
    const end = h('input', { class: 'input', type: 'time', step: '300', 'aria-label': `${day} end` });
    const times = h('div', { class: 'day-times' }, start, h('span', { class: 'text-secondary' }, 'to'), end);
    const off = h('span', { class: 'day-off' }, 'Day off');
    const row = h('div', { class: 'day-row field', dataset: { field: `day-${day}` } },
      h('label', { class: 'check' }, works, h('span', { style: 'font-weight: var(--weight-medium)' }, day)),
      h('div', {}, times, off));
    const refresh = () => { times.hidden = !works.checked; off.hidden = works.checked; };
    works.addEventListener('change', () => {
      if (works.checked && !start.value) { start.value = DEFAULT_START; end.value = DEFAULT_END; }
      refresh();
    });
    dayRows[day] = { works, start, end, row, refresh };
    return row;
  }));
}

function fill(schedule) {
  form.appointmentSlotMinutes.value = String(schedule.appointmentSlotMinutes || 30);
  DAYS.forEach((day) => {
    const saved = schedule.workingDays.find((workingDay) => workingDay.dayOfWeek === day);
    const row = dayRows[day];
    row.works.checked = Boolean(saved);
    row.start.value = saved ? toHHmm(saved.startTime) : '';
    row.end.value = saved ? toHHmm(saved.endTime) : '';
    row.refresh();
  });
  dirty = false;
  clearFieldErrors(form);
}

async function load() {
  try {
    saved = await api.get('/dentists/me/working-hours');
    buildForm();
    fill(saved);
  } catch (error) {
    showLoadError(form, error, load);
  }
}

form.addEventListener('input', () => { dirty = true; clearFieldErrors(form); });
form.addEventListener('change', () => { dirty = true; });
document.getElementById('reset-button').addEventListener('click', () => { if (saved) fill(saved); });
window.addEventListener('beforeunload', (event) => { if (dirty) event.preventDefault(); });

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const errors = {};
  const slot = Number(form.appointmentSlotMinutes.value);
  if (!Number.isInteger(slot) || slot < 10 || slot > 240) errors.appointmentSlotMinutes = 'Enter a whole number of minutes from 10 to 240.';

  const workingDays = [];
  DAYS.forEach((day) => {
    const row = dayRows[day];
    if (!row.works.checked) return;
    if (!row.start.value || !row.end.value) { errors[`day-${day}`] = `Enter a start and end time for ${day}.`; return; }
    if (row.end.value <= row.start.value) { errors[`day-${day}`] = `${day}: the end time must be after the start time.`; return; }
    workingDays.push({ dayOfWeek: day, startTime: row.start.value, endTime: row.end.value });
  });
  if (Object.keys(errors).length) { showFieldErrors(form, errors); return; }

  try {
    await withLoading(saveButton, () => api.put('/dentists/me/working-hours', { appointmentSlotMinutes: slot, workingDays }));
    saved = { appointmentSlotMinutes: slot, workingDays };
    dirty = false;
    showToast(workingDays.length ? 'Working hours saved' : 'Saved: no working days, so no one can book you');
  } catch (error) {
    if (!showFieldErrors(form, error.fields)) showFieldErrors(form, { _form: error.message });
  }
});

load();
