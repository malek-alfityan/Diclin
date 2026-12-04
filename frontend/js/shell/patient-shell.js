// patient-shell.js — the patient frame (phase 3.3 / 3.5, wave 5): the same gradient
// top bar as the staff pages with the bell and account menu, links in the top bar on
// wider screens, and on phones a menu button (side menu, like the staff phone menu)
// plus the bottom tab bar with the "valley" and the floating circle (the user's design).
// Design: "Wave 5 · …(patient, phone)" boards in the Diclin prototype canvas.
// Used by: patient/appointments.html, book.html, record.html, bills.html.
//
//   <body class="app-patient"> <main id="main" class="patient-page"> … </main>
//   const user = await requireRole(['Patient']);
//   renderPatientShell({ user, active: 'appointments' });
//
// The bell shows the unread count (GET /notifications/mine/unread-count) and opens the
// inbox panel (ui/patient.js openNotifications) unless the page passes its own onBell.
//
// Tab bar behaviour (approved 2026-12-02):
//   - the valley and circle slide to the current tab (280 ms); each tab is its own
//     page, so the slide starts from the tab you came from (remembered for the visit)
//   - hides after ~48px of scrolling down, comes back on any 8px scroll up, at the
//     bottom of the page, and never hides on a page shorter than the screen
//   - reduced motion: no slide, it just appears / disappears
//
// ─ Value reference ─
// TABS          = the four pages: key, label, icon, file
// activeIndex   = position of the current tab (0–3)
// LAST_TAB_KEY  = sessionStorage entry holding the previous tab, for the slide
// lastScrollY   = scroll position at the previous scroll event (hide / show decision)

import { appUrl } from '../core/config.js';
import { signOut } from '../core/auth.js';
import { initials } from '../core/format.js';
import { h } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { attachMenu } from '../ui/menu.js';
import { openMyDetails } from '../ui/account.js';
import { api } from '../core/api.js';
import { openNotifications } from '../ui/patient.js';
import { languageSwitch } from '../ui/language.js';

const TABS = [
  { key: 'appointments', label: 'Appointments', menuLabel: 'My appointments',  icon: 'calendar',      page: 'patient/appointments.html' },
  { key: 'book',         label: 'Book',         menuLabel: 'Book appointment', icon: 'calendar-plus', page: 'patient/book.html' },
  { key: 'record',       label: 'Record',       menuLabel: 'Medical record',   icon: 'dental',        page: 'patient/record.html' },
  { key: 'bills',        label: 'Bills',        menuLabel: 'Bills & payments', icon: 'receipt',       page: 'patient/bills.html' },
];
const LAST_TAB_KEY = 'diclin.lastPatientTab';
const SVG_NS = 'http://www.w3.org/2000/svg';
const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)');

/** The bar outline with a dip of ~30px around x = cx. */
function valleyPath(width, height, cx) {
  return `M0 0 H${cx - 44} C${cx - 30} 0 ${cx - 32} 30 ${cx} 30 C${cx + 32} 30 ${cx + 30} 0 ${cx + 44} 0 H${width} V${height} H0 Z`;
}

function buildTabbar(activeIndex) {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('class', 'tabbar-bg');
  svg.setAttribute('aria-hidden', 'true');
  const path = document.createElementNS(SVG_NS, 'path');
  svg.append(path);

  const orb = h('div', { class: 'tabbar-orb', 'aria-hidden': 'true' }, h('span', {}, icon(TABS[activeIndex].icon, { size: 'lg' })));

  const items = TABS.map((tab, index) => h('a', {
    class: 'tabbar-item',
    href: appUrl(tab.page),
    'aria-current': index === activeIndex ? 'page' : null,
    onclick: () => { try { sessionStorage.setItem(LAST_TAB_KEY, String(activeIndex)); } catch { /* ignore */ } },
  }, icon(tab.icon, { size: 'lg' }), h('span', {}, tab.label)));

  const bar = h('nav', { class: 'tabbar', 'aria-label': 'Main' }, svg, h('div', { class: 'tabbar-bg-fill' }), orb, items);

  let currentX = null;
  let frame = null;
  // Right-to-left (Arabic): the first tab sits on the right, so the valley and circle count from there.
  const rtl = document.documentElement.dir === 'rtl';
  const centerOf = (index) => {
    const x = bar.clientWidth * (index + 0.5) / TABS.length;
    return rtl ? bar.clientWidth - x : x;
  };
  const draw = (cx) => path.setAttribute('d', valleyPath(bar.clientWidth, bar.clientHeight, cx));

  function moveTo(index, animate) {
    const target = centerOf(index);
    orb.style.transition = animate ? '' : 'none';
    orb.style.transform = `translateX(${(rtl ? -index : index) * 100}%)`;
    if (!animate || currentX === null || reduceMotion.matches) {
      currentX = target;
      draw(target);
      return;
    }
    const from = currentX;
    const start = performance.now();
    cancelAnimationFrame(frame);
    const step = (now) => {
      const t = Math.min((now - start) / 280, 1);
      const eased = 1 - Math.pow(1 - t, 3);
      currentX = from + (target - from) * eased;
      draw(currentX);
      if (t < 1) frame = requestAnimationFrame(step);
    };
    frame = requestAnimationFrame(step);
  }

  return { bar, moveTo, redraw: () => { currentX = centerOf(activeIndex); draw(currentX); } };
}

