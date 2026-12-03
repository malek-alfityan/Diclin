// period.js — the period picker of the dashboards: Today, This week, This month, Pick dates.
// Used by: dashboard.html, my-income.html.
//
//   const picker = periodPicker({ onChange: load });
//   container.append(picker.element);
//   api.get('/dashboards/clinic', picker.query());
//
// ─ Value reference ─
// key        = 'Daily' | 'Weekly' | 'Monthly' | 'custom' (the first three are the backend's DashboardPeriod)
// query()    = { period } or { fromDate, toDate } for GET /dashboards/*
// rangeText(dto) = "3 Dec 2026" or "28 Nov – 3 Dec 2026", from the dashboard's own fromDate / toDate

import { h, replaceChildren } from './dom.js';
import { formatDate, formatShortDate, todayIso } from '../core/format.js';
import { addDays } from './appointments.js';

const CHOICES = [['Daily', 'Today'], ['Weekly', 'This week'], ['Monthly', 'This month'], ['custom', 'Pick dates']];

export function periodPicker({ initial = 'Daily', onChange }) {
  let key = initial;
  const chips = h('div', { class: 'chip-row', role: 'group', 'aria-label': 'Period' });
  const fromInput = h('input', { class: 'input', type: 'date', style: 'width: 160px', value: addDays(todayIso(), -29), max: todayIso() });
  const toInput = h('input', { class: 'input', type: 'date', style: 'width: 160px', value: todayIso() });
  const dates = h('div', { style: 'display: flex; gap: var(--space-3); align-items: center', hidden: true },
    h('label', { class: 'text-small text-secondary', style: 'display: flex; align-items: center; gap: var(--space-2)' }, 'From', fromInput),
    h('label', { class: 'text-small text-secondary', style: 'display: flex; align-items: center; gap: var(--space-2)' }, 'To', toInput));
  const range = h('span', { class: 'text-small text-secondary', style: 'margin-left: auto' });

  function render() {
    replaceChildren(chips, CHOICES.map(([value, label]) => h('button', {
      class: 'chip chip-filter', type: 'button', 'aria-pressed': String(key === value),
      onclick: () => {
        if (key === value) return;
        key = value;
        render();
        if (value === 'custom') fromInput.focus();
        onChange();
      },
    }, label)));
    dates.hidden = key !== 'custom';
  }
  [fromInput, toInput].forEach((input) => input.addEventListener('change', () => {
    if (!fromInput.value || !toInput.value) return;
    if (fromInput.value > toInput.value) toInput.value = fromInput.value;
    onChange();
  }));
  render();

  return {
    element: h('div', { style: 'display: flex; flex-wrap: wrap; gap: var(--space-3); align-items: center' }, chips, dates, range),
    query: () => (key === 'custom' ? { fromDate: fromInput.value, toDate: toInput.value } : { period: key }),
    label: () => (key === 'custom' ? 'In these dates' : CHOICES.find(([value]) => value === key)[1]),
    showRange: (dto) => {
      range.textContent = dto.fromDate === dto.toDate
        ? formatDate(dto.fromDate)
        : `${formatShortDate(dto.fromDate)} – ${formatDate(dto.toDate)}`;
    },
  };
}
