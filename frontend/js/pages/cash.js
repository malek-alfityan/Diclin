// cash.js — Today's cash (secretary) and Cash book (admin) (docs/en/SCREENS.md §4 #14). Wave 4 of phase 4.
// Design: "Wave 4 · Today's cash / Cash book" board in the Diclin prototype canvas.
// API: GET /payments (paged, fromDate, toDate; newest first), GET /invoices/{id} (patient name of each invoice);
//      the invoice panel is ui/billing.js.
//
// Rules shown in the UI (the backend checks them again):
//   - the secretary sees today only; the admin picks a period (Today, This week, Last 30 days or Custom)
//   - totals per method are net (refunds taken off); "Net in the box" = collected − refunded
//   - refunds are negative payments, made by the admin from the invoice; they show in red with the reason
//   - weeks start on Saturday (the clinic's week)
//
// ─ Value reference ─
// payments        = PatientPaymentDto[] of the period (amount < 0 = refund)
// state.method    = 'all' | 'Cash' | 'Card' | 'BankTransfer' | 'refunds' (table filter, totals stay whole)
// state.period    = 'today' | 'week' | 'month' | 'custom' (admin)
// invoiceNames    = invoiceId → patient name (payments carry only the patient id)

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatMoney, formatShortDate, todayIso } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { emptyState, showLoadError, skeletonRows } from '../ui/states.js';
import { addDays, fetchAllPages } from '../ui/appointments.js';
import { openInvoiceDrawer, PAYMENT_METHOD } from '../ui/billing.js';
import { clock } from '../ui/queue.js';

const user = await requireRole(['Secretary', 'Admin']);
const isAdmin = user.role === 'Admin';
renderStaffShell({ user, active: isAdmin ? 'cashBook' : 'todaysCash' });

const state = { method: 'all', period: 'today', from: todayIso(), to: todayIso() };
let payments = [];
const invoiceNames = new Map();
const listArea = document.getElementById('list-area');

// ---------- Header ----------
if (isAdmin) {
  document.getElementById('page-title').textContent = 'Cash book';
  document.title = 'Cash book · Diclin';
  document.getElementById('period-bar').hidden = false;
}
document.getElementById('page-actions').append(h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => window.print() }, icon('printer'), 'Print'));
document.getElementById('foot-note').textContent = isAdmin
  ? 'Only the admin sees other days. Refunds are made from the invoice, by the admin.'
  : 'Only today is shown. Refunds are made by the admin and show here in red.';

const fromInput = document.getElementById('from-date');
const toInput = document.getElementById('to-date');
function saturdayOf(isoDate) {
  const [year, month, day] = isoDate.split('-').map(Number);
  return addDays(isoDate, -((new Date(year, month - 1, day).getDay() + 1) % 7));
}
function setPeriod(period) {
  state.period = period;
  const today = todayIso();
  if (period === 'today') { state.from = today; state.to = today; }
  if (period === 'week') { state.from = saturdayOf(today); state.to = today; }
  if (period === 'month') { state.from = addDays(today, -29); state.to = today; }
  fromInput.value = state.from; toInput.value = state.to;
  renderPeriodChips();
}
function renderPeriodChips() {
  replaceChildren(document.getElementById('period-chips'), [['today', 'Today'], ['week', 'This week'], ['month', 'Last 30 days'], ['custom', 'Custom']].map(([key, label]) => h('button', {
    class: 'chip chip-filter', type: 'button', 'aria-pressed': String(state.period === key),
    onclick: () => { if (key === 'custom') { state.period = 'custom'; renderPeriodChips(); fromInput.focus(); return; } setPeriod(key); load(); },
  }, label)));
}
[fromInput, toInput].forEach((input) => input.addEventListener('change', () => {
  if (!fromInput.value || !toInput.value) return;
  if (fromInput.value > toInput.value) { toInput.value = fromInput.value; }
  state.period = 'custom'; state.from = fromInput.value; state.to = toInput.value;
  renderPeriodChips(); load();
}));

const oneDay = () => state.from === state.to;
function subtitle() {
  if (!isAdmin) return `${formatShortDate(state.from)} · everything paid at the desk today. Count the box against "Net in the box".`;
  return oneDay() ? `Money in and out on ${formatDate(state.from)}.` : `Money in and out from ${formatDate(state.from)} to ${formatDate(state.to)}.`;
}

