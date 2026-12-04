// queue.js — Queue board, the secretary's home page (docs/en/SCREENS.md §4 #8). Wave 4 of phase 4.
// Design: "Wave 4 · Queue (secretary)" board in the Diclin prototype canvas.
// API: GET /queue/board[?dentistId=], GET /dentists, POST /queue/check-in, POST /queue/tickets/{id}/confirm | leave |
//      call | start | done | requeue, PUT /queue/tickets/{id}/position, POST /queue/delay-notice,
//      POST /rooms/{id}/status, invoices through ui/billing.js.
//
// Rules shown in the UI (the backend checks them again):
//   - the board is refreshed after every action and with Refresh (no automatic polling, by design)
//   - "To confirm" = patients who pressed "I've arrived" in the app; the secretary checks they are at the desk
//   - Call needs an Available room; a room is Cleaning (Sterilizing) after Done until someone presses "Room is ready"
//   - "Didn't come" (requeue) works only before Start; Done finishes the case and completes the appointment
//   - moving a patient who has an appointment needs a reason (saved with the user's name)
//   - Leave needs a reason; for a patient with an appointment it can also cancel today's appointment
//   - a walk-in goes at the end, right after a patient, or at a time of today
//   - Finished today shows the invoice state so the patient can pay before leaving
//
// ─ Value reference ─
// board          = QueueBoardDto { pendingConfirmations, inQueue, notArrivedYet, finished, rooms }
// state.dentistId= null (everyone) or one dentist's id (chips above the rooms)
// IN_ROOM        = ticket statuses shown under "In rooms"
// LATE_AFTER     = minutes after the start time when "Not here yet" turns red

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatMoney, formatTime, initials } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { confirmDialog, formDialog } from '../ui/dialog.js';
import { field, showFieldErrors, withLoading } from '../ui/forms.js';
import { openDrawer } from '../ui/drawer.js';
import { showToast } from '../ui/toast.js';
import { showLoadError } from '../ui/states.js';
import { loadDentists } from '../ui/appointments.js';
import { openInvoiceDrawer, openTodaysServicesDrawer } from '../ui/billing.js';
import { callDialog, clock, clockOrDate, delayNoticeDialog, lengthLabel, LENGTHS, minutesAgo, waitText } from '../ui/queue.js';

const user = await requireRole(['Secretary', 'Admin', 'Dentist']);
renderStaffShell({ user, active: 'queue' });

const IN_ROOM = ['Called', 'InService'];
const LATE_AFTER = 15;
const ownOnly = user.role === 'Dentist' && !user.isHeadDentist; // a dentist sees only their own patients
const state = { dentistId: null };
let board = null;
let dentists = [];

const roomsBox = document.getElementById('rooms');
const boardBox = document.getElementById('board');
const chipsBox = document.getElementById('dentist-chips');

// ---------- Header ----------
document.getElementById('refresh').addEventListener('click', () => load());
document.getElementById('page-actions').append(
  h('button', { class: 'btn btn-secondary', type: 'button', onclick: async () => { if (await delayNoticeDialog({ dentists, dentistId: ownOnly ? user.dentistId : null })) load(); } }, icon('clock'), 'Delay notice'),
  h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openCheckIn() }, icon('door-enter'), 'Check in walk-in'));

const shortName = (name) => name.replace(/^Dr\.?\s*/i, '');
const nowMinutes = () => { const now = new Date(); return now.getHours() * 60 + now.getMinutes(); };
const toMinutes = (time) => { const [hours, minutes] = time.split(':').map(Number); return hours * 60 + minutes; };

function personCell(ticket, extra = []) {
  return h('div', { class: 'q-main' },
    h('span', { class: 'avatar' }, initials(ticket.patientName)),
    h('div', { style: 'min-width: 0' },
      h('a', { class: 'q-name', href: `patient.html?id=${ticket.patientId}` }, ticket.patientName),
      h('div', { class: 'q-sub' }, extra)));
}

function section(title, count, body, { action = null, note = null } = {}) {
  return h('section', { class: 'card q-section' },
    h('div', { class: 'card-header' },
      h('h2', {}, title, count != null ? h('span', { class: 'tab-count' }, count) : null, note ? h('span', { class: 'text-small text-secondary', style: 'font-weight: var(--weight-regular)' }, note) : null),
      action),
    body);
}

