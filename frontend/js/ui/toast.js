// toast.js — short messages about something that just happened.
// Used by: every page after an action ("Payment recorded").
//
//   showToast('Payment recorded')                                   → success, hides after 4 s
//   showToast("Couldn't save. Try again.", { type: 'error', actionLabel: 'Retry', onAction: save })
//                                                                   → error, stays until closed
//
// Rules (phase 3.4 C): bottom-right on desktop, top on phones (CSS), at most 3 on
// screen, errors never disappear by themselves, no "successfully".
//
// ─ Value reference ─
// stack        = the one container on the page (role="status": screen readers read new toasts)
// MAX_TOASTS   = oldest one leaves when a 4th arrives
// SUCCESS_MS   = how long a success toast stays

import { h } from './dom.js';
import { icon } from './icons.js';

const MAX_TOASTS = 3;
const SUCCESS_MS = 4000;
let stack;

function getStack() {
  if (!stack) {
    stack = h('div', { class: 'toast-stack', role: 'status', 'aria-live': 'polite' });
    document.body.append(stack);
  }
  return stack;
}

function removeToast(toast) {
  if (!toast.isConnected || toast.classList.contains('is-leaving')) return;
  toast.classList.add('is-leaving');
  const done = () => toast.remove();
  toast.addEventListener('animationend', done, { once: true });
  setTimeout(done, 400); // reduced motion: no animationend
}

export function showToast(message, { type = 'success', actionLabel, onAction } = {}) {
  const container = getStack();
  const isError = type === 'error';

  const toast = h(
    'div',
    { class: `toast toast-${isError ? 'error' : 'success'}` },
    h('span', { class: 'toast-mark' }, icon(isError ? 'alert-circle' : 'check', { size: 'sm' })),
    h('span', { class: 'toast-text' }, message),
    actionLabel
      ? h('button', {
          class: 'btn btn-ghost btn-sm',
          type: 'button',
          onclick: () => {
            removeToast(toast);
            onAction && onAction();
          },
        }, actionLabel)
      : null,
    h('button', {
      class: 'btn btn-ghost btn-sm btn-icon',
      type: 'button',
      'aria-label': 'Close message',
      style: 'border: none; background: transparent;',
      onclick: () => removeToast(toast),
    }, icon('x', { size: 'sm' })),
  );

  container.append(toast);
  while (container.children.length > MAX_TOASTS) removeToast(container.firstElementChild);
  if (!isError) setTimeout(() => removeToast(toast), SUCCESS_MS);
  return toast;
}