function wireHideOnScroll(bar) {
  let lastScrollY = window.scrollY;
  window.addEventListener('scroll', () => {
    const y = window.scrollY;
    const pageIsLong = document.documentElement.scrollHeight > window.innerHeight + 100;
    const atBottom = window.innerHeight + y >= document.documentElement.scrollHeight - 4;
    const overlayOpen = document.querySelector('dialog[open]');
    if (!pageIsLong || atBottom || overlayOpen || lastScrollY - y >= 8) {
      bar.classList.remove('is-hidden');
    } else if (y - lastScrollY > 0 && y > 48) {
      bar.classList.add('is-hidden');
    }
    lastScrollY = y;
  }, { passive: true });
}

/** Phone side menu: the four pages, then My details and Sign out (same look as the staff phone menu). */
function buildSideMenu(user, activeIndex, showDetails) {
  const closeButton = h('button', { class: 'btn btn-icon patient-drawer-close', type: 'button', 'aria-label': 'Close menu' }, icon('x'));
  const drawer = h('aside', { class: 'patient-drawer', id: 'patient-menu', 'aria-label': 'Menu', hidden: true },
    h('div', { class: 'patient-drawer-head' },
      h('a', { class: 'sidebar-brand', href: appUrl(TABS[0].page), 'aria-label': 'Diclin, go to the home page' },
        h('span', { class: 'sidebar-brand-mark' }, icon('dental')),
        h('span', { class: 'sidebar-brand-text' },
          h('span', { class: 'sidebar-brand-name' }, 'Diclin'),
          h('span', { class: 'sidebar-brand-sub' }, 'Dental clinic'))),
      closeButton),
    h('nav', { 'aria-label': 'Pages' }, TABS.map((tab, index) => h('a', {
      class: 'nav-item', href: appUrl(tab.page), 'aria-current': index === activeIndex ? 'page' : null,
    }, icon(tab.icon), h('span', { class: 'nav-label' }, tab.menuLabel)))),
    h('div', { class: 'patient-drawer-foot' },
      h('div', { class: 'patient-drawer-user' }, h('span', { class: 'avatar' }, initials(user.fullName)),
        h('span', {}, h('span', { class: 'patient-drawer-name' }, user.fullName), h('span', { class: 'sidebar-brand-sub' }, 'Patient'))),
      h('button', { class: 'nav-item', type: 'button', onclick: () => { close(); showDetails(); } }, icon('user-circle'), h('span', { class: 'nav-label' }, 'My details')),
      languageSwitch({ withLabel: true, extraClass: 'lang-switch-dark' }),
      h('button', { class: 'nav-item', type: 'button', onclick: signOut }, icon('logout'), h('span', { class: 'nav-label' }, 'Sign out'))));

  let scrim = null;
  let opener = null;
  function close() {
    if (drawer.hidden) return;
    drawer.classList.remove('is-open');
    if (scrim) { scrim.remove(); scrim = null; }
    if (opener) opener.setAttribute('aria-expanded', 'false');
    setTimeout(() => { if (!drawer.classList.contains('is-open')) drawer.hidden = true; }, 250);
    if (opener) opener.focus();
  }
  function open(button) {
    opener = button;
    drawer.hidden = false;
    scrim = h('div', { class: 'sidebar-scrim', onclick: close });
    drawer.before(scrim);
    requestAnimationFrame(() => drawer.classList.add('is-open'));
    button.setAttribute('aria-expanded', 'true');
    (drawer.querySelector('[aria-current="page"]') || closeButton).focus();
  }
  closeButton.addEventListener('click', close);
  document.addEventListener('keydown', (event) => { if (event.key === 'Escape' && !drawer.hidden) close(); });
  return { drawer, open, close };
}

