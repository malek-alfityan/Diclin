// purchase-orders.js — Purchase orders (docs/en/SCREENS.md §4 #19). All staff. Wave 6 of phase 4.
// Design: "Wave 6 · Purchase orders" board in the Diclin prototype canvas.
// Page address: purchase-orders.html[#waiting | #ordered][?open=<orderId>][?new=low]
// API: GET /purchase-orders (status, searchTerm), GET /purchase-orders/{id}, POST /purchase-orders,
//      PUT /purchase-orders/{id}, POST /purchase-orders/{id}/status, POST /purchase-orders/{id}/receive,
//      GET /inventory (items for the order lines and the low-stock list).
//
// Rules shown in the UI (the backend checks them again):
//   - Draft → Submitted (send for approval) → Ordered (admin approves) → Received / Partly received
//   - Submitted can go back to Draft; Draft, Submitted and Ordered can be cancelled
//   - only Draft orders can be edited; a dentist makes drafts and edits only their own,
//     and cannot send, approve, cancel or receive
//   - receiving adds the quantities to Inventory and updates each item's price
//
// ─ Value reference ─
// TABS            = tab key → [label, statuses it shows]
// STATUS          = order status → [label, badge class]
// isStaff         = Secretary or Admin (dentists only make drafts)
// lowQty(item)    = suggested amount for a low-stock item: twice the minimum minus what is left, at least 1

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatDateTime, formatMoney, formatNumber } from '../core/format.js';
import { renderStaffShell, setNavCounter } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { openDrawer } from '../ui/drawer.js';
import { confirmDialog } from '../ui/dialog.js';
import { field, showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { renderPagination } from '../ui/pagination.js';
import { emptyState, showLoadError, skeletonRows } from '../ui/states.js';
import { showToast } from '../ui/toast.js';
import { fetchAllPages } from '../ui/appointments.js';

const user = await requireRole(['Secretary', 'Dentist', 'Admin']);
renderStaffShell({ user, active: 'purchaseOrders' });

const isStaff = user.role !== 'Dentist';
const isAdmin = user.role === 'Admin';
const PAGE_SIZE = 20;
const STATUS = {
  Draft: ['Draft', 'badge-neutral'],
  Submitted: ['Waiting for approval', 'badge-warning'],
  Ordered: ['Ordered', 'badge-info'],
  PartiallyReceived: ['Partly received', 'badge-info'],
  Received: ['Received', 'badge-success'],
  Cancelled: ['Cancelled', 'badge-neutral'],
};
const TABS = {
  all: ['All', null],
  Draft: ['Drafts', ['Draft']],
  Submitted: ['Waiting for approval', ['Submitted']],
  Ordered: ['Ordered', ['Ordered', 'PartiallyReceived']],
  Received: ['Received', ['Received']],
  Cancelled: ['Cancelled', ['Cancelled']],
};
const filters = { tab: location.hash === '#waiting' ? 'Submitted' : location.hash === '#ordered' ? 'Ordered' : 'all', searchTerm: '', pageNumber: 1 };
const counts = {};
let items = [];          // active inventory items, for the order lines
let allItems = [];       // every item, archived too: names for the list (its lines come without names)
const listArea = document.getElementById('list-area');
const actionsBox = document.getElementById('page-actions');

const statusBadge = (status) => { const [label, cls] = STATUS[status] || [status, 'badge-neutral']; return h('span', { class: `badge ${cls}` }, label); };
const lowItems = () => items.filter((item) => item.quantity <= item.minimumQuantity);
const lowQty = (item) => Math.max(item.minimumQuantity * 2 - item.quantity, 1);
const itemById = (id) => items.find((item) => item.id === Number(id));
const unitOf = (line) => allItems.find((item) => item.id === line.inventoryItemId)?.unit;
const lineName = (line) => line.inventoryItemName || allItems.find((item) => item.id === line.inventoryItemId)?.name || 'Item';
const unitText = (count, unit) => `${formatNumber(count)}${unit ? ` ${unit}` : ''}`;

// ---------- Header, tabs, banner ----------
function renderActions() {
  const low = lowItems();
  replaceChildren(actionsBox,
    low.length ? h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => openOrderForm(null, low.map((item) => ({ inventoryItemId: item.id, quantity: lowQty(item), unitPrice: item.price }))) },
      icon('alert-triangle'), `Order low-stock items (${low.length})`) : null,
    h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openOrderForm(null, []) }, icon('plus'), 'New order'));
}

