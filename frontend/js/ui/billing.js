// billing.js — invoices and payments pieces shared by several screens (docs/en/SCREENS.md §5 #3).
// Design: "Wave 4 · Invoices" board in the Diclin prototype canvas.
// Used by: invoices.html (list), queue.html (Finished today → pay / enter services),
//          visit.html (service lines), cash.html (labels).
// API: GET /services, GET /invoices/{id}, POST /invoices (reception), POST /invoices/{id}/payments,
//      POST /invoices/{id}/refunds (admin), POST /invoices/{id}/review, POST /invoices/{id}/items,
//      DELETE /invoices/{id}/items/{itemId}, GET /patients (search), GET /dentists.
//
//   openInvoiceDrawer(invoiceId, { user, onChanged })               → details, services, payments, record payment
//   openTodaysServicesDrawer({ user, finished, onSaved })            → reception types today's services → new invoice
//   serviceLines({ services, lines, onChange })                      → the editable service table (visit, today's services)
//
// Rules shown in the UI (the backend checks them again):
//   - a payment is more than 0 and at most what the patient still owes
//   - the secretary changes services only before the dentist's review; after it only the
//     invoice's dentist, a head dentist or the admin can
//   - an invoice keeps at least one line, and its total never drops below what is paid
//   - refunds are admin only and need a reason; they show as negative payments
//   - reception invoices wait for the dentist's review; the patient can pay before it
//
// ─ Value reference ─
// PAYMENT_METHOD    = backend PaymentMethod → label
// PAYMENT_STATUS    = backend PaymentStatus → [label, badge class]
// line              = { serviceId, toothNumber, price (text as typed), key }
// canChangeLines    = may this user add / remove services on this invoice now

import { api } from '../core/api.js';
import { formatDate, formatDateTime, formatMoney, initials } from '../core/format.js';
import { h, replaceChildren } from './dom.js';
import { icon } from './icons.js';
import { openDrawer } from './drawer.js';
import { formDialog } from './dialog.js';
import { field, showFieldErrors, clearFieldErrors, withLoading } from './forms.js';
import { showToast } from './toast.js';
import { loadDentists } from './appointments.js';

export const PAYMENT_METHOD = { Cash: 'Cash', Card: 'Card', BankTransfer: 'Bank transfer' };
export const PAYMENT_STATUS = {
  Unpaid: ['Unpaid', 'badge-warning'],
  PartiallyPaid: ['Partly paid', 'badge-warning'],
  Paid: ['Paid', 'badge-success'],
};

export function paymentBadge(status) {
  const [label, tone] = PAYMENT_STATUS[status] || [status, 'badge-neutral'];
  return h('span', { class: `badge ${tone}` }, label);
}
export function reviewBadge(status) {
  return status === 'PendingReview' ? h('span', { class: 'badge badge-info' }, 'To review') : null;
}

let servicesRequest = null;
/** Active services of the price list (cached for the page). */
export function loadServices() {
  if (!servicesRequest) servicesRequest = api.get('/services').catch((error) => { servicesRequest = null; throw error; });
  return servicesRequest;
}

const priceText = (value) => (Number(value) || 0).toFixed(2);
let lineKey = 0;

/**
 * The editable service table: service, tooth, price (prefilled from the list, editable), remove.
 * Returns { element, lines(), total(), payload(), setError(text) }.
 */
