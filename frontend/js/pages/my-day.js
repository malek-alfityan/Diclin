// my-day.js — My day, the dentist's home page (docs/SCREENS.md §4 #9). Wave 4 of phase 4.
// Design: "Wave 4 · My day" board in the Diclin prototype canvas.
// API: GET /queue/board (a dentist gets only their own patients), GET /dashboards/dentist?period=Daily,
//      GET /patients/{id} (medical history of the patient in the room), GET /treatment-plans,
//      POST /queue/tickets/{id}/call | start | done | requeue, PUT /queue/tickets/{id}/estimate,
//      POST /queue/delay-notice.
//
// Rules shown in the UI (the backend checks them again):
//   - one patient at a time: Call opens only when no patient of this dentist is in a room
//   - Called → Start or "Didn't come" (back to waiting); In treatment → How long?, Record visit, Done
//   - medical history of the patient in the room is shown on top, in amber
//   - refreshed after every action and with Refresh (no automatic polling)
//
// ─ Value reference ─
// board        = QueueBoardDto of this dentist
// dashboard    = DentistDashboardDto for today (appointments, invoices to review, open plans)
// inRoom       = this dentist's ticket that is Called or InService (at most one in practice)
// lastRoomId   = room this dentist used last today: offered first when calling the next patient
// OPEN_PLAN    = plan statuses counted as open

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatMoney, formatTime, initials } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { showToast } from '../ui/toast.js';
import { withLoading } from '../ui/forms.js';
import { showLoadError } from '../ui/states.js';
import { callDialog, clock, delayNoticeDialog, estimateDialog, lengthLabel, waitText } from '../ui/queue.js';

const user = await requireRole(['Dentist']);
renderStaffShell({ user, active: 'myDay' });

const IN_ROOM = ['Called', 'InService'];
const OPEN_PLAN = ['Planned', 'InProgress'];
const PLAN_STATUS = { Planned: ['Planned', 'badge-neutral'], InProgress: ['In progress', 'badge-info'] };
const dayBox = document.getElementById('day');
let board = null;
let dashboard = null;
let plans = [];
const historyCache = new Map();

document.getElementById('refresh').addEventListener('click', () => load());
document.getElementById('page-actions').append(
  h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => delayNoticeDialog({ dentists: [], dentistId: user.dentistId }) }, icon('clock'), 'Delay notice'));

const mine = (ticket) => !user.isHeadDentist || ticket.dentistId === user.dentistId;

async function run(button, work, message) {
  try {
    await withLoading(button, work);
    if (message) showToast(message);
  } catch (error) {
    showToast(error.message, { type: 'error' });
  }
  load();
}
const btn = (label, tone, onclick, extra = {}) => h('button', { class: `btn ${tone}`, type: 'button', onclick, ...extra }, label);

function card(title, count, body, action = null) {
  return h('section', { class: 'card q-section' },
    h('div', { class: 'card-header' }, h('h2', {}, title, count != null ? h('span', { class: 'tab-count' }, count) : null), action),
    body);
}

function visitUrl(ticket) {
  const query = new URLSearchParams({ patientId: ticket.patientId });
  if (ticket.appointmentId) query.set('appointmentId', ticket.appointmentId);
  return `visit.html?${query}`;
}

function roomCard(ticket) {
  if (!ticket) {
    return card('In my room', null, h('div', { class: 'q-empty' }, 'No one is in your room. Call the next patient below.'));
  }
  const called = ticket.status === 'Called';
  const history = h('div');
  const showHistory = (text) => replaceChildren(history, text ? h('div', { class: 'banner banner-warning', style: 'margin: 0 var(--space-4) var(--space-4)' }, icon('alert-triangle'),
    h('span', { class: 'banner-text' }, h('strong', { style: 'font-weight: var(--weight-semibold)' }, 'Medical history: '), text)) : null);
  if (historyCache.has(ticket.patientId)) showHistory(historyCache.get(ticket.patientId));
  else api.get(`/patients/${ticket.patientId}`).then((patient) => { historyCache.set(ticket.patientId, patient.medicalHistory || ''); showHistory(patient.medicalHistory); }).catch(() => {});

  const detail = [ticket.appointmentId ? `Appointment ${formatTime(ticket.appointmentTime)}` : 'Walk-in', ticket.dentalRoomName].filter(Boolean).join(' · ');
  const actions = called
    ? [btn("Didn't come", 'btn-ghost', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/requeue`), `${ticket.patientName} is waiting again`)),
      btn('Start', 'btn-primary', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/start`), 'Treatment started'))]
    : [btn(`How long? · ${lengthLabel(ticket.estimatedMinutes)}`, 'btn-ghost', async () => { if (await estimateDialog(ticket)) load(); }),
      h('a', { class: 'btn btn-secondary', href: visitUrl(ticket) }, icon('stethoscope'), 'Record visit'),
      btn('Done', 'btn-approve', (event) => run(event.currentTarget, () => api.post(`/queue/tickets/${ticket.id}/done`), `${ticket.patientName} finished. The room is being cleaned.`))];
  return card('In my room', null, h('div', {},
    h('div', { class: 'q-row' },
      h('div', { class: 'q-main' }, h('span', { class: 'avatar avatar-lg' }, initials(ticket.patientName)),
        h('div', {}, h('a', { class: 'q-name', href: `patient.html?id=${ticket.patientId}`, style: 'font-size: 18px' }, ticket.patientName),
          h('div', { class: 'q-sub' }, detail))),
      h('span', { class: `badge ${called ? 'badge-warning' : 'badge-info'}` }, called ? `Called ${clock(ticket.calledAt)}` : 'In treatment'),
      h('div', { class: 'q-actions' }, actions)),
    history));
}

