// patient-form.js — register or edit a patient (docs/SCREENS.md §4 #13). Secretary and Admin. Wave 2 of phase 4.
// Design: "Wave 2 · Register / edit patient" board in the Diclin prototype canvas.
// API: POST /patients (register), PUT /patients/{id} (edit), GET /patients/{id} (fill the form),
//      GET /patients?searchTerm= (find the guardian).
//
// Rules from the backend (PatientService) shown in the UI:
//   - order on the page: Contact & sign-in → Personal → Guardian (children) → Medical history
//   - under 18 (from the date of birth): a guardian is required, the phone becomes optional,
//     messages go to the guardian's phone by default, and the child can't get their own sign-in
//   - an adult needs a phone number (it is also the sign-in number)
//   - a password can be set only together with a phone number; it is told in person
//   - the notification number: the default (own phone / guardian's) or another number
//   - an archived patient can't be edited until restored
//
// ─ Value reference ─
// patientId   = ?id= in the address (edit); none = register
// ?phone=     = a number typed in the Patients search, carried over to the new form
// saved       = PatientDetailsDto being edited (null when registering)
// state       = { notify: 'default' | 'other', gender: 'Male' | 'Female' | '', guardian: PatientDto | null, withLogin }
// isMinor()   = age from the date-of-birth field is under 18 (ADULT_AGE)
// dirty       = the form changed since it was filled → "Leave without saving?"

import { api } from '../core/api.js';
import { requireRole } from '../core/auth.js';
import { formatDate, initials } from '../core/format.js';
import { renderStaffShell } from '../shell/staff-shell.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { field, passwordField, showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { showToast } from '../ui/toast.js';
import { showLoadError } from '../ui/states.js';

const user = await requireRole(['Secretary', 'Admin']);
renderStaffShell({ user, active: 'patients' });

const ADULT_AGE = 18;
const params = new URLSearchParams(location.search);
const patientId = Number(params.get('id')) || null;
const form = document.getElementById('patient-form');
const backLink = document.getElementById('back-link');
let saved = null;
let dirty = false;
const state = { notify: 'default', gender: '', guardian: null, withLogin: false };

const emptyToNull = (value) => (value && value.trim() ? value.trim() : null);

function ageFrom(isoDate) {
  if (!isoDate) return null;
  const [year, month, day] = isoDate.split('-').map(Number);
  const now = new Date();
  let age = now.getFullYear() - year;
  if (now.getMonth() + 1 < month || (now.getMonth() + 1 === month && now.getDate() < day)) age -= 1;
  return age;
}
const isMinor = () => {
  const age = ageFrom(form.dateOfBirth.value);
  return age !== null && age >= 0 && age < ADULT_AGE;
};

// ---------- Building the form ----------
const card = (title, ...children) => h('section', { class: 'card' },
  h('div', { class: 'card-header' }, h('h2', { class: 'card-title' }, title)), children);

const chips = (items, current, onPick) => h('div', { class: 'chip-row' }, items.map(([value, label]) => h('button', {
  class: 'chip chip-filter', type: 'button', 'aria-pressed': String(value === current), onclick: () => onPick(value),
}, label)));

// Contact & sign-in
const phoneField = field({ name: 'phoneNumber', label: 'Phone number', type: 'tel', required: true, placeholder: '07XXXXXXXX', help: 'Their sign-in and the usual number for messages.' });
const notifyBox = h('div', { class: 'field', dataset: { field: 'notificationPhoneNumber' } });
const notifyOther = field({ name: 'notificationPhoneNumber', label: 'Notification number', type: 'tel', required: true, placeholder: '07XXXXXXXX' });
const loginBox = h('div', { class: 'card', style: 'background: var(--color-surface-muted)' });
const loginSwitch = h('input', { type: 'checkbox', role: 'switch' });
const loginHelp = h('p', { class: 'text-small text-secondary', style: 'margin-top: var(--space-1)' });
const passwordWrap = h('div', { style: 'max-width: 360px; margin-top: var(--space-3)' },
  passwordField({ name: 'password', label: 'Password', help: '8+ characters with upper and lower case, a digit and a symbol. Tell it to the patient in person.' }));

// Personal
const dobField = field({ name: 'dateOfBirth', label: 'Date of birth', type: 'date', required: true, help: 'Day, month and year.' });
const genderBox = h('div', { class: 'field', dataset: { field: 'gender' } });

