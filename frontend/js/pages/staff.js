// staff.js — Staff page (docs/en/SCREENS.md §4 #22). Admin only. Wave 1 of phase 4.
// API: GET /users (paged), POST /users, PUT /users/{id}, POST /users/{id}/deactivate | activate,
//      PUT /dentists/{dentistId}/head-dentist.
//
// Rules from the backend (StaffService) shown in the UI:
//   - the role is chosen when the account is created and never changes (shown as text when editing)
//   - no delete: deactivate (can't sign in, sessions end, records stay)
//   - the admin can't deactivate their own account → the button is not shown on it
//   - a dentist with upcoming appointments can't be deactivated → the backend answers 422,
//     its message is shown as is ("move them first")
//   - head dentist: a switch on dentists, saved at once
//
// ─ Value reference ─
// filters        = { role: null | 'Dentist' | 'Secretary' | 'Admin', isActive: true | false, searchTerm, pageNumber }
// PAGE_SIZE      = rows per page (SCREENS.md: 20)
// currentPage    = last PagedResult<StaffUserDto> from GET /users
// phoneLayout    = true under 640px: rows are drawn as cards instead of a table

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, initials } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { openDrawer } from '../ui/drawer.js';
import { confirmDialog } from '../ui/dialog.js';
import { field, passwordField, showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { renderPagination } from '../ui/pagination.js';
import { skeletonRows, emptyState, showLoadError } from '../ui/states.js';

const user = await requireRole(['Admin']);
renderStaffShell({ user, active: 'staff' });

const PAGE_SIZE = 20;
const ROLE_TABS = [
  { role: null, label: 'All' },
  { role: 'Dentist', label: 'Dentists' },
  { role: 'Secretary', label: 'Secretaries' },
  { role: 'Admin', label: 'Admins' },
];
const filters = { role: null, isActive: true, searchTerm: '', pageNumber: 1 };
const phoneQuery = window.matchMedia('(max-width: 639px)');
const listArea = document.getElementById('list-area');
let currentPage = null;

// ---------- Filters ----------
const addButton = document.getElementById('add-staff');
addButton.append(icon('plus'), 'Add staff member');
addButton.addEventListener('click', () => openStaffForm(null));

const roleTabs = document.getElementById('role-tabs');
ROLE_TABS.forEach((tab) => {
  roleTabs.append(h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(tab.role === filters.role),
    onclick: (event) => {
      roleTabs.querySelectorAll('.tab').forEach((other) => other.setAttribute('aria-selected', 'false'));
      event.currentTarget.setAttribute('aria-selected', 'true');
      filters.role = tab.role;
      filters.pageNumber = 1;
      load();
    },
  }, tab.label));
});

const statusChips = document.getElementById('status-chips');
const statusChipList = [{ value: true, label: 'Active' }, { value: false, label: 'Deactivated' }];
function setStatusFilter(value) {
  statusChips.querySelectorAll('.chip').forEach((chipButton, index) => {
    chipButton.setAttribute('aria-pressed', String(statusChipList[index].value === value));
  });
  filters.isActive = value;
  filters.pageNumber = 1;
}
statusChipList.forEach((chip) => {
  statusChips.append(h('button', {
    class: 'chip chip-filter', type: 'button', 'aria-pressed': String(chip.value === filters.isActive),
    onclick: () => { setStatusFilter(chip.value); load(); },
  }, chip.label));
});

let searchTimer;
const searchInput = document.getElementById('search');
document.getElementById('search-form').addEventListener('submit', (event) => event.preventDefault());
searchInput.addEventListener('input', () => {
  clearTimeout(searchTimer);
  searchTimer = setTimeout(() => {
    filters.searchTerm = searchInput.value.trim();
    filters.pageNumber = 1;
    load();
  }, 300); // wait for a short pause in typing
});

// ---------- List ----------
function roleLabel(member) {
  if (member.role === 'Dentist' && member.isHeadDentist) return 'Head dentist';
  return member.role;
}

function statusBadge(member) {
  return member.isActive
    ? h('span', { class: 'badge badge-success' }, 'Active')
    : h('span', { class: 'badge badge-neutral' }, 'Deactivated');
}

function rowActions(member) {
  const isMe = member.id === user.userId;
  return h('div', { class: 'table-actions' },
    h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => openStaffForm(member) }, 'Edit'),
    isMe ? null : member.isActive
      ? h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => setActive(member, false) }, 'Deactivate')
      : h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => setActive(member, true) }, 'Activate'));
}

