// dashboard.js — Dashboard (docs/SCREENS.md §4 #9). Admin (home page) and head dentist. Wave 7 of phase 4.
// Design: "Wave 7 · Dashboard" board in the Diclin prototype canvas.
// Design: "Dashboard rework · Income today" and "Dashboard rework · Stock" boards (approved 4 Dec 2026).
// API: GET /dashboards/clinic (?period=Daily|Weekly|Monthly or ?fromDate=&toDate=),
//      GET /inventory?lowStockOnly=true (Stock card), POST /purchase-orders, POST /purchase-orders/{id}/status.
//
// Rules shown in the UI (the backend decides them):
//   - "Right now" and "Waiting for a decision" are live: they do not follow the period
//   - the admin and the head dentist both see all the money (clinic owner's decision, 4 Dec 2026);
//     if the backend sends no money (another role), the money parts are left out
//   - only the admin approves purchase orders, so that card says "your approval" to the admin only
//   - "Income today" is always today's money (todayCashBox), whatever the period; the details are in the Cash book
//   - the Stock card is live too: it lists only Low and Out items (at most STOCK_LIST), ticked by default;
//     "Prepare order" opens a new purchase order for the ticked items with suggested amounts.
//     Everyone can save it as a draft; the admin can also "Send and approve" (Draft → Submitted → Ordered),
//     because only the admin approves. A dentist cannot send (the secretary sends the draft).
//
// ─ Value reference ─
// data              = ClinicDashboardDto of the chosen period
// data.money        = null when the caller may not see the money (then "Income today" is left out)
// data.todayCashBox = today's payments: net, refunded, paymentCount, byMethod [{ paymentMethod, amount }]
// DECISIONS         = the "Waiting for a decision" cards: [field, label, note, link, warn when more than 0]
// DONUT_COLORS      = donut slice per payment method, in PAYMENT_METHOD order (Cash, Card, Bank transfer)
// lowItems          = active items at or below their minimum, most urgent first (Out first)
// unticked          = ids of Stock card items the user unticked; kept while the page is open

import { api } from '../core/api.js';
import { requireRole, HEAD_DENTIST } from '../core/auth.js';
import { formatMoney, formatNumber } from '../core/format.js';
import { renderStaffShell, setNavCounter } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { showLoadError } from '../ui/states.js';
import { periodPicker } from '../ui/period.js';
import { PAYMENT_METHOD } from '../ui/billing.js';
import { icon } from '../ui/icons.js';
import { openDrawer } from '../ui/drawer.js';
import { withLoading } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { fetchAllPages } from '../ui/appointments.js';
import { STOCK_STATE, stockState, byUrgency, lowQty, levelBar, stockDot } from '../ui/stock.js';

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
  ['dueForCheckupRecall', 'Due for a check-up', 'No visit for 6 months', 'notifications.html#recall', false],
];

const DONUT_COLORS = ['var(--blue-800)', 'var(--blue-500)', 'var(--blue-400)'];
const STOCK_LIST = 5;
let lowItems = [];
const unticked = new Set();

const plural = (count, word) => `${formatNumber(count)} ${word}${count === 1 ? '' : 's'}`;
const net = (cashBox) => cashBox.net ?? (cashBox.collected - cashBox.refunded);

function linkCard(href, value, label, note, tone = '') {
  return h('a', { class: `stat-card dash-card${tone ? ` dash-card-${tone}` : ''}`, href },
    h('span', { class: 'stat-card-value' }, value),
    h('span', { class: 'dash-card-label' }, label),
    h('span', { class: 'stat-card-note' }, note));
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
  const counts = [['Booked', data.appointments.total], ['Completed', data.appointments.completed], ['Cancelled', data.appointments.cancelled], ['Rejected', data.appointments.rejected], ['New patients', data.newPatients]];
  return h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-4)' },
    h('div', { class: 'card-header', style: 'margin: 0' }, h('h3', {}, `Appointments · ${picker.label()}`), h('a', { href: 'appointments.html', class: 'text-small' }, 'Open')),
    h('div', { class: 'dash-numbers' }, counts.map(([label, value]) => h('div', {},
      h('div', { class: 'dash-number' }, formatNumber(value)), h('div', { class: 'text-small text-secondary' }, label)))));
}