function waitingCard(inRoom) {
  const list = board.inQueue.filter((ticket) => ticket.status === 'Waiting' && mine(ticket));
  const myRooms = board.finished.concat(board.inQueue).filter((ticket) => ticket.dentistId === user.dentistId && ticket.dentalRoomId);
  const lastRoomId = myRooms.length ? myRooms[0].dentalRoomId : null;
  const freeRooms = board.rooms.filter((room) => room.isActive !== false && room.status === 'Available');
  const preferred = freeRooms.find((room) => room.id === lastRoomId);
  const callLabel = preferred ? `Call to ${preferred.name}` : freeRooms.length === 1 ? `Call to ${freeRooms[0].name}` : 'Call';
  const blockedText = inRoom ? 'Finish with the patient in your room to call the next one' : !freeRooms.length ? 'All rooms are busy. Call opens when a room is ready.' : null;
  const body = list.length ? h('div', { class: 'q-list' },
    blockedText ? h('p', { class: 'text-small text-secondary', style: 'padding: var(--space-3) var(--space-4) 0' }, blockedText) : null,
    list.map((ticket, index) => h('div', { class: 'q-row' },
      h('span', { class: 'q-pos' }, index + 1),
      h('div', { class: 'q-main' }, h('span', { class: 'avatar' }, initials(ticket.patientName)),
        h('div', {}, h('a', { class: 'q-name', href: `patient.html?id=${ticket.patientId}` }, ticket.patientName),
          h('div', { class: 'q-sub' }, ticket.appointmentId ? `Appointment ${formatTime(ticket.appointmentTime)}` : h('span', { class: 'badge badge-neutral' }, 'Walk-in'),
            ticket.moveReason ? h('span', { class: 'badge badge-warning' }, `Moved: ${ticket.moveReason}`) : null))),
      h('span', { class: 'q-meta' }, `Here since ${clock(ticket.checkedInAt)}`, ticket.estimatedWaitMinutes != null ? h('span', { style: 'display: block' }, `${waitText(ticket.estimatedWaitMinutes)} wait`) : null),
      h('div', { class: 'q-actions' }, index === 0
        ? btn(callLabel, 'btn-primary btn-sm', async () => {
          const rooms = preferred ? [preferred] : board.rooms;
          if (await callDialog(ticket, rooms)) load();
        }, blockedText ? { disabled: true, title: blockedText } : {})
        : null))))
    : h('div', { class: 'q-empty' }, 'No one is waiting for you.');
  return card('Waiting for me', list.length, body);
}

function appointmentsCard() {
  const list = (dashboard ? dashboard.todayAppointments : []).filter((appointment) => ['Approved', 'Completed'].includes(appointment.status))
    .sort((a, b) => a.startTime.localeCompare(b.startTime));
  const stateOf = (appointment) => {
    if (appointment.status === 'Completed') return ['Done', 'badge-success'];
    const ticket = board.inQueue.find((other) => other.appointmentId === appointment.id);
    if (ticket) return IN_ROOM.includes(ticket.status) ? ['In room', 'badge-info'] : ['Waiting', 'badge-info'];
    if (board.pendingConfirmations.some((other) => other.appointmentId === appointment.id)) return ['At the desk', 'badge-warning'];
    return ['Not here yet', 'badge-neutral'];
  };
  const body = list.length ? h('div', { class: 'q-list' }, list.map((appointment) => {
    const [label, tone] = stateOf(appointment);
    return h('div', { class: 'q-row' },
      h('span', { class: 'q-meta', style: 'width: 44px' }, formatTime(appointment.startTime)),
      h('div', { class: 'q-main' }, h('div', {}, h('a', { class: 'q-name', href: `patient.html?id=${appointment.patientId}` }, appointment.patientName),
        appointment.reason ? h('div', { class: 'q-sub' }, appointment.reason) : null)),
      h('span', { class: `badge ${tone}` }, label));
  })) : h('div', { class: 'q-empty' }, 'No appointments today.');
  return card("Today's appointments", list.length, body, h('a', { class: 'btn-link', href: 'appointments.html' }, 'Open schedule'));
}

