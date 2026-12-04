// patients.js — Patients list (docs/en/SCREENS.md §4 #11). All staff. Wave 2 of phase 4.
// Design: "Wave 2 · Patients list" board in the Diclin prototype canvas.
// API: GET /patients and GET /patients/archive (paged, searchTerm, sortBy, sortDescending),
//      POST /patients/{id}/restore.
//
// Rules shown in the UI:
//   - two tabs: active patients and the archive (archived patients keep their records)
//   - secretary and admin register and restore; dentists only read (buttons hidden)
//   - no results → "No patient matches …" + Register, with the typed phone number carried over
//   - a minor without a phone is "reached through the guardian"
//
// ─ Value reference ─
// filters      = { tab: 'active' | 'archive', searchTerm, sort, pageNumber }
// SORTS        = the sort menu → backend sortBy (firstName | lastName | dateOfBirth | createdAt | archivedAt)
// canEdit      = Secretary or Admin (register, restore)
// PAGE_SIZE    = rows per page (SCREENS.md: 20)
// phoneLayout  = true under 640px: rows are drawn as cards instead of a table

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, formatNumber, initials } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { showToast } from '../ui/toast.js';
import { renderPagination } from '../ui/pagination.js';
import { skeletonRows, emptyState, showLoadError } from '../ui/states.js';

const user = await requireRole(['Secretary', 'Dentist', 'Admin']);
renderStaffShell({ user, active: 'patients' });

const PAGE_SIZE = 20;
const canEdit = user.role === 'Secretary' || user.role === 'Admin';
const SORTS = {
  active: [
    { value: 'new', label: 'Newest first', sortBy: 'createdAt', sortDescending: true },
    { value: 'first', label: 'First name A–Z', sortBy: 'firstName', sortDescending: false },
    { value: 'last', label: 'Last name A–Z', sortBy: 'lastName', sortDescending: false },
  ],
  archive: [
    { value: 'archived', label: 'Recently archived', sortBy: 'archivedAt', sortDescending: true },
    { value: 'first', label: 'First name A–Z', sortBy: 'firstName', sortDescending: false },
  ],
};
const filters = { tab: 'active', searchTerm: '', sort: 'new', pageNumber: 1 };
const totals = { active: null, archive: null };
const phoneQuery = window.matchMedia('(max-width: 639px)');
const listArea = document.getElementById('list-area');
let currentPage = null;

const registerUrl = (phone) => `patient-form.html${phone ? `?phone=${encodeURIComponent(phone)}` : ''}`;
const patientUrl = (patient) => `patient.html?id=${patient.id}`;

// ---------- Header, tabs, search, sort ----------
if (canEdit) {
  document.getElementById('page-actions').append(
    h('a', { class: 'btn btn-primary', href: registerUrl('') }, icon('plus'), 'Register patient'));
}

const tabsBox = document.getElementById('list-tabs');
function renderTabs() {
  replaceChildren(tabsBox, [['active', 'Patients'], ['archive', 'Archive']].map(([key, label]) => h('button', {
    class: 'tab', role: 'tab', type: 'button', 'aria-selected': String(filters.tab === key),
    onclick: () => {
      if (filters.tab === key) return;
      filters.tab = key;
      filters.sort = SORTS[key][0].value;
      filters.pageNumber = 1;
      renderTabs();
      renderSort();
      load();
    },
  }, label, totals[key] === null ? null : h('span', { class: 'tab-count' }, formatNumber(totals[key])))));
}

const sortSelect = document.getElementById('sort');
function renderSort() {
  replaceChildren(sortSelect, SORTS[filters.tab].map((sort) =>
    h('option', { value: sort.value, selected: sort.value === filters.sort }, sort.label)));
}
sortSelect.addEventListener('change', () => { filters.sort = sortSelect.value; filters.pageNumber = 1; load(); });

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

// ---------- Rows ----------
const isArchive = () => filters.tab === 'archive';

function subLine(patient) {
  const parts = [`#${patient.id}`];
  if (patient.isMinor) parts.push('Minor');
  if (patient.guardianName) parts.push(`Guardian: ${patient.guardianName}`);
  return parts.join(' · ');
}

function signInBadge(patient) {
  if (patient.isArchived) return h('span', { class: 'badge badge-neutral' }, `Archived ${formatDate(patient.archivedAt)}`);
  return patient.hasLogin
    ? h('span', { class: 'badge badge-success' }, 'Can sign in')
    : h('span', { class: 'badge badge-neutral' }, 'No login');
}

function nameCell(patient) {
  return h('div', { style: 'display: flex; align-items: center; gap: var(--space-3)' },
    h('span', { class: 'avatar' }, initials(patient.fullName)),
    h('div', {},
      h('a', { href: patientUrl(patient), style: 'font-weight: var(--weight-medium); color: var(--color-text-heading); text-decoration: none' }, patient.fullName),
      h('div', { class: 'text-caption text-muted' }, subLine(patient))));
}

function phoneCell(patient) {
  if (patient.phoneNumber) return patient.phoneNumber;
  return h('div', {}, '—', h('div', { class: 'text-caption text-muted' }, 'Reached through the guardian'));
}

