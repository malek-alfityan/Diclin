// stock-order.js — "Prepare order": a new purchase order for the low-stock items ticked on Inventory.
// Design: "Dashboard rework · Stock" board in the Diclin prototype canvas (the ticks moved to Inventory, 4 Dec 2026).
// API: POST /purchase-orders, POST /purchase-orders/{id}/status.
//
// Rules (the backend checks them again):
//   - every new order starts as a Draft; Draft → Submitted (send for approval) → Ordered (admin approves)
//   - the secretary sends it for approval; the admin can send and approve at once; a dentist only saves a draft
//
// ─ Value reference ─
// picked   = the inventory items to order ({ id, name, unit, quantity, minimumQuantity, price })
// role     = the signed-in user's role: 'Admin' | 'Secretary' | 'Dentist'
// onDone   = called after an order is saved (also when it was saved but not sent or approved)
// SEND     = role → [button label, statuses to move through after the draft is saved, toast]

import { api } from '../core/api.js';
import { formatNumber } from '../core/format.js';
import { h } from './dom.js';
import { icon } from './icons.js';
import { openDrawer } from './drawer.js';
import { withLoading } from './forms.js';
import { showToast } from './toast.js';
import { lowQty } from './stock.js';

const SEND = {
  Admin: ['Send and approve', ['Submitted', 'Ordered'], 'approved · waiting for delivery'],
  Secretary: ['Send for approval', ['Submitted'], "sent for the admin's approval"],
};
const NOTE = {
  Admin: 'You approve orders, so “Send and approve” makes it Ordered at once. “Save as draft” keeps it in Purchase orders to finish later.',
  Secretary: '“Send for approval” sends it to the admin. “Save as draft” keeps it in Purchase orders to finish later.',
  Dentist: 'Saved as a draft. The secretary sends it, then the admin approves it. You can see it in Purchase orders.',
};

export function openStockOrder(picked, { role, onDone = () => {} }) {
  if (!picked.length) return;
  const send = SEND[role];
  const lines = picked.map((item) => ({
    item,
    input: h('input', { class: 'input', inputmode: 'numeric', value: String(lowQty(item)), style: 'width: 96px; text-align: end', 'aria-label': `Amount of ${item.name}` }),
  }));
  const errorBox = h('p', { class: 'field-error', role: 'alert', hidden: true });
  const body = h('div', { class: 'section', style: 'gap: var(--space-4)' },
    h('div', { class: 'banner banner-info' }, icon('info-circle'), h('span', { class: 'banner-text' }, 'Suggested amounts bring each item back to twice its minimum. Change any of them before saving.')),
    h('div', {}, lines.map(({ item, input }) => h('div', { class: 'pay-line' },
      h('span', {}, h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, item.name),
        h('span', { class: 'text-caption text-secondary' }, `${formatNumber(item.quantity)}${item.unit ? ` ${item.unit}` : ''} left · minimum ${formatNumber(item.minimumQuantity)}`)),
      input))),
    errorBox,
    h('p', { class: 'text-small text-secondary', style: 'margin: 0' }, NOTE[role] || NOTE.Dentist));
  let dirty = false;
  body.addEventListener('input', () => { dirty = true; errorBox.hidden = true; });
  const draftButton = h('button', { class: send ? 'btn btn-secondary' : 'btn btn-primary', type: 'button' }, 'Save as draft');
  const sendButton = send ? h('button', { class: 'btn btn-primary', type: 'button' }, send[0]) : null;
  const drawer = openDrawer({
    title: 'New purchase order',
    body: [body],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', style: 'margin-inline-end: auto', onclick: () => drawer.close() }, 'Cancel'), draftButton, sendButton],
    isDirty: () => dirty,
  });

  async function save(steps, button) {
    const amounts = lines.map(({ input }) => Number(input.value.trim()));
    const bad = lines.find((line, index) => !(Number.isInteger(amounts[index]) && amounts[index] >= 1));
    if (bad) { errorBox.textContent = `${bad.item.name}: enter a whole number of 1 or more.`; errorBox.hidden = false; bad.input.focus(); return; }
    let order;
    try {
      order = await withLoading(button, async () => {
        let saved = await api.post('/purchase-orders', { notes: null, items: lines.map(({ item }, index) => ({ inventoryItemId: item.id, quantity: amounts[index], unitPrice: item.price })) });
        try {
          for (const newStatus of steps) saved = await api.post(`/purchase-orders/${saved.id}/status`, { newStatus });
        } catch (error) {
          error.savedOrder = saved;
          throw error;
        }
        return saved;
      });
    } catch (error) {
      if (!error.savedOrder) { errorBox.textContent = error.message; errorBox.hidden = false; return; }
      dirty = false;
      drawer.close();
      showToast(`${error.savedOrder.orderNumber} was saved, but not sent: ${error.message} Finish it in Purchase orders.`, { type: 'error' });
      onDone(error.savedOrder);
      return;
    }
    dirty = false;
    drawer.close();
    showToast(`${order.orderNumber} ${steps.length ? send[2] : 'saved as a draft in Purchase orders'}`);
    onDone(order);
  }
  draftButton.addEventListener('click', () => save([], draftButton));
  sendButton?.addEventListener('click', () => save(send[1], sendButton));
}
