// patient.js — the patient record (docs/SCREENS.md §4 #12). All staff. Wave 2 of phase 4.
// Design: "Wave 2 · Patient record" board in the Diclin prototype canvas.
// API: GET /patients/{id} (the whole file: dependents, appointments, visits, plans, invoices),
//      GET /invoices/balance?patientId=, GET /notifications?patientId= (secretary/admin),
//      POST /patients/{id}/login, PUT /patients/{id}/password, PUT /patients/{id}/notification-phone,
//      PUT /patients/{id}/guardian, POST /patients/{id}/archive | restore.
//      Booking and the appointment panel come from ui/appointments.js.
//
// Rules shown in the UI:
//   - medical history sits above the tabs so the dentist sees it first
//   - secretary and admin edit; dentists read (Edit, the ⋯ menu and Notifications are hidden)
//   - archived: a grey banner "Archived on … · Restore" and every edit is hidden
//   - archiving needs a reason; the backend refuses while the patient has upcoming
//     appointments or active dependents, and its message is shown as is
//   - a password is told to the patient in person, never sent by message
//   - booking comes with the Appointments screen (wave 3): the button is there, disabled with the reason
//
// ─ Value reference ─
// patientId   = ?id= in the address
// patient     = PatientDetailsDto from GET /patients/{id}
// canEdit     = Secretary or Admin, and the patient is not archived
// activeTab   = key of the open tab (TABS); kept in the address as #tab so a reload stays there
// TABS        = details | chart | appointments | visits | plans | invoices | family | notifications

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatDateTime, formatMoney, formatShortDate, formatTime, initials, todayIso } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { attachMenu } from '../ui/menu.js';
import { formDialog, reasonDialog } from '../ui/dialog.js';
import { field, passwordField } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { skeletonRows, emptyState, showLoadError } from '../ui/states.js';
import { openAppointmentDrawer, openBookingDrawer } from '../ui/appointments.js';

const user = await requireRole(['Secretary', 'Dentist', 'Admin']);
renderStaffShell({ user, active: 'patients' });

const isOffice = user.role === 'Secretary' || user.role === 'Admin';
const patientId = Number(new URLSearchParams(location.search).get('id'));
const record = document.getElementById('record');
const backLink = document.getElementById('back-link');
backLink.append(icon('chevron-left', { size: 'sm' }), 'Patients');

let patient = null;
let activeTab = (location.hash || '#details').slice(1);

const APPOINTMENT_STATUS = {
  Pending: ['Waiting for approval', 'badge-warning'],
  Approved: ['Confirmed', 'badge-success'],
  Rejected: ['Rejected', 'badge-danger'],
  Cancelled: ['Cancelled', 'badge-neutral'],
  Completed: ['Completed', 'badge-neutral'],
};
const PLAN_STATUS = {
  Planned: ['Planned', 'badge-neutral'],
  InProgress: ['In progress', 'badge-info'],
  Completed: ['Completed', 'badge-success'],
  Cancelled: ['Cancelled', 'badge-neutral'],
};
const PAYMENT_STATUS = {
  Unpaid: ['Unpaid', 'badge-warning'],
  PartiallyPaid: ['Partly paid', 'badge-warning'],
  Paid: ['Paid', 'badge-success'],
};
const NOTIFICATION_STATUS = {
  Scheduled: ['Scheduled', 'badge-info'],
  Sent: ['Sent', 'badge-success'],
  Failed: ['Failed', 'badge-danger'],
  Cancelled: ['Cancelled', 'badge-neutral'],
};
const badge = ([label, cls]) => h('span', { class: `badge ${cls}` }, label);
const canEdit = () => isOffice && !patient.isArchived;
const firstName = () => patient.firstName;

// ---------- Small building blocks ----------
function card(title, children, { action = null, style = '' } = {}) {
  return h('section', { class: 'card', style },
    h('div', { class: 'card-header' }, h('h2', { class: 'card-title' }, title), action),
    children);
}

function details(pairs) {
  return h('dl', { class: 'details' }, pairs.filter(Boolean).flatMap(([label, value]) => [h('dt', {}, label), h('dd', {}, value)]));
}

function tableCard(headers, rows, empty) {
  if (!rows.length) return h('div', { class: 'card' }, emptyState(empty));
  return h('div', { class: 'table-wrap' }, h('table', { class: 'table' },
    h('thead', {}, h('tr', {}, headers.map((header) => h('th', { scope: 'col', class: header.num ? 'num' : null }, header.label || header)))),
    h('tbody', {}, rows)));
}