function rowActions(patient) {
  return h('div', { class: 'table-actions' },
    isArchive() && canEdit
      ? h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: (event) => restore(patient, event.currentTarget) }, 'Restore')
      : null,
    h('a', { class: 'btn btn-secondary btn-sm', href: patientUrl(patient) }, 'Open'));
}

function renderTable(page) {
  const footer = h('div', { class: 'pagination' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return h('div', { class: 'table-wrap' },
    h('table', { class: 'table' },
      h('thead', {}, h('tr', {},
        h('th', { scope: 'col' }, 'Patient'), h('th', { scope: 'col' }, 'Phone'), h('th', { scope: 'col' }, 'Age'),
        h('th', { scope: 'col' }, isArchive() ? 'Status' : 'Sign-in'),
        h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
      h('tbody', {}, page.items.map((patient) => h('tr', {},
        h('td', {}, nameCell(patient)),
        h('td', { class: 'tabular' }, phoneCell(patient)),
        h('td', { class: 'tabular' }, `${patient.age} · ${patient.gender}`),
        h('td', {}, signInBadge(patient)),
        h('td', {}, rowActions(patient)))))),
    footer);
}

function renderCards(page) {
  const footer = h('div', { class: 'pagination', style: 'border-top: none; padding: var(--space-3) 0' });
  renderPagination(footer, page, (pageNumber) => { filters.pageNumber = pageNumber; load(); });
  return h('div', {},
    h('div', { class: 'list-cards' }, page.items.map((patient) => h('div', { class: 'list-card' },
      h('div', { class: 'list-card-top' }, h('a', { href: patientUrl(patient), style: 'color: inherit; text-decoration: none' }, patient.fullName), signInBadge(patient)),
      h('div', { class: 'list-card-sub' }, `${patient.phoneNumber || 'Through the guardian'} · ${patient.age} · ${patient.gender}`),
      h('div', { style: 'margin-top: var(--space-2)' }, rowActions(patient))))),
    footer);
}

function renderEmpty() {
  const typed = filters.searchTerm;
  const looksLikePhone = /^[0-9+\s-]{4,}$/.test(typed);
  if (isArchive()) {
    return emptyState(typed
      ? { icon: 'search', title: `No archived patient matches “${typed}”`, text: 'Check the spelling, or search by phone number.' }
      : { icon: 'archive', title: 'The archive is empty', text: 'Archived patients show here. Their records are kept.' });
  }
  if (!typed) {
    return emptyState({ icon: 'users', title: 'No patients yet', text: 'Register the first patient to start booking.',
      action: canEdit ? h('a', { class: 'btn btn-primary', href: registerUrl('') }, icon('plus'), 'Register patient') : null });
  }
  return emptyState({
    icon: 'search',
    title: `No patient matches “${typed}”`,
    text: looksLikePhone ? 'Check the number, or register a new patient with it.' : 'Check the spelling, or search by phone number.',
    action: canEdit
      ? h('a', { class: 'btn btn-primary', href: registerUrl(looksLikePhone ? typed.replace(/\s/g, '') : '') }, icon('plus'),
          looksLikePhone ? `Register ${typed} as a new patient` : 'Register new patient')
      : null,
  });
}

function render() {
  const page = currentPage;
  if (!page.items.length) {
    replaceChildren(listArea, h('div', { class: 'card' }, renderEmpty()));
    return;
  }
  replaceChildren(listArea, phoneQuery.matches ? renderCards(page) : renderTable(page));
}
phoneQuery.addEventListener('change', () => { if (currentPage) render(); });

// ---------- Loading ----------
function query() {
  const sort = SORTS[filters.tab].find((option) => option.value === filters.sort) || SORTS[filters.tab][0];
  return {
    pageNumber: filters.pageNumber,
    pageSize: PAGE_SIZE,
    searchTerm: filters.searchTerm,
    sortBy: sort.sortBy,
    sortDescending: sort.sortDescending,
  };
}
const pathFor = (tab) => (tab === 'archive' ? '/patients/archive' : '/patients');

async function load() {
  replaceChildren(listArea, h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(6, 5)))));
  try {
    currentPage = await api.get(pathFor(filters.tab), query());
    if (!filters.searchTerm) { totals[filters.tab] = currentPage.totalCount; renderTabs(); }
    render();
  } catch (error) {
    showLoadError(listArea, error, load);
  }
}

/** Both tab counts, shown next to the labels (one tiny request each). */
async function loadTotals() {
  await Promise.all(['active', 'archive'].map(async (tab) => {
    try {
      totals[tab] = (await api.get(pathFor(tab), { pageNumber: 1, pageSize: 1 })).totalCount;
    } catch { /* the count is a nicety; the list shows its own error */ }
  }));
  renderTabs();
}

async function restore(patient, button) {
  button.classList.add('is-loading');
  try {
    await api.post(`/patients/${patient.id}/restore`);
    showToast(`${patient.fullName} is back in Patients`);
    loadTotals();
    load();
  } catch (error) {
    button.classList.remove('is-loading');
    showToast(error.message, { type: 'error' });
  }
}

renderTabs();
renderSort();
load();
loadTotals();
