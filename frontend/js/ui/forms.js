// forms.js — builds form fields and shows / clears their errors.
// Used by: dialogs, drawers and every page with a form.
//
//   field({ name: 'phoneNumber', label: 'Phone number', type: 'tel', required: true, help: 'Used to sign in.' })
//   showFieldErrors(form, error.fields)   // after an ApiError with status 400 / 409 / 422
//   clearFieldErrors(form)                // call on the first edit (the error leaves at once)
//
// Error style (phase 3.4 A, the user's idea): 2px red border + soft red halo + "!" icon.
// The message says what to do ("Enter a 10-digit phone number."), never "Invalid input".
//
// ─ Value reference ─
// .field[data-field="phoneNumber"] = where the error for "phoneNumber" goes; the name matches
//                                    the API field in camelCase (api.js converts the backend names)
// fields._form                     = an error that belongs to no single field; shown above the buttons

import { h } from './dom.js';

let fieldCounter = 0;

export function field({ name, label, type = 'text', required = false, help = '', value = '', placeholder = '', options = null, rows = 0, autocomplete = 'off' }) {
  const id = `field-${name}-${++fieldCounter}`;
  const helpId = help ? `${id}-help` : null;
  const common = { id, name, class: '', required, placeholder, autocomplete, 'aria-describedby': helpId };

  let control;
  if (options) {
    common.class = 'select';
    control = h('select', common, options.map((option) =>
      h('option', { value: option.value, selected: String(option.value) === String(value) }, option.label)));
  } else if (rows) {
    common.class = 'textarea';
    control = h('textarea', { ...common, rows }, value);
  } else {
    common.class = 'input';
    control = h('input', { ...common, type, value });
  }

  return h(
    'div',
    { class: 'field', dataset: { field: name } },
    h('label', { class: 'field-label', for: id }, label, required ? h('span', { class: 'required', 'aria-hidden': 'true' }, '*') : null),
    control,
    help ? h('p', { class: 'field-help', id: helpId }, help) : null,
  );
}

/** Password field with a Show / Hide button (the secretary checks what she typed). */
export function passwordField({ name = 'password', label = 'Password', required = true, help = '' }) {
  const wrapper = field({ name, label, type: 'password', required, help, autocomplete: 'new-password' });
  const input = wrapper.querySelector('input');
  const toggle = h('button', { class: 'input-action', type: 'button', 'aria-pressed': 'false' }, 'Show');
  toggle.addEventListener('click', () => {
    const show = input.type === 'password';
    input.type = show ? 'text' : 'password';
    toggle.textContent = show ? 'Hide' : 'Show';
    toggle.setAttribute('aria-pressed', String(show));
    input.focus();
  });
  const group = h('div', { class: 'input-group' });
  input.replaceWith(group);
  group.append(input, toggle);
  return wrapper;
}

/** Shows each message under its field. Returns true if at least one field matched. */
export function showFieldErrors(form, fields) {
  clearFieldErrors(form);
  let matched = false;
  let firstControl = null;
  Object.entries(fields || {}).forEach(([name, message]) => {
    const wrapper = form.querySelector(`.field[data-field="${CSS.escape(name)}"]`);
    if (wrapper) {
      matched = true;
      // a choice made with chips or a picker has buttons, not an input: the first one gets the focus
      const control = wrapper.querySelector('input, select, textarea') || wrapper.querySelector('button');
      const errorId = `${control?.id || `field-${name}`}-error`;
      wrapper.classList.add('has-error');
      if (control) {
        control.setAttribute('aria-invalid', 'true');
        control.setAttribute('aria-describedby', [control.getAttribute('aria-describedby'), errorId].filter(Boolean).join(' '));
      }
      wrapper.append(h('p', { class: 'field-error', id: errorId }, message));
      firstControl = firstControl || control;
    } else if (name === '_form') {
      const footer = form.querySelector('.dialog-footer, .drawer-footer, .form-actions');
      const box = h('p', { class: 'field-error form-error', role: 'alert' }, message);
      if (footer) footer.before(box); else form.append(box);
      matched = true;
    }
  });
  if (firstControl) firstControl.focus();
  return matched;
}

export function clearFieldErrors(form) {
  form.querySelectorAll('.field.has-error').forEach((wrapper) => {
    wrapper.classList.remove('has-error');
    const control = wrapper.querySelector('[aria-invalid]');
    if (control) {
      control.removeAttribute('aria-invalid');
      const describedBy = (control.getAttribute('aria-describedby') || '').split(' ').filter((id) => !id.endsWith('-error')).join(' ');
      if (describedBy) control.setAttribute('aria-describedby', describedBy); else control.removeAttribute('aria-describedby');
    }
  });
  form.querySelectorAll('.field-error').forEach((message) => message.remove());
}

/** Reads every named control into a plain object (numbers stay strings; convert in the page). */
export function readForm(form) {
  return Object.fromEntries(new FormData(form).entries());
}

/** Marks a button as busy while an async action runs (no double clicks, e.g. payments). */
export async function withLoading(button, action) {
  button.classList.add('is-loading');
  button.setAttribute('aria-busy', 'true');
  try {
    return await action();
  } finally {
    button.classList.remove('is-loading');
    button.removeAttribute('aria-busy');
  }
}
