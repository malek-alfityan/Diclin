// states.js — the shared loading, empty and error states (docs/en/SCREENS.md §11).
// Used by: every list page.
//
//   tbody.replaceChildren(...skeletonRows(5, 4));                    // while loading a table
//   list.replaceChildren(emptyState({ icon: 'users', title: 'No staff yet',
//     text: 'Add the first dentist or secretary.', action: addButton }));
//   showLoadError(container, error, retry);                          // the list could not load
//
// ─ Value reference ─
// skeletonRows(rows, columns) = grey placeholder rows shaped like the real table
// emptyState                  = icon + headline + one line + one button (an invitation, not an apology)
// showLoadError               = 500 while loading → error page; otherwise a red banner with Retry

import { h } from './dom.js';
import { icon } from './icons.js';
import { appUrl } from '../core/config.js';

export function skeletonRows(rows, columns) {
  return Array.from({ length: rows }, () => h('tr', { 'aria-hidden': 'true' },
    Array.from({ length: columns }, (_, index) => h('td', {},
      h('span', { class: 'skeleton', style: `width: ${index === 0 ? 70 : 45}%` })))));
}

export function emptyState({ icon: iconName = 'info-circle', title, text = '', action = null }) {
  return h('div', { class: 'empty-state' },
    h('span', { class: 'empty-state-icon' }, icon(iconName)),
    h('h3', { class: 'empty-state-title' }, title),
    text ? h('p', { class: 'empty-state-text' }, text) : null,
    action);
}

/** The list could not load: a server failure opens the error page, anything else shows Retry. */
export function showLoadError(container, error, retry) {
  if (error && error.status >= 500) {
    location.href = appUrl('error.html?code=unexpected');
    return;
  }
  container.replaceChildren(h('div', { class: 'banner banner-danger', role: 'alert' },
    icon('alert-circle'),
    h('span', { class: 'banner-text' }, (error && error.message) || "Couldn't load this list."),
    retry ? h('button', { class: 'btn-link', type: 'button', onclick: retry }, 'Retry') : null));
}
