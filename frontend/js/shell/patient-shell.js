// patient-shell.js — the patient frame (phase 3.3 / 3.5): white top bar with the
// bell and account menu, links in the top bar on wider screens, and on phones the
// bottom tab bar with the "valley" and the floating circle (the user's design).
// Used by: patient/appointments.html, book.html, record.html, bills.html.
//
//   <body class="app-patient"> <main id="main" class="patient-page"> … </main>
//   const user = await requireRole(['Patient']);
//   renderPatientShell({ user, active: 'appointments' });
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

const TABS = [
  { key: 'appointments', label: 'Appointments', icon: 'calendar',      page: 'patient/appointments.html' },
  { key: 'book',         label: 'Book',         icon: 'calendar-plus', page: 'patient/book.html' },
  { key: 'record',       label: 'Record',       icon: 'dental',        page: 'patient/record.html' },
  { key: 'bills',        label: 'Bills',        icon: 'receipt',       page: 'patient/bills.html' },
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
  const centerOf = (index) => bar.clientWidth * (index + 0.5) / TABS.length;
  const draw = (cx) => path.setAttribute('d', valleyPath(bar.clientWidth, bar.clientHeight, cx));

  function moveTo(index, animate) {
    const target = centerOf(index);
    orb.style.transition = animate ? '' : 'none';
    orb.style.transform = `translateX(${index * 100}%)`;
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

/** Wraps the page's <main id="main"> in the patient frame. */
export function renderPatientShell({ user, active, unreadCount = 0, onBell, onMyDetails }) {
  document.body.classList.add('app-patient');
  const main = document.getElementById('main');
  const activeIndex = Math.max(0, TABS.findIndex((tab) => tab.key === active));

  const links = h('nav', { class: 'patient-links', 'aria-label': 'Main' },
    TABS.map((tab, index) => h('a', {
      class: 'patient-link',
      href: appUrl(tab.page),
      'aria-current': index === activeIndex ? 'page' : null,
    }, tab.label)));

  const bellButton = h('button', { class: 'btn btn-icon bell-button', type: 'button', 'aria-label': unreadCount ? `Notifications, ${unreadCount} unread` : 'Notifications' },
    icon('bell'), unreadCount ? h('span', { class: 'counter counter-urgent' }, unreadCount > 9 ? '9+' : String(unreadCount)) : null);
  if (onBell) bellButton.addEventListener('click', () => onBell(bellButton));

  const accountButton = h('button', { class: 'btn btn-icon account-avatar-button', type: 'button', 'aria-label': `Account: ${user.fullName}` },
    h('span', { class: 'avatar' }, initials(user.fullName)));
  attachMenu(accountButton, [
    { label: 'My details', icon: 'user-circle', onSelect: () => (onMyDetails ? onMyDetails() : openMyDetails()) },
    'separator',
    { label: 'Sign out', icon: 'logout', onSelect: signOut },
  ]);

  const topbar = h('header', { class: 'patient-topbar' },
    // The clinic logo always takes the patient home (My appointments).
    h('a', { class: 'patient-brand', href: appUrl(TABS[0].page), 'aria-label': 'Diclin, go to the home page' }, icon('dental'), 'Diclin'),
    links,
    h('div', { class: 'patient-tools' }, bellButton, accountButton));

  const { bar, moveTo, redraw } = buildTabbar(activeIndex);

  main.before(h('a', { class: 'skip-link', href: '#main' }, 'Skip to content'));
  main.before(topbar);
  main.after(bar);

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
  return { bellButton };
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
