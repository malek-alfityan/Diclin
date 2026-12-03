// my-income.js — My income (dentist money on its own page, so My day stays light). Dentists; the head dentist
// can pick any dentist. Wave 7 of phase 4.
// Design: "Wave 7 · My income" board in the Diclin prototype canvas.
// Page address: my-income.html[?dentistId=<id>]  (dentistId: head dentist only)
// API: GET /dashboards/dentist (?period=Daily|Weekly|Monthly or ?fromDate=&toDate=, ?dentistId=), GET /dentists (head dentist).
//
// Rules shown in the UI (the backend decides them):
//   - Billed = invoices for the dentist's work in the period
//   - Collected = paid in the period on the dentist's invoices, refunds taken off (older invoices too)
//   - Still owed = unpaid on the dentist's invoices today, any date (does not follow the period)
//   - a dentist sees only themselves; the head dentist (and the admin) may open any dentist
//
// ─ Value reference ─
// dentistId   = whose income is shown (null = the signed-in dentist)
// data        = DentistDashboardDto

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatMoney, formatNumber } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { showLoadError } from '../ui/states.js';
import { periodPicker } from '../ui/period.js';
import { loadDentists } from '../ui/appointments.js';

const user = await requireRole(['Dentist']);
renderStaffShell({ user, active: 'myIncome' });

const box = document.getElementById('income');
const controls = document.getElementById('controls');
const picker = periodPicker({ initial: 'Weekly', onChange: () => load() });
let dentistId = user.isHeadDentist ? Number(new URLSearchParams(location.search).get('dentistId')) || null : null;

if (user.isHeadDentist) {
  const select = h('select', { class: 'select', style: 'width: 240px', 'aria-label': 'Dentist' });
  controls.append(h('label', { class: 'text-small text-secondary', style: 'display: flex; align-items: center; gap: var(--space-2)' }, 'Dentist', select));
  loadDentists().then((dentists) => {
    replaceChildren(select, dentists.map((dentist) => h('option', {
      value: dentist.id, selected: dentist.id === (dentistId || user.dentistId),
    }, dentist.id === user.dentistId ? `${dentist.fullName} (me)` : dentist.fullName)));
  }).catch(() => select.remove());
  select.addEventListener('change', () => {
    dentistId = Number(select.value) === user.dentistId ? null : Number(select.value);
    history.replaceState(null, '', dentistId ? `?dentistId=${dentistId}` : location.pathname);
    load();
  });
}
controls.append(picker.element);
picker.element.style.flex = '1';

function moneyCard(label, value, note, extra = '', href = null) {
  return h(href ? 'a' : 'div', { class: `stat-card${extra}`, href },
    h('span', { class: 'stat-card-label' }, label),
    h('span', { class: 'stat-card-value' }, value == null ? '—' : formatMoney(value)),
    h('span', { class: 'stat-card-note' }, note));
}

let loading = 0;
async function load() {
  const request = ++loading;
  box.setAttribute('aria-busy', 'true');
  try {
    const data = await api.get('/dashboards/dentist', { ...picker.query(), dentistId });
    if (request !== loading) return;
    const mine = data.dentistId === user.dentistId;
    document.getElementById('page-title').textContent = mine ? 'My income' : `Income · ${data.dentistName}`;
    document.getElementById('page-subtitle').textContent = mine
      ? 'Money from your own invoices, and the work behind it. Only you, the head dentist and the admin see it.'
      : `Money from ${data.dentistName}'s invoices, and the work behind it.`;
    picker.showRange(data);
    const work = [['Appointments booked', data.appointments.total], ['Completed', data.appointments.completed], ['Cancelled', data.appointments.cancelled],
      ['Visits recorded', data.visits], ['Patients seen', data.distinctPatients]];
    replaceChildren(box, h('div', { class: 'section', style: 'gap: var(--space-6)' },
      h('div', { class: 'stat-grid' },
        moneyCard('Billed', data.billedAmount, 'Invoices for the work in this period'),
        moneyCard('Collected', data.collectedAmount, 'Paid in this period on these invoices, after refunds', ' stat-card-net'),
        moneyCard('Still owed', data.outstandingAmount, 'Unpaid on these invoices today, any date · See them', ' dash-card dash-card-warn', 'invoices.html#balance')),
      h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-4)' },
        h('div', { class: 'card-header', style: 'margin: 0' }, h('h3', {}, `Work · ${picker.label()}`), h('a', { href: 'appointments.html', class: 'text-small' }, 'Open schedule')),
        h('div', { class: 'dash-numbers' }, work.map(([label, value]) => h('div', {},
          h('div', { class: 'dash-number' }, formatNumber(value)), h('div', { class: 'text-small text-secondary' }, label)))),
        h('p', { class: 'text-small text-secondary', style: 'margin: 0; padding-top: var(--space-3); border-top: 1px solid var(--color-border)' },
          data.openTreatmentPlans === 1 ? '1 treatment plan is still open' : `${formatNumber(data.openTreatmentPlans)} treatment plans are still open`,
          ' · ', h('a', { href: 'patients.html' }, 'See patients')))));
  } catch (error) {
    if (request === loading) showLoadError(box, error, load);
  } finally {
    if (request === loading) box.removeAttribute('aria-busy');
  }
}

replaceChildren(box, h('div', { class: 'skeleton', style: 'height: 320px' }));
load();
