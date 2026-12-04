// patient-appointments.js — My appointments, the patient's home page (docs/en/SCREENS.md §3 #1). Wave 5 of phase 4.
// Design: "Wave 5 · My appointments (patient, phone)" board in the Diclin prototype canvas.
// Page address: patient/appointments.html
// API: GET /patients/me/family, GET /appointments/mine, GET /queue/me, POST /queue/arrival,
//      GET /invoices/balance?patientId=, POST /appointments/{id}/status (Cancelled + reason).
//
// The top card shows the most useful thing right now, in this order:
//   called to a room → with the dentist → in the queue (people ahead, wait) → arrival sent
//   → "I've arrived" (today's confirmed appointment, arrival window open) → next confirmed appointment
//   → nothing (only requests waiting for approval: they show in "Coming up") → nothing booked.
// Rules shown in the UI (the backend checks them again):
//   - cancelling needs a reason; a confirmed appointment can be cancelled online only 24 h or more before it
//   - a request waiting for approval can be withdrawn at any time
//
// ─ Value reference ─
// family      = me + my dependents (ui/patient.js loadFamily)
// who         = patient id picked in the family chips, null = everyone
// appointments= every appointment of the family (all pages of /appointments/mine)
// queue       = today's queue status of each family member (MyQueueStatusDto[])
// balances    = Map patientId → PatientBalanceDto

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatMoney, formatShortDate, formatTime, todayIso } from '../core/format.js';
import { renderPatientShell } from '../shell/patient-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { reasonDialog } from '../ui/dialog.js';
import { emptyState, showLoadError } from '../ui/states.js';
import { showToast } from '../ui/toast.js';
import { fetchAllPages } from '../ui/appointments.js';
import { waitText } from '../ui/queue.js';
import { APPT_STATUS, badge, familyFilter, loadBalances, loadFamily, whoText } from '../ui/patient.js';

const user = await requireRole(['Patient']);
renderPatientShell({ user, active: 'appointments' });

const CANCEL_NOTICE_HOURS = 24;
const ACTIVE_QUEUE = ['Called', 'InService', 'Waiting', 'PendingConfirmation'];
const box = {
  family: document.getElementById('family'),
  owes: document.getElementById('owes'),
  next: document.getElementById('next'),
  upcoming: document.getElementById('upcoming'),
  past: document.getElementById('past'),
};

let family = [];
let appointments = [];
let queue = [];
let balances = new Map();
let who = null;

const startsAt = (appointment) => new Date(`${appointment.date}T${appointment.startTime}`);
const isAhead = (appointment) => new Date(`${appointment.date}T${appointment.endTime}`) >= new Date();
const mine = (patientId) => who === null || patientId === who;
const whenOf = (appointment) => `${formatShortDate(appointment.date)} · ${formatTime(appointment.startTime)}`;

async function load() {
  replaceChildren(box.next, h('div', { class: 'skeleton', style: 'height: 180px' }));
  try {
    [family, appointments, queue] = await Promise.all([
      loadFamily(),
      fetchAllPages('/appointments/mine', {}),
      api.get('/queue/me').catch(() => []),
    ]);
    balances = await loadBalances(family);
  } catch (error) {
    showLoadError(box.next, error, load);
    return;
  }
  familyFilter(box.family, family, (patientId) => { who = patientId; render(); });
  render();
}

function render() {
  renderOwes();
  const hero = renderNext();
  const upcoming = appointments
    .filter((item) => mine(item.patientId) && (item.status === 'Approved' || item.status === 'Pending') && isAhead(item) && item.id !== hero)
    .sort((a, b) => startsAt(a) - startsAt(b));
  replaceChildren(box.upcoming, upcoming.length
    ? upcoming.map(upcomingCard)
    : h('p', { class: 'text-small text-secondary' }, hero ? 'Nothing else booked.' : 'Nothing booked yet.'));
  // the empty top card already has its own Book button
  box.upcoming.nextElementSibling.hidden = !box.next.childElementCount ? false : !hero && !upcoming.length;

  const past = appointments
    .filter((item) => mine(item.patientId) && !(['Approved', 'Pending'].includes(item.status) && isAhead(item)))
    .sort((a, b) => startsAt(b) - startsAt(a));
  replaceChildren(box.past, past.length
    ? past.map(pastCard)
    : h('p', { class: 'text-small text-secondary' }, 'No past appointments yet.'));
}