const emptyRow = (text, action = null) => h('div', { class: 'q-empty' }, h('p', {}, text), action);

/** Runs an action on a button, then reloads the board. */
async function run(button, work, message) {
  try {
    await withLoading(button, work);
    if (message) showToast(message);
  } catch (error) {
    showToast(error.message, { type: 'error' });
  }
  load();
}
const actionButton = (label, tone, onclick, extra = {}) => h('button', { class: `btn btn-sm ${tone}`, type: 'button', onclick, ...extra }, label);

// ---------- Rooms ----------
function renderRooms() {
  const rooms = board.rooms.filter((room) => room.isActive !== false);
  replaceChildren(roomsBox, rooms.map((room) => {
    const patient = board.inQueue.find((ticket) => ticket.dentalRoomId === room.id && IN_ROOM.includes(ticket.status));
    const label = { Available: 'Available', Occupied: 'Busy', Sterilizing: 'Cleaning' }[room.status] || room.status;
    const tone = { Available: 'badge-success', Occupied: 'badge-info', Sterilizing: 'badge-warning' }[room.status] || 'badge-neutral';
    return h('div', { class: `room-card${room.status === 'Available' ? ' is-available' : ''}${room.status === 'Sterilizing' ? ' is-sterilizing' : ''}` },
      h('div', { class: 'room-card-top' }, h('span', {}, icon('door'), ' ', room.name), h('span', { class: `badge ${tone}` }, label)),
      h('span', { class: 'text-small text-secondary' },
        patient ? `${patient.patientName} · ${shortName(patient.dentistName)}` : room.status === 'Sterilizing' ? 'Being cleaned after the last patient' : 'Free for the next patient'),
      h('span', { class: 'text-caption text-muted' }, `Since ${clockOrDate(room.statusChangedAt)}`),
      room.status === 'Sterilizing'
        ? h('button', { class: 'btn btn-secondary btn-sm', type: 'button', style: 'align-self: flex-start; margin-top: var(--space-1)',
          onclick: (event) => run(event.currentTarget, () => api.post(`/rooms/${room.id}/status`, { newStatus: 'Available' }), `${room.name} is ready`) }, icon('check', { size: 'sm' }), 'Room is ready')
        : null);
  }));
}

// ---------- Lists ----------
function toConfirmSection() {
  const list = board.pendingConfirmations;
  if (!list.length) return null;
  return section('To confirm', list.length, h('div', { class: 'q-list' }, list.map((ticket) => h('div', { class: 'q-row' },
    personCell(ticket, [`Appointment ${formatTime(ticket.appointmentTime)}`, '·', ticket.dentistName]),
    h('span', { class: 'q-meta' }, `Pressed ${minutesAgo(ticket.arrivalRequestedAt)} min ago`),
    h('div', { class: 'q-actions' },
      actionButton('Not here', 'btn-secondary', (event) => notHere(event.currentTarget, ticket)),
      actionButton('Confirm arrival', 'btn-approve', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/confirm`), `${ticket.patientName} is in the queue`)))))),
  { note: 'They pressed "I\'ve arrived" in the app. Check they are at the desk.' });
}

function inRoomsSection() {
  const list = board.inQueue.filter((ticket) => IN_ROOM.includes(ticket.status));
  const body = list.length ? h('div', { class: 'q-list' }, list.map((ticket) => {
    const called = ticket.status === 'Called';
    return h('div', { class: 'q-row' },
      personCell(ticket, [ticket.dentistName]),
      h('span', { class: 'badge badge-info' }, ticket.dentalRoomName || 'Room'),
      h('span', { class: 'q-meta' }, called ? `Called ${clock(ticket.calledAt)}` : `In treatment · ${lengthLabel(ticket.estimatedMinutes)}`),
      h('div', { class: 'q-actions' }, called
        ? [actionButton("Didn't come · back to queue", 'btn-ghost', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/requeue`), `${ticket.patientName} is waiting again`)),
          actionButton('Start', 'btn-primary', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/start`), 'Treatment started'))]
        : actionButton('Done', 'btn-approve', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/done`), `${ticket.patientName} finished. ${ticket.dentalRoomName || 'The room'} is being cleaned.`))));
  })) : emptyRow('No one is in a room.');
  return section('In rooms', list.length, body);
}

