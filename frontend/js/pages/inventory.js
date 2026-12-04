// inventory.js — Inventory (docs/en/SCREENS.md §4 #18, side panels §5 #8 and #9). All staff. Wave 6 of phase 4.
// Design: "Wave 6 · Inventory" board, plus the Stock levels summary and Level column from
//         "Dashboard rework · Stock" (approved 4 Dec 2026), in the Diclin prototype canvas.
// Page address: inventory.html[#low | #history][?open=<itemId>]
// API: GET /inventory (searchTerm, lowStockOnly, includeInactive), GET /inventory/{id}, POST /inventory,
//      PUT /inventory/{id} (also archive / restore), POST /inventory/{id}/adjustments, GET /inventory/movements.
//
// Rules shown in the UI (the backend checks them again):
//   - Low stock = quantity at or below the item's minimum; Out of stock = 0 left (ui/stock.js)
//   - the quantity is typed only when an item is added; later it changes through Change stock
//     (Used −, Damaged or expired −, Correction ±) or a delivery received on a purchase order
//   - Damaged and Correction need a reason; stock never goes below 0
//   - an archived item is hidden from the lists and from new purchase orders; it can be restored
//   - Low and Out rows have a tick; "Prepare order (N)" opens a new purchase order for the ticked items
//     (ui/stock-order.js: the secretary sends it for approval, the admin can send and approve, a dentist saves a draft)
//
// ─ Value reference ─
// filters.tab   = 'items' | 'low' | 'history'
// TYPES         = stock movement type → [label, badge class]
// counts        = active items, low-stock items (Out included) and Out items (tab counts and the Stock levels summary)
// lowList       = every active Low or Out item (for the counts and for "Prepare order")
// unticked      = ids of Low / Out items the user unticked; all are ticked by default, kept while the page is open
// allItems      = every item (also archived), for the History item filter

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDateTime, formatMoney, formatNumber, todayIso } from '../core/format.js';
import { renderStaffShell, setNavCounter } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { openDrawer } from '../ui/drawer.js';
import { confirmDialog, formDialog } from '../ui/dialog.js';
import { field, showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { renderPagination } from '../ui/pagination.js';
import { emptyState, showLoadError, skeletonRows } from '../ui/states.js';
import { showToast } from '../ui/toast.js';
import { addDays, fetchAllPages } from '../ui/appointments.js';
import { STOCK_STATE, stockState, levelBar, byUrgency } from '../ui/stock.js';
import { openStockOrder } from '../ui/stock-order.js';

const user = await requireRole(['Secretary', 'Dentist', 'Admin']);
renderStaffShell({ user, active: 'inventory' });

const PAGE_SIZE = 20;
export const TYPES = {
  PurchaseReceived: ['Delivery', 'badge-success'],
  Usage: ['Used', 'badge-info'],
  Damaged: ['Damaged', 'badge-danger'],
  Adjustment: ['Correction', 'badge-neutral'],
};
const filters = {
  tab: location.hash === '#low' ? 'low' : location.hash === '#history' ? 'history' : 'items',
  searchTerm: '', includeInactive: false, pageNumber: 1,
  itemId: '', movementType: '', period: '30',
};
const counts = { items: null, low: null, out: null };
let allItems = [];
let lowList = [];
const unticked = new Set();
const ticked = () => lowList.filter((item) => !unticked.has(item.id));
const listArea = document.getElementById('list-area');
const filtersBox = document.getElementById('filters');

const unitText = (count, unit) => `${formatNumber(count)}${unit ? ` ${unit}` : ''}`;
function stockBadge(item) {
  if (!item.isActive) return h('span', { class: 'badge badge-neutral' }, 'Archived');
  const state = STOCK_STATE[stockState(item)];
  return state.badge ? h('span', { class: `badge ${state.badge}` }, state.label) : null;
}
const qtyStyle = (item) => (item.isActive && stockState(item) !== 'ok' ? `color: ${STOCK_STATE[stockState(item)].text}; font-weight: var(--weight-semibold)` : '');
const changeText = (change) => h('span', { class: 'tabular', style: `font-weight: var(--weight-semibold); color: var(--status-${change > 0 ? 'success' : 'danger'}-text)` },
  `${change > 0 ? '+' : '−'}${formatNumber(Math.abs(change))}`);
const typeBadge = (type) => { const [label, cls] = TYPES[type] || [type, 'badge-neutral']; return h('span', { class: `badge ${cls}` }, label); };

document.getElementById('page-actions').append(h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openItemForm(null) }, icon('plus'), 'Add item'));