function loginBadge() {
  return patient.hasLogin
    ? h('span', { class: 'badge badge-success' }, 'Can sign in')
    : h('span', { class: 'badge badge-neutral' }, 'No login');
}

const upcoming = () => patient.appointments
  .filter((appointment) => (appointment.status === 'Pending' || appointment.status === 'Approved') && appointment.date >= todayIso())
  .sort((a, b) => (a.date + a.startTime).localeCompare(b.date + b.startTime));

// ---------- Header ----------
function renderHeader() {
  const metaParts = [`#${patient.id}`, `${patient.age} years`, patient.gender, patient.phoneNumber, `Registered ${formatDate(patient.createdAt)}`].filter(Boolean);

  const actions = h('div', { class: 'page-actions' });
  if (canEdit()) {
    const moreButton = h('button', { class: 'btn btn-secondary btn-icon', type: 'button', 'aria-label': 'More actions' }, icon('dots'));
    attachMenu(moreButton, [
      patient.hasLogin
        ? { label: 'Set new password', icon: 'lock', onSelect: setPassword }
        : { label: 'Enable sign-in', icon: 'lock', onSelect: enableLogin },
      { label: 'Notification number', icon: 'bell', onSelect: editNotificationPhone },
      patient.isMinor ? { label: 'Change guardian', icon: 'users', onSelect: changeGuardian } : null,
      'separator',
      { label: 'Archive patient', icon: 'archive', onSelect: archive },
    ].filter(Boolean));
    actions.append(
      h('a', { class: 'btn btn-secondary', href: `patient-form.html?id=${patient.id}` }, icon('edit'), 'Edit'),
      moreButton);
  }
  if (!patient.isArchived) {
    actions.append(h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openBookingDrawer({ patient, onSaved: () => load() }) },
      icon('calendar-plus'), 'Book appointment'));
  }

  return h('div', { class: 'page-header', style: 'align-items: flex-start' },
    h('div', { style: 'display: flex; align-items: center; gap: var(--space-4); min-width: 0' },
      h('span', { class: 'avatar avatar-lg' }, initials(patient.fullName)),
      h('div', { style: 'min-width: 0' },
        h('div', { style: 'display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-2)' },
          h('h1', {}, patient.fullName),
          patient.isArchived ? h('span', { class: 'badge badge-neutral' }, 'Archived') : loginBadge(),
          patient.isMinor ? h('span', { class: 'badge badge-info' }, 'Minor') : null),
        h('p', { class: 'page-subtitle tabular' }, metaParts.join(' · ')))),
    actions);
}

function renderBanners() {
  const banners = [];
  if (patient.isArchived) {
    const by = patient.archivedByName ? ` by ${patient.archivedByName}` : '';
    const why = patient.archiveReason ? ` · ${patient.archiveReason}` : '';
    banners.push(h('div', { class: 'banner banner-neutral', role: 'status' },
      icon('archive'),
      h('span', { class: 'banner-text' }, `Archived on ${formatDate(patient.archivedAt)}${by}${why}. Editing is off until the patient is restored.`),
      isOffice ? h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: (event) => restore(event.currentTarget) }, 'Restore') : null));
  }
  if (patient.medicalHistory) {
    banners.push(h('div', { class: 'banner banner-warning', role: 'note' },
      icon('alert-triangle'),
      h('span', { class: 'banner-text' }, h('strong', { style: 'font-weight: var(--weight-semibold)' }, 'Medical history: '), patient.medicalHistory)));
  }
  return banners;
}

// ---------- Tabs ----------
function tabList() {
  return [
    { key: 'details', label: 'Details' },
    { key: 'chart', label: 'Dental chart' },
    { key: 'appointments', label: 'Appointments', count: patient.appointments.length },
    { key: 'visits', label: 'Visits', count: patient.treatments.length },
    { key: 'plans', label: 'Plans', count: patient.treatmentPlans.length },
    { key: 'invoices', label: 'Invoices & balance', count: patient.invoices.length },
    { key: 'family', label: 'Family', count: patient.dependents.length + (patient.guardianId ? 1 : 0) },
    isOffice ? { key: 'notifications', label: 'Notifications' } : null,
  ].filter(Boolean);
}

