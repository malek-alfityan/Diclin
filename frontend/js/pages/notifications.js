// notifications.js — Notifications (docs/en/SCREENS.md §4 #21). Secretary and admin. Wave 7 of phase 4.
// Design: "Wave 7 · Notifications" board in the Diclin prototype canvas.
// Page address: notifications.html[#recall]
// API: GET /notifications (patientId, type, status, fromDate, toDate, paged, newest first), POST /notifications,
//      POST /notifications/{id}/cancel, GET /notifications/checkup-recall (preview, paged), POST /notifications/checkup-recall,
//      GET /patients (searchTerm) for the patient filter and the New message panel.
//
// Rules shown in the UI (the backend checks them again):
//   - reminders a day and an hour before each appointment are sent by themselves ("Automatic")
//   - a scheduled message can be stopped before it goes out; it stays in the list as Stopped
//   - a message goes in the app, by SMS, or both; at most 500 characters; "Later" is at most 90 days ahead
//   - SMS goes to the patient's notification number (a child's goes to the guardian)
//   - the check-up recall reaches everyone with no visit for 6 months, in the app and by SMS, once per patient
//
// ─ Value reference ─
// filters.tab     = 'history' | 'recall'
// TYPES           = notification type → label
// STATUS          = notification status → [label, badge class] (Cancelled shows as "Stopped")
// filters.period  = '7' | 'today' | 'month' | 'any'
// recallTotal     = number of patients the recall would reach now

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDateTime, formatDate, formatNumber, todayIso, initials } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { openDrawer } from '../ui/drawer.js';
import { confirmDialog } from '../ui/dialog.js';
import { showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { renderPagination } from '../ui/pagination.js';
import { emptyState, showLoadError, skeletonRows } from '../ui/states.js';
import { showToast } from '../ui/toast.js';
import { addDays } from '../ui/appointments.js';

const user = await requireRole(['Secretary', 'Admin']);
renderStaffShell({ user, active: 'notifications' });

const PAGE_SIZE = 20;
const TYPES = {
  Reminder24Hours: 'Reminder · 1 day', Reminder1Hour: 'Reminder · 1 hour', AppointmentApproved: 'Approved', AppointmentRejected: 'Rejected',
  QueueDelay: 'Running late', CheckupRecall: 'Check-up recall', General: 'Message',
};
const STATUS = { Scheduled: ['Scheduled', 'badge-info'], Sent: ['Sent', 'badge-success'], Failed: ['Failed', 'badge-danger'], Cancelled: ['Stopped', 'badge-neutral'] };
const filters = { tab: location.hash === '#recall' ? 'recall' : 'history', patient: null, type: '', status: '', period: '7', pageNumber: 1, recallPage: 1 };
let historyTotal = null;
let recallTotal = null;
const area = document.getElementById('tab-area');

const statusBadge = (status) => { const [label, cls] = STATUS[status] || [status, 'badge-neutral']; return h('span', { class: `badge ${cls}` }, label); };
const channelText = (channel) => (channel === 'Sms' ? 'SMS' : 'In the app');
const whenOf = (note) => (note.status === 'Sent' && note.sentAt ? note.sentAt : note.scheduledAt);
const plural = (count, word) => `${formatNumber(count)} ${word}${count === 1 ? '' : 's'}`;

document.getElementById('page-actions').append(h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openMessageForm() }, icon('plus'), 'New message'));

// ---------- Tabs ----------
const tabsBox = document.getElementById('tabs');
function renderTabs() {
  replaceChildren(tabsBox, [['history', 'Sent and scheduled', historyTotal], ['recall', 'Check-up recall', recallTotal]].map(([key, label, count]) => h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(filters.tab === key),
    onclick: () => {
      if (filters.tab === key) return;
      filters.tab = key;
      history.replaceState(null, '', key === 'recall' ? '#recall' : location.pathname);
      renderTabs(); show();
    },
  }, label, count == null ? null : h('span', { class: 'tab-count' }, formatNumber(count)))));
}