// Guardian
const guardianCard = h('section', { class: 'card', style: 'border-color: var(--blue-400)' });
const guardianResults = h('div', { style: 'display: flex; flex-direction: column; max-width: 480px; margin-top: var(--space-2)' });
const guardianSearch = h('input', { class: 'input', type: 'search', placeholder: 'Find the guardian by name or phone', 'aria-label': 'Find the guardian' });

function renderNotify() {
  const minor = isMinor();
  replaceChildren(notifyBox,
    h('span', { class: 'field-label' }, 'Send reminders and invoices to'),
    chips([['default', minor ? "Guardian's phone" : 'Their own phone'], ['other', 'Another number']], state.notify, (value) => {
      state.notify = value;
      dirty = true;
      renderNotify();
    }));
  notifyOther.hidden = state.notify !== 'other';
}

function renderLogin() {
  if (saved) {
    replaceChildren(loginBox,
      h('div', { style: 'display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: var(--space-3)' },
        h('span', {}, saved.hasLogin ? h('span', { class: 'badge badge-success' }, 'Can sign in') : h('span', { class: 'badge badge-neutral' }, 'No login'),
          h('span', { class: 'text-small text-secondary', style: 'margin-left: var(--space-2)' }, saved.hasLogin ? `with ${saved.phoneNumber}` : 'Sign-in is set from the patient record')),
        h('a', { class: 'btn btn-secondary btn-sm', href: `patient.html?id=${saved.id}` }, saved.hasLogin ? 'Set new password' : 'Enable sign-in')));
    return;
  }
  const minor = isMinor();
  loginSwitch.disabled = minor;
  if (minor) { loginSwitch.checked = false; state.withLogin = false; }
  loginHelp.textContent = minor
    ? 'Children sign in through their guardian, not on their own.'
    : 'You can also do this later from the patient record.';
  passwordWrap.hidden = !state.withLogin;
}

function renderPhone() {
  const minor = isMinor();
  const label = phoneField.querySelector('.field-label');
  replaceChildren(label, 'Phone number', minor ? null : h('span', { class: 'required', 'aria-hidden': 'true' }, '*'));
  form.phoneNumber.required = !minor;
  phoneField.querySelector('.field-help').textContent = minor
    ? 'Optional for a child: the guardian is contacted instead.'
    : 'Their sign-in and the usual number for messages.';
}

function renderAge() {
  const age = ageFrom(form.dateOfBirth.value);
  dobField.querySelector('.field-help').textContent = age === null || age < 0
    ? 'Day, month and year.'
    : `${age} ${age === 1 ? 'year' : 'years'}${age < ADULT_AGE ? ' · a guardian is required' : ''}`;
}