const panel = h('div', { role: 'tabpanel' });

function renderTabs() {
  const tabs = tabList();
  if (!tabs.some((tab) => tab.key === activeTab)) activeTab = 'details';
  return h('div', { class: 'tabs', role: 'tablist', 'aria-label': 'Patient record' }, tabs.map((tab) => h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(tab.key === activeTab),
    onclick: (event) => {
      activeTab = tab.key;
      history.replaceState(null, '', `#${tab.key}`);
      event.currentTarget.parentElement.querySelectorAll('.tab').forEach((other) => other.setAttribute('aria-selected', String(other === event.currentTarget)));
      renderPanel();
    },
  }, tab.label, tab.count ? h('span', { class: 'tab-count' }, String(tab.count)) : null)));
}

function renderPanel() {
  const builders = { details: detailsTab, chart: chartTab, appointments: appointmentsTab, visits: visitsTab, plans: plansTab, invoices: invoicesTab, family: familyTab, notifications: notificationsTab };
  replaceChildren(panel, (builders[activeTab] || detailsTab)());
}

function detailsTab() {
  const notifyText = patient.hasCustomNotificationPhone
    ? h('span', {}, patient.notificationPhoneNumber, h('span', { class: 'text-muted' }, ' · its own number'))
    : h('span', {}, patient.notificationPhoneNumber, h('span', { class: 'text-muted' }, patient.isMinor && patient.guardianId ? " · the guardian's phone" : ' · same as phone'));

  const signIn = h('span', { style: 'display: inline-flex; flex-wrap: wrap; align-items: center; gap: var(--space-2)' }, loginBadge(),
    canEdit() ? h('button', { class: 'btn btn-ghost btn-sm', type: 'button', onclick: patient.hasLogin ? setPassword : enableLogin }, patient.hasLogin ? 'Set new password' : 'Enable sign-in') : null);

  const guardian = patient.guardianId
    ? h('a', { href: `patient.html?id=${patient.guardianId}` }, patient.guardianName)
    : h('span', { class: 'text-muted' }, patient.isMinor ? 'None yet — a guardian is required' : '—');

  const next = upcoming()[0];
  const comingUp = card('Coming up', next
    ? h('div', { style: 'display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-4)' },
        h('div', { style: 'display: flex; flex-direction: column; align-items: center; justify-content: center; width: 56px; height: 56px; border-radius: var(--radius-lg); background: var(--blue-100); color: var(--blue-800)' },
          h('span', { class: 'text-caption', style: 'font-weight: var(--weight-semibold); text-transform: uppercase' }, formatShortDate(next.date).split(' ')[2]),
          h('span', { style: 'font-size: 20px; font-weight: var(--weight-semibold); line-height: 1' }, String(Number(next.date.slice(8, 10))))),
        h('div', { style: 'flex: 1; min-width: 200px' },
          h('div', { style: 'font-weight: var(--weight-medium)' }, `${formatShortDate(next.date)} · ${formatTime(next.startTime)} – ${formatTime(next.endTime)}`),
          h('div', { class: 'text-secondary text-small' }, [next.dentistName, next.reason].filter(Boolean).join(' · '))),
        badge(APPOINTMENT_STATUS[next.status]))
    : h('p', { class: 'text-secondary' }, 'No upcoming appointment.'),
  { action: h('button', { class: 'btn btn-ghost btn-sm', type: 'button', onclick: () => document.querySelector('.tab:nth-child(3)').click() }, 'All appointments'), style: 'grid-column: 1 / -1' });

  return h('div', { style: 'display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 420px), 1fr)); gap: var(--space-4); align-items: start' },
    card('Contact & sign-in', details([
      ['Phone', patient.phoneNumber || h('span', { class: 'text-muted' }, 'None — reached through the guardian')],
      ['Notifications to', notifyText],
      ['Email', patient.email || h('span', { class: 'text-muted' }, '—')],
      ['Sign-in', signIn],
    ])),
    card('Personal', details([
      ['Date of birth', h('span', {}, formatDate(patient.dateOfBirth), h('span', { class: 'text-muted' }, ` · ${patient.age} years`))],
      ['Gender', patient.gender],
      ['Guardian', guardian],
      ['Patient number', `#${patient.id}`],
      ['Registered', formatDate(patient.createdAt)],
    ])),
    comingUp);
}