export function serviceLines({ services, lines = [], onChange = () => {}, toothColumn = true, emptyHint = '' }) {
  let rows = lines.map((line) => ({ key: ++lineKey, ...line }));
  const body = h('tbody');
  const totalValue = h('b');
  const errorBox = h('div');
  const byId = (id) => services.find((service) => service.id === Number(id));

  const total = () => rows.reduce((sum, row) => sum + (Number(row.price) || 0), 0);
  const changed = () => { totalValue.textContent = formatMoney(total()); onChange(); };

  function render() {
    if (!rows.length) {
      replaceChildren(body, h('tr', {}, h('td', { colspan: toothColumn ? 4 : 3, class: 'text-secondary text-small', style: 'text-align: center; padding: var(--space-4)' },
        emptyHint || 'No services yet. Add the first one.')));
    } else {
      replaceChildren(body, rows.map((row) => {
        const service = byId(row.serviceId);
        const select = h('select', { class: 'select', 'aria-label': 'Service' },
          services.map((option) => h('option', { value: option.id, selected: option.id === row.serviceId }, `${option.name} · ${priceText(option.price)}`)));
        const priceInput = h('input', { class: 'input', inputmode: 'decimal', value: row.price, 'aria-label': 'Price', style: 'text-align: end' });
        const listHint = h('p', { class: 'field-help' });
        const showHint = () => {
          const current = byId(row.serviceId);
          listHint.textContent = current && Number(row.price) !== Number(current.price) ? `List price ${priceText(current.price)}` : '';
        };
        select.addEventListener('change', () => {
          row.serviceId = Number(select.value);
          row.price = priceText(byId(row.serviceId).price);
          priceInput.value = row.price;
          showHint(); changed();
        });
        priceInput.addEventListener('input', () => { row.price = priceInput.value.trim(); showHint(); changed(); });
        showHint();
        const toothInput = h('input', { class: 'input', inputmode: 'numeric', maxlength: 50, placeholder: 'e.g. 16', value: row.toothNumber || '', 'aria-label': 'Tooth number' });
        toothInput.addEventListener('input', () => { row.toothNumber = toothInput.value.trim(); onChange(); });
        return h('tr', {},
          h('td', {}, select, service ? null : h('p', { class: 'field-help' }, 'This service is no longer offered.')),
          toothColumn ? h('td', { style: 'width: 120px' }, toothInput) : null,
          h('td', { style: 'width: 140px' }, priceInput, listHint),
          h('td', { style: 'width: 48px' }, h('button', {
            class: 'btn btn-icon btn-ghost', type: 'button', 'aria-label': 'Remove line',
            onclick: () => { rows = rows.filter((other) => other !== row); render(); changed(); },
          }, icon('trash'))));
      }));
    }
    totalValue.textContent = formatMoney(total());
  }

  const addButton = h('button', {
    class: 'btn btn-secondary btn-sm', type: 'button',
    onclick: () => {
      const first = services[0];
      if (!first) return;
      rows.push({ key: ++lineKey, serviceId: first.id, toothNumber: '', price: priceText(first.price) });
      render(); changed();
      body.querySelector('tr:last-child select')?.focus();
    },
  }, icon('plus', { size: 'sm' }), 'Add service');

  const element = h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-3)' },
    h('div', { class: 'table-wrap' }, h('table', { class: 'table lines-table' },
      h('thead', {}, h('tr', {}, h('th', { scope: 'col' }, 'Service'), toothColumn ? h('th', { scope: 'col' }, 'Tooth') : null,
        h('th', { scope: 'col' }, 'Price'), h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Remove')))),
      body)),
    errorBox,
    h('div', { class: 'lines-total' }, addButton, h('span', {}, h('span', { class: 'text-secondary' }, 'Total '), totalValue)));
  render();

  return {
    element,
    lines: () => rows,
    total,
    /** Lines for the API; null (and an error under the table) when a price is not a number. */
    payload() {
      const bad = rows.find((row) => row.price === '' || Number.isNaN(Number(row.price)) || Number(row.price) < 0);
      if (bad) { this.setError('Enter a price of 0 or more on every line.'); return null; }
      this.setError('');
      return rows.map((row) => ({ serviceId: row.serviceId, price: Number(row.price), toothNumber: row.toothNumber || null }));
    },
    setError(text) {
      replaceChildren(errorBox, text ? h('p', { class: 'field-error', role: 'alert' }, text) : null);
    },
  };
}

// ---------- Invoice drawer ----------
function canChangeLines(user, invoice) {
  if (user.role === 'Admin') return true;
  if (user.role === 'Dentist') return user.isHeadDentist || invoice.dentistId === user.dentistId;
  return user.role === 'Secretary' && invoice.reviewStatus === 'PendingReview';
}
const canReview = (user, invoice) => invoice.reviewStatus === 'PendingReview'
  && (user.role === 'Admin' || (user.role === 'Dentist' && (user.isHeadDentist || invoice.dentistId === user.dentistId)));
