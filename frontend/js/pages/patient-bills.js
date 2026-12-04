// patient-bills.js — Bills & payments (docs/en/SCREENS.md §3 #4). Wave 5 of phase 4. Read only:
// patients pay at the clinic desk.
// Design: "Wave 5 · Bills & payments (patient, phone)" board in the Diclin prototype canvas.
// Page address: patient/bills.html[?open=invoiceId]  (Medical record → "See the invoice")
// API: GET /patients/me/family, GET /invoices/balance?patientId=, GET /invoices/mine,
//      GET /payments/mine, GET /invoices/{id} (lines and payments).
//
// ─ Value reference ─
// who       = patient id picked in the family chips, null = everyone
// tab       = 'invoices' | 'payments'
// balances  = Map patientId → PatientBalanceDto; the hero adds up the people shown
// invoices  = PatientInvoiceSummaryDto[] newest first; payments = PatientPaymentDto[] newest first
//             (a refund is a payment with a negative amount)

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatMoney, PAGE_LOCALE } from '../core/format.js';
import { renderPatientShell } from '../shell/patient-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { openDrawer } from '../ui/drawer.js';
import { emptyState, showLoadError } from '../ui/states.js';
import { fetchAllPages } from '../ui/appointments.js';
import { PAYMENT_METHOD, paymentBadge } from '../ui/billing.js';
import { familyFilter, loadBalances, loadFamily, whoText } from '../ui/patient.js';

const user = await requireRole(['Patient']);
renderPatientShell({ user, active: 'bills' });

const TABS = [['invoices', 'Invoices'], ['payments', 'Payments']];
const familyBox = document.getElementById('family');
const balanceBox = document.getElementById('balance');
const tabsBox = document.getElementById('tabs');
const list = document.getElementById('list');
let family = [];
let balances = new Map();
let invoices = [];
let payments = [];
let who = null;
let tab = location.hash === '#payments' ? 'payments' : 'invoices';

const mine = (item) => who === null || item.patientId === who;
const payTitle = (payment) => (payment.amount < 0 ? 'Refund' : PAYMENT_METHOD[payment.paymentMethod] || payment.paymentMethod);

async function load() {
  replaceChildren(list, h('div', { class: 'skeleton', style: 'height: 220px' }));
  try {
    [family, invoices, payments] = await Promise.all([
      loadFamily(),
      fetchAllPages('/invoices/mine', {}),
      fetchAllPages('/payments/mine', {}),
    ]);
    balances = await loadBalances(family);
  } catch (error) {
    showLoadError(list, error, load);
    return;
  }
  invoices.sort((a, b) => new Date(b.issueDate) - new Date(a.issueDate));
  payments.sort((a, b) => new Date(b.paidAt) - new Date(a.paidAt));
  familyFilter(familyBox, family, (patientId) => { who = patientId; render(); });
  render();
  const openId = Number(new URLSearchParams(location.search).get('open'));
  if (openId) openInvoice(openId);
}

function renderBalance() {
  const people = family.filter((member) => mine(member));
  const owed = people.reduce((total, member) => total + Math.max(0, (balances.get(member.patientId) || {}).remaining || 0), 0);
  const open = people.reduce((total, member) => total + ((balances.get(member.patientId) || {}).openInvoices || 0), 0);
  const label = who === null
    ? `${new Intl.ListFormat(PAGE_LOCALE, { type: 'conjunction' }).format(family.map((member) => window.DiclinI18n.t(whoText(member.patientId, family))))} owe`
    : `${whoText(who, family)} ${people[0] && people[0].isSelf ? 'owe' : 'owes'}`;
  replaceChildren(balanceBox, h('section', { class: 'balance-hero' },
    h('div', { class: 'balance-hero-label' }, label),
    h('div', { class: 'balance-hero-value' }, formatMoney(owed)),
    h('div', { class: 'balance-hero-note' }, owed > 0
      ? `On ${open} invoice${open === 1 ? '' : 's'} · pay at the clinic desk`
      : 'Nothing to pay. Thank you!')));
}

function renderTabs() {
  replaceChildren(tabsBox, TABS.map(([key, label]) => h('button', {
    class: 'tab', type: 'button', role: 'tab', 'aria-selected': String(tab === key),
    onclick: () => { tab = key; history.replaceState(null, '', key === 'payments' ? '#payments' : location.pathname); render(); },
  }, label)));
}