function chartTab() {
  return h('div', { class: 'card' }, emptyState({
    icon: 'dental',
    title: 'The dental chart comes later',
    text: 'Teeth and surfaces need new records on the server first. Until then, the tooth number is written on each visit.',
  }));
}

function appointmentsTab() {
  const list = patient.appointments.slice().sort((a, b) => (b.date + b.startTime).localeCompare(a.date + a.startTime));
  return tableCard(['When', 'Dentist', 'Reason', 'Status'], list.map((appointment) => {
    const note = appointment.cancellationReason || appointment.rejectionReason;
    return h('tr', {},
      h('td', { class: 'tabular' }, h('button', {
        class: 'btn-link', type: 'button',
        onclick: () => openAppointmentDrawer(appointment, {
          patientLink: false,
          onChanged: () => load(),
          onMove: (moving) => openBookingDrawer({ appointment: moving, onSaved: () => load() }),
        }),
      }, `${formatShortDate(appointment.date)} ${appointment.date.slice(0, 4)} · ${formatTime(appointment.startTime)}`)),
      h('td', {}, appointment.dentistName),
      h('td', {}, appointment.reason || h('span', { class: 'text-muted' }, '—')),
      h('td', {}, badge(APPOINTMENT_STATUS[appointment.status] || [appointment.status, 'badge-neutral']),
        note ? h('div', { class: 'text-caption text-muted', style: 'margin-top: 2px' }, note) : null));
  }), { icon: 'calendar', title: 'No appointments yet', text: 'Booked and past appointments show here.' });
}

function visitsTab() {
  const list = patient.treatments.slice().sort((a, b) => b.visitDate.localeCompare(a.visitDate));
  return tableCard(['Date', 'Dentist', 'Diagnosis', 'Services', 'Tooth', { label: 'Invoice', num: true }], list.map((visit) => {
    const teeth = [...new Set(visit.services.map((service) => service.toothNumber).filter(Boolean))];
    return h('tr', {},
      h('td', { class: 'tabular' }, formatDate(visit.visitDate)),
      h('td', {}, visit.dentistName),
      h('td', {}, visit.diagnosis || visit.treatmentPlanTitle || h('span', { class: 'text-muted' }, '—')),
      h('td', {}, visit.services.map((service) => service.serviceName).join(', ') || h('span', { class: 'text-muted' }, '—')),
      h('td', { class: 'tabular' }, teeth.join(', ') || '—'),
      h('td', { class: 'num tabular' }, visit.invoiceTotal == null ? '—' : formatMoney(visit.invoiceTotal)));
  }), { icon: 'stethoscope', title: 'No visits yet', text: 'Each visit the dentist records shows here.' });
}

function plansTab() {
  if (!patient.treatmentPlans.length) {
    return h('div', { class: 'card' }, emptyState({ icon: 'clipboard-text', title: 'No treatment plans', text: 'Plans the dentist makes for this patient show here.' }));
  }
  return h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-3)' }, patient.treatmentPlans.map((plan) => card(plan.title,
    h('p', { class: 'text-secondary text-small' }, [
      plan.dentistName,
      plan.serviceName,
      `started ${formatDate(plan.createdAt)}`,
      plan.completedAt ? `completed ${formatDate(plan.completedAt)}` : null,
      `estimate ${formatMoney(plan.estimatedCost)}`,
    ].filter(Boolean).join(' · '), plan.description ? h('span', { style: 'display: block; margin-top: var(--space-2); color: var(--color-text)' }, plan.description) : null),
    { action: badge(PLAN_STATUS[plan.status] || [plan.status, 'badge-neutral']) })));
}

