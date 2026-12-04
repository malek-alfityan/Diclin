// visit.js — Record visit (docs/en/SCREENS.md §4 #9, from My day → In my room). Dentist only. Wave 4 of phase 4.
// Design: "Wave 4 · Record visit" board in the Diclin prototype canvas.
// Page address: visit.html?patientId=12[&appointmentId=34]
// API: GET /patients/{id}, GET /services, GET /invoices (today's reception invoice of this patient and dentist),
//      POST /treatments, POST /treatment-plans (+ New plan…).
//
// Rules shown in the UI (the backend checks them again):
//   - diagnosis up to 500 characters, notes up to 2000; notes are for staff only
//   - the services become the invoice; the price starts at the list price and can be changed per line
//   - no services → the visit is saved without an invoice
//   - when reception already entered today's services, the visit is saved WITHOUT services and the
//     dentist reviews that invoice instead (nothing is billed twice)
//   - a visit can be linked to one of the patient's open treatment plans
//
// ─ Value reference ─
// receptionInvoice = today's PendingReview invoice of this patient with this dentist, or null
// editor           = ui/billing.js serviceLines (service, tooth FDI 11–48, price)
// saved            = the TreatmentDto returned after saving (the form is then locked)

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatMoney, formatTime, initials, todayIso } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { formDialog } from '../ui/dialog.js';
import { field, showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { showLoadError } from '../ui/states.js';
import { loadServices, serviceLines } from '../ui/billing.js';

const user = await requireRole(['Dentist']);
renderStaffShell({ user, active: 'myDay' });

const params = new URLSearchParams(location.search);
const patientId = Number(params.get('patientId'));
const appointmentId = params.get('appointmentId') ? Number(params.get('appointmentId')) : null;
const box = document.getElementById('visit');

if (!patientId) {
  replaceChildren(box, h('div', { class: 'banner banner-warning' }, icon('alert-triangle'),
    h('span', { class: 'banner-text' }, 'Open Record visit from My day, on the patient in your room.')));
} else {
  start();
}

async function start() {
  replaceChildren(box, h('div', { class: 'skeleton', style: 'height: 320px' }));
  let patient; let services; let receptionInvoice = null;
  try {
    const today = todayIso();
    const [patientResult, servicesResult, invoicesPage] = await Promise.all([
      api.get(`/patients/${patientId}`),
      loadServices(),
      api.get('/invoices', { patientId, dentistId: user.dentistId, reviewStatus: 'PendingReview', fromDate: today, toDate: today, pageNumber: 1, pageSize: 5 }).catch(() => ({ items: [] })),
    ]);
    patient = patientResult;
    services = servicesResult;
    receptionInvoice = invoicesPage.items[0] || null;
  } catch (error) {
    showLoadError(box, error, start);
    return;
  }
  render(patient, services, receptionInvoice);
}

function render(patient, services, receptionInvoice) {
  document.title = `Record visit · ${patient.fullName} · Diclin`;
  const appointment = appointmentId ? patient.appointments.find((item) => item.id === appointmentId) : null;
  const subtitle = [
    appointment ? `Today, appointment ${formatTime(appointment.startTime)}` : 'Today, walk-in',
    appointment && appointment.reason ? appointment.reason : null,
  ].filter(Boolean).join(' · ');

  // --- what you found ---
  const diagnosis = field({ name: 'diagnosis', label: 'Diagnosis', placeholder: 'e.g. Deep caries on 16' });
  diagnosis.querySelector('input').setAttribute('maxlength', 500);
  const notes = field({ name: 'medicalNotes', label: 'Notes', rows: 3, placeholder: 'What you did, what to watch next time. Only staff see this.' });
  notes.querySelector('textarea').setAttribute('maxlength', 2000);
  const planSelect = h('select', { class: 'select', id: 'visit-plan', name: 'treatmentPlanId' });
  let plans = patient.treatmentPlans.filter((plan) => plan.status === 'Planned' || plan.status === 'InProgress');
  const renderPlans = (selectedId = '') => {
    replaceChildren(planSelect,
      h('option', { value: '' }, 'Not part of a plan'),
      plans.map((plan) => h('option', { value: plan.id, selected: String(plan.id) === String(selectedId) }, `${plan.title} · ${plan.status === 'InProgress' ? 'In progress' : 'Planned'}`)),
      h('option', { value: 'new' }, '+ New plan…'));
  };
  renderPlans(plans.length === 1 ? plans[0].id : '');
  let lastPlan = planSelect.value;
  planSelect.addEventListener('change', async () => {
    if (planSelect.value !== 'new') { lastPlan = planSelect.value; return; }
    planSelect.value = lastPlan;
    const created = await newPlan(patient, services);
    if (created) { plans = [...plans, created]; renderPlans(created.id); lastPlan = String(created.id); }
  });
  const planField = h('div', { class: 'field', dataset: { field: 'treatmentPlanId' } },
    h('label', { class: 'field-label', for: 'visit-plan' }, 'Treatment plan'), planSelect,
    h('p', { class: 'field-help' }, "Linking the visit keeps the plan's history in one place."));

  // --- services ---
  const saveButton = h('button', { class: 'btn btn-primary', type: 'submit' });
  let editor = null;
  let servicesBody;
  if (receptionInvoice) {
    servicesBody = h('div', { class: 'banner banner-info' }, icon('info-circle'),
      h('span', { class: 'banner-text' }, `Reception already entered the services for this visit (${formatMoney(receptionInvoice.totalAmount)}). Invoice ${receptionInvoice.invoiceNumber} is waiting for your review.`),
      h('a', { class: 'btn btn-secondary btn-sm', href: `invoices.html?open=${receptionInvoice.id}` }, 'Review invoice'));
  } else {
    editor = serviceLines({ services, onChange: () => updateSaveLabel(), emptyHint: 'No services yet. Add what you did today.' });
    servicesBody = h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-3)' }, editor.element,
      h('p', { class: 'field-help' }, 'Tooth numbers use FDI (11–48). Picking the tooth on the dental chart comes later. No services? Save anyway: the visit is recorded without an invoice.'));
  }
  function updateSaveLabel() {
    saveButton.textContent = editor && editor.lines().length ? `Save visit · invoice ${formatMoney(editor.total())}` : 'Save visit';
  }
  updateSaveLabel();

  const resultBox = h('div');
  const form = h('form', { novalidate: true, style: 'display: flex; flex-direction: column; gap: var(--space-5)' },
    h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-4)' },
      h('h2', { class: 'card-title' }, 'What you found'), diagnosis, notes, planField),
    h('section', { class: 'card', style: 'display: flex; flex-direction: column; gap: var(--space-4)' },
      h('div', { class: 'card-header', style: 'margin: 0' }, h('h2', { class: 'card-title' }, 'Services done today'), h('span', { class: 'text-small text-secondary' }, 'They become the invoice')),
      servicesBody),
    h('div', { class: 'form-actions', style: 'display: flex; justify-content: flex-end; gap: var(--space-2)' },
      h('a', { class: 'btn btn-secondary', href: 'my-day.html' }, 'Cancel'), saveButton));
  form.addEventListener('input', () => clearFieldErrors(form));

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    const body = {
      patientId,
      appointmentId,
      treatmentPlanId: planSelect.value && planSelect.value !== 'new' ? Number(planSelect.value) : null,
      diagnosis: form.diagnosis.value.trim() || null,
      medicalNotes: form.medicalNotes.value.trim() || null,
      services: [],
    };
    if (editor) {
      const lines = editor.payload();
      if (!lines) return;
      body.services = lines;
    }
    try {
      const saved = await withLoading(saveButton, () => api.post('/treatments', body));
      form.querySelectorAll('input, select, textarea, button').forEach((control) => { control.disabled = true; });
      const text = saved.invoiceTotal != null && !receptionInvoice
        ? `Visit saved. Invoice for ${formatMoney(saved.invoiceTotal)} is with reception for payment.`
        : 'Visit saved.';
      replaceChildren(resultBox, h('div', { class: 'banner', role: 'status', style: 'background: var(--status-success-bg); border-color: var(--status-success-border); color: var(--status-success-text)' },
        icon('circle-check'), h('span', { class: 'banner-text' }, text),
        h('a', { class: 'btn btn-secondary btn-sm', href: 'my-day.html' }, 'Back to My day'),
        h('a', { class: 'btn btn-primary btn-sm', href: `patient.html?id=${patientId}` }, 'Book follow-up')));
      resultBox.scrollIntoView({ behavior: 'smooth', block: 'center' });
      showToast('Visit saved');
    } catch (error) {
      if (!showFieldErrors(form, error.fields || {})) showFieldErrors(form, { _form: error.message });
    }
  });

  replaceChildren(box,
    h('div', { class: 'page-header' },
      h('div', { class: 'page-header-text', style: 'display: flex; flex-direction: row; gap: var(--space-4); align-items: center' },
        h('span', { class: 'avatar avatar-lg' }, initials(patient.fullName)),
        h('div', {}, h('h1', {}, `Record visit · ${patient.fullName}`),
          h('p', { class: 'page-subtitle' }, subtitle, ' · ', h('a', { href: `patient.html?id=${patientId}` }, 'Open record'))))),
    patient.medicalHistory
      ? h('div', { class: 'banner banner-warning' }, icon('alert-triangle'),
        h('span', { class: 'banner-text' }, h('strong', { style: 'font-weight: var(--weight-semibold)' }, 'Medical history: '), patient.medicalHistory))
      : null,
    resultBox,
    form);
}