const tabsBox = document.getElementById('tabs');
function renderTabs() {
  replaceChildren(tabsBox, Object.entries(TABS).map(([key, [label]]) => h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(filters.tab === key),
    onclick: () => { if (filters.tab !== key) { filters.tab = key; filters.pageNumber = 1; renderTabs(); load(); } },
  }, label, counts[key] == null ? null : h('span', { class: 'tab-count' }, formatNumber(counts[key])))));
}

function renderWaiting() {
  const waiting = counts.Submitted || 0;
  if (isAdmin) setNavCounter('purchaseOrders', waiting);
  const box = document.getElementById('waiting-banner');
  if (!isAdmin || !waiting || filters.tab === 'Submitted') { replaceChildren(box); return; }
  replaceChildren(box, h('div', { class: 'banner banner-warning' }, icon('clock'),
    h('span', { class: 'banner-text' }, `${waiting} order${waiting === 1 ? ' is' : 's are'} waiting for your approval.`),
    h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => { filters.tab = 'Submitted'; filters.pageNumber = 1; renderTabs(); load(); } }, 'Show')));
}

const search = document.getElementById('search');
let searchTimer;
search.addEventListener('input', () => {
  clearTimeout(searchTimer);
  searchTimer = setTimeout(() => { filters.searchTerm = search.value.trim(); filters.pageNumber = 1; load(); }, 300);
});
document.getElementById('search-form').addEventListener('submit', (event) => event.preventDefault());

// ---------- List ----------
function itemsText(order) {
  const names = order.items.map(lineName);
  return `${names.length} item${names.length === 1 ? '' : 's'} · ${names.slice(0, 2).join(', ')}${names.length > 2 ? '…' : ''}`;
}
const arrivedLines = (order) => order.items.filter((line) => line.remainingQuantity <= 0).length;

function ordersTable(page) {
  const footer = h('div', { class: 'pagination' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return h('div', { class: 'table-wrap' },
    h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        ['Order', 'Status', 'Items', 'Made by', 'Created'].map((label) => h('th', { scope: 'col' }, label)),
        h('th', { scope: 'col', class: 'num' }, 'Total'))),
      h('tbody', {}, page.items.map((order) => h('tr', { dataset: { href: '1' }, onclick: (event) => { if (!event.target.closest('a, button')) openOrder(order.id); } },
        h('td', {}, h('button', { class: 'btn-link tabular', type: 'button', onclick: () => openOrder(order.id) }, order.orderNumber)),
        h('td', {}, statusBadge(order.status)),
        h('td', {}, itemsText(order), order.status === 'PartiallyReceived'
          ? h('span', { class: 'text-caption text-secondary', style: 'display: block' }, `${arrivedLines(order)} of ${order.items.length} lines arrived`) : null),
        h('td', { class: 'text-secondary' }, order.createdByName),
        h('td', { class: 'text-secondary tabular' }, formatDate(order.createdAt)),
        h('td', { class: 'num money' }, formatMoney(order.totalCost)))))),
    footer);
}

async function loadCounts() {
  const results = await Promise.all(['all', 'Draft', 'Submitted', 'Ordered', 'PartiallyReceived', 'Received', 'Cancelled'].map((status) =>
    api.get('/purchase-orders', { status: status === 'all' ? '' : status, pageNumber: 1, pageSize: 1 }).then((page) => [status, page.totalCount])));
  const byStatus = Object.fromEntries(results);
  Object.assign(counts, byStatus, { Ordered: byStatus.Ordered + byStatus.PartiallyReceived });
}