// "Income today": a donut of today's payments by method, with the net in the middle.
// The admin opens the Cash book from it; the head dentist has no Cash book, so the card is not a link.
function incomeTodayCard(cashBox) {
  const amounts = Object.keys(PAYMENT_METHOD).map((key) => Math.max(0, cashBox.byMethod.find((method) => method.paymentMethod === key)?.amount || 0));
  const gross = amounts.reduce((sum, amount) => sum + amount, 0);
  let end = 0;
  const stops = amounts.map((amount, index) => {
    const from = end;
    end = index === amounts.length - 1 ? 100 : end + (gross ? (amount / gross) * 100 : 0);
    return `${DONUT_COLORS[index]} ${from}% ${end}%`;
  });
  const summary = gross
    ? Object.values(PAYMENT_METHOD).map((label, index) => `${label} ${formatMoney(amounts[index])}`).join(', ')
    : 'No payments yet today';
  const footer = [plural(cashBox.paymentCount, 'payment'), cashBox.refunded > 0 ? `${formatMoney(cashBox.refunded)} refunded` : null].filter(Boolean).join(' · ');
  const body = [
    h('div', { class: 'card-header', style: 'margin: 0' }, h('h3', {}, 'Income today'),
      isAdmin ? h('span', { class: 'dash-income-go' }, 'Cash book', h('span', { 'aria-hidden': 'true' }, '›')) : null),
    h('div', { class: 'dash-income' },
      h('div', { class: 'dash-donut', role: 'img', 'aria-label': summary, style: gross ? `background: conic-gradient(${stops.join(', ')})` : '' },
        h('span', { class: 'dash-donut-value' }, formatMoney(net(cashBox)).replace(/ \S+$/, '')),
        h('span', { class: 'dash-donut-unit' }, formatMoney(0).split(' ').pop())),
      h('div', { class: 'dash-income-side' },
        gross
          ? h('div', { class: 'dash-legend' }, Object.values(PAYMENT_METHOD).map((label, index) => h('div', {},
            h('i', { style: `background: ${DONUT_COLORS[index]}` }), h('span', {}, label),
            h('span', { class: `tabular${amounts[index] ? '' : ' text-muted'}` }, formatMoney(amounts[index])))))
          : h('p', { class: 'text-secondary', style: 'margin: 0' }, 'No payments yet today.'),
        h('div', { class: 'dash-income-foot' }, footer))),
  ];
  return isAdmin
    ? h('a', { class: 'card dash-card dash-income-card', href: 'cash.html', 'aria-label': `Income today ${formatMoney(net(cashBox))}. Open the Cash book` }, body)
    : h('section', { class: 'card dash-income-card' }, body);
}

