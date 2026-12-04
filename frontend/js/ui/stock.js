// stock.js — stock level state, colors and the level bar, shared by the Dashboard Stock card and Inventory.
// Design: "Dashboard rework · Stock" board in the Diclin prototype canvas.
//
// Rules (same as the backend's lowStockOnly filter):
//   - Out   = 0 left
//   - Low   = at or below the item's minimum
//   - Stocked = above the minimum
//
// ─ Value reference ─
// STOCK_STATE      = state → { label, color (bar / dot), text (number color), badge class }
// stockState(item) = 'out' | 'low' | 'ok'
// byUrgency        = sort: out first, then the lowest share of the minimum
// lowQty(item)     = suggested order amount: twice the minimum minus what is left, at least 1
// levelBar(item)   = bar filled to the quantity, with a line at the minimum (scale = the larger of quantity and twice the minimum)

import { h } from './dom.js';

export const STOCK_STATE = {
  ok: { label: 'Stocked', color: 'var(--blue-500)', text: '', badge: null },
  low: { label: 'Low stock', color: 'var(--chart-warning)', text: 'var(--status-warning-text)', badge: 'badge-warning' },
  out: { label: 'Out of stock', color: 'var(--chart-danger)', text: 'var(--status-danger-text)', badge: 'badge-danger' },
};

export const stockState = (item) => (item.quantity <= 0 ? 'out' : item.quantity <= item.minimumQuantity ? 'low' : 'ok');
export const byUrgency = (a, b) => a.quantity / (a.minimumQuantity || 1) - b.quantity / (b.minimumQuantity || 1);
export const lowQty = (item) => Math.max(item.minimumQuantity * 2 - item.quantity, 1);

export function levelBar(item) {
  const scale = Math.max(item.quantity, item.minimumQuantity * 2, 1);
  const fill = Math.max(0, Math.min(100, (item.quantity / scale) * 100));
  const mark = Math.min(100, (item.minimumQuantity / scale) * 100);
  return h('span', { class: 'stock-level', role: 'img', 'aria-label': `${item.quantity} left, minimum ${item.minimumQuantity}` },
    h('i', { style: `width: ${fill}%; background: ${STOCK_STATE[stockState(item)].color}` }),
    item.minimumQuantity > 0 ? h('b', { style: `left: calc(${mark}% - 1px)` }) : null);
}

export const stockDot = (state) => h('i', { class: 'stock-dot', style: `background: ${STOCK_STATE[state].color}`, 'aria-hidden': 'true' });