/** "+ New plan…": title, optional service, estimated cost. Returns the new plan or null. */
async function newPlan(patient, services) {
  let created = null;
  const cost = field({ name: 'estimatedCost', label: 'Estimated cost', value: '0.00', help: 'What the whole plan should cost the patient.' });
  cost.querySelector('input').setAttribute('inputmode', 'decimal');
  const title = field({ name: 'title', label: 'Title', required: true, placeholder: 'e.g. Fillings, upper right' });
  title.querySelector('input').setAttribute('maxlength', 150);
  const serviceField = field({ name: 'serviceId', label: 'Main service (optional)', options: [{ value: '', label: 'None' }, ...services.map((service) => ({ value: service.id, label: service.name }))] });
  await formDialog({
    title: `New plan for ${patient.fullName}`,
    confirmLabel: 'Create plan',
    fields: [title, serviceField, cost],
    onSubmit: async (form) => {
      const errors = {};
      const amount = Number(form.estimatedCost.value.trim() || 0);
      if (!form.title.value.trim()) errors.title = 'Write the plan title.';
      if (Number.isNaN(amount) || amount < 0) errors.estimatedCost = 'Enter a cost of 0 or more.';
      if (Object.keys(errors).length) { showFieldErrors(form, errors); return false; }
      created = await api.post('/treatment-plans', {
        patientId: patient.id, title: form.title.value.trim(),
        serviceId: form.serviceId.value ? Number(form.serviceId.value) : null, estimatedCost: amount,
      });
      return true;
    },
  });
  if (created) showToast('Plan created');
  return created;
}