function show() { if (filters.tab === 'recall') showRecall(); else showHistory(); }

// ---------- Patient picker (filter and New message) ----------
function patientPicker({ id, onPick, placeholder = 'Name or phone' }) {
  const results = h('div', { class: 'patient-results', hidden: true });
  const input = h('input', { class: 'input', type: 'search', id, placeholder, autocomplete: 'off' });
  let timer;
  input.addEventListener('input', () => {
    clearTimeout(timer);
    const term = input.value.trim();
    if (term.length < 2) { results.hidden = true; return; }
    timer = setTimeout(async () => {
      try {
        const page = await api.get('/patients', { searchTerm: term, pageNumber: 1, pageSize: 6 });
        results.hidden = false;
        replaceChildren(results, page.items.length ? page.items.map((patient) => h('button', {
          class: 'pick-row', type: 'button', onclick: () => { results.hidden = true; onPick(patient); },
        }, h('span', { class: 'avatar' }, initials(patient.fullName)),
          h('span', { style: 'flex: 1; min-width: 0; text-align: start' },
            h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, patient.fullName),
            h('span', { class: 'text-caption text-muted' }, `#${patient.id} · SMS to ${patient.notificationPhoneNumber || '—'}`))))
          : h('p', { class: 'text-small text-secondary', style: 'padding: var(--space-2)' }, 'No patient matches.'));
      } catch (error) {
        results.hidden = false;
        replaceChildren(results, h('p', { class: 'text-small text-secondary', style: 'padding: var(--space-2)' }, error.message));
      }
    }, 300);
  });
  input.addEventListener('keydown', (event) => { if (event.key === 'Enter') event.preventDefault(); });
  return { input, results };
}

// ---------- History ----------
function dateRange() {
  const today = todayIso();
  if (filters.period === 'today') return { fromDate: today, toDate: today };
  if (filters.period === 'month') return { fromDate: `${today.slice(0, 8)}01` };
  if (filters.period === '7') return { fromDate: addDays(today, -6) };
  return {};
}

function historyFilters() {
  let patientField;
  if (filters.patient) {
    patientField = h('div', { class: 'chip-row', style: 'align-items: center' },
      h('span', { class: 'chip', 'aria-pressed': 'true' }, filters.patient.fullName,
        h('button', { class: 'btn-icon-inline', type: 'button', 'aria-label': `Clear patient ${filters.patient.fullName}`, onclick: () => { filters.patient = null; filters.pageNumber = 1; showHistory(); } }, icon('x', { size: 'sm' }))));
  } else {
    const picker = patientPicker({ id: 'filter-patient', onPick: (patient) => { filters.patient = patient; filters.pageNumber = 1; showHistory(); } });
    patientField = h('div', { style: 'position: relative' }, picker.input, picker.results);
  }
  const select = (label, value, options, onPick, width) => {
    const element = h('select', { class: 'select', 'aria-label': label, style: `width: ${width}` },
      options.map(([optionValue, text]) => h('option', { value: optionValue, selected: optionValue === value }, text)));
    element.addEventListener('change', () => { onPick(element.value); filters.pageNumber = 1; loadHistory(); });
    return element;
  };
  return h('div', { style: 'display: flex; flex-wrap: wrap; gap: var(--space-3); align-items: flex-start' },
    h('div', { style: 'flex: 1 1 240px; max-width: 320px' }, patientField),
    select('Type', filters.type, [['', 'All types'], ...Object.entries(TYPES)], (value) => { filters.type = value; }, '200px'),
    select('Status', filters.status, [['', 'Any status'], ...Object.entries(STATUS).map(([key, [label]]) => [key, label])], (value) => { filters.status = value; }, '160px'),
    select('Date', filters.period, [['7', 'Last 7 days'], ['today', 'Today'], ['month', 'This month'], ['any', 'Any date']], (value) => { filters.period = value; }, '160px'));
}