async function fetchPage() {
  const statuses = TABS[filters.tab][1];
  const base = { searchTerm: filters.searchTerm, sortBy: 'createdAt' };
  if (!statuses || statuses.length === 1) {
    return api.get('/purchase-orders', { ...base, status: statuses ? statuses[0] : '', pageNumber: filters.pageNumber, pageSize: PAGE_SIZE });
  }
  // Ordered tab = Ordered + Partly received: open orders are few, so both lists come whole
  const lists = await Promise.all(statuses.map((status) => fetchAllPages('/purchase-orders', { ...base, status })));
  const all = lists.flat().sort((a, b) => b.createdAt.localeCompare(a.createdAt));
  return { items: all, pageNumber: 1, pageSize: Math.max(all.length, 1), totalCount: all.length, totalPages: 1 };
}

let loading = 0;
async function load() {
  const request = ++loading;
  replaceChildren(listArea, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(6, 6)))));
  try {
    const [page] = await Promise.all([fetchPage(), loadCounts()]);
    if (request !== loading) return;
    renderTabs();
    renderWaiting();
    if (!page.items.length) {
      replaceChildren(listArea, h('div', { class: 'card' }, emptyState(filters.searchTerm
        ? { icon: 'search', title: 'No orders match', text: 'Check the order number.' }
        : filters.tab === 'all'
          ? { icon: 'truck-delivery', title: 'No purchase orders yet', text: 'Make an order when materials run low.', action: h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openOrderForm(null, []) }, icon('plus'), 'New order') }
          : { icon: 'truck-delivery', title: `No orders in ${TABS[filters.tab][0]}`, text: 'Orders show here when they reach this step.' })));
      return;
    }
    replaceChildren(listArea, ordersTable(page));
  } catch (error) {
    if (request === loading) showLoadError(listArea, error, load);
  }
}

// ---------- Order panel ----------
function stepText(order) {
  const own = order.createdByUserId === user.userId;
  switch (order.status) {
    case 'Draft': return isStaff ? "A draft. Check it, then send it for the admin's approval." : own ? 'Your draft. The secretary sends it for approval.' : 'A draft by someone else. Only they or the secretary can change it.';
    case 'Submitted': return isAdmin ? 'Waiting for your approval. Approve it, or return it to draft.' : "Waiting for the admin's approval.";
    case 'Ordered': return 'Approved. When the delivery comes, press Receive delivery: the stock goes up by itself.';
    case 'PartiallyReceived': return 'Part of it came. Receive the rest when it arrives, or close the order.';
    default: return '';
  }
}

async function openOrder(orderId) {
  const drawer = openDrawer({ title: 'Purchase order', wide: true, body: [h('div', { class: 'skeleton', style: 'height: 260px' })], onClose: () => load() });
  let order;
  try { order = await api.get(`/purchase-orders/${orderId}`); } catch (error) {
    drawer.body.replaceChildren(h('p', { class: 'text-secondary' }, error.message));
    return;
  }
  showOrder(drawer, order);
}

function setFooter(drawer, buttons) {
  drawer.element.querySelector('.drawer-footer')?.remove();
  const shown = buttons.filter(Boolean);
  if (shown.length) drawer.element.append(h('div', { class: 'drawer-footer' }, shown));
}