function waitingSection() {
  const list = board.inQueue.filter((ticket) => ticket.status === 'Waiting');
  const roomFree = board.rooms.some((room) => room.isActive !== false && room.status === 'Available');
  const body = list.length ? h('div', { class: 'q-list' }, list.map((ticket, index) => h('div', { class: 'q-row' },
    h('span', { class: 'q-pos', 'aria-label': `Number ${index + 1}` }, index + 1),
    personCell(ticket, [
      ticket.dentistName,
      ticket.appointmentId ? h('span', {}, `· Appointment ${formatTime(ticket.appointmentTime)}`) : h('span', { class: 'badge badge-neutral' }, 'Walk-in'),
      ticket.moveReason ? h('span', { class: 'badge badge-warning', title: ticket.moveReason }, `Moved: ${ticket.moveReason}`) : null]),
    h('span', { class: 'q-meta' }, `Here since ${clock(ticket.checkedInAt)}`, ticket.estimatedWaitMinutes != null ? h('span', { style: 'display: block' }, waitText(ticket.estimatedWaitMinutes)) : null),
    h('div', { class: 'q-actions' },
      actionButton('Move', 'btn-ghost', () => openMove(ticket)),
      actionButton('Leave', 'btn-ghost', () => openLeave(ticket)),
      actionButton('Call', 'btn-primary', async () => { if (await callDialog(ticket, board.rooms)) load(); },
        roomFree ? {} : { disabled: true, title: 'All rooms are busy. Call opens when a room is ready.' })))))
    : emptyRow('No one is waiting. Patients show here after they arrive.',
      h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => openCheckIn() }, 'Check in a walk-in'));
  return section('Waiting', list.length, body, {
    note: list.length && !roomFree ? 'All rooms are busy · Call opens when a room is ready' : null,
  });
}

function notHereSection() {
  const list = board.notArrivedYet;
  const now = nowMinutes();
  const body = list.length ? h('div', { class: 'q-list' }, list.map((appointment) => {
    const late = now - toMinutes(appointment.startTime);
    return h('div', { class: 'q-row' },
      h('span', { class: 'q-meta', style: 'width: 44px' }, formatTime(appointment.startTime)),
      h('div', { class: 'q-main' }, h('div', { style: 'min-width: 0' },
        h('a', { class: 'q-name', href: `patient.html?id=${appointment.patientId}` }, appointment.patientName),
        h('div', { class: 'q-sub' }, shortName(appointment.dentistName), late > LATE_AFTER ? h('span', { class: 'q-late' }, `· ${late} min late`) : late > 0 ? '· due now' : null))),
      h('div', { class: 'q-actions' }, actionButton('Check in', 'btn-secondary', (event) => run(event.currentTarget,
        () => api.post('/queue/check-in', { patientId: appointment.patientId, appointmentId: appointment.id }), `${appointment.patientName} is in the queue`))));
  })) : emptyRow('Everyone with an appointment today has arrived.');
  return section('Not here yet', list.length, body);
}

function finishedSection() {
  const list = board.finished;
  const body = list.length ? h('div', { class: 'q-list' }, list.map((ticket) => {
    let bill; let action;
    if (!ticket.invoiceId) {
      bill = h('span', { class: 'badge badge-neutral' }, 'No invoice yet');
      action = actionButton('Enter services', 'btn-secondary', () => openTodaysServicesDrawer({ user, finished: board.finished.filter((other) => other.id === ticket.id).concat(board.finished.filter((other) => other.id !== ticket.id)), onSaved: load }));
    } else if (ticket.invoicePaymentStatus === 'Paid') {
      bill = h('span', { class: 'badge badge-success' }, 'Paid');
      action = actionButton('Invoice', 'btn-ghost', () => openInvoiceDrawer(ticket.invoiceId, { user, onChanged: load }));
    } else {
      bill = h('span', { class: 'money money-owes' }, `Owes ${formatMoney(ticket.invoiceRemainingAmount)}`);
      action = actionButton('Record payment', 'btn-primary', () => openInvoiceDrawer(ticket.invoiceId, { user, onChanged: load }));
    }
    return h('div', { class: 'q-row' },
      h('div', { class: 'q-main' }, h('div', { style: 'min-width: 0' },
        h('a', { class: 'q-name', href: `patient.html?id=${ticket.patientId}` }, ticket.patientName),
        h('div', { class: 'q-sub' }, `${shortName(ticket.dentistName)} · done ${clock(ticket.completedAt)}`))),
      bill, h('div', { class: 'q-actions' }, action));
  })) : emptyRow('No one has finished yet today.');
  return section('Finished today', list.length, body, { action: h('a', { class: 'btn-link', href: 'invoices.html' }, 'All invoices') });
}