const failedBox = h('div');
const listBox = h('div');
function showHistory() {
  replaceChildren(area, failedBox, historyFilters(), listBox);
  loadHistory();
}

let loading = 0;
async function loadHistory() {
  const request = ++loading;
  replaceChildren(listBox, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(6, 6)))));
  try {
    const [page, failed] = await Promise.all([
      api.get('/notifications', { patientId: filters.patient?.id, type: filters.type, status: filters.status, ...dateRange(), pageNumber: filters.pageNumber, pageSize: PAGE_SIZE }),
      api.get('/notifications', { status: 'Failed', channel: 'Sms', fromDate: addDays(todayIso(), -6), pageNumber: 1, pageSize: 1 }),
    ]);
    if (request !== loading) return;
    if (!filters.patient && !filters.type && !filters.status && filters.period === '7') { historyTotal = page.totalCount; renderTabs(); }
    replaceChildren(failedBox, failed.totalCount && filters.status !== 'Failed'
      ? h('div', { class: 'banner banner-warning' }, icon('alert-triangle'),
        h('span', { class: 'banner-text' }, h('strong', { style: 'font-weight: var(--weight-semibold)' }, `${plural(failed.totalCount, 'SMS')} could not be sent in the last 7 days. `), 'Check the number, or send the message again.'),
        h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => { filters.status = 'Failed'; filters.period = '7'; filters.pageNumber = 1; showHistory(); } }, 'Show'))
      : null);
    if (!page.items.length) {
      replaceChildren(listBox, h('div', { class: 'card' }, emptyState(filters.patient || filters.type || filters.status
        ? { icon: 'search', title: 'No messages match', text: 'Try other filters or another date.' }
        : { icon: 'bell', title: 'No messages yet', text: 'Reminders, approvals and your own messages show here.' })));
      return;
    }
    const footer = h('div', { class: 'pagination' });
    renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; loadHistory(); });
    replaceChildren(listBox, h('div', { class: 'table-wrap' },
      h('table', { class: 'table' },
        h('thead', {}, h('tr', {},
          ['When', 'Patient', 'Type', 'Sent by', 'Message', 'Status'].map((label) => h('th', { scope: 'col' }, label)),
          h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
        h('tbody', {}, page.items.map((note) => h('tr', { dataset: { href: '1' }, onclick: (event) => { if (!event.target.closest('a, button')) openNote(note); } },
          h('td', { class: 'text-secondary tabular', style: 'white-space: nowrap' }, formatDateTime(whenOf(note))),
          h('td', {}, h('button', { class: 'btn-link', type: 'button', onclick: () => openNote(note) }, note.patientName)),
          h('td', {}, TYPES[note.type] || note.type),
          h('td', {}, channelText(note.channel), note.sentToPhoneNumber ? h('span', { class: 'text-caption text-secondary', style: 'display: block' }, note.sentToPhoneNumber) : null),
          h('td', { style: 'max-width: 360px' },
            h('span', { class: 'line-clamp-1' }, note.message),
            h('span', { class: 'text-caption text-secondary' }, `by ${note.createdByName || 'Automatic'}`)),
          h('td', {}, statusBadge(note.status)),
          h('td', { class: 'num' }, note.status === 'Scheduled' ? h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => stopNote(note) }, 'Stop') : null))))),
      footer));
  } catch (error) {
    if (request === loading) showLoadError(listBox, error, loadHistory);
  }
}