function renderGender() {
  replaceChildren(genderBox,
    h('span', { class: 'field-label' }, 'Gender', h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
    chips([['Female', 'Female'], ['Male', 'Male']], state.gender, (value) => {
      state.gender = value;
      dirty = true;
      clearFieldErrors(form);
      renderGender();
    }));
}

let guardianTimer;
async function findGuardians() {
  try {
    const page = await api.get('/patients', { searchTerm: guardianSearch.value.trim(), pageNumber: 1, pageSize: 6 });
    const adults = page.items.filter((candidate) => !candidate.isMinor && candidate.id !== patientId);
    replaceChildren(guardianResults, adults.length
      ? adults.map((candidate) => h('button', {
          class: 'pick-row', type: 'button',
          onclick: () => { state.guardian = candidate; dirty = true; clearFieldErrors(form); renderGuardian(); },
        }, h('span', { class: 'avatar' }, initials(candidate.fullName)),
          h('span', { style: 'flex: 1' },
            h('span', { style: 'display: block; font-weight: var(--weight-medium)' }, candidate.fullName),
            h('span', { class: 'text-caption text-muted' }, `#${candidate.id} · ${candidate.phoneNumber || ''}`))))
      : h('p', { class: 'text-small text-secondary', style: 'padding: var(--space-2) 0' }, 'No adult patient matches. Register the guardian first.'));
  } catch (error) {
    replaceChildren(guardianResults, h('p', { class: 'text-small text-secondary' }, error.message));
  }
}
guardianSearch.addEventListener('input', () => { clearTimeout(guardianTimer); guardianTimer = setTimeout(findGuardians, 300); });
guardianSearch.addEventListener('keydown', (event) => { if (event.key === 'Enter') event.preventDefault(); });

function renderGuardian() {
  guardianCard.hidden = !isMinor();
  if (guardianCard.hidden) return;
  const chosen = state.guardian;
  replaceChildren(guardianCard,
    h('div', { class: 'card-header' }, h('h2', { class: 'card-title' }, 'Guardian', h('span', { class: 'required', 'aria-hidden': 'true' }, ' *')), h('span', { class: 'badge badge-info' }, 'Under 18')),
    h('p', { class: 'text-small text-secondary', style: 'margin-bottom: var(--space-3)' }, "A child needs a guardian who is already a patient. The guardian's phone gets the child's reminders."),
    h('div', { class: 'field', dataset: { field: 'guardianId' } },
      chosen
        ? h('div', { style: 'display: flex; align-items: center; gap: var(--space-3); max-width: 480px; padding: var(--space-3); border: 1px solid var(--color-border); border-radius: var(--radius-md)' },
            h('span', { class: 'avatar' }, initials(chosen.fullName || chosen.guardianName)),
            h('div', { style: 'flex: 1' }, h('div', { style: 'font-weight: var(--weight-medium)' }, chosen.fullName),
              h('div', { class: 'text-caption text-muted' }, [`#${chosen.id}`, chosen.phoneNumber].filter(Boolean).join(' · '))),
            h('button', { class: 'btn btn-secondary btn-sm', type: 'button', onclick: () => { state.guardian = null; dirty = true; renderGuardian(); guardianSearch.focus(); } }, 'Change'))
        : h('div', { style: 'max-width: 480px' }, guardianSearch)),
    chosen ? null : guardianResults);
  if (!chosen) findGuardians();
}

function onDateChange() {
  renderAge();
  renderPhone();
  renderNotify();
  renderLogin();
  renderGuardian();
}

function build() {
  const isEdit = Boolean(saved);
  loginSwitch.addEventListener('change', () => { state.withLogin = loginSwitch.checked; renderLogin(); });
  if (!isEdit) {
    loginBox.append(
      h('label', { class: 'switch' }, loginSwitch, 'Let the patient sign in to the app'),
      loginHelp, passwordWrap);
  }

  form.append(
    card('Contact & sign-in',
      h('div', { class: 'form-grid' }, phoneField, field({ name: 'email', label: 'Email', type: 'email', value: saved?.email || '' })),
      h('div', { style: 'margin-top: var(--space-4); display: flex; flex-direction: column; gap: var(--space-3)' }, notifyBox, h('div', { style: 'max-width: 320px' }, notifyOther)),
      h('div', { style: 'margin-top: var(--space-4)' }, loginBox)),
    card('Personal',
      h('div', { class: 'form-grid' },
        field({ name: 'firstName', label: 'First name', required: true, value: saved?.firstName || '', autocomplete: 'given-name' }),
        field({ name: 'middleName', label: 'Middle name', value: saved?.middleName || '' }),
        field({ name: 'lastName', label: 'Last name', required: true, value: saved?.lastName || '', autocomplete: 'family-name' }),
        dobField,
        genderBox)),
    guardianCard,
    card('Medical history',
      field({ name: 'medicalHistory', label: 'Allergies, conditions and medicines the dentist must know', rows: 4, value: saved?.medicalHistory || '',
        placeholder: 'For example: penicillin allergy, asthma, takes blood thinners', help: 'Shown at the top of the patient record. Up to 1000 characters.' })),
    isEdit ? h('p', { class: 'text-small text-muted' }, `Patient #${saved.id} · registered ${formatDate(saved.createdAt)}`) : null,
    h('div', { class: 'form-actions-sticky form-actions' },
      h('a', { class: 'btn btn-secondary', href: backLink.href }, 'Cancel'),
      h('button', { class: 'btn btn-primary', type: 'submit', id: 'save-button' }, isEdit ? 'Save changes' : 'Register patient')));

  form.medicalHistory.maxLength = 1000;
  form.phoneNumber.value = saved ? (saved.phoneNumber || '') : (params.get('phone') || '');
  form.dateOfBirth.value = saved ? saved.dateOfBirth : '';
  form.dateOfBirth.max = new Date().toISOString().slice(0, 10);
  form.notificationPhoneNumber.value = saved?.hasCustomNotificationPhone ? saved.notificationPhoneNumber : '';
  form.dateOfBirth.addEventListener('input', onDateChange);
  form.dateOfBirth.addEventListener('change', onDateChange);
  form.addEventListener('input', () => { dirty = true; clearFieldErrors(form); });

  renderGender();
  onDateChange();
}

// ---------- Saving ----------
function readBody() {
  const minor = isMinor();
  return {
    firstName: form.firstName.value.trim(),
    middleName: emptyToNull(form.middleName.value),
    lastName: form.lastName.value.trim(),
    email: emptyToNull(form.email.value),
    phoneNumber: emptyToNull(form.phoneNumber.value),
    notificationPhoneNumber: state.notify === 'other' ? emptyToNull(form.notificationPhoneNumber.value) : null,
    dateOfBirth: form.dateOfBirth.value || null,
    gender: state.gender || null,
    medicalHistory: emptyToNull(form.medicalHistory.value),
    guardianId: minor && state.guardian ? state.guardian.id : null,
  };
}

function missingFields(body) {
  const missing = {};
  if (!body.firstName) missing.firstName = 'Enter the first name.';
  if (!body.lastName) missing.lastName = 'Enter the last name.';
  if (!body.dateOfBirth) missing.dateOfBirth = 'Enter the date of birth.';
  else if (ageFrom(body.dateOfBirth) < 0) missing.dateOfBirth = 'The date of birth is in the future.';
  if (!body.gender) missing.gender = 'Choose the gender.';
  if (!isMinor() && !body.phoneNumber) missing.phoneNumber = 'Enter the phone number. Adults need one.';
  if (isMinor() && !body.guardianId) missing.guardianId = 'Pick the guardian.';
  if (state.notify === 'other' && !body.notificationPhoneNumber) missing.notificationPhoneNumber = 'Enter the number.';
  if (!saved && state.withLogin && !form.password.value) missing.password = 'Enter a password, or turn sign-in off.';
  return missing;
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const body = readBody();
  const missing = missingFields(body);
  if (Object.keys(missing).length) { showFieldErrors(form, missing); return; }

  const saveButton = document.getElementById('save-button');
  try {
    const result = await withLoading(saveButton, () => (saved
      ? api.put(`/patients/${saved.id}`, body)
      : api.post('/patients', { ...body, password: state.withLogin ? form.password.value : null })));
    dirty = false;
    sessionStorage.setItem('diclin-flash', saved ? 'Changes saved' : `${result.fullName} registered`);
    location.href = `patient.html?id=${result.id}`;
  } catch (error) {
    if (error.status === 409 && /phone/i.test(error.message)) { showFieldErrors(form, { phoneNumber: error.message }); return; }
    if (!showFieldErrors(form, error.fields)) showFieldErrors(form, { _form: error.message });
  }
});