const canPay = (user) => user.role === 'Secretary' || user.role === 'Admin';

function methodChips(name, selected, onPick) {
  return h('div', { class: 'chip-row', role: 'group', 'aria-label': 'Payment method' },
    Object.entries(PAYMENT_METHOD).map(([value, label]) => h('button', {
      class: 'chip chip-filter', type: 'button', 'aria-pressed': String(value === selected), name,
      onclick: (event) => {
        event.currentTarget.parentElement.querySelectorAll('button').forEach((button) => button.setAttribute('aria-pressed', 'false'));
        event.currentTarget.setAttribute('aria-pressed', 'true');
        onPick(value);
      },
    }, icon({ Cash: 'cash', Card: 'credit-card', BankTransfer: 'building-bank' }[value], { size: 'sm' }), label)));
}

/** A printable copy of the invoice in a new tab (text only, built with the DOM: no HTML from data). */
function printInvoice(invoice) {
  const win = window.open('', '_blank');
  if (!win) { showToast('Allow pop-ups to print the invoice.', { type: 'error' }); return; }
  const doc = win.document;
  doc.title = `Invoice ${invoice.invoiceNumber}`;
  const add = (parent, tag, text, style) => { const el = doc.createElement(tag); if (text != null) el.textContent = text; if (style) el.style.cssText = style; parent.append(el); return el; };
  doc.body.style.cssText = 'font-family: system-ui, sans-serif; max-width: 640px; margin: 32px auto; color: #25323E';
  add(doc.body, 'h1', `Diclin · Invoice ${invoice.invoiceNumber}`, 'font-size: 20px');
  add(doc.body, 'p', `${invoice.patientName} · ${invoice.dentistName || ''} · ${formatDate(invoice.issueDate.slice(0, 10))}`);
  const table = add(doc.body, 'table', null, 'width: 100%; border-collapse: collapse');
  invoice.items.forEach((item) => {
    const tr = add(table, 'tr');
    add(tr, 'td', item.toothNumber ? `${item.serviceName} · tooth ${item.toothNumber}` : item.serviceName, 'padding: 6px 0; border-bottom: 1px solid #ddd');
    add(tr, 'td', formatMoney(item.price), 'text-align: end; border-bottom: 1px solid #ddd');
  });
  [['Total', invoice.totalAmount], ['Paid', invoice.paidAmount], ['Owes', invoice.remainingAmount]].forEach(([label, value]) => {
    const tr = add(table, 'tr');
    add(tr, 'td', label, 'padding: 6px 0; font-weight: 600');
    add(tr, 'td', formatMoney(value), 'text-align: end; font-weight: 600');
  });
  if (window.DiclinI18n.isArabic) {
    doc.documentElement.lang = 'ar';
    doc.documentElement.dir = 'rtl';
    window.DiclinI18n.translateTree(doc.documentElement);
    doc.title = window.DiclinI18n.t(doc.title);
  }
  win.print();
}