function openNote(note) {
  const footer = [
    note.status === 'Scheduled' ? h('button', { class: 'btn btn-ghost-danger', type: 'button', style: 'margin-inline-end: auto', onclick: async () => { if (await stopNote(note)) drawer.close(); } }, 'Stop it') : null,
    note.status === 'Failed' ? h('button', { class: 'btn btn-primary', type: 'button', onclick: () => { drawer.close(); openMessageForm({ patient: { id: note.patientId, fullName: note.patientName, notificationPhoneNumber: note.sentToPhoneNumber }, channels: [note.channel], message: note.message }); } }, 'Send again') : null,
    h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Close'),
  ].filter(Boolean);
  const drawer = openDrawer({
    title: `${TYPES[note.type] || note.type} · ${note.patientName}`,
    body: [h('div', { class: 'section', style: 'gap: var(--space-5)' },
      h('div', {}, statusBadge(note.status)),
      h('div', { class: 'card', style: 'background: var(--color-surface-muted); white-space: pre-wrap' }, note.message),
      h('dl', { class: 'details' },
        h('dt', {}, 'Sent by'), h('dd', {}, channelText(note.channel), note.sentToPhoneNumber ? ` · ${note.sentToPhoneNumber}` : ''),
        h('dt', {}, 'Planned for'), h('dd', {}, formatDateTime(note.scheduledAt)),
        h('dt', {}, 'Sent'), h('dd', {}, note.sentAt ? formatDateTime(note.sentAt) : '—'),
        note.channel === 'InApp' && note.status === 'Sent' ? [h('dt', {}, 'Read'), h('dd', {}, note.isRead ? 'Read' : 'Not read yet')] : null,
        h('dt', {}, 'Written by'), h('dd', {}, note.createdByName || 'Automatic'),
        note.attemptCount > 1 ? [h('dt', {}, 'Tries'), h('dd', {}, formatNumber(note.attemptCount))] : null),
      note.lastError ? h('div', { class: 'banner banner-warning' }, icon('alert-triangle'), h('span', { class: 'banner-text' }, note.lastError)) : null)],
    actions: footer,
  });
}

async function stopNote(note) {
  const ok = await confirmDialog({ title: 'Stop this message?', message: `It won't be sent to ${note.patientName}. It stays in the list as Stopped.`, confirmLabel: 'Stop', cancelLabel: 'Keep it', tone: 'danger' });
  if (!ok) return false;
  try {
    await api.post(`/notifications/${note.id}/cancel`);
    showToast(`Stopped · it won't be sent to ${note.patientName}`);
    loadHistory();
    return true;
  } catch (error) {
    showToast(error.message, { type: 'error' });
    return false;
  }
}