/** Wraps the page's <main id="main"> in the patient frame. */
export function renderPatientShell({ user, active, unreadCount = null, onBell, onMyDetails }) {
  document.body.classList.add('app-patient');
  const main = document.getElementById('main');
  const activeIndex = Math.max(0, TABS.findIndex((tab) => tab.key === active));

  const links = h('nav', { class: 'patient-links', 'aria-label': 'Main' },
    TABS.map((tab, index) => h('a', {
      class: 'patient-link',
      href: appUrl(tab.page),
      'aria-current': index === activeIndex ? 'page' : null,
    }, tab.label)));

  const bellButton = h('button', { class: 'btn btn-icon bell-button', type: 'button', 'aria-label': 'Notifications' }, icon('bell'));
  const setUnread = (count) => {
    bellButton.querySelector('.counter')?.remove();
    bellButton.setAttribute('aria-label', count ? `Notifications, ${count} unread` : 'Notifications');
    if (count) bellButton.append(h('span', { class: 'counter counter-urgent' }, count > 9 ? '9+' : String(count)));
  };
  if (unreadCount === null) {
    api.get('/notifications/mine/unread-count').then((result) => setUnread(result.unreadCount || 0)).catch(() => {});
  } else {
    setUnread(unreadCount);
  }
  bellButton.addEventListener('click', () => (onBell ? onBell(bellButton) : openNotifications({ onCountChange: setUnread })));
  const showDetails = () => (onMyDetails ? onMyDetails() : openMyDetails());

  const accountButton = h('button', { class: 'btn btn-icon account-avatar-button', type: 'button', 'aria-label': `Account: ${user.fullName}` },
    h('span', { class: 'avatar' }, initials(user.fullName)));
  attachMenu(accountButton, [
    { label: 'My details', icon: 'user-circle', onSelect: showDetails },
    'separator',
    { element: languageSwitch({ withLabel: true }) },
    'separator',
    { label: 'Sign out', icon: 'logout', onSelect: signOut },
  ]);

  const menu = buildSideMenu(user, activeIndex, showDetails);
  const menuButton = h('button', { class: 'btn btn-icon patient-menu-button', type: 'button', 'aria-label': 'Open menu', 'aria-controls': 'patient-menu', 'aria-expanded': 'false' }, icon('menu-2'));
  menuButton.addEventListener('click', () => menu.open(menuButton));

  const topbar = h('header', { class: 'patient-topbar' },
    menuButton,
    // The clinic logo always takes the patient home (My appointments).
    h('a', { class: 'patient-brand', href: appUrl(TABS[0].page), 'aria-label': 'Diclin, go to the home page' }, icon('dental'), 'Diclin'),
    links,
    h('div', { class: 'patient-tools' }, bellButton, accountButton));

  const { bar, moveTo, redraw } = buildTabbar(activeIndex);

  main.before(h('a', { class: 'skip-link', href: '#main' }, 'Skip to content'));
  main.before(topbar);
  main.after(bar);
  bar.after(menu.drawer);

  // Start where the visitor came from, then slide to this page's tab.
  let previous = activeIndex;
  try {
    const saved = sessionStorage.getItem(LAST_TAB_KEY);
    if (saved !== null) previous = Number(saved);
    sessionStorage.setItem(LAST_TAB_KEY, String(activeIndex));
  } catch { /* storage blocked: no slide */ }
  requestAnimationFrame(() => {
    if (!bar.clientWidth) return; // tab bar hidden on wider screens
    moveTo(previous, false);
    if (previous !== activeIndex) requestAnimationFrame(() => moveTo(activeIndex, true));
  });
  window.addEventListener('resize', () => { if (bar.clientWidth) redraw(); });

  wireHideOnScroll(bar);
  return { bellButton, setUnread };
}

/**
 * Family switcher chips [All] [Me] [Omar] (only when the patient has dependents).
 * people = [{ patientId, name, isSelf }]; onChange(patientIdOrNull).
 */
export function renderFamilySwitcher(container, people, onChange) {
  if (!people || people.length < 2) { container.hidden = true; return; }
  const chips = [{ patientId: null, name: 'All' }, ...people.map((person) => ({ patientId: person.patientId, name: person.isSelf ? 'Me' : person.name }))];
  container.hidden = false;
  container.classList.add('family-switcher');
  container.setAttribute('role', 'group');
  container.setAttribute('aria-label', 'Show for');
  container.replaceChildren(...chips.map((chip, index) => {
    const button = h('button', { class: 'chip chip-person', type: 'button', 'aria-pressed': index === 0 ? 'true' : 'false' }, chip.name);
    button.addEventListener('click', () => {
      container.querySelectorAll('.chip').forEach((other) => other.setAttribute('aria-pressed', 'false'));
      button.setAttribute('aria-pressed', 'true');
      onChange(chip.patientId);
    });
    return button;
  }));
}
