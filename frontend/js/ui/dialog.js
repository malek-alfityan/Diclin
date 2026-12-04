// dialog.js — the dialog templates (docs/en/SCREENS.md §6), built on the native
// <dialog> element: focus stays inside, Esc closes, the page behind is inert,
// and focus returns to the button that opened it.
// Used by: every page with a short action.
//
//   if (await confirmDialog({ title: 'Approve this appointment?', message: '…', confirmLabel: 'Approve', tone: 'approve' })) { … }
//   const reason = await reasonDialog({ title: 'Reject this request?', reasonLabel: 'Reason (the patient will see it)', confirmLabel: 'Reject', tone: 'danger' });
//   if (reason !== null) { … }
//
// formDialog() is the base for the Amount, Password, Pick and Short-form templates:
// give it field nodes and an onSubmit that returns true to close (or throws an
// ApiError, whose field messages are shown under the fields).
//
// ─ Value reference ─
// tone          = colour of the main button: 'primary' | 'approve' | 'danger'
// cancelLabel   = says what happens, e.g. "Keep request" (default "Cancel")
// resolve(value)= what the promise returns: true/false (confirm), text/null (reason)

import { h } from './dom.js';
import { showFieldErrors, clearFieldErrors } from './forms.js';

const TONE_CLASS = { primary: 'btn-primary', approve: 'btn-approve', danger: 'btn-danger' };

function openShell({ title, message, body = [], confirmLabel, cancelLabel = 'Cancel', tone = 'primary', wide = false }) {
  const titleId = `dialog-title-${Math.random().toString(36).slice(2, 8)}`;
  const confirmButton = h('button', { class: `btn ${TONE_CLASS[tone]}`, type: 'submit' }, confirmLabel);
  const cancelButton = h('button', { class: 'btn btn-secondary', type: 'button', value: 'cancel' }, cancelLabel);
  const form = h(
    'form',
    { method: 'dialog', novalidate: true },
    h(
      'div',
      { class: 'dialog-body' },
      h('h2', { class: 'dialog-title', id: titleId }, title),
      message ? h('p', { class: 'dialog-message' }, message) : null,
      body,
    ),
    h('div', { class: 'dialog-footer' }, cancelButton, confirmButton),
  );
  const dialog = h('dialog', { class: `dialog${wide ? ' dialog-form' : ''}`, 'aria-labelledby': titleId }, form);
  document.body.append(dialog);
  cancelButton.addEventListener('click', () => dialog.close('cancel'));
  dialog.addEventListener('close', () => dialog.remove());
  dialog.showModal();
  return { dialog, form, confirmButton };
}

export function confirmDialog(options) {
  return new Promise((resolve) => {
    const { dialog, form } = openShell(options);
    form.addEventListener('submit', (event) => {
      event.preventDefault();
      dialog.close('confirm');
    });
    dialog.addEventListener('close', () => resolve(dialog.returnValue === 'confirm'));
  });
}

/** Confirm + a required reason. Resolves with the reason text, or null when cancelled. */
export function reasonDialog({ reasonLabel = 'Reason', placeholder = '', ...options }) {
  const reasonId = `reason-${Math.random().toString(36).slice(2, 8)}`;
  const textarea = h('textarea', { class: 'textarea', id: reasonId, name: 'reason', placeholder, maxlength: 500, required: true });
  const field = h('div', { class: 'field', dataset: { field: 'reason' } },
    h('label', { class: 'field-label', for: reasonId }, reasonLabel, h('span', { class: 'required', 'aria-hidden': 'true' }, '*')),
    textarea,
  );
  return new Promise((resolve) => {
    const { dialog, form } = openShell({ ...options, body: [field], wide: true });
    textarea.addEventListener('input', () => clearFieldErrors(form));
    form.addEventListener('submit', (event) => {
      event.preventDefault();
      if (!textarea.value.trim()) {
        showFieldErrors(form, { reason: 'Write a reason first.' });
        textarea.focus();
        return;
      }
      dialog.close('confirm');
    });
    dialog.addEventListener('close', () => resolve(dialog.returnValue === 'confirm' ? textarea.value.trim() : null));
    textarea.focus();
  });
}

/**
 * Base for the other templates. fields = nodes built with forms.js field();
 * onSubmit(form) does the work and returns true to close. Resolves true when done.
 */
export function formDialog({ fields, onSubmit, ...options }) {
  return new Promise((resolve) => {
    const { dialog, form, confirmButton } = openShell({ ...options, body: fields, wide: true });
    form.addEventListener('input', () => clearFieldErrors(form));
    form.addEventListener('submit', async (event) => {
      event.preventDefault();
      confirmButton.classList.add('is-loading');
      try {
        if (await onSubmit(form)) dialog.close('confirm');
      } catch (error) {
        if (!showFieldErrors(form, error.fields || {})) {
          showFieldErrors(form, { _form: error.message });
        }
      } finally {
        confirmButton.classList.remove('is-loading');
      }
    });
    dialog.addEventListener('close', () => resolve(dialog.returnValue === 'confirm'));
    const first = form.querySelector('input, select, textarea');
    if (first) first.focus();
  });
}