// ---------- Tabs and filters ----------
const tabsBox = document.getElementById('tabs');
function renderTabs() {
  replaceChildren(tabsBox, [['items', 'Items'], ['low', 'Low stock'], ['history', 'History']].map(([key, label]) => h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(filters.tab === key),
    onclick: () => {
      if (filters.tab === key) return;
      filters.tab = key; filters.pageNumber = 1;
      history.replaceState(null, '', key === 'items' ? location.pathname : `#${key}`);
      renderTabs(); renderFilters(); load();
    },
  }, label, counts[key] == null ? null : h('span', { class: 'tab-count' }, formatNumber(counts[key])))));
}

// Keep the row ticks and the summary button in step after a change.
function syncTicks() {
  listArea.querySelectorAll('input[data-tick]').forEach((input) => { input.checked = !unticked.has(Number(input.dataset.tick)); });
  renderStockSummary();
}

// Stock levels: one bar split into Stocked / Low / Out (active items), with the count of each.
function renderStockSummary() {
  const box = document.getElementById('stock-summary');
  if (!counts.items) { replaceChildren(box); return; }
  const parts = [['ok', counts.items - counts.low], ['low', counts.low - counts.out], ['out', counts.out]];
  const need = counts.low;
  replaceChildren(box, h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-3)', 'aria-labelledby': 'levels-title' },
    h('div', { style: 'display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--space-3)' },
      h('div', {}, h('h2', { id: 'levels-title', class: 'card-title', style: 'margin: 0' }, 'Stock levels'),
        h('span', { class: 'text-small text-secondary' }, need
          ? `${formatNumber(counts.items)} items · ${formatNumber(need)} need ordering`
          : `All ${formatNumber(counts.items)} items are above their minimum`)),
      need ? h('div', { class: 'chip-row', style: 'align-items: center' },
        h('button', { class: 'btn-link text-small', type: 'button', onclick: () => {
          const clear = ticked().length === lowList.length;
          lowList.forEach((item) => (clear ? unticked.add(item.id) : unticked.delete(item.id)));
          syncTicks();
        } }, ticked().length === lowList.length ? 'Clear all' : 'Select all'),
        h('button', { class: 'btn btn-primary btn-sm', type: 'button', disabled: !ticked().length,
          onclick: () => openStockOrder([...ticked()].sort(byUrgency), { role: user.role, onDone: () => { unticked.clear(); load(); } }) },
        icon('truck-delivery', { size: 'sm' }), ticked().length ? `Prepare order (${ticked().length})` : 'Prepare order')) : null),
    h('div', { class: 'stock-seg', role: 'img', 'aria-label': parts.map(([key, count]) => `${count} ${STOCK_STATE[key].label.toLowerCase()}`).join(', ') },
      parts.map(([key, count]) => (count ? h('i', { style: `flex: ${count} 0 0; background: ${STOCK_STATE[key].color}` }) : null))),
    need ? h('p', { class: 'text-caption text-secondary', style: 'margin: 0' }, 'Low and Out items are ticked. Untick what you do not need, then press Prepare order.') : null,
    h('div', { class: 'stock-keys' }, parts.map(([key, count]) => h('span', { class: 'stock-key' },
      h('i', { style: `background: ${STOCK_STATE[key].color}` }), key === 'ok' ? 'Stocked' : key === 'low' ? 'Low' : 'Out', ' ', formatNumber(count))))));
}