function showOrder(drawer, order) {
  drawer.setTitle(order.orderNumber);
  const st = order.status;
  const showArrived = ['Ordered', 'PartiallyReceived', 'Received'].includes(st);
  const step = stepText(order);
  drawer.body.replaceChildren(h('div', { class: 'section', style: 'gap: var(--space-5)' },
    h('div', {}, statusBadge(st)),
    step ? h('div', { class: 'banner banner-info' }, icon('info-circle'), h('span', { class: 'banner-text' }, step)) : null,
    h('dl', { class: 'details' },
      h('dt', {}, 'Made by'), h('dd', {}, order.createdByName),
      h('dt', {}, 'Created'), h('dd', {}, formatDateTime(order.createdAt)),
      order.receivedAt ? [h('dt', {}, 'Received'), h('dd', {}, formatDateTime(order.receivedAt))] : null,
      h('dt', {}, 'Note'), h('dd', { style: 'white-space: pre-wrap' }, order.notes || '—')),
    h('div', { class: 'table-wrap' }, h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        h('th', { scope: 'col' }, 'Item'),
        ['Qty', 'Unit price', 'Total'].map((label) => h('th', { scope: 'col', class: 'num' }, label)),
        showArrived ? h('th', { scope: 'col', class: 'num' }, 'Arrived') : null)),
      h('tbody', {}, order.items.map((line) => {
        const unit = unitOf(line);
        const tone = line.receivedQuantity >= line.quantity ? 'success' : line.receivedQuantity > 0 ? 'warning' : 'neutral';
        return h('tr', {},
          h('td', {}, lineName(line)),
          h('td', { class: 'num' }, unitText(line.quantity, unit)),
          h('td', { class: 'num money' }, formatMoney(line.unitPrice)),
          h('td', { class: 'num money' }, formatMoney(line.lineTotal)),
          showArrived ? h('td', { class: 'num', style: `color: var(--status-${tone}-text)` }, `${formatNumber(line.receivedQuantity)} of ${formatNumber(line.quantity)}`) : null);
      })),
      h('tfoot', {}, h('tr', {},
        h('td', { colspan: 3, style: 'font-weight: var(--weight-semibold)' }, 'Total'),
        h('td', { class: 'num money', style: 'font-weight: var(--weight-semibold)' }, formatMoney(order.totalCost)),
        showArrived ? h('td', {}) : null))))));

  const own = order.createdByUserId === user.userId;
  const button = (label, cls, onclick, extra = {}) => h('button', { class: `btn ${cls}`, type: 'button', onclick, ...extra }, label);
  const canCancel = isStaff && ['Draft', 'Submitted', 'Ordered'].includes(st);
  const canEdit = st === 'Draft' && (isStaff || own);
  setFooter(drawer, [
    canCancel ? button('Cancel order', 'btn-ghost-danger', () => cancelOrder(drawer, order), { style: 'margin-inline-end: auto' }) : null,
    canEdit ? button('Edit', 'btn-secondary', () => { drawer.close(); openOrderForm(order, order.items); }) : null,
    st === 'Draft' && isStaff ? button('Send for approval', 'btn-primary', () => changeStatus(drawer, order, 'Submitted', 'sent for approval')) : null,
    st === 'Submitted' && isStaff ? button('Return to draft', 'btn-secondary', () => changeStatus(drawer, order, 'Draft', 'returned to draft')) : null,
    st === 'Submitted' && isAdmin ? button('Approve', 'btn-approve', () => changeStatus(drawer, order, 'Ordered', 'approved')) : null,
    ['Ordered', 'PartiallyReceived'].includes(st) && isStaff ? button('Receive delivery', 'btn-primary', () => showReceive(drawer, order)) : null,
  ]);
}

async function changeStatus(drawer, order, newStatus, done) {
  try {
    const saved = await api.post(`/purchase-orders/${order.id}/status`, { newStatus });
    showToast(`${order.orderNumber} ${done}`);
    showOrder(drawer, saved);
    load();
  } catch (error) { showToast(error.message, { type: 'error' }); }
}

async function cancelOrder(drawer, order) {
  const ok = await confirmDialog({
    title: `Cancel ${order.orderNumber}?`,
    message: order.status === 'Ordered' ? 'The order was already sent to the supplier. Tell them too.' : 'It stays in the list as Cancelled. Nothing is added to Inventory.',
    confirmLabel: 'Cancel order', cancelLabel: 'Keep order', tone: 'danger',
  });
  if (ok) changeStatus(drawer, order, 'Cancelled', 'cancelled');
}