// ---------- Totals ----------
const plural = (count, word) => `${count} ${word}${count === 1 ? '' : 's'}`;
function renderTotals() {
  const sum = (list) => list.reduce((total, payment) => total + Number(payment.amount), 0);
  const refunds = payments.filter((payment) => payment.amount < 0);
  const collected = sum(payments.filter((payment) => payment.amount > 0));
  const cards = Object.entries(PAYMENT_METHOD).map(([method, label]) => {
    const list = payments.filter((payment) => payment.paymentMethod === method);
    return h('div', { class: 'stat-card' },
      h('span', { class: 'stat-card-label' }, label),
      h('span', { class: 'stat-card-value' }, formatMoney(sum(list))),
      h('span', { class: 'stat-card-note' }, plural(list.filter((payment) => payment.amount > 0).length, 'payment')));
  });
  cards.push(
    h('div', { class: 'stat-card stat-card-refund' }, h('span', { class: 'stat-card-label' }, 'Refunded'),
      h('span', { class: 'stat-card-value' }, formatMoney(-sum(refunds))), h('span', { class: 'stat-card-note' }, plural(refunds.length, 'refund'))),
    h('div', { class: 'stat-card stat-card-net' }, h('span', { class: 'stat-card-label' }, 'Net in the box'),
      h('span', { class: 'stat-card-value' }, formatMoney(sum(payments))), h('span', { class: 'stat-card-note' }, `Collected ${formatMoney(collected)} − refunded`)));
  replaceChildren(document.getElementById('totals'), cards);
}

// ---------- Table ----------
function renderMethodChips() {
  replaceChildren(document.getElementById('method-chips'), [['all', 'All'], ['Cash', 'Cash'], ['Card', 'Card'], ['BankTransfer', 'Bank transfer'], ['refunds', 'Refunds']].map(([key, label]) => h('button', {
    class: 'chip chip-filter', type: 'button', 'aria-pressed': String(state.method === key),
    onclick: () => { state.method = key; renderMethodChips(); renderList(); },
  }, label)));
}

function renderList() {
  const shown = payments.filter((payment) => state.method === 'all' || (state.method === 'refunds' ? payment.amount < 0 : payment.paymentMethod === state.method));
  document.getElementById('list-title').replaceChildren(isAdmin ? 'Payments and refunds' : "Today's payments", ' ', h('span', { class: 'tab-count' }, shown.length));
  if (!shown.length) {
    replaceChildren(listArea, emptyState(payments.length
      ? { icon: 'filter', title: 'Nothing with this filter', text: 'Pick All to see every payment.' }
      : { icon: 'cash', title: oneDay() && state.from === todayIso() ? 'No payments yet today' : 'No payments in this period', text: 'Payments recorded on invoices show here.' }));
    return;
  }
  replaceChildren(listArea, h('div', { class: 'table-wrap', style: 'border: none; border-radius: 0' }, h('table', { class: 'table' },
    h('thead', {}, h('tr', {}, h('th', { scope: 'col' }, oneDay() ? 'Time' : 'Date'), h('th', { scope: 'col' }, 'Patient'), h('th', { scope: 'col' }, 'Invoice'),
      h('th', { scope: 'col' }, 'Method'), h('th', { scope: 'col' }, 'Recorded by'), h('th', { scope: 'col', class: 'num' }, 'Amount'))),
    h('tbody', {}, shown.map((payment) => {
      const refund = payment.amount < 0;
      return h('tr', { class: refund ? 'row-refund' : null },
        h('td', { class: 'tabular text-secondary' }, oneDay() ? clock(payment.paidAt) : `${formatShortDate(localDay(payment.paidAt))} ${clock(payment.paidAt)}`),
        h('td', {}, h('a', { href: `patient.html?id=${payment.patientId}` }, invoiceNames.get(payment.patientInvoiceId) || `Patient #${payment.patientId}`),
          refund ? h('div', { class: 'text-caption', style: 'color: var(--status-danger-text)' }, `Refund${payment.notes ? ` · ${payment.notes}` : ''}`) : null),
        h('td', {}, h('button', { class: 'btn-link tabular', type: 'button', onclick: () => openInvoiceDrawer(payment.patientInvoiceId, { user, onChanged: load }) }, payment.invoiceNumber)),
        h('td', {}, PAYMENT_METHOD[payment.paymentMethod] || payment.paymentMethod),
        h('td', { class: 'text-secondary' }, payment.recordedByName),
        h('td', { class: 'num money', style: `font-weight: var(--weight-semibold)${refund ? '; color: var(--status-danger-text)' : ''}` }, formatMoney(payment.amount)));
    })))));
}
function localDay(moment) {
  const date = new Date(moment);
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;
}

/** Patient names come from the invoices (one request per invoice not seen yet). */
async function loadNames() {
  const missing = [...new Set(payments.map((payment) => payment.patientInvoiceId))].filter((id) => !invoiceNames.has(id));
  await Promise.all(missing.map((id) => api.get(`/invoices/${id}`).then((invoice) => invoiceNames.set(id, invoice.patientName)).catch(() => {})));
}

let loading = 0;
async function load() {
  const request = ++loading;
  document.getElementById('page-subtitle').textContent = subtitle();
  replaceChildren(listArea, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(5, 6))));
  try {
    const result = await fetchAllPages('/payments', { fromDate: state.from, toDate: state.to });
    if (request !== loading) return;
    payments = result;
    renderTotals();
    await loadNames();
    if (request !== loading) return;
    renderList();
  } catch (error) {
    if (request === loading) showLoadError(listArea, error, load);
  }
}

setPeriod('today');
renderMethodChips();
load();