let searchTimer;
function renderFilters() {
  if (filters.tab !== 'history') {
    const search = h('input', { class: 'input', type: 'search', placeholder: 'Item name', 'aria-label': 'Search items', value: filters.searchTerm });
    search.addEventListener('input', () => {
      clearTimeout(searchTimer);
      searchTimer = setTimeout(() => { filters.searchTerm = search.value.trim(); filters.pageNumber = 1; load(); }, 300);
    });
    const archived = h('input', { type: 'checkbox', checked: filters.includeInactive });
    archived.addEventListener('change', () => { filters.includeInactive = archived.checked; filters.pageNumber = 1; load(); });
    replaceChildren(filtersBox,
      h('form', { class: 'input-group', role: 'search', style: 'flex: 1 1 260px; max-width: 360px', onsubmit: (event) => event.preventDefault() }, icon('search'), search),
      filters.tab === 'items' ? h('label', { class: 'check' }, archived, h('span', {}, 'Show archived items')) : null);
    return;
  }
  drawHistoryFilters();
  // items may have been added since the page opened: refresh the Item list
  loadAllItems().then(() => { if (filters.tab === 'history') drawHistoryFilters(); });
}

function drawHistoryFilters() {
  const itemSelect = h('select', { class: 'select', style: 'width: 240px', 'aria-label': 'Item' },
    h('option', { value: '' }, 'All items'),
    allItems.map((item) => h('option', { value: item.id, selected: String(item.id) === filters.itemId }, item.isActive ? item.name : `${item.name} (archived)`)));
  const typeSelect = h('select', { class: 'select', style: 'width: 180px', 'aria-label': 'Type' },
    h('option', { value: '' }, 'All types'),
    Object.entries(TYPES).map(([value, [label]]) => h('option', { value, selected: value === filters.movementType }, label)));
  const periodSelect = h('select', { class: 'select', style: 'width: 160px', 'aria-label': 'Date' },
    [['30', 'Last 30 days'], ['today', 'Today'], ['month', 'This month'], ['any', 'Any date']].map(([value, label]) => h('option', { value, selected: value === filters.period }, label)));
  itemSelect.addEventListener('change', () => { filters.itemId = itemSelect.value; filters.pageNumber = 1; load(); });
  typeSelect.addEventListener('change', () => { filters.movementType = typeSelect.value; filters.pageNumber = 1; load(); });
  periodSelect.addEventListener('change', () => { filters.period = periodSelect.value; filters.pageNumber = 1; load(); });
  replaceChildren(filtersBox, itemSelect, typeSelect, periodSelect);
}

function dateRange() {
  const today = todayIso();
  if (filters.period === 'today') return { fromDate: today, toDate: today };
  if (filters.period === 'month') return { fromDate: `${today.slice(0, 8)}01`, toDate: today };
  if (filters.period === '30') return { fromDate: addDays(today, -29), toDate: today };
  return {};
}

// ---------- Lists ----------
function pager(page) {
  const footer = h('div', { class: 'pagination' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return footer;
}

// A tick for a Low or Out item (active only); nothing for the others.
function tickBox(item) {
  if (!item.isActive || stockState(item) === 'ok' || !lowList.some((low) => low.id === item.id)) return null;
  const input = h('input', { type: 'checkbox', dataset: { tick: item.id }, checked: !unticked.has(item.id), 'aria-label': `Order ${item.name}` });
  input.addEventListener('change', () => { if (input.checked) unticked.delete(item.id); else unticked.add(item.id); renderStockSummary(); });
  return h('label', { class: 'check', style: 'justify-content: center' }, input);
}

function itemsTable(page) {
  return h('div', { class: 'table-wrap' },
    h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        h('th', { scope: 'col', style: 'width: 40px' }, h('span', { class: 'visually-hidden' }, 'Order')),
        h('th', { scope: 'col' }, 'Item'),
        h('th', { scope: 'col', style: 'width: 22%' }, 'Level ', h('span', { class: 'text-secondary', style: 'font-weight: var(--weight-regular)' }, '(line = minimum)')),
        ['In stock', 'Minimum', 'Price'].map((label) => h('th', { scope: 'col', class: 'num' }, label)),
        h('th', { scope: 'col' }, 'Last change'),
        h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
      h('tbody', {}, page.items.map((item) => h('tr', { dataset: { href: '1' }, onclick: (event) => { if (!event.target.closest('a, button, input, .tick-cell')) openItem(item.id); } },
        h('td', { class: 'tick-cell' }, tickBox(item)),
        h('td', {}, h('span', { class: 'chip-row', style: 'align-items: center' },
          h('button', { class: 'btn-link', type: 'button', onclick: () => openItem(item.id) }, item.name), stockBadge(item))),
        h('td', {}, item.isActive ? levelBar(item) : null),
        h('td', { class: 'num', style: qtyStyle(item) }, unitText(item.quantity, item.unit)),
        h('td', { class: 'num text-secondary' }, formatNumber(item.minimumQuantity)),
        h('td', { class: 'num money' }, formatMoney(item.price)),
        h('td', { class: 'text-secondary tabular' }, formatDateTime(item.updatedAt)),
        h('td', { class: 'num' }, item.isActive ? h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => changeStock(item) }, 'Change stock') : null))))),
    pager(page));
}