function renderChips() {
  const options = [{ id: null, fullName: 'All dentists' }, ...dentists];
  replaceChildren(chipsBox, options.map((dentist) => h('button', {
    class: 'chip chip-filter', type: 'button', 'aria-pressed': String(state.dentistId === dentist.id),
    onclick: () => { state.dentistId = dentist.id; renderChips(); load(); },
  }, dentist.fullName)));
  chipsBox.hidden = ownOnly || dentists.length < 2;
}

function render() {
  renderRooms();
  replaceChildren(boardBox, h('div', { class: 'q-layout' },
    h('div', { class: 'q-column' }, toConfirmSection(), inRoomsSection(), waitingSection()),
    h('div', { class: 'q-column' }, notHereSection(), finishedSection())));
  document.getElementById('updated').textContent = `Updated ${clock(new Date())} ·`;
}

let loading = 0;
async function load() {
  const request = ++loading;
  if (!board) replaceChildren(boardBox, h('div', { class: 'skeleton', style: 'height: 240px' }));
  try {
    const result = await api.get('/queue/board', { dentistId: state.dentistId });
    if (request !== loading) return;
    board = result;
    render();
  } catch (error) {
    if (request === loading) showLoadError(boardBox, error, load);
  }
}

// ---------- Dialogs ----------
async function notHere(button, ticket) {
  const ok = await confirmDialog({
    title: `${ticket.patientName} is not at the desk?`,
    message: 'The arrival is turned down and the patient leaves the list. The appointment stays, so they can still check in at the desk.',
    confirmLabel: 'Not here', cancelLabel: 'Go back', tone: 'danger',
  });
  if (!ok) return;
  run(button, () => api.post(`/queue/tickets/${ticket.id}/leave`, { reason: 'Arrival not confirmed: not at the desk', cancelAppointment: false }), 'Arrival turned down');
}

async function openLeave(ticket) {
  const reason = field({ name: 'reason', label: 'Reason', required: true, rows: 2, placeholder: 'For example: had to go, will book another day' });
  reason.querySelector('textarea').setAttribute('maxlength', 200);
  const cancelBox = ticket.appointmentId
    ? h('label', { class: 'check' }, h('input', { type: 'checkbox', name: 'cancelAppointment', checked: true }), h('span', {}, "Also cancel today's appointment"))
    : null;
  const done = await formDialog({
    title: `${ticket.patientName} leaves the queue?`,
    message: 'The patient leaves today\'s list. The reason is saved.',
    confirmLabel: 'Leave queue', tone: 'danger', cancelLabel: 'Go back',
    fields: [reason, cancelBox],
    onSubmit: async (form) => {
      const text = form.reason.value.trim();
      if (!text) { showFieldErrors(form, { reason: 'Write the reason.' }); return false; }
      await api.post(`/queue/tickets/${ticket.id}/leave`, { reason: text, cancelAppointment: Boolean(form.cancelAppointment && form.cancelAppointment.checked) });
      return true;
    },
  });
  if (done) { showToast(`${ticket.patientName} left the queue`); load(); }
}