function nameCell(member) {
  return h('div', { style: 'display: flex; align-items: center; gap: var(--space-3)' },
    h('span', { class: 'avatar' }, initials(member.fullName)),
    h('div', {},
      h('div', { style: 'font-weight: var(--weight-medium)' }, member.fullName, member.id === user.userId ? h('span', { class: 'text-muted' }, ' (you)') : null),
      member.email ? h('div', { class: 'text-caption text-muted' }, member.email) : null));
}

function renderTable(page) {
  const tbody = h('tbody', {}, page.items.map((member) => h('tr', {},
    h('td', {}, nameCell(member)),
    h('td', {}, roleLabel(member)),
    h('td', { class: 'tabular' }, member.phoneNumber || '—'),
    h('td', {}, statusBadge(member)),
    h('td', { class: 'tabular text-secondary' }, formatDate(member.createdAt)),
    h('td', {}, rowActions(member)))));
  const footer = h('div', { class: 'pagination' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return h('div', { class: 'table-wrap' },
    h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        h('th', { scope: 'col' }, 'Name'), h('th', { scope: 'col' }, 'Role'), h('th', { scope: 'col' }, 'Phone'),
        h('th', { scope: 'col' }, 'Status'), h('th', { scope: 'col' }, 'Since'),
        h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
      tbody),
    footer);
}

function renderCards(page) {
  const footer = h('div', { class: 'pagination', style: 'border-top: none; padding: var(--space-3) 0' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return h('div', {},
    h('div', { class: 'list-cards' }, page.items.map((member) => h('div', { class: 'list-card' },
      h('div', { class: 'list-card-top' }, member.fullName, statusBadge(member)),
      h('div', { class: 'list-card-sub' }, `${roleLabel(member)} · ${member.phoneNumber || 'no phone'}`),
      h('div', { style: 'margin-top: var(--space-2)' }, rowActions(member))))),
    footer);
}

function render() {
  const page = currentPage;
  if (!page.items.length) {
    const searching = filters.searchTerm || filters.role || !filters.isActive;
    replaceChildren(listArea, h('div', { class: 'card' }, emptyState(searching
      ? { icon: 'search', title: 'No one matches', text: 'Try another name, phone or filter.' }
      : { icon: 'id-badge-2', title: 'Add your team', text: 'Create accounts for the dentists and secretaries.',
          action: h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => openStaffForm(null) }, icon('plus'), 'Add staff member') })));
    return;
  }
  replaceChildren(listArea, phoneQuery.matches ? renderCards(page) : renderTable(page));
}
phoneQuery.addEventListener('change', () => { if (currentPage) render(); });

async function load() {
  replaceChildren(listArea, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(5, 6)))));
  try {
    currentPage = await api.get('/users', {
      pageNumber: filters.pageNumber,
      pageSize: PAGE_SIZE,
      role: filters.role,
      isActive: filters.isActive,
      searchTerm: filters.searchTerm,
    });
    render();
  } catch (error) {
    showLoadError(listArea, error, load);
  }
}

// ---------- Activate / deactivate ----------
async function setActive(member, activate) {
  const ok = await confirmDialog(activate
    ? { title: `Activate ${member.fullName}?`, message: 'They can sign in again with their current password.', confirmLabel: 'Activate' }
    : { title: `Deactivate ${member.fullName}?`, message: "They won't be able to sign in, and any open sessions end now. Their records stay as they are.", confirmLabel: 'Deactivate', tone: 'danger' });
  if (!ok) return;
  try {
    await api.post(`/users/${member.id}/${activate ? 'activate' : 'deactivate'}`);
    showToast(activate ? `${member.fullName} can sign in again` : `${member.fullName} deactivated`);
    load();
  } catch (error) {
    showToast(error.message, { type: 'error' });
  }
}

// ---------- Add / edit panel ----------
const emptyToNull = (value) => (value && value.trim() ? value.trim() : null);