// ---------- New message ----------
function openMessageForm(start = {}) {
  let patient = start.patient || null;
  let when = 'now';
  let dirty = false;
  const patientBox = h('div', { class: 'field', dataset: { field: 'patientId' } });
  const inApp = h('input', { type: 'checkbox', name: 'inApp', checked: start.channels ? start.channels.includes('InApp') : true });
  const sms = h('input', { type: 'checkbox', name: 'sms', checked: start.channels ? start.channels.includes('Sms') : false });
  const message = h('textarea', { class: 'textarea', id: 'message-text', name: 'message', rows: 5, maxlength: 500, placeholder: 'e.g. Your crown is ready. Please book a fitting visit this week.' }, start.message || '');
  const left = h('p', { class: 'field-help' });
  const countLeft = () => { left.textContent = `${500 - message.value.length} characters left`; };
  message.addEventListener('input', countLeft);
  countLeft();
  const dateInput = h('input', { class: 'input', type: 'date', 'aria-label': 'Date', style: 'width: 170px', value: addDays(todayIso(), 1), min: todayIso(), max: addDays(todayIso(), 90) });
  const timeInput = h('input', { class: 'input', type: 'time', 'aria-label': 'Time', style: 'width: 130px', value: '10:00' });
  const whenChips = h('div', { class: 'chip-row', role: 'group', 'aria-label': 'When' });
  const laterBox = h('div', { hidden: true },
    h('div', { style: 'display: flex; gap: var(--space-3); margin-top: var(--space-2)' }, dateInput, timeInput),
    h('p', { class: 'field-help' }, 'Up to 90 days ahead. You can stop it before it goes out.'));
  const sendButton = h('button', { class: 'btn btn-primary', type: 'button' }, 'Send');

  function renderPatient() {
    if (patient) {
      replaceChildren(patientBox, h('span', { class: 'field-label' }, 'Patient'),
        h('div', { class: 'pick-row', style: 'cursor: default; border-color: var(--color-border)' },
          h('span', { class: 'avatar' }, initials(patient.fullName)),
          h('span', { style: 'flex: 1; min-width: 0' },
            h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, patient.fullName),
            h('span', { class: 'text-caption text-muted' }, `SMS to ${patient.notificationPhoneNumber || 'the notification number'}`)),
          h('button', { class: 'btn-link', type: 'button', onclick: () => { patient = null; renderPatient(); } }, 'Change')));
      return;
    }
    const picker = patientPicker({ id: 'message-patient', placeholder: 'Name or phone, e.g. Huda', onPick: (picked) => { patient = picked; dirty = true; clearFieldErrors(form); renderPatient(); } });
    replaceChildren(patientBox,
      h('label', { class: 'field-label', for: 'message-patient' }, 'Patient', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
      picker.input, picker.results);
  }
  function renderWhen() {
    replaceChildren(whenChips, [['now', 'Now'], ['later', 'Later']].map(([key, label]) => h('button', {
      class: 'chip chip-filter', type: 'button', 'aria-pressed': String(when === key),
      onclick: () => { when = key; dirty = true; renderWhen(); },
    }, label)));
    laterBox.hidden = when !== 'later';
    sendButton.textContent = when === 'later' ? 'Schedule' : 'Send';
  }

  const form = h('form', { novalidate: true, class: 'section', style: 'gap: var(--space-5)' },
    h('p', { class: 'text-small text-secondary', style: 'margin: 0' }, 'To one patient. For a whole group, use Check-up recall.'),
    patientBox,
    h('div', { class: 'field', dataset: { field: 'channels' } },
      h('span', { class: 'field-label' }, 'Send it'),
      h('div', { style: 'display: flex; gap: var(--space-6)' },
        h('label', { class: 'check' }, inApp, h('span', {}, 'In the app')),
        h('label', { class: 'check' }, sms, h('span', {}, 'By SMS'))),
      h('p', { class: 'field-help' }, "SMS goes to the patient's notification number (a child's goes to the guardian).")),
    h('div', { class: 'field', dataset: { field: 'message' } },
      h('label', { class: 'field-label', for: 'message-text' }, 'Message', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
      message, left),
    h('div', { class: 'field', dataset: { field: 'scheduledAt' } }, h('span', { class: 'field-label' }, 'When'), whenChips, laterBox));
  form.addEventListener('input', () => { dirty = true; clearFieldErrors(form); });
  renderPatient();
  renderWhen();

  const drawer = openDrawer({
    title: 'New message',
    body: [form],
    actions: [h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'), sendButton],
    isDirty: () => dirty,
  });
  sendButton.addEventListener('click', () => form.requestSubmit());

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    const errors = {};
    const channels = [inApp.checked ? 'InApp' : null, sms.checked ? 'Sms' : null].filter(Boolean);
    let scheduledAt = null;
    if (!patient) errors.patientId = 'Choose the patient.';
    if (!channels.length) errors.channels = 'Choose in the app, SMS, or both.';
    if (!message.value.trim()) errors.message = 'Write the message.';
    if (when === 'later') {
      const moment = new Date(`${dateInput.value}T${timeInput.value || '00:00'}`);
      if (!dateInput.value || Number.isNaN(moment.getTime()) || moment <= new Date()) errors.scheduledAt = 'Pick a time later than now.';
      else if (dateInput.value > addDays(todayIso(), 90)) errors.scheduledAt = 'Pick a day within the next 90 days.';
      else scheduledAt = moment.toISOString();
    }
    if (Object.keys(errors).length) { showFieldErrors(form, errors); return; }
    try {
      await withLoading(sendButton, () => api.post('/notifications', { patientId: patient.id, channels, message: message.value.trim(), scheduledAt }));
      dirty = false;
      drawer.close();
      showToast(scheduledAt
        ? `Message to ${patient.fullName} scheduled for ${formatDateTime(scheduledAt)}`
        : `Message sent to ${patient.fullName}`);
      filters.tab = 'history';
      history.replaceState(null, '', location.pathname);
      renderTabs();
      showHistory();
    } catch (error) {
      if (!showFieldErrors(form, error.fields || {})) showFieldErrors(form, { message: error.message });
    }
  });
}