function invoicesTab() {
  const stats = h('div', { class: 'stat-grid' }, h('div', { class: 'stat-card' }, h('span', { class: 'skeleton', style: 'width: 60%' })));
  api.get('/invoices/balance', { patientId: patient.id }).then((balance) => {
    replaceChildren(stats,
      statCard('Balance due', formatMoney(balance.remaining), balance.remaining > 0 ? 'var(--status-danger-text)' : null),
      statCard('Billed', formatMoney(balance.totalBilled)),
      statCard('Paid', formatMoney(balance.totalPaid), 'var(--status-success-text)'));
  }).catch((error) => replaceChildren(stats, h('p', { class: 'text-secondary' }, error.message)));

  const list = patient.invoices.slice().sort((a, b) => b.issueDate.localeCompare(a.issueDate));
  return h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-4)' }, stats,
    tableCard(['Invoice', 'Date', 'Dentist', { label: 'Total', num: true }, { label: 'Remaining', num: true }, 'Status'], list.map((invoice) => h('tr', {},
      h('td', { class: 'tabular' }, invoice.invoiceNumber),
      h('td', { class: 'tabular' }, formatDate(invoice.issueDate)),
      h('td', {}, invoice.dentistName || '—'),
      h('td', { class: 'num tabular' }, formatMoney(invoice.totalAmount)),
      h('td', { class: 'num tabular' }, formatMoney(invoice.remainingAmount)),
      h('td', {}, badge(PAYMENT_STATUS[invoice.paymentStatus] || [invoice.paymentStatus, 'badge-neutral'])))),
    { icon: 'file-invoice', title: 'No invoices yet', text: 'Invoices from visits show here.' }));
}

function statCard(label, value, color = null) {
  return h('div', { class: 'stat-card' },
    h('span', { class: 'text-small text-secondary' }, label),
    h('span', { class: 'tabular', style: `font-size: var(--text-h1-size); line-height: var(--text-h1-line); font-weight: var(--weight-semibold); color: ${color || 'var(--color-text-heading)'}` }, value));
}

function familyTab() {
  const person = (member, note) => h('div', { style: 'display: flex; align-items: center; gap: var(--space-3); padding: var(--space-2) 0' },
    h('span', { class: 'avatar' }, initials(member.fullName)),
    h('div', { style: 'flex: 1; min-width: 0' },
      h('a', { href: `patient.html?id=${member.id}`, style: 'font-weight: var(--weight-medium); color: var(--color-text-heading); text-decoration: none' }, member.fullName),
      h('div', { class: 'text-caption text-muted' }, note)),
    h('a', { class: 'btn btn-secondary btn-sm', href: `patient.html?id=${member.id}` }, 'Open'));

  const blocks = [];
  if (patient.guardianId) {
    blocks.push(card('Guardian', person({ id: patient.guardianId, fullName: patient.guardianName }, "Gets this patient's reminders unless a number of its own is set"),
      { action: canEdit() ? h('button', { class: 'btn btn-ghost btn-sm', type: 'button', onclick: changeGuardian }, 'Change') : null }));
  }
  blocks.push(card(`Children ${firstName()} is guardian for`, patient.dependents.length
    ? h('div', {}, patient.dependents.map((child) => person(child, `#${child.id} · ${child.age} years${child.isArchived ? ' · archived' : ''}`)))
    : h('p', { class: 'text-secondary' }, 'None.')));
  if (canEdit()) {
    blocks.push(h('p', { class: 'text-small text-secondary' },
      `To add a child, register them as a patient and pick ${firstName()} as guardian, or open the child and use Change guardian.`));
  }
  return h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-4)' }, blocks);
}

function notificationsTab() {
  const box = h('div', {}, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(3, 4)))));
  const load = async () => {
    try {
      const page = await api.get('/notifications', { patientId: patient.id, pageNumber: 1, pageSize: 20 });
      replaceChildren(box, tableCard(['When', 'Message', 'To', 'Status'], page.items.map((notification) => h('tr', {},
        h('td', { class: 'tabular', style: 'white-space: nowrap' }, formatDateTime(notification.sentAt || notification.scheduledAt)),
        h('td', {}, notification.message),
        h('td', { class: 'tabular' }, notification.sentToPhoneNumber || (notification.channel === 'InApp' ? 'In the app' : '—')),
        h('td', {}, badge(NOTIFICATION_STATUS[notification.status] || [notification.status, 'badge-neutral'])))),
      { icon: 'bell', title: 'No messages yet', text: 'Reminders and invoice messages sent to this patient show here.' }));
    } catch (error) {
      showLoadError(box, error, load);
    }
  };
  load();
  return box;
}

// ---------- Actions ----------
async function reload(message) {
  if (message) showToast(message);
  await load();
}

/** Stops the dialog with friendly messages for empty fields: { fieldName: message }. */
function requireFilled(form, messages) {
  const fields = {};
  Object.entries(messages).forEach(([name, message]) => { if (!form[name].value.trim()) fields[name] = message; });
  if (Object.keys(fields).length) {
    const error = new Error(Object.values(fields)[0]);
    error.fields = fields;
    throw error;
  }
}

