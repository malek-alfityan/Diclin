// dashboard.js — Dashboard (docs/SCREENS.md §4 #9). Admin (home page) and head dentist. Wave 7 of phase 4.
// Design: "Wave 7 · Dashboard" board in the Diclin prototype canvas.
// API: GET /dashboards/clinic (?period=Daily|Weekly|Monthly or ?fromDate=&toDate=).
//
// Rules shown in the UI (the backend decides them):
//   - "Right now" and "Waiting for a decision" are live: they do not follow the period
//   - the admin and the head dentist both see all the money (clinic owner's decision, 4 Dec 2026);
//     if the backend sends no money (another role), the money parts are left out
//   - only the admin approves purchase orders, so that card says "your approval" to the admin only
//   - "Owed by patients" is everything unpaid today, whatever the period
//
// ─ Value reference ─
// data            = ClinicDashboardDto of the chosen period
// data.money      = null when the caller may not see the money
// DECISIONS       = the "Waiting for a decision" cards: [field, label, note, link, warn when more than 0]

import { api } from '../core/api.js';
import { requireRole, HEAD_DENTIST } from '../core/auth.js';
import { formatMoney, formatNumber } from '../core/format.js';
import { renderStaffShell, setNavCounter } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { showLoadError } from '../ui/states.js';
import { periodPicker } from '../ui/period.js';
import { PAYMENT_METHOD } from '../ui/billing.js';

const user = await requireRole(['Admin', HEAD_DENTIST]);
renderStaffShell({ user, active: 'dashboard' });
const isAdmin = user.role === 'Admin';

const box = document.getElementById('dashboard');
const picker = periodPicker({ initial: 'Daily', onChange: () => load() });

const DECISIONS = [
  ['pendingRequests', 'Booking requests', 'Waiting for approval', 'appointments.html#requests', false],
  ['invoicesWaitingReview', 'Invoices to review', 'Typed at the desk, a dentist checks them', 'invoices.html#review', false],
  ['purchaseOrdersWaitingApproval', 'Purchase orders', isAdmin ? 'Waiting for your approval' : "Waiting for the admin's approval", 'purchase-orders.html#waiting', isAdmin],
  ['purchaseOrdersWaitingDelivery', 'Orders on the way', 'Approved, waiting for delivery', 'purchase-orders.html#ordered', false],
  ['lowStockItems', 'Low stock', 'Items at or below the minimum', 'inventory.html#low', true],
  ['dueForCheckupRecall', 'Due for a check-up', 'No visit for 6 months', 'notifications.html#recall', false],
];

const plural = (count, word) => `${formatNumber(count)} ${word}${count === 1 ? '' : 's'}`;
const net = (cashBox) => cashBox.net ?? (cashBox.collected - cashBox.refunded);

function linkCard(href, value, label, note, tone = '') {
  return h('a', { class: `stat-card dash-card${tone ? ` dash-card-${tone}` : ''}`, href },
    h('span', { class: 'stat-card-value' }, value),
    h('span', { class: 'dash-card-label' }, label),
    h('span', { class: 'stat-card-note' }, note));
}
function sectionHead(title, link, linkText) {
  return h('div', { class: 'dash-head' }, h('h2', {}, title), link ? h('a', { href: link, class: 'text-small' }, linkText) : null);
}

function nowSection(now) {
  return h('section', { class: 'section', 'aria-labelledby': 'now-title' },
    h('div', { class: 'dash-head' }, h('h2', { id: 'now-title' }, 'Right now'), h('a', { href: 'queue.html', class: 'text-small' }, 'Open the queue')),
    h('div', { class: 'stat-grid' },
      linkCard('queue.html', formatNumber(now.waitingPatients), 'Waiting', 'In the waiting room'),
      linkCard('queue.html', formatNumber(now.arrivalsToConfirm), 'Arrivals to confirm', "Pressed “I've arrived”", now.arrivalsToConfirm ? 'warn' : ''),
      linkCard('queue.html', formatNumber(now.patientsInRooms), 'In rooms', 'With a dentist now'),
      h('a', { class: 'stat-card dash-card', href: 'queue.html' },
        h('span', { class: 'dash-card-label text-secondary' }, 'Rooms'),
        h('span', { class: 'dash-rooms' }, `${now.roomsAvailable} free · ${now.roomsOccupied} busy · ${now.roomsSterilizing} cleaning`),
        h('span', { class: 'stat-card-note' }, 'Cleaning = being sterilised'))));
}

function decisionsSection(data) {
  return h('section', { class: 'section', 'aria-labelledby': 'decide-title' },
    h('div', { class: 'dash-head' }, h('h2', { id: 'decide-title' }, 'Waiting for a decision')),
    h('div', { class: 'stat-grid dash-grid-6' }, DECISIONS.map(([field, label, note, href, warn]) => {
      const count = data[field] || 0;
      return linkCard(href, formatNumber(count), label, note, count === 0 ? 'clear' : warn ? 'warn' : '');
    })));
}

function appointmentsCard(data) {
  const counts = [['Booked', data.appointments.total], ['Completed', data.appointments.completed], ['Cancelled', data.appointments.cancelled], ['Not approved', data.appointments.rejected], ['New patients', data.newPatients]];
  return h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-4)' },
    h('div', { class: 'card-header', style: 'margin: 0' }, h('h3', {}, `Appointments · ${picker.label()}`), h('a', { href: 'appointments.html', class: 'text-small' }, 'Open')),
    h('div', { class: 'dash-numbers' }, counts.map(([label, value]) => h('div', {},
      h('div', { class: 'dash-number' }, formatNumber(value)), h('div', { class: 'text-small text-secondary' }, label)))));
}