function openStaffForm(member) {
  const isNew = !member;
  let dirty = false;
  const form = h('form', { novalidate: true, style: 'display: flex; flex-direction: column; gap: var(--space-4)' });

  const roleField = isNew
    ? field({ name: 'role', label: 'Role', required: true, value: 'Dentist', options: [
        { value: 'Dentist', label: 'Dentist' }, { value: 'Secretary', label: 'Secretary' }, { value: 'Admin', label: 'Admin' }] })
    : h('dl', { class: 'details' }, h('dt', {}, 'Role'), h('dd', {}, roleLabel(member), h('span', { class: 'text-caption text-muted' }, ' · set when the account was created')));

  const dentistFields = h('div', { class: 'form-grid' },
    field({ name: 'specialization', label: 'Specialization', value: member?.specialization || '' }),
    field({ name: 'licenseNumber', label: 'License number', value: member?.licenseNumber || '' }));
  const secretaryFields = h('div', { class: 'form-grid' },
    field({ name: 'hireDate', label: 'Hire date', type: 'date', value: member?.hireDate || '' }));

  form.append(
    roleField,
    h('div', { class: 'form-grid' },
      field({ name: 'firstName', label: 'First name', required: true, value: member?.firstName || '', autocomplete: 'given-name' }),
      field({ name: 'middleName', label: 'Middle name', value: member?.middleName || '' }),
      field({ name: 'lastName', label: 'Last name', required: true, value: member?.lastName || '', autocomplete: 'family-name' })),
    h('div', { class: 'form-grid' },
      field({ name: 'phoneNumber', label: 'Phone number', type: 'tel', required: true, value: member?.phoneNumber || '', help: 'Used to sign in.' }),
      field({ name: 'email', label: 'Email', type: 'email', value: member?.email || '' })),
    dentistFields,
    secretaryFields,
    isNew
      ? passwordField({ name: 'password', label: 'Password', help: '8+ characters with upper and lower case, a digit and a symbol.' })
      : passwordField({ name: 'newPassword', label: 'New password', required: false, help: "Leave empty to keep the current one. A new password signs them out everywhere." }),
  );

  // Head dentist: saved at once, separate from the form.
  if (!isNew && member.role === 'Dentist' && member.dentistId) {
    const toggle = h('input', { type: 'checkbox', role: 'switch', checked: member.isHeadDentist });
    toggle.addEventListener('change', async () => {
      try {
        await api.put(`/dentists/${member.dentistId}/head-dentist`, { isHeadDentist: toggle.checked });
        showToast(toggle.checked ? `${member.fullName} is now a head dentist` : `${member.fullName} is no longer a head dentist`);
        load();
      } catch (error) {
        toggle.checked = !toggle.checked;
        showToast(error.message, { type: 'error' });
      }
    });
    form.append(h('div', { class: 'card' },
      h('label', { class: 'switch' }, toggle, 'Head dentist'),
      h('p', { class: 'text-small text-secondary', style: 'margin-top: var(--space-1)' }, 'Sees every dentist\'s appointments, queue and invoices, and the clinic dashboard without money.')));
  }

  const showRoleFields = () => {
    const role = isNew ? form.role.value : member.role;
    dentistFields.hidden = role !== 'Dentist';
    secretaryFields.hidden = role !== 'Secretary';
  };
  showRoleFields();
  if (isNew) form.role.addEventListener('change', showRoleFields);
  form.addEventListener('input', () => { dirty = true; clearFieldErrors(form); });

  const saveButton = h('button', { class: 'btn btn-primary', type: 'submit', form: 'staff-form' }, isNew ? 'Create account' : 'Save changes');
  form.id = 'staff-form';

  const drawer = openDrawer({
    title: isNew ? 'Add staff member' : `Edit ${member.fullName}`,
    body: [form],
    wide: true,
    isDirty: () => dirty,
    actions: [
      h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => drawer.close() }, 'Cancel'),
      saveButton,
    ],
  });

  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    const role = isNew ? form.role.value : member.role;
    const body = {
      firstName: form.firstName.value.trim(),
      middleName: emptyToNull(form.middleName.value),
      lastName: form.lastName.value.trim(),
      email: emptyToNull(form.email.value),
      phoneNumber: form.phoneNumber.value.trim(),
      specialization: role === 'Dentist' ? emptyToNull(form.specialization.value) : null,
      licenseNumber: role === 'Dentist' ? emptyToNull(form.licenseNumber.value) : null,
      hireDate: role === 'Secretary' ? emptyToNull(form.hireDate.value) : null,
    };
    const missing = {};
    if (!body.firstName) missing.firstName = 'Enter the first name.';
    if (!body.lastName) missing.lastName = 'Enter the last name.';
    if (!body.phoneNumber) missing.phoneNumber = 'Enter the phone number.';
    if (isNew && !form.password.value) missing.password = 'Enter a password.';
    if (Object.keys(missing).length) { showFieldErrors(form, missing); return; }

    try {
      await withLoading(saveButton, () => (isNew
        ? api.post('/users', { ...body, role, password: form.password.value })
        : api.put(`/users/${member.id}`, { ...body, newPassword: emptyToNull(form.newPassword.value) })));
      dirty = false;
      drawer.close();
      showToast(isNew ? `${body.firstName} ${body.lastName} added` : 'Changes saved');
      if (isNew && !filters.isActive) setStatusFilter(true); // a new account is active: show the list it is in
      load();
    } catch (error) {
      // 409 "phone number already used": show it under the phone field, where the fix is
      if (error.status === 409 && /phone/i.test(error.message)) { showFieldErrors(form, { phoneNumber: error.message }); return; }
      if (!showFieldErrors(form, error.fields)) showFieldErrors(form, { _form: error.message });
    }
  });
}

load();