function passwordPair(form) {
  if (form.password.value !== form.repeat.value) {
    const error = new Error("The two passwords don't match.");
    error.fields = { repeat: "The two passwords don't match." };
    throw error;
  }
  return form.password.value;
}

async function setPassword() {
  const done = await formDialog({
    title: `Set a new password for ${firstName()}`,
    message: 'The old password stops working and the patient is signed out on every device.',
    fields: [
      passwordField({ name: 'password', label: 'New password', help: '8+ characters with upper and lower case, a digit and a symbol.' }),
      passwordField({ name: 'repeat', label: 'Repeat the password' }),
      h('p', { class: 'text-small text-secondary' }, 'Tell the patient the password in person. It is never sent by message.'),
    ],
    confirmLabel: 'Set password',
    onSubmit: async (form) => {
      requireFilled(form, { password: 'Enter the new password.', repeat: 'Repeat the password.' });
      const newPassword = passwordPair(form);
      await api.put(`/patients/${patient.id}/password`, { newPassword });
      return true;
    },
  });
  if (done) reload('New password set');
}

async function enableLogin() {
  const done = await formDialog({
    title: `Let ${firstName()} sign in`,
    message: 'The patient signs in to the patient app with this phone number and password.',
    fields: [
      field({ name: 'phoneNumber', label: 'Phone number to sign in with', type: 'tel', required: true, value: patient.phoneNumber || '' }),
      passwordField({ name: 'password', label: 'Password', help: '8+ characters with upper and lower case, a digit and a symbol.' }),
      passwordField({ name: 'repeat', label: 'Repeat the password' }),
      h('p', { class: 'text-small text-secondary' }, 'Tell the patient the password in person. It is never sent by message.'),
    ],
    confirmLabel: 'Enable sign-in',
    onSubmit: async (form) => {
      requireFilled(form, { phoneNumber: 'Enter the phone number.', password: 'Enter a password.', repeat: 'Repeat the password.' });
      const password = passwordPair(form);
      await api.post(`/patients/${patient.id}/login`, { patientId: patient.id, phoneNumber: form.phoneNumber.value.trim(), password });
      return true;
    },
  });
  if (done) reload(`${firstName()} can sign in now`);
}

async function editNotificationPhone() {
  const defaultText = patient.isMinor && patient.guardianId ? "The guardian's phone" : 'Their own phone';
  const radio = (value, title, note, checked) => h('label', { class: 'card', style: 'display: flex; align-items: flex-start; gap: var(--space-3); cursor: pointer' },
    h('input', { type: 'radio', name: 'choice', value, checked }),
    h('span', {}, h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, title), h('span', { class: 'text-small text-secondary' }, note)));
  const otherField = field({ name: 'notificationPhoneNumber', label: 'Notification number', type: 'tel', value: patient.hasCustomNotificationPhone ? patient.notificationPhoneNumber : '' });
  const done = await formDialog({
    title: 'Where should messages go?',
    message: 'Reminders and invoices are sent to one number.',
    fields: [
      radio('default', defaultText, patient.hasCustomNotificationPhone ? 'Go back to the usual number' : patient.notificationPhoneNumber, !patient.hasCustomNotificationPhone),
      radio('other', 'Another number', 'For example a family member who handles the visits', patient.hasCustomNotificationPhone),
      otherField,
    ],
    confirmLabel: 'Save',
    onSubmit: async (form) => {
      const useDefault = form.choice.value === 'default';
      if (!useDefault && !form.notificationPhoneNumber.value.trim()) {
        const error = new Error('Enter the number.');
        error.fields = { notificationPhoneNumber: 'Enter the number.' };
        throw error;
      }
      await api.put(`/patients/${patient.id}/notification-phone`, {
        patientId: patient.id,
        notificationPhoneNumber: useDefault ? null : form.notificationPhoneNumber.value.trim(),
        resetToDefault: useDefault,
      });
      return true;
    },
  });
  if (done) reload('Notification number saved');
}

