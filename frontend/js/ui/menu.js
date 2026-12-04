// menu.js — a small popover menu opened by a button (account menu, row "More").
// Used by: shells (account menu) and pages (row actions).
//
//   attachMenu(accountButton, [
//     { label: 'My account', icon: 'user-circle', onSelect: openMyAccount },
//     'separator',
//     { label: 'Sign out', icon: 'logout', onSelect: signOut },
//   ]);
//
// Keyboard: Enter/Space opens, ↑/↓ move, Esc closes and returns focus to the button.
//
// ─ Value reference ─
// items        = objects { label, icon?, href?, onSelect? }, the string 'separator',
//                or { element } — a ready-made block shown as is (the language switch);
//                its buttons join the ↑/↓ order
// FOCUSABLE    = what ↑/↓ move between
// openMenu     = the menu element while open, else null

import { h } from './dom.js';
import { icon } from './icons.js';

const FOCUSABLE = '.menu-item, .lang-option';

export function attachMenu(button, items) {
  let openMenu = null;
  button.setAttribute('aria-haspopup', 'menu');
  button.setAttribute('aria-expanded', 'false');

  function close(returnFocus = true) {
    if (!openMenu) return;
    openMenu.remove();
    openMenu = null;
    button.setAttribute('aria-expanded', 'false');
    document.removeEventListener('pointerdown', onOutside, true);
    if (returnFocus) button.focus();
  }

  function onOutside(event) {
    if (openMenu && !openMenu.contains(event.target) && !button.contains(event.target)) close(false);
  }

  function open() {
    openMenu = h('div', { class: 'menu', role: 'menu' }, items.map((item) => {
      if (item === 'separator') return h('div', { class: 'menu-separator', role: 'separator' });
      if (item.element) return item.element;
      const tag = item.href ? 'a' : 'button';
      return h(tag, {
        class: 'menu-item',
        role: 'menuitem',
        href: item.href,
        type: item.href ? null : 'button',
        tabindex: '-1',
        onclick: () => {
          close(false);
          item.onSelect && item.onSelect();
        },
      }, item.icon ? icon(item.icon) : null, item.label);
    }));

    openMenu.addEventListener('keydown', (event) => {
      const entries = [...openMenu.querySelectorAll(FOCUSABLE)];
      const index = entries.indexOf(document.activeElement);
      if (event.key === 'ArrowDown') { event.preventDefault(); entries[(index + 1) % entries.length].focus(); }
      if (event.key === 'ArrowUp') { event.preventDefault(); entries[(index - 1 + entries.length) % entries.length].focus(); }
      if (event.key === 'Escape') { event.preventDefault(); close(); }
      if (event.key === 'Tab') close(false);
    });

    button.parentElement.append(openMenu);
    button.setAttribute('aria-expanded', 'true');
    document.addEventListener('pointerdown', onOutside, true);
    const first = openMenu.querySelector('.menu-item');
    if (first) first.focus();
  }

  button.addEventListener('click', () => (openMenu ? close() : open()));
  return { close };
}
