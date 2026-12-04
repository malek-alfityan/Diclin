// invoices.js — Invoices list (docs/en/SCREENS.md §4 #13). All staff. Wave 4 of phase 4.
// Design: "Wave 4 · Invoices" board in the Diclin prototype canvas.
// Page address: invoices.html[#review][?open=<invoiceId>]
// API: GET /invoices (paged: searchTerm, dentistId, hasBalance, reviewStatus, fromDate, toDate), GET /dentists,
//      GET /queue/board (finished today, for "Enter today's services"); the drawer is in ui/billing.js.
//
// Rules shown in the UI (the backend checks them again):
//   - three tabs: All, With balance (the patient still owes), To review (reception invoices waiting for the dentist)
//   - a dentist starts on To review; secretary and admin start on All
//   - "Enter today's services" is for secretary and admin (a dentist bills through Record visit)
//   - payments are recorded in the invoice panel (secretary and admin)
//
// ─ Value reference ─
// filters.tab     = 'all' | 'balance' | 'review'
// filters.period  = '30' | 'today' | 'month' | 'any' → fromDate / toDate
// TAB_QUERY       = extra API filter of each tab
// counts          = number of invoices on each tab (with the same search and filters)

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatMoney, formatNumber, todayIso } from '../core/format.js';
import { renderStaffShell, setNavCounter } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { renderPagination } from '../ui/pagination.js';
import { emptyState, showLoadError, skeletonRows } from '../ui/states.js';
import { addDays, loadDentists } from '../ui/appointments.js';
import { openInvoiceDrawer, openTodaysServicesDrawer, paymentBadge, reviewBadge } from '../ui/billing.js';

const user = await requireRole(['Secretary', 'Dentist', 'Admin']);
renderStaffShell({ user, active: 'invoices' });

const PAGE_SIZE = 20;
const TAB_QUERY = { all: {}, balance: { hasBalance: true }, review: { reviewStatus: 'PendingReview' } };
const canBill = user.role === 'Secretary' || user.role === 'Admin';
const filters = {
  tab: location.hash === '#review' || (user.role === 'Dentist' && location.hash !== '#all') ? 'review' : location.hash === '#balance' ? 'balance' : 'all',
  searchTerm: '', dentistId: '', period: '30', pageNumber: 1,
};
const counts = { all: null, balance: null, review: null };
const listArea = document.getElementById('list-area');

if (canBill) {
  document.getElementById('page-actions').append(h('button', {
    class: 'btn btn-primary', type: 'button',
    onclick: async () => {
      let finished = [];
      try { finished = (await api.get('/queue/board')).finished; } catch { /* the patient can still be searched */ }
      openTodaysServicesDrawer({ user, finished, onSaved: () => load() });
    },
  }, icon('receipt'), "Enter today's services"));
} else {
  document.getElementById('page-subtitle').textContent = 'Bills for your visits. Review the ones reception entered.';
}

// ---------- Tabs and filters ----------
const tabsBox = document.getElementById('tabs');
function renderTabs() {
  replaceChildren(tabsBox, [['all', 'All'], ['balance', 'With balance'], ['review', 'To review']].map(([key, label]) => h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(filters.tab === key),
    onclick: () => {
      if (filters.tab === key) return;
      filters.tab = key; filters.pageNumber = 1;
      history.replaceState(null, '', key === 'all' ? `${location.pathname}#all` : `#${key}`);
      renderTabs(); load();
    },
  }, label, counts[key] === null ? null : h('span', { class: 'tab-count' }, formatNumber(counts[key])))));
  document.getElementById('review-note').hidden = filters.tab !== 'review';
}

const dentistSelect = document.getElementById('dentist');
const periodSelect = document.getElementById('period');
dentistSelect.addEventListener('change', () => { filters.dentistId = dentistSelect.value; filters.pageNumber = 1; load(); });
periodSelect.addEventListener('change', () => { filters.period = periodSelect.value; filters.pageNumber = 1; load(); });
let searchTimer;
document.getElementById('search-form').addEventListener('submit', (event) => event.preventDefault());
document.getElementById('search').addEventListener('input', (event) => {
  clearTimeout(searchTimer);
  searchTimer = setTimeout(() => { filters.searchTerm = event.target.value.trim(); filters.pageNumber = 1; load(); }, 300);
});