function renderOwes() {
  const owed = family.filter((member) => mine(member.patientId))
    .reduce((total, member) => total + Math.max(0, (balances.get(member.patientId) || {}).remaining || 0), 0);
  if (owed <= 0) { replaceChildren(box.owes); return; }
  const owner = who === null ? (family.length > 1 ? 'Your family owes' : 'You owe') : `${whoText(who, family)} ${who === family[0].patientId ? 'owe' : 'owes'}`;
  replaceChildren(box.owes, h('a', { class: 'owes-strip', href: 'bills.html' },
    h('span', {}, `${owner} `, h('b', {}, formatMoney(owed)), '. Pay at the clinic desk.'), h('u', {}, 'Bills')));
}

/** Draws the top card and returns the appointment id it shows (so "Coming up" skips it). */
function renderNext() {
  const statuses = queue.filter((item) => mine(item.patientId));
  const active = ACTIVE_QUEUE.map((status) => statuses.find((item) => item.status === status)).find(Boolean);
  if (active) { replaceChildren(box.next, queueCard(active)); return active.appointmentId; }

  const canArrive = statuses.find((item) => item.canRequestArrival && item.appointmentId);
  if (canArrive) { replaceChildren(box.next, arriveCard(canArrive)); return canArrive.appointmentId; }

  const next = appointments
    .filter((item) => mine(item.patientId) && item.status === 'Approved' && isAhead(item))
    .sort((a, b) => startsAt(a) - startsAt(b))[0];
  if (next) { replaceChildren(box.next, nextCard(next)); return next.id; }

  // only requests waiting for approval: they show in "Coming up", no empty card above them
  if (appointments.some((item) => mine(item.patientId) && item.status === 'Pending' && isAhead(item))) { replaceChildren(box.next); return null; }

  replaceChildren(box.next, h('section', { class: 'card' }, emptyState({
    icon: 'calendar', title: 'No appointment booked',
    text: 'Pick a dentist and a free time. The clinic confirms it and you get a message.',
    action: h('a', { class: 'btn btn-primary', href: 'book.html' }, 'Book appointment'),
  })));
  return null;
}

function visitCard({ kicker, when, whoLine, big = null, bigNote = '', text = '', actions = [] }) {
  return h('section', { class: 'card visit-card', 'aria-live': 'polite' },
    h('div', { class: 'visit-card-head' },
      h('div', { class: 'visit-card-kicker' }, kicker),
      h('div', { class: 'visit-card-when' }, when),
      h('div', { class: 'visit-card-who' }, whoLine)),
    h('div', { class: 'visit-card-body' },
      big ? h('div', { class: 'visit-card-big' }, h('b', {}, big), h('span', { class: 'text-small text-secondary' }, bigNote)) : null,
      text ? h('p', { class: 'text-small' }, text) : null,
      actions));
}

const refreshButton = () => h('button', { class: 'btn btn-secondary', type: 'button', onclick: load }, icon('refresh'), 'Refresh');

function queueCard(status) {
  const person = whoText(status.patientId, family);
  const time = status.appointmentTime ? formatTime(status.appointmentTime) : 'Walk-in';
  if (status.status === 'Called') {
    return visitCard({ kicker: 'Your turn', when: `Go to ${status.roomName || 'the room'}`, whoLine: `${person} · ${status.dentistName} is ready`,
      big: status.roomName || 'Now', bigNote: 'Please go in now.', actions: [refreshButton()] });
  }
  if (status.status === 'InService') {
    return visitCard({ kicker: 'Today', when: `With ${status.dentistName}`, whoLine: `${person} · ${status.roomName || ''}`.replace(/ · $/, ''),
      text: 'The visit is in progress. The invoice shows in Bills after it.' });
  }
  if (status.status === 'Waiting') {
    const ahead = status.peopleAhead;
    return visitCard({ kicker: 'Today · in the queue', when: `${time} with ${status.dentistName}`, whoLine: `${person} · confirmed at the desk`,
      big: ahead > 0 ? `${ahead} ahead` : 'Next in line', bigNote: [ahead > 0 ? waitText(status.estimatedWaitMinutes) : '', 'Refresh to update'].filter(Boolean).join(' · '),
      text: 'Stay close to the waiting area. This page shows the room when you are called.', actions: [refreshButton()] });
  }
  return visitCard({ kicker: 'Today', when: 'Arrival sent', whoLine: `${person} · ${time} · ${status.dentistName}`,
    text: 'The reception will confirm that you are at the desk. Then your turn shows here.', actions: [refreshButton()] });
}

