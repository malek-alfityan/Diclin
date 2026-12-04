// settings.js — Settings page (docs/en/SCREENS.md §4 #23). Admin only. Wave 1 of phase 4.
// Two tabs: Services & prices, Rooms. The open tab is kept in the address (#services / #rooms).
// API: GET /services?includeInactive=true, POST /services, PUT /services/{id},
//      GET /rooms?includeInactive=true, POST /rooms, PUT /rooms/{id}.
//
// Rules from the backend shown in the UI:
//   - services are never deleted: "Stop offering" (isActive=false). Old invoices keep pointing at them.
//   - a service name and a room name are unique (409 → message under the name)
//   - a room can't be archived while it is occupied → the switch is disabled with the reason
//
// ─ Value reference ─
// activeTab    = 'services' | 'rooms'
// services     = ServiceDto[]   { id, name, description, price, isActive }
// rooms        = DentalRoomDto[] { id, name, status: Available|Occupied|Sterilizing, currentDentistName, isActive }
// ROOM_STATUS  = badge colour and text per room status (blue = happening now)

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatMoney } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { formDialog } from '../ui/dialog.js';
import { field } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { skeletonRows, emptyState, showLoadError } from '../ui/states.js';

const user = await requireRole(['Admin']);
renderStaffShell({ user, active: 'settings' });

const ROOM_STATUS = {
  Available: { tone: 'success', label: 'Available' },
  Occupied: { tone: 'info', label: 'Occupied' },
  Sterilizing: { tone: 'warning', label: 'Sterilizing' },
};
const panels = { services: document.getElementById('panel-services'), rooms: document.getElementById('panel-rooms') };
const tabs = { services: document.getElementById('tab-services'), rooms: document.getElementById('tab-rooms') };
const pageActions = document.getElementById('page-actions');

// ---------- Tabs ----------
function showTab(name) {
  Object.keys(panels).forEach((key) => {
    panels[key].hidden = key !== name;
    tabs[key].setAttribute('aria-selected', String(key === name));
  });
  history.replaceState(null, '', `#${name}`);
  // One primary action per screen: it follows the open tab.
  replaceChildren(pageActions, name === 'services'
    ? h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openServiceForm(null) }, icon('plus'), 'Add service')
    : h('button', { class: 'btn btn-primary', type: 'button', onclick: () => openRoomForm(null) }, icon('plus'), 'Add room'));
  if (name === 'services') loadServices(); else loadRooms();
}
tabs.services.addEventListener('click', () => showTab('services'));
tabs.rooms.addEventListener('click', () => showTab('rooms'));

function loadingTable(columns) {
  return h('div', { class: 'table-wrap' }, h('table', { class: 'table' }, h('tbody', {}, skeletonRows(4, columns))));
}

/** The "Offered / Active" switch used in both edit dialogs. */
function activeSwitch(label, checked, disabledReason) {
  const input = h('input', { type: 'checkbox', role: 'switch', name: 'isActive', checked, disabled: Boolean(disabledReason) });
  return h('div', { class: 'field' },
    h('label', { class: 'switch' }, input, label),
    disabledReason ? h('p', { class: 'field-help' }, disabledReason) : null);
}

// ---------- Services ----------
async function loadServices() {
  replaceChildren(panels.services, loadingTable(4));
  try {
    const services = await api.get('/services', { includeInactive: true });
    if (!services.length) {
      replaceChildren(panels.services, h('div', { class: 'card' }, emptyState({
        icon: 'file-invoice', title: 'Add your first service',
        text: 'Services and their prices are what dentists and reception put on invoices.',
        action: h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => openServiceForm(null) }, icon('plus'), 'Add service'),
      })));
      return;
    }
    replaceChildren(panels.services, h('div', { class: 'table-wrap' },
      h('table', { class: 'table' },
        h('thead', {}, h('tr', {},
          h('th', { scope: 'col' }, 'Service'), h('th', { scope: 'col', class: 'num' }, 'Price'),
          h('th', { scope: 'col' }, 'Status'), h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
        h('tbody', {}, services.map((service) => h('tr', {},
          h('td', {},
            h('div', { style: 'font-weight: var(--weight-medium)' }, service.name),
            service.description ? h('div', { class: 'text-caption text-muted' }, service.description) : null),
          h('td', { class: 'num' }, formatMoney(service.price)),
          h('td', {}, service.isActive
            ? h('span', { class: 'badge badge-success' }, 'Offered')
            : h('span', { class: 'badge badge-neutral' }, 'Stopped')),
          h('td', {}, h('div', { class: 'table-actions' },
            h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => openServiceForm(service) }, 'Edit')))))))));
  } catch (error) {
    showLoadError(panels.services, error, loadServices);
  }
}