async function changeGuardian() {
  let picked = null;
  const results = h('div', { style: 'display: flex; flex-direction: column; max-height: 240px; overflow-y: auto' });
  const search = h('input', { class: 'input', type: 'search', placeholder: 'Name or phone', 'aria-label': 'Find the guardian' });
  const chosen = h('p', { class: 'text-small text-secondary' }, 'Pick an adult patient.');
  let timer;
  const find = async () => {
    try {
      const page = await api.get('/patients', { searchTerm: search.value.trim(), pageNumber: 1, pageSize: 8 });
      const adults = page.items.filter((candidate) => !candidate.isMinor && candidate.id !== patient.id);
      replaceChildren(results, adults.length ? adults.map((candidate) => h('button', {
        class: 'pick-row', type: 'button',
        onclick: (event) => {
          picked = candidate;
          results.querySelectorAll('.pick-row').forEach((row) => row.removeAttribute('aria-pressed'));
          event.currentTarget.setAttribute('aria-pressed', 'true');
          chosen.textContent = `Guardian: ${candidate.fullName}`;
        },
      }, h('span', { class: 'avatar' }, initials(candidate.fullName)),
        h('span', { style: 'flex: 1' }, h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, candidate.fullName),
          h('span', { class: 'text-caption text-muted' }, `#${candidate.id} · ${candidate.phoneNumber || ''}`)))) : h('p', { class: 'text-small text-secondary' }, 'No adult patient matches.'));
    } catch (error) {
      replaceChildren(results, h('p', { class: 'text-small text-secondary' }, error.message));
    }
  };
  search.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(find, 300); });
  search.addEventListener('keydown', (event) => { if (event.key === 'Enter') event.preventDefault(); });
  find();

  const done = await formDialog({
    title: `Guardian for ${firstName()}`,
    message: 'The guardian must be an adult patient. Their phone gets the reminders unless this patient has a number of its own.',
    fields: [h('div', { class: 'field', dataset: { field: 'guardianId' } }, search), results, chosen],
    confirmLabel: 'Save guardian',
    onSubmit: async () => {
      if (!picked) {
        const error = new Error('Pick the guardian first.');
        error.fields = { guardianId: 'Pick the guardian first.' };
        throw error;
      }
      await api.put(`/patients/${patient.id}/guardian`, { patientId: patient.id, guardianId: picked.id });
      return true;
    },
  });
  if (done) reload('Guardian saved');
}

async function archive() {
  const reason = await reasonDialog({
    title: `Archive ${patient.fullName}?`,
    message: "The patient leaves the list and can't sign in. Visits, plans and invoices stay, and you can restore the patient from Archive.",
    reasonLabel: 'Reason',
    placeholder: 'For example: moved abroad',
    confirmLabel: 'Archive',
    tone: 'danger',
  });
  if (reason === null) return;
  try {
    await api.post(`/patients/${patient.id}/archive`, { reason });
    reload(`${patient.fullName} archived`);
  } catch (error) {
    showToast(error.message, { type: 'error' });
  }
}

async function restore(button) {
  button.classList.add('is-loading');
  try {
    await api.post(`/patients/${patient.id}/restore`);
    reload(`${patient.fullName} is back in Patients`);
  } catch (error) {
    button.classList.remove('is-loading');
    showToast(error.message, { type: 'error' });
  }
}

// ---------- Load ----------
async function load() {
  if (!patient) {
    replaceChildren(record, h('div', { class: 'card' },
      h('span', { class: 'skeleton', style: 'display: block; width: 40%; height: 24px' }),
      h('span', { class: 'skeleton', style: 'display: block; width: 60%; margin-top: var(--space-3)' })));
  }
  try {
    patient = await api.get(`/patients/${patientId}`);
    document.title = `${patient.fullName} · Diclin`;
    replaceChildren(record, h('div', { style: 'display: flex; flex-direction: column; gap: var(--space-5)' },
      renderHeader(), renderBanners(), renderTabs(), panel));
    renderPanel();
  } catch (error) {
    if (error.status === 404) {
      replaceChildren(record, h('div', { class: 'card' }, emptyState({ icon: 'users', title: 'Patient not found', text: 'The link may be old. Search for the patient instead.',
        action: h('a', { class: 'btn btn-secondary', href: 'patients.html' }, 'Go to Patients') })));
      return;
    }
    showLoadError(record, error, load);
  }
}

if (!patientId) location.replace('patients.html');
else {
  await load();
  const flash = sessionStorage.getItem('diclin-flash'); // set by patient-form.js after saving
  if (flash) { sessionStorage.removeItem('diclin-flash'); showToast(flash); }
}