function historyTable(page) {
  return h('div', { class: 'table-wrap' },
    h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        ['When', 'Item', 'Type'].map((label) => h('th', { scope: 'col' }, label)),
        ['Change', 'After'].map((label) => h('th', { scope: 'col', class: 'num' }, label)),
        ['By', 'Reason'].map((label) => h('th', { scope: 'col' }, label)))),
      h('tbody', {}, page.items.map((move) => h('tr', {},
        h('td', { class: 'text-secondary tabular' }, formatDateTime(move.createdAt)),
        h('td', {}, h('button', { class: 'btn-link', type: 'button', onclick: () => openItem(move.inventoryItemId) }, move.inventoryItemName)),
        h('td', {}, typeBadge(move.movementType)),
        h('td', { class: 'num' }, changeText(move.quantityChange)),
        h('td', { class: 'num' }, formatNumber(move.quantityAfter)),
        h('td', { class: 'text-secondary' }, move.performedByName),
        h('td', {}, move.purchaseOrderId
          ? h('a', { href: `purchase-orders.html?open=${move.purchaseOrderId}` }, move.reason || 'Purchase order')
          : (move.reason || '—')))))),
    pager(page));
}

let loading = 0;
async function load() {
  const request = ++loading;
  replaceChildren(listArea, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(6, 6)))));
  try {
    const [page, itemsCount, lowItems] = await Promise.all([
      filters.tab === 'history'
        ? api.get('/inventory/movements', { inventoryItemId: filters.itemId, movementType: filters.movementType, ...dateRange(), pageNumber: filters.pageNumber, pageSize: PAGE_SIZE })
        : api.get('/inventory', { searchTerm: filters.searchTerm, lowStockOnly: filters.tab === 'low', includeInactive: filters.tab === 'items' && filters.includeInactive, sortBy: 'name', pageNumber: filters.pageNumber, pageSize: PAGE_SIZE }),
      api.get('/inventory', { pageNumber: 1, pageSize: 1 }),
      fetchAllPages('/inventory', { lowStockOnly: true, sortBy: 'name' }),
    ]);
    if (request !== loading) return;
    counts.items = itemsCount.totalCount;
    lowList = lowItems.filter((item) => item.isActive !== false);
    counts.low = lowList.length;
    counts.out = lowList.filter((item) => stockState(item) === 'out').length;
    renderTabs();
    renderStockSummary();
    if (!page.items.length) {
      replaceChildren(listArea, h('div', { class: 'card' }, emptyState(
        filters.tab === 'history'
          ? { icon: 'clipboard-text', title: 'No stock changes', text: 'Use, damage, corrections and deliveries show here.' }
          : filters.searchTerm
            ? { icon: 'search', title: 'No items match', text: 'Try another name.' }
            : filters.tab === 'low'
              ? { icon: 'circle-check', title: 'Nothing is low', text: 'Items at or below their minimum show here.' }
              : { icon: 'package', title: 'No items yet', text: 'Add the materials the clinic keeps, with a minimum for each.', action: h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openItemForm(null) }, icon('plus'), 'Add item') })));
      return;
    }
    replaceChildren(listArea, filters.tab === 'history' ? historyTable(page) : itemsTable(page));
  } catch (error) {
    if (request === loading) showLoadError(listArea, error, load);
  }
}