// ---------- Receive delivery ----------
function showReceive(drawer, order) {
  let mode = 'Full';
  const open = order.items.filter((line) => line.remainingQuantity > 0);
  const inputs = new Map();
  const modeChips = h('div', { class: 'chip-row', role: 'group', 'aria-label': 'What arrived' });
  const linesBox = h('div', { class: 'section', style: 'gap: var(--space-3)' });
  const closeBox = h('input', { type: 'checkbox', name: 'closeRemaining' });
  const closeLabel = h('label', { class: 'check' }, closeBox, h('span', {}, "Close the order: the rest won't come"));
  const note = field({ name: 'notes', label: 'Note (optional)', placeholder: 'e.g. Invoice 5521 from the supplier' });
  note.querySelector('input').setAttribute('maxlength', 150);
  const summary = h('div', { class: 'book-summary', 'aria-live': 'polite' });
  const errorBox = h('div', { class: 'field', dataset: { field: 'lines' } });
  const form = h('form', { novalidate: true, class: 'section', style: 'gap: var(--space-4)' },
    h('div', { class: 'field' }, h('span', { class: 'field-label' }, 'What arrived'), modeChips),
    linesBox, closeLabel, errorBox, note, summary);

  open.forEach((line) => {
    const input = h('input', { class: 'input', inputmode: 'numeric', value: String(line.remainingQuantity), style: 'width: 96px', 'aria-label': `${lineName(line)} arrived` });
    input.addEventListener('input', () => { clearFieldErrors(form); render(); });
    inputs.set(line.id, input);
  });

  function render() {
    replaceChildren(modeChips, [['Full', 'Everything arrived'], ['Partial', 'Only part of it']].map(([key, label]) => h('button', {
      class: 'chip chip-filter', type: 'button', 'aria-pressed': String(mode === key),
      onclick: () => { mode = key; clearFieldErrors(form); render(); },
    }, label)));
    const partial = mode === 'Partial';
    linesBox.hidden = !partial;
    closeLabel.hidden = !partial;
    if (partial && !linesBox.childElementCount) {
      linesBox.append(...open.map((line) => h('div', { class: 'pay-line' },
        h('span', {}, lineName(line), h('span', { class: 'text-caption text-secondary', style: 'display: block' }, `${unitText(line.remainingQuantity, unitOf(line))} expected`)),
        inputs.get(line.id))));
    }
    const pieces = open.map((line) => (partial ? Math.max(Number(inputs.get(line.id).value) || 0, 0) : line.remainingQuantity));
    summary.textContent = `Adds ${formatNumber(pieces.reduce((a, b) => a + b, 0))} units to Inventory and updates the prices.`;
  }
  closeBox.addEventListener('change', () => clearFieldErrors(form));
  render();

  drawer.setTitle(`Receive delivery · ${order.orderNumber}`);
  drawer.body.replaceChildren(form);
  const saveButton = h('button', { class: 'btn btn-primary', type: 'button' }, 'Add to stock');
  setFooter(drawer, [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => showOrder(drawer, order) }, 'Back'), saveButton]);
  saveButton.addEventListener('click', () => form.requestSubmit());

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    const body = { mode, lines: [], closeRemaining: false, notes: note.querySelector('input').value.trim() || null };
    if (mode === 'Partial') {
      for (const line of open) {
        const text = inputs.get(line.id).value.trim();
        const value = Number(text);
        if (text === '' || !Number.isInteger(value) || value < 0 || value > line.remainingQuantity) {
          showFieldErrors(form, { lines: `${lineName(line)}: enter 0 to ${line.remainingQuantity}.` });
          inputs.get(line.id).focus();
          return;
        }
        body.lines.push({ purchaseOrderItemId: line.id, receivedQuantity: value });
      }
      body.closeRemaining = closeBox.checked;
      if (body.lines.every((line) => line.receivedQuantity === 0) && !body.closeRemaining) {
        showFieldErrors(form, { lines: 'Nothing arrived. Enter what came, or close the order.' });
        return;
      }
    }
    try {
      const saved = await withLoading(saveButton, () => api.post(`/purchase-orders/${order.id}/receive`, body));
      showToast(saved.status === 'Received' ? `${order.orderNumber} received · stock updated` : `${order.orderNumber} partly received · stock updated`);
      loadItems();
      showOrder(drawer, saved);
      load();
    } catch (error) {
      if (!showFieldErrors(form, error.fields || {})) showFieldErrors(form, { lines: error.message });
    }
  });
}