window.addEventListener('beforeunload', (event) => {
  if (dirty) event.preventDefault(); // the browser asks "Leave without saving?"
});

// ---------- Start ----------
async function start() {
  if (!patientId) {
    backLink.append(icon('chevron-left', { size: 'sm' }), 'Patients');
    build();
    form.firstName.focus();
    return;
  }
  try {
    saved = await api.get(`/patients/${patientId}`);
  } catch (error) {
    showLoadError(form, error, start);
    return;
  }
  document.title = `Edit ${saved.fullName} · Diclin`;
  document.getElementById('form-title').textContent = `Edit ${saved.fullName}`;
  backLink.href = `patient.html?id=${saved.id}`;
  backLink.append(icon('chevron-left', { size: 'sm' }), saved.fullName);
  if (saved.isArchived) {
    form.append(h('div', { class: 'banner banner-neutral', role: 'status' }, icon('archive'),
      h('span', { class: 'banner-text' }, 'This patient is in the archive. Restore them from the record before making changes.'),
      h('a', { class: 'btn btn-secondary btn-sm', href: backLink.href }, 'Open the record')));
    return;
  }
  state.gender = saved.gender;
  state.notify = saved.hasCustomNotificationPhone ? 'other' : 'default';
  state.guardian = saved.guardianId ? { id: saved.guardianId, fullName: saved.guardianName } : null;
  build();
}

start();