function arriveCard(status) {
  const button = h('button', { class: 'btn btn-approve btn-block', type: 'button' }, icon('door-enter'), "I've arrived");
  button.addEventListener('click', async () => {
    button.disabled = true;
    try {
      queue = await api.post('/queue/arrival', { appointmentId: status.appointmentId });
      showToast('Arrival sent to the reception');
      render();
    } catch (error) {
      button.disabled = false;
      showToast(error.message, { type: 'error' });
    }
  });
  const appointment = appointments.find((item) => item.id === status.appointmentId);
  return visitCard({ kicker: 'Today', when: `${formatTime(status.appointmentTime)} with ${status.dentistName}`,
    whoLine: [whoText(status.patientId, family), appointment && appointment.reason].filter(Boolean).join(' · '),
    text: 'At the clinic? Press the button so the reception adds you to the queue.', actions: [button] });
}

function nextCard(appointment) {
  const today = appointment.date === todayIso();
  return visitCard({
    kicker: today ? 'Today' : 'Next appointment',
    when: today ? `${formatTime(appointment.startTime)} with ${appointment.dentistName}` : whenOf(appointment),
    whoLine: [whoText(appointment.patientId, family), today ? null : appointment.dentistName, appointment.reason].filter(Boolean).join(' · '),
    text: 'Come 10 minutes early. On the day, press "I\'ve arrived" when you get to the clinic.',
    actions: [h('div', { class: 'visit-card-actions' },
      h('a', { class: 'btn btn-secondary', href: `book.html?dentistId=${appointment.dentistId}&patientId=${appointment.patientId}` }, 'Change time'),
      h('button', { class: 'btn btn-ghost-danger', type: 'button', onclick: () => cancel(appointment) }, 'Cancel'))],
  });
}

function upcomingCard(appointment) {
  return h('div', { class: 'list-card' },
    h('span', { class: 'list-card-top' }, whenOf(appointment), badge(APPT_STATUS, appointment.status)),
    h('span', { class: 'list-card-sub' }, `${whoText(appointment.patientId, family)} · ${appointment.dentistName}`),
    appointment.reason ? h('span', { class: 'text-small' }, appointment.reason) : null,
    h('button', { class: 'btn btn-secondary btn-sm', type: 'button', style: 'align-self: flex-start; margin-top: var(--space-1)', onclick: () => cancel(appointment) },
      appointment.status === 'Pending' ? 'Withdraw request' : 'Cancel'));
}

function pastCard(appointment) {
  const note = appointment.status === 'Rejected' ? appointment.rejectionReason
    : appointment.status === 'Cancelled' ? appointment.cancellationReason : null;
  return h('div', { class: 'list-card' },
    h('span', { class: 'list-card-top', style: 'font-weight: var(--weight-medium)' }, whenOf(appointment), badge(APPT_STATUS, appointment.status)),
    h('span', { class: 'list-card-sub' }, [whoText(appointment.patientId, family), appointment.dentistName, appointment.reason].filter(Boolean).join(' · ')),
    note ? h('span', { class: 'text-small', style: 'color: var(--status-danger-text)' }, note) : null);
}

async function cancel(appointment) {
  const pending = appointment.status === 'Pending';
  if (!pending && startsAt(appointment) - new Date() < CANCEL_NOTICE_HOURS * 3600 * 1000) {
    showToast(`Approved appointments can be cancelled online only ${CANCEL_NOTICE_HOURS} hours before they start. Please call the clinic.`, { type: 'error' });
    return;
  }
  const reason = await reasonDialog({
    title: pending ? 'Withdraw this request?' : 'Cancel this appointment?',
    message: `${whenOf(appointment)}. The time goes back to other patients.`,
    reasonLabel: 'Reason',
    placeholder: "For example: I'm travelling that week",
    confirmLabel: pending ? 'Withdraw' : 'Cancel appointment',
    cancelLabel: 'Keep it',
    tone: 'danger',
  });
  if (reason === null) return;
  try {
    const saved = await api.post(`/appointments/${appointment.id}/status`, { newStatus: 'Cancelled', reason });
    appointments = appointments.map((item) => (item.id === saved.id ? saved : item));
    showToast(pending ? 'Request withdrawn' : 'Appointment cancelled');
    render();
  } catch (error) {
    showToast(error.message, { type: 'error' });
  }
}

load();
