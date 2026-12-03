// patient.js — pieces shared by the four patient pages (docs/SCREENS.md §3, wave 5 of phase 4).
// Design: "Wave 5 · …(patient, phone)" boards in the Diclin prototype canvas.
// Used by: shell/patient-shell.js (the bell), patient/appointments.html, book.html, record.html, bills.html.
// API: GET /patients/me/family, GET /notifications/mine, POST /notifications/{id}/read,
//      POST /notifications/mine/read-all, GET /invoices/balance?patientId=.
//
//   loadFamily()                         → [{ patientId, fullName, age, isSelf }] (me first), fetched once per page
//   familyFilter(container, family, cb)  → All / Me / Omar chips; cb(patientIdOrNull). Hidden with no dependents
//   whoText(patientId, family)           → "You" or the dependent's first name
//   openNotifications({ onCountChange }) → the inbox panel behind the bell
//   loadBalances(family)                 → Map patientId → PatientBalanceDto (what each person owes)
//
// ─ Value reference ─
// APPT_STATUS  = appointment status → [patient wording, badge class] ("Pending" reads "Waiting for approval")
// PLAN_STATUS  = treatment plan status → [label, badge class]
// NOTE_ICON    = notification type → icon name

import { api } from '../core/api.js';
import { formatRelative } from '../core/format.js';
import { h, replaceChildren } from './dom.js';
import { icon } from './icons.js';
import { openDrawer } from './drawer.js';
import { renderFamilySwitcher } from '../shell/patient-shell.js';
import { emptyState } from './states.js';
import { showToast } from './toast.js';

export const APPT_STATUS = {
  Pending: ['Waiting for approval', 'badge-warning'],
  Approved: ['Confirmed', 'badge-info'],
  Completed: ['Completed', 'badge-neutral'],
  Cancelled: ['Cancelled', 'badge-danger'],
  Rejected: ['Not approved', 'badge-danger'],
};
export const PLAN_STATUS = {
  Planned: ['Planned', 'badge-neutral'],
  InProgress: ['In progress', 'badge-info'],
  Completed: ['Completed', 'badge-success'],
  Cancelled: ['Cancelled', 'badge-danger'],
};
const NOTE_ICON = {
  Reminder24Hours: 'clock', Reminder1Hour: 'clock', AppointmentApproved: 'circle-check',
  AppointmentRejected: 'alert-circle', QueueDelay: 'clock', CheckupRecall: 'dental', General: 'mail',
};

export const badge = (map, status) => {
  const [label, cls] = map[status] || [status, 'badge-neutral'];
  return h('span', { class: `badge ${cls}` }, label);
};

let familyPromise = null;
export function loadFamily() {
  if (!familyPromise) {
    familyPromise = api.get('/patients/me/family')
      .then((people) => [...people].sort((a, b) => Number(b.isSelf) - Number(a.isSelf)))
      .catch((error) => { familyPromise = null; throw error; });
  }
  return familyPromise;
}

const firstName = (fullName) => (fullName || '').split(/\s+/)[0];
export function whoText(patientId, family) {
  const person = family.find((member) => member.patientId === patientId);
  if (!person) return '';
  return person.isSelf ? 'You' : firstName(person.fullName);
}

/** All / Me / <dependents> chips. Nothing shows for a patient without dependents. */
export function familyFilter(container, family, onChange) {
  renderFamilySwitcher(container, family.map((member) => ({ patientId: member.patientId, name: firstName(member.fullName), isSelf: member.isSelf })), onChange);
}

/** What each person in the family owes (a person whose balance fails to load counts as 0). */
export async function loadBalances(family) {
  const results = await Promise.all(family.map((member) => api.get('/invoices/balance', { patientId: member.patientId }).catch(() => null)));
  return new Map(family.map((member, index) => [member.patientId, results[index]]));
}

/** The bell's inbox: newest first, unread marked; opening one marks it read. */
export function openNotifications({ onCountChange = () => {} } = {}) {
  const list = h('div', { class: 'list-cards' }, h('div', { class: 'skeleton', style: 'height: 160px' }));
  const readAll = h('button', { class: 'btn btn-secondary', type: 'button', disabled: true }, icon('check'), 'Mark all as read');
  openDrawer({ title: 'Notifications', body: [list], actions: [readAll] });

  let items = [];
  const unread = () => items.filter((item) => !item.isRead).length;
  function render() {
    readAll.disabled = !unread();
    onCountChange(unread());
    if (!items.length) {
      replaceChildren(list, emptyState({ icon: 'bell', title: 'No messages yet', text: 'Confirmations, reminders and clinic news show here.' }));
      return;
    }
    replaceChildren(list, items.map((item) => {
      const row = h('button', { class: `list-card note-card${item.isRead ? '' : ' is-unread'}`, type: 'button' },
        h('span', { class: 'note-card-top' }, icon(NOTE_ICON[item.type] || 'bell'),
          h('span', { class: 'note-card-text' }, item.message),
          item.isRead ? null : h('span', { class: 'note-dot', 'aria-label': 'Unread' })),
        h('span', { class: 'list-card-sub' }, `${item.patientName} · ${formatRelative(item.sentAt || item.scheduledAt)}`));
      row.addEventListener('click', async () => {
        if (item.isRead) return;
        try {
          await api.post(`/notifications/${item.id}/read`);
          item.isRead = true;
          render();
        } catch (error) { showToast(error.message, { type: 'error' }); }
      });
      return row;
    }));
  }

  readAll.addEventListener('click', async () => {
    try {
      await api.post('/notifications/mine/read-all');
      items.forEach((item) => { item.isRead = true; });
      render();
    } catch (error) { showToast(error.message, { type: 'error' }); }
  });

  api.get('/notifications/mine', { pageNumber: 1, pageSize: 30 })
    .then((page) => { items = page.items; render(); })
    .catch((error) => replaceChildren(list, h('p', { class: 'text-secondary' }, error.message)));
}