// ---------- Item panel ----------
async function openItem(itemId) {
  const drawer = openDrawer({ title: 'Item', body: [h('div', { class: 'skeleton', style: 'height: 240px' })], onClose: () => load() });
  let item; let moves;
  try {
    [item, moves] = await Promise.all([
      api.get(`/inventory/${itemId}`),
      api.get('/inventory/movements', { inventoryItemId: itemId, pageNumber: 1, pageSize: 5 }),
    ]);
  } catch (error) {
    drawer.body.replaceChildren(h('p', { class: 'text-secondary' }, error.message));
    return;
  }
  drawer.setTitle(item.name);
  const badge = stockBadge(item);
  drawer.body.replaceChildren(h('div', { class: 'section', style: 'gap: var(--space-5)' },
    badge ? h('div', {}, badge) : null,
    h('dl', { class: 'details' },
      h('dt', {}, 'In stock'), h('dd', { style: qtyStyle(item) || 'font-weight: var(--weight-semibold)' }, unitText(item.quantity, item.unit)),
      h('dt', {}, 'Minimum'), h('dd', {}, unitText(item.minimumQuantity, item.unit), h('span', { class: 'text-caption text-secondary', style: 'display: block' }, 'Low stock shows at this number or below')),
      h('dt', {}, 'Price per unit'), h('dd', {}, formatMoney(item.price), h('span', { class: 'text-caption text-secondary', style: 'display: block' }, 'Updated from the last delivery')),
      h('dt', {}, 'Last change'), h('dd', {}, formatDateTime(item.updatedAt))),
    h('div', {},
      h('div', { class: 'card-header', style: 'margin-bottom: var(--space-2)' }, h('h3', {}, 'Recent changes'),
        h('a', { class: 'btn-link', href: '#history', onclick: (event) => {
          event.preventDefault(); drawer.close();
          filters.tab = 'history'; filters.itemId = String(item.id); filters.pageNumber = 1;
          history.replaceState(null, '', '#history'); renderTabs(); renderFilters(); load();
        } }, 'See all')),
      moves.items.length
        ? moves.items.map((move) => h('div', { class: 'pay-line' },
          h('span', {}, h('span', { style: 'display: block' }, TYPES[move.movementType]?.[0] || move.movementType,
            h('span', { class: 'text-caption text-secondary' }, ` · ${formatDateTime(move.createdAt)} · ${move.performedByName}`)),
          move.reason ? h('span', { class: 'text-caption text-secondary' }, move.reason) : null),
          changeText(move.quantityChange)))
        : h('p', { class: 'text-small text-secondary' }, 'No changes yet.'))));

  const actions = item.isActive
    ? [h('button', { class: 'btn btn-ghost-danger', type: 'button', style: 'margin-inline-end: auto', onclick: () => archive(item, drawer) }, 'Archive'),
      h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => { drawer.close(); openItemForm(item); } }, 'Edit'),
      h('button', { class: 'btn btn-primary', type: 'button', onclick: async () => { if (await changeStock(item)) { drawer.close(); openItem(item.id); } } }, 'Change stock')]
    : [h('span', { class: 'text-small text-secondary', style: 'margin-inline-end: auto; align-self: center' }, 'Archived: hidden from lists and new orders.'),
      h('button', { class: 'btn btn-primary', type: 'button', onclick: () => setActive(item, true, drawer) }, 'Restore')];
  drawer.element.querySelector('.drawer-footer')?.remove();
  drawer.element.append(h('div', { class: 'drawer-footer' }, actions));
}

const itemBody = (item, isActive) => ({ name: item.name, unit: item.unit, minimumQuantity: item.minimumQuantity, price: item.price, isActive });

async function archive(item, drawer) {
  const ok = await confirmDialog({ title: `Archive ${item.name}?`, message: 'It disappears from the lists and from new purchase orders. Its history stays, and you can restore it later.', confirmLabel: 'Archive', cancelLabel: 'Keep it', tone: 'danger' });
  if (ok) setActive(item, false, drawer);
}
async function setActive(item, isActive, drawer) {
  try {
    await api.put(`/inventory/${item.id}`, itemBody(item, isActive));
    showToast(`${item.name} ${isActive ? 'restored' : 'archived'}`);
    drawer.close();
    if (isActive) openItem(item.id);
  } catch (error) { showToast(error.message, { type: 'error' }); }
}