async function openMove(ticket) {
  const sameDentist = board.inQueue.filter((other) => other.dentistId === ticket.dentistId && other.id !== ticket.id);
  const inRoom = sameDentist.find((other) => IN_ROOM.includes(other.status));
  const waiting = sameDentist.filter((other) => other.status === 'Waiting');
  const options = [{ value: 'first', label: 'First in line' }, ...waiting.map((other) => ({ value: other.id, label: `After ${other.patientName}` }))];
  const fields = [field({ name: 'after', label: 'Put after', required: true, options })];
  if (ticket.appointmentId) {
    const reason = field({ name: 'reason', label: 'Reason', required: true, rows: 2, help: `${ticket.patientName} has an appointment, so the move needs a reason. It is saved with your name.` });
    reason.querySelector('textarea').setAttribute('maxlength', 200);
    fields.push(reason);
  }
  const done = await formDialog({
    title: `Move ${ticket.patientName}`,
    confirmLabel: 'Move',
    fields,
    onSubmit: async (form) => {
      const text = form.reason ? form.reason.value.trim() : '';
      if (ticket.appointmentId && !text) { showFieldErrors(form, { reason: 'Write the reason.' }); return false; }
      const body = { reason: text || null };
      if (form.after.value === 'first') {
        if (inRoom) body.placeAfterTicketId = inRoom.id; else body.plannedTime = '00:00:00';
      } else body.placeAfterTicketId = Number(form.after.value);
      await api.put(`/queue/tickets/${ticket.id}/position`, body);
      return true;
    },
  });
  if (done) { showToast(`${ticket.patientName} moved`); load(); }
}