// ---------- Stock card ----------
function stockCard() {
  const out = lowItems.filter((item) => stockState(item) === 'out').length;
  const low = lowItems.length - out;
  const shown = lowItems.slice(0, STOCK_LIST);
  const card = h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-4)', 'aria-labelledby': 'stock-title' });
  const head = h('div', { class: 'card-header', style: 'margin: 0' }, h('h3', { id: 'stock-title' }, 'Stock'),
    h('a', { class: 'dash-income-go', href: 'inventory.html' }, 'Inventory', h('span', { 'aria-hidden': 'true' }, '›')));
  if (!lowItems.length) {
    card.append(head,
      h('div', { class: 'stock-status stock-status-ok' }, icon('check'), h('span', {}, 'All stocked')),
      h('p', { class: 'text-small text-secondary', style: 'margin: 0' }, 'Every item is above its minimum.'));
    return card;
  }
  const status = [out ? `${formatNumber(out)} out` : null, low ? `${formatNumber(low)} low` : null].filter(Boolean).join(' · ');
  const ticked = () => shown.filter((item) => !unticked.has(item.id));
  const pickedText = h('span', { class: 'text-caption text-secondary' });
  const orderButton = h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openStockOrder(ticked()) });
  const allButton = h('button', { class: 'btn-link text-caption', type: 'button' });
  const boxes = shown.map((item) => {
    const input = h('input', { type: 'checkbox', checked: !unticked.has(item.id) });
    input.addEventListener('change', () => { if (input.checked) unticked.delete(item.id); else unticked.add(item.id); refresh(); });
    const state = stockState(item);
    return { item, input, row: h('label', { class: 'stock-pick' }, input,
      h('span', { class: 'stock-pick-name' }, stockDot(state), h('span', {}, item.name)),
      levelBar(item),
      h('span', { class: 'tabular', style: `text-align: right; font-weight: var(--weight-semibold); color: ${STOCK_STATE[state].text}` },
        `${formatNumber(item.quantity)} / ${formatNumber(item.minimumQuantity)}`)) };
  });
  function refresh() {
    const count = ticked().length;
    pickedText.textContent = count ? `${count} of ${shown.length} ticked` : 'Tick the items to order';
    replaceChildren(orderButton, icon('truck-delivery'), count ? `Prepare order (${count})` : 'Prepare order');
    orderButton.disabled = count === 0;
    allButton.textContent = count === shown.length ? 'Clear all' : 'Select all';
  }
  allButton.addEventListener('click', () => {
    const clear = ticked().length === shown.length;
    boxes.forEach(({ item, input }) => { input.checked = !clear; if (clear) unticked.add(item.id); else unticked.delete(item.id); });
    refresh();
  });
  refresh();
  card.append(head,
    h('div', { class: 'stock-status stock-status-warn' }, icon('alert-triangle'), h('span', {}, `${status}: order soon`)),
    h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-1)' },
      h('div', { class: 'text-caption text-secondary', style: 'display: flex; justify-content: space-between; align-items: center' }, h('span', {}, 'Tick what to order'), allButton),
      boxes.map(({ row }) => row),
      lowItems.length > STOCK_LIST
        ? h('a', { class: 'dash-income-go', href: 'inventory.html#low', style: 'padding-top: var(--space-1)' }, `+${formatNumber(lowItems.length - STOCK_LIST)} more in Inventory`, h('span', { 'aria-hidden': 'true' }, '›'))
        : null),
    h('div', { style: 'display: flex; align-items: center; justify-content: space-between; gap: var(--space-3); padding-top: var(--space-3); border-top: 1px solid var(--color-border)' },
      pickedText, orderButton));
  return card;
}

