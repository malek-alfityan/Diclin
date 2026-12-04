// account.js — the "My account" panel (staff) and "My details" panel (patient),
// opened from the avatar menu of both shells (docs/en/SCREENS.md §5 #12).
// Used by: shell/staff-shell.js, shell/patient-shell.js.
// API: POST /auth/change-password (staff only), GET /patients/me (patient).
//
// Layout (approved 2026-12-01): what can be changed on top (Change password),
// then the details as plain text — never greyed-out fields.
//
// Known gap: GET /auth/me gives a staff member only name, role and head-dentist,
// so phone / email / hire date can't be shown here yet (only the admin endpoint
// /users/{id} has them). Noted in docs/en/SCREENS.md §13.
//
// ─ Value reference ─
// user          = the signed-in user from auth.js
// ROLE_TEXT     = how the role is written ("Head dentist" for a head dentist)
// password rule = 8+ characters with upper, lower, digit and symbol (backend ValidationRules)

import { api } from '../core/api.js';
import { signOut } from '../core/auth.js';
import { formatDate } from '../core/format.js';
import { h } from './dom.js';
import { icon } from './icons.js';
import { openDrawer } from './drawer.js';
import { formDialog } from './dialog.js';
import { passwordField } from './forms.js';
import { showToast } from './toast.js';

function roleText(user) {
  if (user.role === 'Dentist' && user.isHeadDentist) return 'Head dentist';
  return user.role;
}

function detailsList(rows) {
  return h('dl', { class: 'details' }, rows.flatMap(([label, value]) => [h('dt', {}, label), h('dd', {}, value || '—')]));
}

async function changePassword() {
  const done = await formDialog({
    title: 'Change password',
    message: "You'll be signed out on every device, then sign in with the new password.",
    confirmLabel: 'Change password',
    fields: [
      passwordField({ name: 'currentPassword', label: 'Current password' }),
      passwordField({ name: 'newPassword', label: 'New password', help: '8+ characters with upper and lower case, a digit and a symbol.' }),
      passwordField({ name: 'confirmPassword', label: 'Repeat the new password' }),
    ],
    onSubmit: async (form) => {
      const body = {
        currentPassword: form.currentPassword.value,
        newPassword: form.newPassword.value,
        confirmPassword: form.confirmPassword.value,
      };
      if (body.newPassword !== body.confirmPassword) {
        throw { fields: { confirmPassword: "The two new passwords don't match." } };
      }
      await api.post('/auth/change-password', body);
      return true;
    },
  });
  if (done) {
    showToast('Password changed. Sign in again.');
    setTimeout(signOut, 1200);
  }
}

export function openMyAccount(user) {
  openDrawer({
    title: 'My account',
    body: [
      h('section', { class: 'section', style: 'margin-bottom: var(--space-6)' },
        h('div', { class: 'card', style: 'display: flex; align-items: center; justify-content: space-between; gap: var(--space-3)' },
          h('div', {},
            h('h3', {}, 'Password'),
            h('p', { class: 'text-small text-secondary' }, 'Changing it signs you out everywhere.')),
          h('button', { class: 'btn btn-secondary', type: 'button', onclick: changePassword }, icon('lock'), 'Change password'))),
      h('section', { class: 'section' },
        h('h3', {}, 'Details'),
        detailsList([['Name', user.fullName], ['Role', roleText(user)]]),
        h('p', { class: 'text-small text-secondary' }, user.role === 'Admin'
          ? ['Change your name, phone number or email from ', h('a', { href: 'staff.html' }, 'Staff'), '.'] // an admin edits their own row there
          :'Ask the admin to change your name, phone number or email.')),
    ],
  });
}

export async function openMyDetails() {
  const drawer = openDrawer({ title: 'My details', body: [h('div', { class: 'skeleton', style: 'height: 120px' })] });
  try {
    const patient = await api.get('/patients/me');
    drawer.body.replaceChildren(
      detailsList([
        ['Name', patient.fullName],
        ['Phone', patient.phoneNumber],
        ['Date of birth', formatDate(patient.dateOfBirth)],
        ['Email', patient.email],
      ]),
      h('div', { class: 'banner banner-info', style: 'margin-top: var(--space-6)' },
        icon('lock'),
        h('span', { class: 'banner-text' }, 'To change your password or details, ask the clinic\'s reception.')),
    );
  } catch (error) {
    drawer.body.replaceChildren(h('p', { class: 'text-secondary' }, error.message));
  }
}