export async function openInvoiceDrawer(invoiceId, { user, onChanged = () => {} } = {}) {
  const drawer = openDrawer({ title: 'Invoice', body: [h('div', { class: 'skeleton', style: 'height: 120px' })], onClose: () => { if (changed) onChanged(); } });
  let changed = false;
  let invoice;
  let services = [];

  async function reload() {
    try {
      [invoice, services] = await Promise.all([api.get(`/invoices/${invoiceId}`), loadServices().catch(() => [])]);
    } catch (error) {
      replaceChildren(drawer.body, h('div', { class: 'banner banner-danger', role: 'alert' }, icon('alert-circle'), h('span', { class: 'banner-text' }, error.message)));
      return;
    }
    render();
  }

  async function act(button, work, message) {
    try {
      await withLoading(button, work);
      changed = true;
      if (message) showToast(message);
      await reload();
    } catch (error) {
      showToast(error.message, { type: 'error' });
    }
  }

  function render() {
    drawer.setTitle(`Invoice ${invoice.invoiceNumber}`);
    const editable = canChangeLines(user, invoice);
    const owes = Number(invoice.remainingAmount) || 0;

    // --- services ---
    const itemRows = invoice.items.map((item) => h('div', { class: 'pay-line' },
      h('span', {}, item.serviceName, item.toothNumber ? h('span', { class: 'text-secondary' }, ` · tooth ${item.toothNumber}`) : null),
      h('span', { style: 'display: flex; align-items: center; gap: var(--space-2)' },
        h('span', { class: 'money' }, formatMoney(item.price)),
        editable && invoice.items.length > 1 ? h('button', {
          class: 'btn btn-icon btn-ghost btn-sm', type: 'button', 'aria-label': `Remove ${item.serviceName}`,
          onclick: (event) => act(event.currentTarget, () => api.del(`/invoices/${invoice.id}/items/${item.id}`), 'Service removed'),
        }, icon('trash', { size: 'sm' })) : null)));

    let addBox = null;
    if (editable && services.length) {
      const select = h('select', { class: 'select', 'aria-label': 'Service' }, services.map((service) => h('option', { value: service.id }, `${service.name} · ${priceText(service.price)}`)));
      const tooth = h('input', { class: 'input', placeholder: 'Tooth', maxlength: 50, 'aria-label': 'Tooth number', style: 'width: 90px' });
      const addButton = h('button', { class: 'btn btn-secondary btn-sm', type: 'button' }, 'Add');
      addButton.addEventListener('click', () => act(addButton,
        () => api.post(`/invoices/${invoice.id}/items`, { serviceId: Number(select.value), toothNumber: tooth.value.trim() || null }), 'Service added'));
      addBox = h('div', { hidden: true, style: 'display: flex; gap: var(--space-2); align-items: center; padding-top: var(--space-2)' }, select, tooth, addButton);
    }

    const servicesCard = h('section', { class: 'card' },
      h('div', { class: 'card-header' }, h('h3', { class: 'card-title' }, 'Services'),
        addBox ? h('button', { class: 'btn-link', type: 'button', onclick: () => { addBox.hidden = !addBox.hidden; } }, '+ Add service') : null),
      itemRows, addBox,
      h('div', { class: 'pay-line', style: 'font-weight: var(--weight-semibold)' }, h('span', {}, 'Total'), h('span', { class: 'money' }, formatMoney(invoice.totalAmount))),
      invoice.reviewStatus === 'Reviewed' && !editable
        ? h('p', { class: 'field-help' }, 'Reviewed by the dentist. Only the dentist or the admin can change the services now.') : null);

    // --- payments ---
    const paymentRows = invoice.payments.length
      ? invoice.payments.slice().sort((a, b) => a.paidAt.localeCompare(b.paidAt)).map((payment) => h('div', { class: 'pay-line' },
        h('span', {}, h('span', { style: payment.amount < 0 ? 'color: var(--status-danger-text)' : null }, payment.amount < 0 ? 'Refund' : PAYMENT_METHOD[payment.paymentMethod]),
          h('span', { class: 'text-secondary text-small' }, ` · ${formatDateTime(payment.paidAt)} · ${payment.recordedByName}`),
          payment.notes ? h('span', { class: 'text-secondary text-small', style: 'display: block' }, payment.notes) : null),
        h('span', { class: 'money', style: payment.amount < 0 ? 'color: var(--status-danger-text)' : null }, formatMoney(payment.amount))))
      : [h('p', { class: 'text-secondary text-small' }, 'Nothing paid yet.')];

    const paymentsCard = h('section', { class: 'card' },
      h('div', { class: 'card-header' }, h('h3', { class: 'card-title' }, 'Payments')),
      paymentRows,
      h('div', { class: 'pay-line', style: 'font-weight: var(--weight-semibold)' }, h('span', {}, 'Owes'),
        h('span', { class: `money${owes > 0 ? ' money-owes' : ''}` }, formatMoney(owes))));

    // --- record payment ---
    let payForm = null;
    if (canPay(user) && owes > 0) {
      let method = 'Cash';
      const amountField = field({ name: 'amount', label: `Amount (${formatMoney(0).split(' ').pop()})`, value: priceText(owes), required: true });
      const amountInput = amountField.querySelector('input');
      amountInput.setAttribute('inputmode', 'decimal');
      const noteField = field({ name: 'notes', label: 'Note (optional)' });
      noteField.querySelector('input').setAttribute('maxlength', 500);
      const saveButton = h('button', { class: 'btn btn-primary', type: 'submit' }, 'Save payment');
      payForm = h('form', { class: 'card', novalidate: true, style: 'display: flex; flex-direction: column; gap: var(--space-3)' },
        h('h3', { class: 'card-title' }, 'Record payment'),
        h('div', { class: 'field', dataset: { field: 'paymentMethod' } }, h('span', { class: 'field-label' }, 'Method'), methodChips('method', method, (value) => { method = value; })),
        amountField, noteField,
        h('div', { class: 'form-actions', style: 'display: flex; justify-content: flex-end' }, saveButton));
      payForm.addEventListener('input', () => clearFieldErrors(payForm));
      payForm.addEventListener('submit', async (event) => {
        event.preventDefault();
        const amount = Number(amountInput.value.trim());
        if (!amountInput.value.trim() || Number.isNaN(amount) || amount <= 0) { showFieldErrors(payForm, { amount: 'Enter the amount.' }); return; }
        if (amount > owes + 0.0001) { showFieldErrors(payForm, { amount: `More than the patient owes (${formatMoney(owes)}).` }); return; }
        try {
          await withLoading(saveButton, () => api.post(`/invoices/${invoice.id}/payments`, {
            paymentMethod: method, amount, notes: noteField.querySelector('input').value.trim() || null,
          }));
          changed = true;
          showToast(`Payment of ${formatMoney(amount)} recorded`);
          await reload();
        } catch (error) {
          if (!showFieldErrors(payForm, error.fields || {})) showFieldErrors(payForm, { amount: error.message });
        }
      });
    }

    replaceChildren(drawer.body,
      h('div', { class: 'chip-row' }, paymentBadge(invoice.paymentStatus), reviewBadge(invoice.reviewStatus)),
      h('dl', { class: 'details' },
        h('dt', {}, 'Patient'), h('dd', {}, h('a', { href: `patient.html?id=${invoice.patientId}` }, invoice.patientName)),
        h('dt', {}, 'Dentist'), h('dd', {}, invoice.dentistName || '—'),
        h('dt', {}, 'Date'), h('dd', {}, formatDateTime(invoice.issueDate)),
        h('dt', {}, 'Made by'), h('dd', {}, invoice.createdByName || '—'),
        invoice.reviewedByName ? [h('dt', {}, 'Reviewed by'), h('dd', {}, `${invoice.reviewedByName}${invoice.reviewedAt ? `, ${formatDateTime(invoice.reviewedAt)}` : ''}`)] : null,
        invoice.notes ? [h('dt', {}, 'Note'), h('dd', {}, invoice.notes)] : null),
      invoice.reviewStatus === 'PendingReview' && user.role !== 'Dentist'
        ? h('div', { class: 'banner banner-info' }, icon('info-circle'), h('span', { class: 'banner-text' }, 'Reception entered these services. The dentist checks them later. The patient can pay now.'))
        : null,
      servicesCard, paymentsCard, payForm);

    // footer buttons (replace each render)
    const footer = drawer.element.querySelector('.drawer-footer') || h('div', { class: 'drawer-footer' });
    const buttons = [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => printInvoice(invoice) }, icon('printer', { size: 'sm' }), 'Print')];
    if (user.role === 'Admin' && Number(invoice.paidAmount) > 0) {
      buttons.push(h('button', { class: 'btn btn-ghost-danger', type: 'button', onclick: () => refund() }, 'Refund'));
    }
    if (canReview(user, invoice)) {
      buttons.push(h('button', { class: 'btn btn-approve', type: 'button', onclick: (event) => act(event.currentTarget, () => api.post(`/invoices/${invoice.id}/review`), 'Invoice marked reviewed') }, icon('check', { size: 'sm' }), 'Mark reviewed'));
    }
    replaceChildren(footer, buttons);
    if (!footer.isConnected) drawer.element.append(footer);
  }

  async function refund() {
    let method = 'Cash';
    const done = await formDialog({
      title: `Refund on ${invoice.invoiceNumber}`,
      message: `Paid so far: ${formatMoney(invoice.paidAmount)}. The refund shows in red in the cash book.`,
      confirmLabel: 'Record refund',
      tone: 'danger',
      fields: [
        h('div', { class: 'field', dataset: { field: 'paymentMethod' } }, h('span', { class: 'field-label' }, 'Paid back in'), methodChips('refund-method', method, (value) => { method = value; })),
        field({ name: 'amount', label: 'Amount', required: true }),
        field({ name: 'notes', label: 'Reason', required: true, rows: 2 }),
      ],
      onSubmit: async (form) => {
        const amount = Number(form.amount.value.trim());
        const notes = form.notes.value.trim();
        const errors = {};
        if (!form.amount.value.trim() || Number.isNaN(amount) || amount <= 0) errors.amount = 'Enter the amount.';
        else if (amount > Number(invoice.paidAmount)) errors.amount = `More than was paid (${formatMoney(invoice.paidAmount)}).`;
        if (!notes) errors.notes = 'Write the reason.';
        if (Object.keys(errors).length) { showFieldErrors(form, errors); return false; }
        await api.post(`/invoices/${invoice.id}/refunds`, { paymentMethod: method, amount, notes });
        return true;
      },
    });
    if (done) { changed = true; showToast('Refund recorded'); await reload(); }
  }

  await reload();
  return drawer;
}