// ---------- Change stock ----------
const CHANGE_TYPES = [
  ['Usage', 'Used', 'Taken from the shelf for patients.', 'e.g. Used for Huda Salem'],
  ['Damaged', 'Damaged or expired', 'Broken, wet or past its date. Taken off the stock.', 'e.g. Past its date'],
  ['Adjustment', 'Correction', 'The count on the shelf is different. Add or remove the difference.', 'e.g. Count after stock check'],
];
async function changeStock(item) {
  let type = 'Usage';
  let direction = -1;
  const typeHelp = h('p', { class: 'field-help' });
  const typeChips = h('div', { class: 'chip-row', role: 'group', 'aria-label': 'What happened' });
  const dirChips = h('div', { class: 'chip-row', role: 'group', 'aria-label': 'Direction' });
  const quantity = field({ name: 'change', label: `Quantity${item.unit ? ` (${item.unit})` : ''}`, required: true, value: '1' });
  const qtyInput = quantity.querySelector('input');
  qtyInput.setAttribute('inputmode', 'numeric');
  qtyInput.style.width = '120px';
  const reason = field({ name: 'reason', label: 'Reason' });
  const reasonInput = reason.querySelector('input');
  reasonInput.setAttribute('maxlength', 200);
  const after = h('div', { class: 'book-summary', 'aria-live': 'polite' });

  function render() {
    const [, , help, hint] = CHANGE_TYPES.find(([key]) => key === type);
    typeHelp.textContent = help;
    reasonInput.placeholder = hint;
    const label = reason.querySelector('label');
    replaceChildren(label, 'Reason', type === 'Usage' ? ' (optional)' : h('span', { class: 'required', 'aria-hidden': 'true' }, '*'));
    replaceChildren(typeChips, CHANGE_TYPES.map(([key, text]) => h('button', {
      class: 'chip chip-filter', type: 'button', 'aria-pressed': String(type === key),
      onclick: () => { type = key; if (key !== 'Adjustment') direction = -1; clearFieldErrors(form()); render(); },
    }, text)));
    dirChips.hidden = type !== 'Adjustment';
    replaceChildren(dirChips, [[-1, 'Remove'], [1, 'Add']].map(([value, text]) => h('button', {
      class: 'chip chip-filter', type: 'button', 'aria-pressed': String(direction === value),
      onclick: () => { direction = value; render(); },
    }, text)));
    const amount = Number(qtyInput.value);
    const next = item.quantity + direction * (Number.isInteger(amount) && amount > 0 ? amount : 0);
    after.textContent = next < 0
      ? `Only ${unitText(item.quantity, item.unit)} in stock.`
      : `After saving: ${unitText(next, item.unit)}${next <= item.minimumQuantity ? ' · Low stock' : ''}`;
  }
  const form = () => qtyInput.form;
  qtyInput.addEventListener('input', render);

  render();
  const done = await formDialog({
    title: `Change stock · ${item.name}`,
    message: `In stock now: ${unitText(item.quantity, item.unit)}. Deliveries are added from Purchase orders.`,
    confirmLabel: 'Save',
    fields: [
      h('div', { class: 'field', dataset: { field: 'movementType' } }, h('span', { class: 'field-label' }, 'What happened'), typeChips, typeHelp),
      dirChips, quantity, reason, after,
    ],
    onSubmit: async (formElement) => {
      const amount = Number(qtyInput.value.trim());
      const errors = {};
      if (!Number.isInteger(amount) || amount < 1) errors.change = 'Enter a whole number of 1 or more.';
      else if (direction < 0 && amount > item.quantity) errors.change = `Only ${unitText(item.quantity, item.unit)} in stock.`;
      if (type !== 'Usage' && !reasonInput.value.trim()) errors.reason = 'Write a reason.';
      if (Object.keys(errors).length) { showFieldErrors(formElement, errors); return false; }
      const saved = await api.post(`/inventory/${item.id}/adjustments`, { movementType: type, change: direction * amount, reason: reasonInput.value.trim() || null });
      showToast(`${saved.name}: ${unitText(saved.quantity, saved.unit)} left`);
      return true;
    },
  });
  if (done) load();
  return done;
}