// ---------- Check-up recall ----------
async function showRecall() {
  replaceChildren(area, h('div', { class: 'skeleton', style: 'height: 320px' }));
  try {
    const page = await api.get('/notifications/checkup-recall', { pageNumber: filters.recallPage, pageSize: PAGE_SIZE });
    recallTotal = page.totalCount;
    renderTabs();
    if (filters.tab !== 'recall') return;
    if (!page.totalCount) {
      replaceChildren(area, h('div', { class: 'card' }, emptyState({ icon: 'circle-check', title: 'Nobody is due for a check-up', text: 'Patients show here 6 months after their last visit.' })));
      return;
    }
    const footer = h('div', { class: 'pagination' });
    renderPagination(footer, page, (pageNumber) => { filters.recallPage = pageNumber; showRecall(); });
    replaceChildren(area,
      h('div', { class: 'card', style: 'display: flex; flex-wrap: wrap; gap: var(--space-4); align-items: center' },
        h('div', { style: 'flex: 1; min-width: 280px' },
          h('h3', { style: 'margin: 0 0 var(--space-1)' }, `${plural(page.totalCount, 'patient')} ${page.totalCount === 1 ? 'has' : 'have'} not visited for 6 months`),
          h('p', { class: 'text-small text-secondary', style: 'margin: 0' }, 'They get a "time for your check-up" message in the app and by SMS. Each patient gets it once; it starts again after their next visit.')),
        h('button', { class: 'btn btn-primary', type: 'button', onclick: () => sendRecall(page.totalCount) }, `Send the recall to ${plural(page.totalCount, 'patient')}`)),
      h('div', { class: 'table-wrap' },
        h('table', { class: 'table' },
          h('thead', {}, h('tr', {}, ['Patient', 'SMS goes to', 'Last visit'].map((label) => h('th', { scope: 'col' }, label)))),
          h('tbody', {}, page.items.map((candidate) => h('tr', {},
            h('td', {}, h('a', { href: `patient.html?id=${candidate.patientId}` }, candidate.patientName)),
            h('td', { class: 'text-secondary tabular' }, candidate.notificationPhoneNumber),
            h('td', {}, formatDate(candidate.lastVisitDate)))))),
        footer));
  } catch (error) {
    showLoadError(area, error, showRecall);
  }
}

async function sendRecall(count) {
  const ok = await confirmDialog({
    title: `Send the check-up recall to ${plural(count, 'patient')}?`,
    message: "Each one gets it in the app and by SMS. SMS go out within a minute. This can't be taken back.",
    confirmLabel: `Send to ${plural(count, 'patient')}`, cancelLabel: 'Not now',
  });
  if (!ok) return;
  try {
    const result = await api.post('/notifications/checkup-recall');
    showToast(`Recall sent to ${plural(result.recalledPatients, 'patient')} · ${formatNumber(result.smsQueued)} SMS on the way`);
    filters.recallPage = 1;
    showRecall();
  } catch (error) {
    showToast(error.message, { type: 'error' });
  }
}

// ---------- Start ----------
renderTabs();
show();
// both tab counts from the start
if (filters.tab === 'recall') api.get('/notifications', { ...dateRange(), pageNumber: 1, pageSize: 1 }).then((page) => { historyTotal = page.totalCount; renderTabs(); }).catch(() => {});
else api.get('/notifications/checkup-recall', { pageNumber: 1, pageSize: 1 }).then((page) => { recallTotal = page.totalCount; renderTabs(); }).catch(() => {});