// New purchase order for the ticked Stock card items: suggested amounts, then save as a draft or (admin) send and approve.
function openStockOrder(picked) {
  if (!picked.length) return;
  const lines = picked.map((item) => {
    const input = h('input', { class: 'input', inputmode: 'numeric', value: String(lowQty(item)), style: 'width: 96px; text-align: right', 'aria-label': `Amount of ${item.name}` });
    return { item, input };
  });
  const errorBox = h('p', { class: 'field-error', role: 'alert', hidden: true });
  const body = h('div', { class: 'section', style: 'gap: var(--space-4)' },
    h('div', { class: 'banner banner-info' }, icon('info-circle'), h('span', { class: 'banner-text' }, 'Suggested amounts bring each item back to twice its minimum. Change any of them before saving.')),
    h('div', {}, lines.map(({ item, input }) => h('div', { class: 'pay-line' },
      h('span', {}, h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, item.name),
        h('span', { class: 'text-caption text-secondary' }, `${formatNumber(item.quantity)}${item.unit ? ` ${item.unit}` : ''} left · minimum ${formatNumber(item.minimumQuantity)}`)),
      input))),
    errorBox,
    h('p', { class: 'text-small text-secondary', style: 'margin: 0' }, isAdmin
      ? 'You approve orders, so “Send and approve” makes it Ordered at once. “Save as draft” keeps it in Purchase orders to finish later.'
      : 'Saved as a draft. The secretary sends it, then the admin approves it. You can see it in Purchase orders.'));
  let dirty = false;
  body.addEventListener('input', () => { dirty = true; errorBox.hidden = true; });
  const draftButton = h('button', { class: isAdmin ? 'btn btn-secondary' : 'btn btn-primary', type: 'button' }, 'Save as draft');
  const sendButton = isAdmin ? h('button', { class: 'btn btn-primary', type: 'button' }, 'Send and approve') : null;
  const drawer = openDrawer({
    title: 'New purchase order',
    body: [body],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', style: 'margin-right: auto', onclick: () => drawer.close() }, 'Cancel'), draftButton, sendButton],
    isDirty: () => dirty,
  });

  async function save(approve, button) {
    const amounts = lines.map(({ input }) => Number(input.value.trim()));
    const bad = lines.find((line, index) => !(Number.isInteger(amounts[index]) && amounts[index] >= 1));
    if (bad) { errorBox.textContent = `${bad.item.name}: enter a whole number of 1 or more.`; errorBox.hidden = false; bad.input.focus(); return; }
    let order;
    try {
      order = await withLoading(button, async () => {
        const saved = await api.post('/purchase-orders', { notes: null, items: lines.map(({ item }, index) => ({ inventoryItemId: item.id, quantity: amounts[index], unitPrice: item.price })) });
        if (!approve) return saved;
        try {
          await api.post(`/purchase-orders/${saved.id}/status`, { newStatus: 'Submitted' });
          return await api.post(`/purchase-orders/${saved.id}/status`, { newStatus: 'Ordered' });
        } catch (error) {
          error.savedOrder = saved;
          throw error;
        }
      });
    } catch (error) {
      if (error.savedOrder) {
        dirty = false;
        drawer.close();
        showToast(`${error.savedOrder.orderNumber} was saved, but not approved: ${error.message} Finish it in Purchase orders.`, { type: 'error' });
        load();
      } else {
        errorBox.textContent = error.message;
        errorBox.hidden = false;
      }
      return;
    }
    dirty = false;
    drawer.close();
    picked.forEach((item) => unticked.delete(item.id));
    showToast(approve ? `${order.orderNumber} approved · waiting for delivery` : `${order.orderNumber} saved as a draft in Purchase orders`);
    load();
  }
  draftButton.addEventListener('click', () => save(false, draftButton));
  sendButton?.addEventListener('click', () => save(true, sendButton));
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
    const [data, low] = await Promise.all([
      api.get('/dashboards/clinic', picker.query()),
      fetchAllPages('/inventory', { lowStockOnly: true, sortBy: 'name' }),
    ]);
    if (request !== loading) return;
    lowItems = low.filter((item) => item.isActive !== false).sort(byUrgency);
    picker.showRange(data);
    if (isAdmin) setNavCounter('purchaseOrders', data.purchaseOrdersWaitingApproval);
    replaceChildren(box,
      nowSection(data.now),
      decisionsSection(data),
      h('div', { class: 'dash-period' }, picker.element),
      h('div', { class: 'dash-pair' }, appointmentsCard(data), data.money ? incomeTodayCard(data.todayCashBox) : null, stockCard()),
      dentistsSection(data));
  } catch (error) {
    if (request === loading) showLoadError(box, error, load);
  } finally {
    if (request === loading) box.removeAttribute('aria-busy');
  }
}

replaceChildren(box, h('div', { class: 'skeleton', style: 'height: 420px' }));
load();