// ---------- New / edit order ----------
function openOrderForm(order, startLines) {
  const isNew = !order;
  let lines = startLines.map((line) => ({ itemId: line.inventoryItemId, qty: String(line.quantity), price: Number(line.unitPrice ?? itemById(line.inventoryItemId)?.price ?? 0).toFixed(2) }));
  let dirty = false;
  const rowsBox = h('tbody');
  const totalBox = h('span', { class: 'money', style: 'font-weight: var(--weight-semibold)' });
  const note = field({ name: 'notes', label: 'Note for the secretary (optional)', rows: 2, value: order?.notes || '', placeholder: isStaff ? '' : 'e.g. Composite A2 runs out by Thursday' });
  note.querySelector('textarea').setAttribute('maxlength', 500);
  const errorBox = h('div', { class: 'field', dataset: { field: 'items' } });
  const form = h('form', { novalidate: true, class: 'section', style: 'gap: var(--space-4)' },
    h('p', { class: 'text-small text-secondary' }, isStaff ? 'Saved as a draft. Send it for approval when it is ready.' : 'Saved as a draft for the secretary. Add a note to say why.'),
    h('div', { class: 'table-wrap' }, h('table', { class: 'table lines-table' },
      h('thead', {}, h('tr', {},
        h('th', { scope: 'col' }, 'Item'),
        h('th', { scope: 'col', class: 'num', style: 'width: 96px' }, 'Qty'),
        h('th', { scope: 'col', class: 'num', style: 'width: 120px' }, 'Unit price (JD)'),
        h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Remove')))),
      rowsBox)),
    h('div', { class: 'chip-row' },
      h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => addLine() }, icon('plus', { size: 'sm' }), 'Add item'),
      h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => addLow() }, icon('plus', { size: 'sm' }), 'Add all low-stock items')),
    errorBox,
    note,
    h('div', { class: 'book-summary', style: 'display: flex; justify-content: space-between' }, h('span', {}, 'Total'), totalBox));
  form.addEventListener('input', () => { dirty = true; clearFieldErrors(form); });

  const changed = () => { dirty = true; clearFieldErrors(form); renderLines(); };
  function addLine() {
    const free = items.find((item) => !lines.some((line) => Number(line.itemId) === item.id)) || items[0];
    if (!free) return;
    lines.push({ itemId: free.id, qty: '1', price: Number(free.price).toFixed(2) });
    changed();
  }
  function addLow() {
    lowItems().filter((item) => !lines.some((line) => Number(line.itemId) === item.id))
      .forEach((item) => lines.push({ itemId: item.id, qty: String(lowQty(item)), price: Number(item.price).toFixed(2) }));
    changed();
  }
  function renderTotal() {
    totalBox.textContent = formatMoney(lines.reduce((sum, line) => sum + (Number(line.qty) || 0) * (Number(line.price) || 0), 0));
  }
  function renderLines() {
    if (!lines.length) {
      replaceChildren(rowsBox, h('tr', {}, h('td', { colspan: 4, class: 'text-secondary' }, items.length
        ? 'No items yet. Add what you need.'
        : h('span', {}, 'Inventory has no items yet. ', h('a', { href: 'inventory.html' }, 'Add them in Inventory'), ' first.'))));
      renderTotal();
      return;
    }
    replaceChildren(rowsBox, lines.map((line) => {
      const item = itemById(line.itemId);
      const select = h('select', { class: 'select', 'aria-label': 'Item' },
        item ? null : h('option', { value: line.itemId, selected: true }, 'Archived item'),
        items.map((option) => h('option', { value: option.id, selected: option.id === Number(line.itemId) }, option.name)));
      select.addEventListener('change', () => { line.itemId = Number(select.value); line.price = Number(itemById(line.itemId).price).toFixed(2); changed(); });
      const qty = h('input', { class: 'input', inputmode: 'numeric', value: line.qty, 'aria-label': 'Quantity' });
      qty.addEventListener('input', () => { line.qty = qty.value; renderTotal(); });
      const price = h('input', { class: 'input', inputmode: 'decimal', value: line.price, 'aria-label': 'Unit price' });
      price.addEventListener('input', () => { line.price = price.value; renderTotal(); });
      return h('tr', {},
        h('td', {}, select, item ? h('p', { class: 'field-help' },
          `In stock ${unitText(item.quantity, item.unit)} · minimum ${formatNumber(item.minimumQuantity)}${item.quantity <= item.minimumQuantity ? ' · Low stock' : ''}`) : null),
        h('td', { class: 'num' }, qty),
        h('td', { class: 'num' }, price),
        h('td', { class: 'num' }, h('button', { class: 'btn btn-icon btn-sm', type: 'button', 'aria-label': `Remove ${item?.name || 'line'}`, onclick: () => { lines = lines.filter((other) => other !== line); changed(); } }, icon('trash', { size: 'sm' }))));
    }));
    renderTotal();
  }
  renderLines();

  const saveButton = h('button', { class: 'btn btn-primary', type: 'button' }, 'Save draft');
  const drawer = openDrawer({
    title: isNew ? 'New order' : `Edit ${order.orderNumber}`,
    wide: true,
    body: [form],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'), saveButton],
    isDirty: () => dirty,
  });
  dirty = isNew && startLines.length > 0;
  saveButton.addEventListener('click', () => form.requestSubmit());

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    let message = '';
    if (!lines.length) message = 'Add at least one item.';
    else if (lines.some((line) => !(Number.isInteger(Number(line.qty)) && Number(line.qty) >= 1))) message = 'Each quantity must be a whole number of 1 or more.';
    else if (lines.some((line) => String(line.price).trim() === '' || Number.isNaN(Number(line.price)) || Number(line.price) < 0)) message = 'Prices must be 0 or more.';
    else if (new Set(lines.map((line) => Number(line.itemId))).size !== lines.length) message = 'An item is on the list twice. Add the quantities together.';
    if (message) { showFieldErrors(form, { items: message }); return; }
    const body = {
      notes: note.querySelector('textarea').value.trim() || null,
      items: lines.map((line) => ({ inventoryItemId: Number(line.itemId), quantity: Number(line.qty), unitPrice: Number(line.price) })),
    };
    try {
      const saved = await withLoading(saveButton, () => (isNew ? api.post('/purchase-orders', body) : api.put(`/purchase-orders/${order.id}`, body)));
      dirty = false;
      drawer.close();
      showToast(isNew ? `${saved.orderNumber} saved as a draft` : `${saved.orderNumber} saved`);
      load();
      openOrder(saved.id);
    } catch (error) {
      if (!showFieldErrors(form, error.fields || {})) showFieldErrors(form, { items: error.message });
    }
  });
}

// ---------- Start ----------
async function loadItems() {
  try { allItems = await fetchAllPages('/inventory', { includeInactive: true, sortBy: 'name' }); } catch { allItems = []; }
  items = allItems.filter((item) => item.isActive);
  renderActions();
}
renderTabs();
renderActions();
const params = new URLSearchParams(location.search);
loadItems().then(() => {
  load();
  if (params.get('new') === 'low') {
    history.replaceState(null, '', location.pathname);
    const low = lowItems();
    openOrderForm(null, low.map((item) => ({ inventoryItemId: item.id, quantity: lowQty(item), unitPrice: item.price })));
  }
});
const openId = Number(params.get('open'));
if (openId) openOrder(openId);