function sideColumn() {
  const seen = board.finished.filter(mine).length;
  const toCome = board.notArrivedYet.length + board.pendingConfirmations.length + board.inQueue.filter((ticket) => ticket.status === 'Waiting' && mine(ticket)).length;
  const toReview = dashboard ? dashboard.invoicesToReview : 0;
  const openPlans = plans.filter((plan) => OPEN_PLAN.includes(plan.status));
  return h('div', { class: 'q-column' },
    h('div', { class: 'stat-grid', style: 'grid-template-columns: 1fr 1fr' },
      h('div', { class: 'stat-card' }, h('span', { class: 'stat-card-label' }, 'Seen today'), h('span', { class: 'stat-card-value' }, seen)),
      h('div', { class: 'stat-card' }, h('span', { class: 'stat-card-label' }, 'Still to come'), h('span', { class: 'stat-card-value' }, toCome))),
    card('Invoices to review', toReview, h('div', { style: 'padding: var(--space-3) var(--space-4); display: flex; flex-direction: column; gap: var(--space-3)' },
      h('p', { class: 'text-small text-secondary' }, toReview ? 'Reception entered the services for these visits. Check the lines and prices.' : 'Nothing to review.'),
      toReview ? h('a', { class: 'btn btn-secondary btn-sm', href: 'invoices.html#review', style: 'align-self: flex-start' }, 'Review invoices') : null)),
    card('Open plans', openPlans.length, openPlans.length ? h('div', { class: 'q-list' }, openPlans.slice(0, 6).map((plan) => {
      const [label, tone] = PLAN_STATUS[plan.status];
      return h('div', { class: 'q-row' },
        h('div', { class: 'q-main' }, h('div', {}, h('a', { class: 'q-name', href: `patient.html?id=${plan.patientId}#plans` }, plan.title),
          h('div', { class: 'q-sub' }, `${plan.patientName} · ${formatMoney(plan.estimatedCost)}`))),
        h('span', { class: `badge ${tone}` }, label));
    })) : h('div', { class: 'q-empty' }, 'No open plans.')));
}

function render() {
  const inRoom = board.inQueue.find((ticket) => IN_ROOM.includes(ticket.status) && ticket.dentistId === user.dentistId) || null;
  const waiting = board.inQueue.filter((ticket) => ticket.status === 'Waiting' && mine(ticket)).length;
  const appointments = dashboard ? dashboard.todayAppointments.filter((appointment) => ['Approved', 'Completed'].includes(appointment.status)).length : 0;
  document.getElementById('summary').textContent = `${waiting} waiting · ${appointments} appointment${appointments === 1 ? '' : 's'} today · Updated ${clock(new Date())} ·`;
  replaceChildren(dayBox, h('div', { class: 'q-layout' },
    h('div', { class: 'q-column' }, roomCard(inRoom), waitingCard(inRoom), appointmentsCard()),
    sideColumn()));
}

let loading = 0;
async function load() {
  const request = ++loading;
  if (!board) replaceChildren(dayBox, h('div', { class: 'skeleton', style: 'height: 240px' }));
  try {
    const [boardResult, dashboardResult, planPage] = await Promise.all([
      api.get('/queue/board', user.isHeadDentist ? { dentistId: user.dentistId } : undefined),
      api.get('/dashboards/dentist', { period: 'Daily' }).catch(() => null),
      api.get('/treatment-plans', { dentistId: user.dentistId, pageNumber: 1, pageSize: 50 }).catch(() => ({ items: [] })),
    ]);
    if (request !== loading) return;
    board = boardResult;
    dashboard = dashboardResult;
    plans = planPage.items;
    render();
  } catch (error) {
    if (request === loading) showLoadError(dayBox, error, load);
  }
}
load();