function render() {
  renderBalance();
  renderTabs();
  if (tab === 'invoices') {
    const shown = invoices.filter(mine);
    replaceChildren(list, shown.length ? h('div', { class: 'list-cards' }, shown.map(invoiceCard))
      : emptyState({ icon: 'receipt', title: 'No invoices yet', text: 'After a visit, its invoice shows here.' }));
    return;
  }
  const shown = payments.filter(mine);
  replaceChildren(list, shown.length
    ? h('div', { class: 'card', style: 'padding: var(--space-1) var(--space-4)' }, shown.map((payment) => h('div', { class: 'pay-line' },
      h('span', {},
        h('span', { style: `display: block; font-weight: var(--weight-medium);${payment.amount < 0 ? ' color: var(--status-danger-text)' : ''}` }, payTitle(payment)),
        h('span', { class: 'text-caption text-secondary' }, `${formatDate(payment.paidAt)} · ${payment.invoiceNumber} · ${whoText(payment.patientId, family)}`)),
      h('span', { class: `money${payment.amount < 0 ? ' money-owes' : ''}`, style: 'font-weight: var(--weight-semibold)' }, formatMoney(payment.amount)))))
    : emptyState({ icon: 'cash', title: 'No payments yet', text: 'What you pay at the desk shows here.' }));
}

function invoiceCard(invoice) {
  const owes = invoice.remainingAmount > 0;
  return h('button', { class: 'list-card', type: 'button', onclick: () => openInvoice(invoice.id) },
    h('span', { class: 'list-card-top' }, formatDate(invoice.issueDate), paymentBadge(invoice.paymentStatus)),
    h('span', { class: 'list-card-sub' }, [invoice.invoiceNumber, whoText(invoice.patientId, family), invoice.dentistName].filter(Boolean).join(' · ')),
    h('span', { class: 'list-card-line' },
      h('span', {}, 'Total ', h('b', { class: 'money', style: 'font-weight: var(--weight-semibold)' }, formatMoney(invoice.totalAmount))),
      h('span', { class: owes ? 'money money-owes' : 'text-secondary' }, owes ? `Left ${formatMoney(invoice.remainingAmount)}` : 'Paid in full')));
}

async function openInvoice(invoiceId) {
  const drawer = openDrawer({ title: 'Invoice', body: [h('div', { class: 'skeleton', style: 'height: 200px' })] });
  let invoice;
  try {
    invoice = await api.get(`/invoices/${invoiceId}`);
  } catch (error) {
    drawer.body.replaceChildren(h('p', { class: 'text-secondary' }, error.message));
    return;
  }
  const block = (label, ...content) => h('div', { class: 'field' }, h('span', { class: 'field-label' }, label), ...content);
  const row = (left, right, { strong = false, owes = false } = {}) => h('div', { class: 'pay-line', style: strong ? 'font-weight: var(--weight-semibold)' : '' },
    h('span', {}, left), h('span', { class: `money${owes ? ' money-owes' : ''}` }, right));
  drawer.setTitle(`Invoice ${invoice.invoiceNumber}`);
  drawer.body.replaceChildren(h('div', { class: 'section', style: 'gap: var(--space-4)' },
    h('div', { style: 'display: flex; justify-content: space-between; gap: var(--space-2); align-items: center' },
      h('span', { class: 'text-small text-secondary' }, [formatDate(invoice.issueDate), whoText(invoice.patientId, family), invoice.dentistName].filter(Boolean).join(' · ')),
      paymentBadge(invoice.paymentStatus)),
    block('Services', h('div', {},
      invoice.items.map((line) => row(`${line.serviceName}${line.toothNumber ? ` · tooth ${line.toothNumber}` : ''}`, formatMoney(line.price))),
      row('Total', formatMoney(invoice.totalAmount), { strong: true }))),
    block('Payments', h('div', {},
      invoice.payments.length
        ? invoice.payments.map((payment) => row(`${payTitle(payment)} · ${formatDate(payment.paidAt)}`, formatMoney(payment.amount)))
        : h('p', { class: 'text-small text-secondary' }, 'Nothing paid yet.'),
      row('Left to pay', formatMoney(Math.max(0, invoice.remainingAmount)), { strong: true, owes: invoice.remainingAmount > 0 }))),
    h('p', { class: 'text-small text-secondary' }, 'Pay at the clinic desk by cash, card or bank transfer.')));
}

load();