// ---------- Add / edit item ----------
function openItemForm(item) {
  const isNew = !item;
  const name = field({ name: 'name', label: 'Name', required: true, value: item ? item.name : '', placeholder: 'e.g. Composite resin A2' });
  name.querySelector('input').setAttribute('maxlength', 100);
  const unit = field({ name: 'unit', label: 'Unit', value: item ? item.unit || '' : '', placeholder: 'box, pack, syringe…' });
  unit.querySelector('input').setAttribute('maxlength', 20);
  const quantity = field({ name: 'quantity', label: 'In stock now', value: '0', help: 'What is on the shelf today. Later changes go through Change stock.' });
  const minimum = field({ name: 'minimumQuantity', label: 'Minimum', value: item ? String(item.minimumQuantity) : '0', help: 'At this number or below, the item shows as Low stock.' });
  const price = field({ name: 'price', label: 'Price per unit (JD)', value: item ? Number(item.price).toFixed(2) : '0.00', help: 'Used for new purchase orders. Each delivery updates it.' });
  [quantity, minimum].forEach((wrapper) => wrapper.querySelector('input').setAttribute('inputmode', 'numeric'));
  price.querySelector('input').setAttribute('inputmode', 'decimal');
  const saveButton = h('button', { class: 'btn btn-primary', type: 'submit' }, isNew ? 'Add item' : 'Save');
  const form = h('form', { novalidate: true, class: 'section', style: 'gap: var(--space-4)' }, name, unit, isNew ? quantity : null, minimum, price);
  let dirty = false;
  form.addEventListener('input', () => { dirty = true; clearFieldErrors(form); });
  const drawer = openDrawer({
    title: isNew ? 'Add item' : `Edit · ${item.name}`,
    body: [form],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'), saveButton],
    isDirty: () => dirty,
  });
  saveButton.addEventListener('click', (event) => { event.preventDefault(); form.requestSubmit(); });

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    const inputs = form.elements;
    const values = { name: inputs.name.value.trim(), unit: inputs.unit.value.trim() || null, minimumQuantity: Number(inputs.minimumQuantity.value), price: Number(inputs.price.value) };
    const errors = {};
    if (!values.name) errors.name = 'Write the item name.';
    if (!Number.isInteger(values.minimumQuantity) || values.minimumQuantity < 0) errors.minimumQuantity = 'Numbers must be 0 or more.';
    if (Number.isNaN(values.price) || values.price < 0) errors.price = 'Numbers must be 0 or more.';
    if (isNew) {
      values.quantity = Number(inputs.quantity.value);
      if (!Number.isInteger(values.quantity) || values.quantity < 0) errors.quantity = 'Numbers must be 0 or more.';
    }
    if (Object.keys(errors).length) { showFieldErrors(form, errors); return; }
    try {
      const saved = await withLoading(saveButton, () => (isNew
        ? api.post('/inventory', values)
        : api.put(`/inventory/${item.id}`, { ...values, isActive: item.isActive })));
      dirty = false;
      drawer.close();
      showToast(isNew ? `${saved.name} added` : 'Item saved');
      load();
      openItem(saved.id);
    } catch (error) {
      if (error.status === 409) showFieldErrors(form, { name: 'An item with this name already exists.' });
      else if (!showFieldErrors(form, error.fields || {})) showFieldErrors(form, { _form: error.message });
    }
  });
}

// ---------- Start ----------
async function loadAllItems() {
  try { allItems = await fetchAllPages('/inventory', { includeInactive: true, sortBy: 'name' }); } catch { allItems = []; }
}
if (user.role === 'Admin') {
  api.get('/purchase-orders', { status: 'Submitted', pageNumber: 1, pageSize: 1 }).then((page) => setNavCounter('purchaseOrders', page.totalCount)).catch(() => {});
}
renderTabs();
renderFilters();
load();
const openId = Number(new URLSearchParams(location.search).get('open'));
if (openId) openItem(openId);
