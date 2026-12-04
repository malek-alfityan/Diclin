// queue.js — dialogs and helpers shared by the Queue board and My day (docs/en/SCREENS.md §4 #8, #9).
// Design: "Wave 4 · Queue" and "Wave 4 · My day" boards in the Diclin prototype canvas.
// Used by: queue.html, my-day.html.
// API: POST /queue/delay-notice, POST /queue/tickets/{id}/call, PUT /queue/tickets/{id}/estimate.
//
//   delayNoticeDialog({ dentists, dentistId })     → "running late" message to that dentist's patients
//   callDialog(ticket, rooms)                       → pick a free room, call the patient (true when done)
//   estimateDialog(ticket)                          → dentist sets how long the case takes
//
// ─ Value reference ─
// DELAYS        = choices for "Late by" (the backend allows 5–240 minutes)
// LENGTHS       = choices for a case length (the backend allows 5–480 minutes)
// minutesAgo()  = whole minutes since a UTC moment
// clock()       = UTC moment → local "10:14"

import { api } from '../core/api.js';
import { h } from './dom.js';
import { formDialog } from './dialog.js';
import { field } from './forms.js';
import { showToast } from './toast.js';

export const DELAYS = [10, 15, 30, 45, 60];
export const LENGTHS = [15, 30, 45, 60, 90, 120];
export const lengthLabel = (minutes) => (minutes < 60 ? `${minutes} minutes` : minutes % 60 ? `${Math.floor(minutes / 60)} h ${minutes % 60} min` : `${minutes / 60} hour${minutes > 60 ? 's' : ''}`);

export const minutesAgo = (moment) => Math.max(0, Math.round((Date.now() - new Date(moment).getTime()) / 60000));
export const clock = (moment) => (moment ? new Date(moment).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }) : '');
/** Like clock, but a moment from another day also shows its date: "02:02" today, "1 Jan, 03:00" otherwise. */
export const clockOrDate = (moment) => {
  if (!moment) return '';
  const date = new Date(moment);
  if (date.toDateString() === new Date().toDateString()) return clock(moment);
  return `${date.toLocaleDateString(window.DiclinI18n && window.DiclinI18n.isArabic ? 'ar-JO-u-nu-latn' : 'en-GB', { day: 'numeric', month: 'short' })}, ${clock(moment)}`;
};
/** Wait shown under a waiting patient: "Next in line", "~25 min wait", "~1 h 10 min wait". */
export const waitText = (minutes) => (minutes == null ? '' : minutes <= 0 ? 'Next in line' : minutes < 60 ? `~${minutes} min wait` : `~${Math.floor(minutes / 60)} h ${minutes % 60} min wait`);

/** "Delay notice": dentists = [{ id, fullName }]; a dentist sends for themself (no picker). */
export async function delayNoticeDialog({ dentists, dentistId = null }) {
  const fields = [];
  if (!dentistId) {
    fields.push(field({ name: 'dentistId', label: 'Dentist', required: true, options: dentists.map((dentist) => ({ value: dentist.id, label: dentist.fullName })) }));
  }
  fields.push(field({ name: 'delayMinutes', label: 'Late by', required: true, value: 15, options: DELAYS.map((minutes) => ({ value: minutes, label: lengthLabel(minutes) })) }));
  const message = field({ name: 'message', label: 'Message (optional)', rows: 2, help: 'Goes to everyone still waiting or not here yet for that dentist.' });
  message.querySelector('textarea').setAttribute('maxlength', 300);
  fields.push(message);
  let sent = 0;
  const done = await formDialog({
    title: 'Delay notice',
    message: dentistId ? 'Tell your patients still to come today that you are running late.' : "Tell today's patients of one dentist that they are running late.",
    confirmLabel: 'Send',
    fields,
    onSubmit: async (form) => {
      const result = await api.post('/queue/delay-notice', {
        dentistId: dentistId || Number(form.dentistId.value),
        delayMinutes: Number(form.delayMinutes.value),
        message: form.message.value.trim() || null,
      });
      sent = result.notifiedPatients;
      return true;
    },
  });
  if (done) showToast(sent ? `Delay notice sent to ${sent} patient${sent === 1 ? '' : 's'}` : 'No patients to tell right now');
  return done;
}

/** Pick one of the available rooms and call the patient. Resolves true when called. */
export async function callDialog(ticket, rooms) {
  const free = rooms.filter((room) => room.isActive !== false && room.status === 'Available');
  if (!free.length) { showToast('All rooms are busy. Call opens when a room is ready.', { type: 'error' }); return false; }
  if (free.length === 1) {
    try {
      await api.post(`/queue/tickets/${ticket.id}/call`, { dentalRoomId: free[0].id });
      showToast(`${ticket.patientName} called to ${free[0].name}`);
      return true;
    } catch (error) { showToast(error.message, { type: 'error' }); return false; }
  }
  let roomName = '';
  const done = await formDialog({
    title: `Call ${ticket.patientName}`,
    message: 'Pick the room. The patient\'s app says "Go to" that room.',
    confirmLabel: 'Call',
    fields: [field({ name: 'dentalRoomId', label: 'Room', required: true, options: free.map((room) => ({ value: room.id, label: `${room.name} · Available` })) })],
    onSubmit: async (form) => {
      const room = free.find((candidate) => String(candidate.id) === form.dentalRoomId.value);
      await api.post(`/queue/tickets/${ticket.id}/call`, { dentalRoomId: room.id });
      roomName = room.name;
      return true;
    },
  });
  if (done) showToast(`${ticket.patientName} called to ${roomName}`);
  return done;
}

/** Dentist: how long the case in the room will take (everyone after it gets a better wait time). */
export async function estimateDialog(ticket) {
  const values = LENGTHS.includes(ticket.estimatedMinutes) ? LENGTHS : [...LENGTHS, ticket.estimatedMinutes].sort((a, b) => a - b);
  const done = await formDialog({
    title: `How long will ${ticket.patientName.split(' ')[0]} take?`,
    message: 'The people waiting see a better time.',
    confirmLabel: 'Save',
    fields: [field({ name: 'estimatedMinutes', label: 'Expected length', value: ticket.estimatedMinutes, options: values.map((minutes) => ({ value: minutes, label: lengthLabel(minutes) })) })],
    onSubmit: async (form) => {
      await api.put(`/queue/tickets/${ticket.id}/estimate`, { estimatedMinutes: Number(form.estimatedMinutes.value) });
      return true;
    },
  });
  if (done) showToast('Length saved');
  return done;
}