function todayBoxCard(cashBox) {
  const parts = cashBox.byMethod.filter((method) => method.amount).map((method) => `${PAYMENT_METHOD[method.paymentMethod] || method.paymentMethod} ${formatMoney(method.amount)}`);
  return h('section', { class: 'stat-card stat-card-net', style: 'flex-direction: row; align-items: center; gap: var(--space-4)' },
    h('div', { style: 'flex: 1; display: flex; flex-direction: column; gap: 2px' },
      h('span', { class: 'stat-card-label' }, 'In the box today'),
      h('span', { class: 'stat-card-value' }, formatMoney(net(cashBox))),
      h('span', { class: 'stat-card-note' }, [...parts, plural(cashBox.paymentCount, 'payment')].join(' · '))),
    isAdmin ? h('a', { class: 'btn btn-secondary', href: 'cash.html' }, 'Cash book') : null);
}

function moneySection(money) {
  const payments = money.payments;
  const collected = payments.collected;
  const card = (label, value, note, extra = '') => h('div', { class: `stat-card${extra}` },
    h('span', { class: 'stat-card-label' }, label), h('span', { class: 'stat-card-value' }, formatMoney(value)), h('span', { class: 'stat-card-note' }, note));
  return h('section', { class: 'section', 'aria-labelledby': 'money-title' },
    sectionHead(`Money · ${picker.label()}`, isAdmin ? 'cash.html' : null, 'Open the cash book'),
    h('div', { class: 'dash-money' },
      card('Collected', collected, plural(payments.paymentCount, 'payment')),
      card('Refunded', payments.refunded, 'Given back', payments.refunded > 0 ? ' stat-card-refund' : ''),
      card('Billed', money.billed, 'Invoices issued in the period'),
      card('Owed by patients', money.outstanding, 'All unpaid invoices today', ' dash-card-warn'),
      h('div', { class: 'stat-card', style: 'gap: var(--space-2)' },
        h('div', { style: 'display: flex; justify-content: space-between' }, h('span', { class: 'stat-card-label' }, 'Net received'), h('strong', { class: 'tabular' }, formatMoney(net(payments)))),
        Object.entries(PAYMENT_METHOD).map(([key, label]) => {
          const amount = payments.byMethod.find((method) => method.paymentMethod === key)?.amount || 0;
          const share = collected > 0 ? Math.max(0, Math.min(100, Math.round((amount / collected) * 100))) : 0;
          return h('div', { class: 'dash-method' }, h('span', {}, label),
            h('span', { class: 'dash-bar', role: 'img', 'aria-label': `${share}%` }, h('i', { style: `width: ${share}%` })),
            h('span', { class: 'tabular', style: 'text-align: right' }, formatMoney(amount)));
        }))));
}

function dentistsSection(data) {
  const withMoney = data.dentists.some((dentist) => dentist.billedAmount != null);
  const top = Math.max(...data.dentists.map((dentist) => dentist.billedAmount || 0), 0);
  return h('section', { class: 'card', style: 'padding: 0' },
    h('div', { class: 'card-header', style: 'padding: var(--space-4) var(--space-4) 0' }, h('h3', {}, `Dentists · ${picker.label()}`)),
    data.dentists.length
      ? h('div', { class: 'table-wrap', style: 'border: none' }, h('table', { class: 'table' },
        h('thead', {}, h('tr', {},
          h('th', { scope: 'col' }, 'Dentist'),
          h('th', { scope: 'col', class: 'num' }, 'Completed appointments'),
          h('th', { scope: 'col', class: 'num' }, 'Visits'),
          withMoney ? [h('th', { scope: 'col', class: 'num' }, 'Billed'), h('th', { scope: 'col', style: 'width: 30%' }, h('span', { class: 'visually-hidden' }, 'Share'))] : null)),
        h('tbody', {}, data.dentists.map((dentist) => h('tr', {},
          h('td', {}, dentist.dentistName),
          h('td', { class: 'num' }, formatNumber(dentist.completedAppointments)),
          h('td', { class: 'num' }, formatNumber(dentist.visits)),
          withMoney ? [
            h('td', { class: 'num money', style: 'font-weight: var(--weight-semibold)' }, formatMoney(dentist.billedAmount || 0)),
            h('td', {}, h('span', { class: 'dash-bar', style: 'display: block' }, h('i', { style: `width: ${top ? Math.round(((dentist.billedAmount || 0) / top) * 100) : 0}%` })))] : null)))))
      : h('p', { class: 'text-secondary', style: 'padding: var(--space-4)' }, 'No active dentists.'));
}

let loading = 0;
async function load() {
  const request = ++loading;
  box.setAttribute('aria-busy', 'true');
  try {
    const data = await api.get('/dashboards/clinic', picker.query());
    if (request !== loading) return;
    picker.showRange(data);
    if (isAdmin) setNavCounter('purchaseOrders', data.purchaseOrdersWaitingApproval);
    replaceChildren(box,
      nowSection(data.now),
      decisionsSection(data),
      h('div', { class: 'dash-period' }, picker.element),
      h('div', { class: 'dash-pair' }, appointmentsCard(data), data.money ? todayBoxCard(data.todayCashBox) : null),
      data.money ? moneySection(data.money) : null,
      dentistsSection(data));
  } catch (error) {
    if (request === loading) showLoadError(box, error, load);
  } finally {
    if (request === loading) box.removeAttribute('aria-busy');
  }
}

replaceChildren(box, h('div', { class: 'skeleton', style: 'height: 420px' }));
load();