function dateRange() {
  const today = todayIso();
  if (filters.period === 'today') return { fromDate: today, toDate: today };
  if (filters.period === 'month') return { fromDate: `${today.slice(0, 8)}01`, toDate: today };
  if (filters.period === '30') return { fromDate: addDays(today, -29), toDate: today };
  return {};
}
const baseQuery = () => ({ searchTerm: filters.searchTerm, dentistId: filters.dentistId, ...dateRange() });

// ---------- Table ----------
const openInvoice = (invoice) => openInvoiceDrawer(invoice.id, { user, onChanged: () => load() });

function renderTable(page) {
  const footer = h('div', { class: 'pagination' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return h('div', { class: 'table-wrap' },
    h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        ['Invoice', 'Patient', 'Dentist', 'Date'].map((label) => h('th', { scope: 'col' }, label)),
        ['Total', 'Paid', 'Owes'].map((label) => h('th', { scope: 'col', class: 'num' }, label)),
        h('th', { scope: 'col' }, 'Status'))),
      h('tbody', {}, page.items.map((invoice) => h('tr', { dataset: { href: '1' }, onclick: (event) => { if (!event.target.closest('a, button')) openInvoice(invoice); } },
        h('td', {}, h('button', { class: 'btn-link tabular', type: 'button', onclick: () => openInvoice(invoice) }, invoice.invoiceNumber)),
        h('td', {}, h('a', { href: `patient.html?id=${invoice.patientId}` }, invoice.patientName)),
        h('td', {}, invoice.dentistName || '—'),
        h('td', { class: 'tabular' }, formatDate(invoice.issueDate.slice(0, 10))),
        h('td', { class: 'num money' }, formatMoney(invoice.totalAmount)),
        h('td', { class: 'num money' }, formatMoney(invoice.paidAmount)),
        h('td', { class: `num money${invoice.remainingAmount > 0 ? ' money-owes' : ''}` }, invoice.remainingAmount > 0 ? formatMoney(invoice.remainingAmount) : '—'),
        h('td', {}, h('span', { class: 'chip-row', style: 'flex-wrap: nowrap' }, paymentBadge(invoice.paymentStatus), reviewBadge(invoice.reviewStatus))))))),
    footer);
}

let loading = 0;
async function load() {
  const request = ++loading;
  replaceChildren(listArea, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(6, 8)))));
  try {
    const query = baseQuery();
    const [page, ...tabPages] = await Promise.all([
      api.get('/invoices', { ...query, ...TAB_QUERY[filters.tab], pageNumber: filters.pageNumber, pageSize: PAGE_SIZE }),
      ...Object.keys(TAB_QUERY).map((key) => api.get('/invoices', { ...query, ...TAB_QUERY[key], pageNumber: 1, pageSize: 1 })),
    ]);
    if (request !== loading) return;
    Object.keys(TAB_QUERY).forEach((key, index) => { counts[key] = tabPages[index].totalCount; });
    renderTabs();
    if (user.role === 'Dentist') setNavCounter('invoices', counts.review);
    if (!page.items.length) {
      const hasFilters = filters.searchTerm || filters.dentistId;
      replaceChildren(listArea, h('div', { class: 'card' }, emptyState(hasFilters
        ? { icon: 'search', title: 'No invoices match', text: 'Try another name or number, or clear the dentist filter.' }
        : filters.tab === 'review'
          ? { icon: 'circle-check', title: 'Nothing to review', text: 'Invoices that reception enters show here for the dentist.' }
          : filters.tab === 'balance'
            ? { icon: 'circle-check', title: 'No one owes money', text: 'Invoices with something left to pay show here.' }
            : { icon: 'file-invoice', title: 'No invoices in this period', text: 'Invoices are made when a visit is recorded or reception enters the services.' })));
      return;
    }
    replaceChildren(listArea, renderTable(page));
  } catch (error) {
    if (request === loading) showLoadError(listArea, error, load);
  }
}

// ---------- Start ----------
try {
  const dentists = await loadDentists();
  replaceChildren(dentistSelect, h('option', { value: '' }, 'All dentists'), dentists.map((dentist) => h('option', { value: dentist.id }, dentist.fullName)));
  if (user.role === 'Dentist' && !user.isHeadDentist) dentistSelect.closest('label').hidden = true;
} catch {
  dentistSelect.closest('label').hidden = true;
}
renderTabs();
load();
const openId = Number(new URLSearchParams(location.search).get('open'));
if (openId) openInvoiceDrawer(openId, { user, onChanged: () => load() });