// ---------- Enter today's services (reception) ----------
/**
 * finished = today's finished queue tickets (newest first); those without an invoice are offered first.
 */
export async function openTodaysServicesDrawer({ user, finished = [], onSaved = () => {} }) {
  let services; let dentists;
  try {
    [services, dentists] = await Promise.all([loadServices(), loadDentists()]);
  } catch (error) {
    showToast(error.message, { type: 'error' });
    return;
  }
  const candidates = finished.filter((ticket) => !ticket.invoiceId);
  const state = { ticket: candidates[0] || null, patient: null, dentistId: (candidates[0] || {}).dentistId || (dentists[0] || {}).id };
  let dirty = false;

  const patientBox = h('div', { class: 'field', dataset: { field: 'patientId' } });
  const dentistSelect = h('select', { class: 'select', id: 'services-dentist' },
    dentists.map((dentist) => h('option', { value: dentist.id, selected: dentist.id === state.dentistId }, dentist.fullName)));
  dentistSelect.addEventListener('change', () => { state.dentistId = Number(dentistSelect.value); dirty = true; });

  function renderPatient() {
    if (state.patient) {
      replaceChildren(patientBox, h('span', { class: 'field-label' }, 'Patient'),
        h('div', { class: 'pick-row', style: 'cursor: default' }, h('span', { class: 'avatar' }, initials(state.patient.fullName)),
          h('span', { style: 'flex: 1' }, state.patient.fullName, h('span', { class: 'text-caption text-muted', style: 'display: block' }, `#${state.patient.id}`)),
          h('button', { class: 'btn-link', type: 'button', onclick: () => { state.patient = null; state.ticket = candidates[0] || null; renderPatient(); } }, 'Change')));
      return;
    }
    const select = h('select', { class: 'select', id: 'services-patient' },
      candidates.map((ticket) => h('option', { value: ticket.id, selected: state.ticket && ticket.id === state.ticket.id },
        `${ticket.patientName} · done ${formatDateTime(ticket.completedAt).split(', ').pop()} with ${ticket.dentistName}`)),
      h('option', { value: 'other', selected: !state.ticket }, 'Other patient…'));
    const searchArea = h('div');
    const showSearch = () => {
      const results = h('div', { style: 'display: flex; flex-direction: column; max-height: 200px; overflow-y: auto' });
      const search = h('input', { class: 'input', type: 'search', placeholder: 'Name or phone', 'aria-label': 'Search patients', autocomplete: 'off' });
      let timer;
      const find = async () => {
        try {
          const page = await api.get('/patients', { searchTerm: search.value.trim(), pageNumber: 1, pageSize: 6 });
          replaceChildren(results, page.items.length ? page.items.map((candidate) => h('button', {
            class: 'pick-row', type: 'button', onclick: () => { state.patient = candidate; state.ticket = null; dirty = true; renderPatient(); },
          }, h('span', { class: 'avatar' }, initials(candidate.fullName)),
            h('span', { style: 'flex: 1; text-align: start' }, candidate.fullName, h('span', { class: 'text-caption text-muted', style: 'display: block' }, `#${candidate.id}`))))
            : h('p', { class: 'text-small text-secondary' }, 'No patient matches.'));
        } catch (error) { replaceChildren(results, h('p', { class: 'text-small text-secondary' }, error.message)); }
      };
      search.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(find, 300); });
      search.addEventListener('keydown', (event) => { if (event.key === 'Enter') event.preventDefault(); });
      replaceChildren(searchArea, search, results);
      find();
      search.focus();
    };
    select.addEventListener('change', () => {
      dirty = true;
      if (select.value === 'other') { state.ticket = null; showSearch(); return; }
      state.ticket = candidates.find((ticket) => String(ticket.id) === select.value);
      state.dentistId = state.ticket.dentistId; dentistSelect.value = String(state.dentistId);
      replaceChildren(searchArea);
    });
    replaceChildren(patientBox, h('label', { class: 'field-label', for: 'services-patient' }, 'Patient', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
      candidates.length ? select : null, searchArea,
      candidates.length ? h('p', { class: 'field-help' }, 'Patients who finished today come first.') : null);
    if (!candidates.length || !state.ticket) showSearch();
  }
  renderPatient();

  const editor = serviceLines({ services, onChange: () => { dirty = true; }, emptyHint: 'Add the services done in this visit.' });
  const saveButton = h('button', { class: 'btn btn-primary', type: 'button' }, 'Make invoice');
  const formError = h('div');
  const drawer = openDrawer({
    title: "Enter today's services",
    wide: true,
    isDirty: () => dirty,
    body: [
      h('p', { class: 'text-secondary' }, "For a visit the dentist hasn't recorded. The dentist reviews it later."),
      patientBox,
      h('div', { class: 'field' }, h('label', { class: 'field-label', for: 'services-dentist' }, 'Dentist', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')), dentistSelect),
      h('div', { class: 'field', dataset: { field: 'items' } }, h('span', { class: 'field-label' }, 'Services', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')), editor.element),
      formError,
    ],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'), saveButton],
  });

  saveButton.addEventListener('click', async () => {
    replaceChildren(formError);
    const patientId = state.patient ? state.patient.id : state.ticket ? state.ticket.patientId : null;
    if (!patientId) { replaceChildren(formError, h('p', { class: 'field-error', role: 'alert' }, 'Pick the patient.')); return; }
    if (!editor.lines().length) { editor.setError('Add at least one service.'); return; }
    const items = editor.payload();
    if (!items) return;
    try {
      const invoice = await withLoading(saveButton, () => api.post('/invoices', {
        patientId, dentistId: state.dentistId, appointmentId: state.ticket && state.ticket.dentistId === state.dentistId ? state.ticket.appointmentId : null, items,
      }));
      dirty = false;
      drawer.close();
      showToast(`Invoice ${invoice.invoiceNumber} made`);
      onSaved(invoice);
      openInvoiceDrawer(invoice.id, { user, onChanged: () => onSaved(invoice) });
    } catch (error) {
      replaceChildren(formError, h('p', { class: 'field-error', role: 'alert' }, error.message));
    }
  });
}


