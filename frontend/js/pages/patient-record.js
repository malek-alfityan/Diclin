// patient-record.js — Medical record (docs/en/SCREENS.md §3 #3). Wave 5 of phase 4. Read only.
// Design: "Wave 5 · Medical record (patient, phone)" board in the Diclin prototype canvas.
// Page address: patient/record.html
// API: GET /patients/me/family, GET /treatments/mine, GET /treatment-plans/mine,
//      GET /invoices/{id} (the visit's services: the visits list comes without them).
//
// Visits: date, dentist, diagnosis and services; tapping one opens the details (plan, lines, total,
// link to the invoice). The dentist's notes are for staff only and are never shown here.
// The dental chart comes later (phase 4, wave 8).
//
// ─ Value reference ─
// who    = patient id picked in the family chips, null = everyone
// tab    = 'visits' | 'plans'
// visits = TreatmentDto[] newest first; plans = TreatmentPlanDto[] newest first

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatMoney } from '../core/format.js';
import { renderPatientShell } from '../shell/patient-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { openDrawer } from '../ui/drawer.js';
import { emptyState, showLoadError } from '../ui/states.js';
import { fetchAllPages } from '../ui/appointments.js';
import { PLAN_STATUS, badge, familyFilter, loadFamily, whoText } from '../ui/patient.js';

const user = await requireRole(['Patient']);
renderPatientShell({ user, active: 'record' });

const TABS = [['visits', 'Visits'], ['plans', 'Treatment plans']];
const familyBox = document.getElementById('family');
const tabsBox = document.getElementById('tabs');
const list = document.getElementById('list');
let family = [];
let visits = [];
let plans = [];
let who = null;
let tab = location.hash === '#plans' ? 'plans' : 'visits';

const lineName = (line) => `${line.serviceName}${line.toothNumber ? ` · tooth ${line.toothNumber}` : ''}`;
const sum = (lines) => lines.reduce((total, line) => total + Number(line.price || 0), 0);

async function load() {
  replaceChildren(list, h('div', { class: 'skeleton', style: 'height: 220px' }));
  try {
    [family, visits, plans] = await Promise.all([
      loadFamily(),
      fetchAllPages('/treatments/mine', {}),
      fetchAllPages('/treatment-plans/mine', {}),
    ]);
  } catch (error) {
    showLoadError(list, error, load);
    return;
  }
  visits.sort((a, b) => new Date(b.visitDate) - new Date(a.visitDate));
  plans.sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  familyFilter(familyBox, family, (patientId) => { who = patientId; render(); });
  render();
}

function renderTabs() {
  replaceChildren(tabsBox, TABS.map(([key, label]) => h('button', {
    class: 'tab', type: 'button', role: 'tab', 'aria-selected': String(tab === key),
    onclick: () => { tab = key; history.replaceState(null, '', key === 'plans' ? '#plans' : location.pathname); render(); },
  }, label)));
}

function render() {
  renderTabs();
  const mine = (item) => who === null || item.patientId === who;
  if (tab === 'visits') {
    const shown = visits.filter(mine);
    replaceChildren(list, shown.length ? shown.map(visitCard)
      : emptyState({ icon: 'dental', title: 'No visits yet', text: 'After each visit, what the dentist found and did shows here.' }));
  } else {
    const shown = plans.filter(mine);
    replaceChildren(list, shown.length ? shown.map(planCard)
      : emptyState({ icon: 'clipboard-text', title: 'No treatment plans', text: 'When your dentist plans work over several visits, it shows here.' }));
  }
}

function visitCard(visit) {
  const lines = visit.services || [];
  const total = visit.invoiceTotal != null ? visit.invoiceTotal : sum(lines);
  return h('button', { class: 'list-card', type: 'button', onclick: () => openVisit(visit) },
    h('span', { class: 'list-card-top' }, formatDate(visit.visitDate), visit.invoiceId || lines.length ? h('span', { class: 'money text-small' }, formatMoney(total)) : null),
    h('span', { class: 'list-card-sub' }, `${whoText(visit.patientId, family)} · ${visit.dentistName}`),
    visit.diagnosis ? h('span', { class: 'text-small' }, visit.diagnosis) : null,
    lines.length ? h('span', { class: 'list-card-sub' }, lines.map(lineName).join(', ')) : null);
}

function openVisit(visit) {
  const block = (label, ...content) => h('div', { class: 'field' }, h('span', { class: 'field-label' }, label), ...content);
  const services = h('div', {}, h('div', { class: 'skeleton', style: 'height: 64px' }));
  openDrawer({
    title: `Visit · ${formatDate(visit.visitDate)}`,
    body: [h('div', { class: 'section', style: 'gap: var(--space-4)' },
      h('p', { class: 'text-small text-secondary' }, `${whoText(visit.patientId, family)} · ${visit.dentistName}`),
      block('Diagnosis', h('p', {}, visit.diagnosis || '—')),
      visit.treatmentPlanTitle ? block('Plan', h('p', {}, visit.treatmentPlanTitle)) : null,
      block('Services', services))],
    actions: visit.invoiceId ? [h('a', { class: 'btn btn-secondary', href: `bills.html?open=${visit.invoiceId}` }, 'See the invoice')] : [],
  });
  const showLines = (lines) => replaceChildren(services, lines.length
    ? [lines.map((line) => h('div', { class: 'pay-line' }, h('span', {}, lineName(line)), h('span', { class: 'money' }, formatMoney(line.price)))),
      h('div', { class: 'pay-line', style: 'font-weight: var(--weight-semibold)' }, h('span', {}, 'Total'), h('span', { class: 'money' }, formatMoney(sum(lines))))]
    : h('p', { class: 'text-small text-secondary' }, 'No services were billed for this visit.'));
  if ((visit.services || []).length || !visit.invoiceId) { showLines(visit.services || []); return; }
  api.get(`/invoices/${visit.invoiceId}`)
    .then((invoice) => showLines(invoice.items))
    .catch((error) => replaceChildren(services, h('p', { class: 'text-small text-secondary' }, error.message)));
}

function planCard(plan) {
  return h('div', { class: 'list-card' },
    h('span', { class: 'list-card-top' }, plan.title, badge(PLAN_STATUS, plan.status)),
    h('span', { class: 'list-card-sub' }, `${whoText(plan.patientId, family)} · ${plan.dentistName} · started ${formatDate(plan.createdAt)}`),
    plan.description ? h('span', { class: 'text-small' }, plan.description) : null,
    plan.serviceName ? h('span', { class: 'text-small text-secondary' }, plan.serviceName) : null,
    h('span', { class: 'text-small' }, 'Estimated cost ', h('b', { class: 'money', style: 'font-weight: var(--weight-semibold)' }, formatMoney(plan.estimatedCost))));
}

load();