function openCheckIn() {
  if (!dentists.length) { showToast('No dentist is set up yet.', { type: 'error' }); return; }
  const state2 = { patient: null, dentistId: state.dentistId || dentists[0].id, place: 'end' };
  const patientBox = h('div', { class: 'field', dataset: { field: 'patientId' } });
  const formError = h('div');

  function renderPatient() {
    if (state2.patient) {
      replaceChildren(patientBox, h('span', { class: 'field-label' }, 'Patient'),
        h('div', { class: 'pick-row', style: 'cursor: default' }, h('span', { class: 'avatar' }, initials(state2.patient.fullName)),
          h('span', { style: 'flex: 1' }, state2.patient.fullName, h('span', { class: 'text-caption text-muted', style: 'display: block' }, `#${state2.patient.id}${state2.patient.phoneNumber ? ` · ${state2.patient.phoneNumber}` : ''}`)),
          h('button', { class: 'btn-link', type: 'button', onclick: () => { state2.patient = null; renderPatient(); } }, 'Change')));
      return;
    }
    const results = h('div', { style: 'display: flex; flex-direction: column; max-height: 220px; overflow-y: auto' });
    const search = h('input', { class: 'input', type: 'search', id: 'checkin-patient', placeholder: 'Name or phone', autocomplete: 'off' });
    let timer;
    const find = async () => {
      try {
        const page = await api.get('/patients', { searchTerm: search.value.trim(), pageNumber: 1, pageSize: 6 });
        replaceChildren(results, page.items.length ? page.items.map((candidate) => h('button', {
          class: 'pick-row', type: 'button', onclick: () => { state2.patient = candidate; renderPatient(); },
        }, h('span', { class: 'avatar' }, initials(candidate.fullName)),
          h('span', { style: 'flex: 1; text-align: start' }, candidate.fullName,
            h('span', { class: 'text-caption text-muted', style: 'display: block' }, `#${candidate.id} · ${candidate.phoneNumber || `Through ${candidate.guardianName || 'the guardian'}`}`))))
          : h('p', { class: 'text-small text-secondary' }, 'No patient matches.'));
      } catch (error) { replaceChildren(results, h('p', { class: 'text-small text-secondary' }, error.message)); }
    };
    search.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(find, 300); });
    search.addEventListener('keydown', (event) => { if (event.key === 'Enter') event.preventDefault(); });
    replaceChildren(patientBox,
      h('label', { class: 'field-label', for: 'checkin-patient' }, 'Patient', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
      search, results,
      h('p', { class: 'field-help' }, 'Not registered yet? ', h('a', { href: 'patient-form.html' }, 'Register a new patient')));
    find();
  }
  renderPatient();

  const dentistSelect = h('select', { class: 'select', id: 'checkin-dentist' }, dentists.map((dentist) => h('option', { value: dentist.id, selected: dentist.id === state2.dentistId }, dentist.fullName)));
  const afterSelect = h('select', { class: 'select', 'aria-label': 'Put after' });
  const timeInput = h('input', { class: 'input', type: 'time', 'aria-label': 'Time today', style: 'width: 140px' });
  const placeBox = h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-2)' });
  const lengthSelect = h('select', { class: 'select', id: 'checkin-length' },
    h('option', { value: '' }, "Dentist's usual length"), LENGTHS.map((minutes) => h('option', { value: minutes }, lengthLabel(minutes))));

  function renderPlace() {
    const waiting = board.inQueue.filter((ticket) => ticket.dentistId === state2.dentistId && ticket.status === 'Waiting');
    replaceChildren(afterSelect, waiting.length ? waiting.map((ticket) => h('option', { value: ticket.id }, ticket.patientName)) : h('option', { value: '' }, 'No one is waiting'));
    const radio = (value, label, help, extra) => h('label', { class: 'check', style: 'align-items: flex-start' },
      h('input', { type: 'radio', name: 'checkin-place', value, checked: state2.place === value, disabled: value === 'after' && !waiting.length,
        onchange: () => { state2.place = value; renderPlace(); } }),
      h('span', {}, h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, label), h('span', { class: 'text-caption text-muted' }, help),
        state2.place === value && extra ? h('div', { style: 'margin-top: var(--space-2)' }, extra) : null));
    replaceChildren(placeBox,
      radio('end', 'End of the queue', 'After everyone waiting for this dentist'),
      radio('after', 'After a patient', 'For example right after the patient in the chair', afterSelect),
      radio('time', 'At a time', 'Takes the place of that time today', timeInput));
  }
  dentistSelect.addEventListener('change', () => { state2.dentistId = Number(dentistSelect.value); if (state2.place === 'after') state2.place = 'end'; renderPlace(); });
  renderPlace();

  const saveButton = h('button', { class: 'btn btn-primary', type: 'button' }, 'Check in');
  const drawer = openDrawer({
    title: 'Check in walk-in',
    isDirty: () => Boolean(state2.patient),
    body: [
      h('p', { class: 'text-secondary' }, 'For a patient without an appointment today. Patients with an appointment are checked in from "Not here yet".'),
      patientBox,
      h('div', { class: 'field', dataset: { field: 'dentistId' } }, h('label', { class: 'field-label', for: 'checkin-dentist' }, 'Dentist', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')), dentistSelect),
      h('div', { class: 'field', dataset: { field: 'plannedTime' } }, h('span', { class: 'field-label' }, 'Place in the queue'), placeBox),
      h('div', { class: 'field', dataset: { field: 'estimatedMinutes' } }, h('label', { class: 'field-label', for: 'checkin-length' }, 'Expected length'), lengthSelect),
      formError,
    ],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'), saveButton],
  });

  saveButton.addEventListener('click', async () => {
    replaceChildren(formError);
    const form = drawer.element;
    if (!state2.patient) { showFieldErrors(form, { patientId: 'Pick the patient.' }); return; }
    const body = { patientId: state2.patient.id, dentistId: state2.dentistId, estimatedMinutes: lengthSelect.value ? Number(lengthSelect.value) : null };
    if (state2.place === 'after') {
      if (!afterSelect.value) { showFieldErrors(form, { plannedTime: 'Pick the patient to follow.' }); return; }
      body.placeAfterTicketId = Number(afterSelect.value);
    }
    if (state2.place === 'time') {
      if (!timeInput.value) { showFieldErrors(form, { plannedTime: 'Pick the time.' }); return; }
      body.plannedTime = `${timeInput.value}:00`;
    }
    try {
      await withLoading(saveButton, () => api.post('/queue/check-in', body));
      const name = state2.patient.fullName;
      state2.patient = null;
      drawer.close();
      showToast(`${name} is in the queue`);
      load();
    } catch (error) {
      if (!showFieldErrors(form, error.fields || {})) replaceChildren(formError, h('p', { class: 'field-error', role: 'alert' }, error.message));
    }
  });
}

// ---------- Start ----------
try {
  dentists = await loadDentists();
} catch {
  dentists = [];
}
renderChips();
load();