async function openServiceForm(service) {
  const isNew = !service;
  const done = await formDialog({
    title: isNew ? 'Add service' : `Edit ${service.name}`,
    message: isNew ? null : 'A new price applies to new invoices only; old invoices keep their price.',
    confirmLabel: isNew ? 'Add service' : 'Save changes',
    fields: [
      field({ name: 'name', label: 'Name', required: true, value: service?.name || '', placeholder: 'Filling' }),
      field({ name: 'price', label: 'Price (JD)', type: 'number', required: true, value: service ? String(service.price) : '', placeholder: '25.00' }),
      field({ name: 'description', label: 'Description', rows: 2, value: service?.description || '' }),
      isNew ? null : activeSwitch('Offered', service.isActive, null),
    ].filter(Boolean),
    onSubmit: async (form) => {
      const name = form.name.value.trim();
      const price = Number(form.price.value);
      if (!name) throw { fields: { name: 'Enter the service name.' } };
      if (form.price.value === '' || Number.isNaN(price) || price < 0) throw { fields: { price: 'Enter a price of 0 or more.' } };
      const body = { name, price, description: form.description.value.trim() || null };
      if (isNew) await api.post('/services', body);
      else await api.put(`/services/${service.id}`, { ...body, isActive: form.isActive.checked });
      return true;
    },
  });
  if (done) {
    showToast(isNew ? 'Service added' : 'Service saved');
    loadServices();
  }
}

// ---------- Rooms ----------
async function loadRooms() {
  replaceChildren(panels.rooms, loadingTable(4));
  try {
    const rooms = await api.get('/rooms', { includeInactive: true });
    if (!rooms.length) {
      replaceChildren(panels.rooms, h('div', { class: 'card' }, emptyState({
        icon: 'door', title: 'Add your treatment rooms',
        text: 'Patients are called into a room from the queue.',
        action: h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => openRoomForm(null) }, icon('plus'), 'Add room'),
      })));
      return;
    }
    replaceChildren(panels.rooms, h('div', { class: 'table-wrap' },
      h('table', { class: 'table' },
        h('thead', {}, h('tr', {},
          h('th', { scope: 'col' }, 'Room'), h('th', { scope: 'col' }, 'Now'),
          h('th', { scope: 'col' }, 'In use'), h('th', { scope: 'col' }, h('span', { class: 'visually-hidden' }, 'Actions')))),
        h('tbody', {}, rooms.map((room) => {
          const status = ROOM_STATUS[room.status] || ROOM_STATUS.Available;
          return h('tr', {},
            h('td', { style: 'font-weight: var(--weight-medium)' }, room.name),
            h('td', {}, room.isActive
              ? h('span', { class: `badge badge-${status.tone}` }, status.label, room.currentDentistName ? ` · ${room.currentDentistName}` : '')
              : h('span', { class: 'text-muted' }, '—')),
            h('td', {}, room.isActive
              ? h('span', { class: 'badge badge-success' }, 'Active')
              : h('span', { class: 'badge badge-neutral' }, 'Archived')),
            h('td', {}, h('div', { class: 'table-actions' },
              h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => openRoomForm(room) }, 'Edit'))));
        })))));
  } catch (error) {
    showLoadError(panels.rooms, error, loadRooms);
  }
}

async function openRoomForm(room) {
  const isNew = !room;
  const occupied = room && room.status === 'Occupied';
  const done = await formDialog({
    title: isNew ? 'Add room' : `Edit ${room.name}`,
    confirmLabel: isNew ? 'Add room' : 'Save changes',
    fields: [
      field({ name: 'name', label: 'Name', required: true, value: room?.name || '', placeholder: 'Room 1' }),
      isNew ? null : activeSwitch('In use', room.isActive, occupied ? 'Room is occupied: it can be archived once the patient leaves.' : null),
    ].filter(Boolean),
    onSubmit: async (form) => {
      const name = form.name.value.trim();
      if (!name) throw { fields: { name: 'Enter the room name.' } };
      if (isNew) await api.post('/rooms', { name });
      else await api.put(`/rooms/${room.id}`, { name, isActive: form.isActive.checked });
      return true;
    },
  });
  if (done) {
    showToast(isNew ? 'Room added' : 'Room saved');
    loadRooms();
  }
}

showTab(location.hash === '#rooms' ? 'rooms' : 'services');
