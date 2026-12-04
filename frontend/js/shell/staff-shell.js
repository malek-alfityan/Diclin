// staff-shell.js — the staff frame around every staff page (phase 3.3):
// navy sidebar (left; right in Arabic) with the role's menu, gradient top bar with the date,
// patient search and account menu (with the English / العربية switch), and the offline banner.
// Used by: every staff page (queue, my-day, appointments, …).
//
// A page writes only its own content:
//   <main id="main" class="page"> …page header and content… </main>
//   <script type="module">
//     const user = await requireRole(['Secretary', 'Admin']);
//     renderStaffShell({ user, active: 'queue' });
//   </script>
//
// ─ Value reference ─
// NAV_ITEMS          = every menu entry: key, label, icon, page file (docs/en/SCREENS.md §9)
// MENU_BY_ROLE       = which keys each role sees, in order; strings starting with "#" are group titles
// active             = key of the current page, marked with aria-current="page"
// setNavCounter(k,n) = shows n on the "k" item (amber = waits for you); 0 hides it

import { appUrl, ROLE_LABEL } from '../core/config.js';
import { signOut, homeUrlFor } from '../core/auth.js';
import { formatShortDate, todayIso, initials } from '../core/format.js';
import { h } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { attachMenu } from '../ui/menu.js';
import { openMyAccount } from '../ui/account.js';
import { languageSwitch } from '../ui/language.js';

const NAV_ITEMS = {
  dashboard:        { label: 'Dashboard',       icon: 'layout-dashboard', page: 'dashboard.html' },
  queue:            { label: 'Queue',           icon: 'list-numbers',     page: 'queue.html' },
  myDay:            { label: 'My day',          icon: 'sun',              page: 'my-day.html' },
  myIncome:         { label: 'My income',       icon: 'receipt',          page: 'my-income.html' },
  appointments:     { label: 'Appointments',    icon: 'calendar',         page: 'appointments.html' },
  patients:         { label: 'Patients',        icon: 'users',            page: 'patients.html' },
  invoices:         { label: 'Invoices',        icon: 'file-invoice',     page: 'invoices.html' },
  todaysCash:       { label: "Today's cash",    icon: 'cash',             page: 'cash.html' },
  cashBook:         { label: 'Cash book',       icon: 'cash',             page: 'cash.html' },
  inventory:        { label: 'Inventory',       icon: 'package',          page: 'inventory.html' },
  purchaseOrders:   { label: 'Purchase orders', icon: 'truck-delivery',   page: 'purchase-orders.html' },
  notifications:    { label: 'Notifications',   icon: 'bell',             page: 'notifications.html' },
  staff:            { label: 'Staff',           icon: 'id-badge-2',       page: 'staff.html' },
  settings:         { label: 'Settings',        icon: 'settings',         page: 'settings.html' },
};

const MENU_BY_ROLE = {
  Secretary: ['queue', 'appointments', 'patients', 'invoices', 'todaysCash', 'inventory', 'purchaseOrders', 'notifications'],
  Dentist: ['myDay', 'myIncome', 'appointments', 'patients', 'invoices', 'inventory', 'purchaseOrders'],
  HeadDentist: ['myDay', 'myIncome', 'dashboard', 'appointments', 'patients', 'invoices', 'inventory', 'purchaseOrders'],
  Admin: ['dashboard', '#Operations', 'queue', 'appointments', 'patients', '#Finance', 'invoices', 'cashBook',
          '#Stock', 'inventory', 'purchaseOrders', '#Admin', 'notifications', 'staff', 'settings'],
};

const navLinks = new Map();

function menuFor(user) {
  if (user.role === 'Dentist' && user.isHeadDentist) return MENU_BY_ROLE.HeadDentist;
  return MENU_BY_ROLE[user.role] || [];
}

function buildSidebar(user, active) {
  const nav = h('nav', { 'aria-label': 'Main' });
  menuFor(user).forEach((entry) => {
    if (entry.startsWith('#')) {
      nav.append(h('div', { class: 'nav-group-label', 'data-i18n': 'group' }, entry.slice(1)));
      return;
    }
    const item = NAV_ITEMS[entry];
    const link = h('a', {
      class: 'nav-item',
      href: appUrl(item.page),
      title: item.label,
      'aria-current': entry === active ? 'page' : null,
    }, icon(item.icon), h('span', { class: 'nav-label' }, item.label));
    navLinks.set(entry, link);
    nav.append(link);
  });

  return h(
    'aside',
    { class: 'sidebar', id: 'sidebar' },
    // The clinic logo always takes the user to their home page (Queue, My day or Dashboard).
    h('a', { class: 'sidebar-brand', href: homeUrlFor(user), 'aria-label': 'Diclin, go to the home page' },
      h('span', { class: 'sidebar-brand-mark' }, icon('dental')),
      h('span', { class: 'sidebar-brand-text' },
        h('span', { class: 'sidebar-brand-name' }, 'Diclin'),
        h('span', { class: 'sidebar-brand-sub' }, 'Dental clinic'))),
    nav,
  );
}

function buildTopbar(user) {
  const menuButton = h('button', { class: 'btn btn-icon topbar-menu', type: 'button', 'aria-label': 'Open menu', 'aria-controls': 'sidebar', 'aria-expanded': 'false' }, icon('menu-2'));

  const searchInput = h('input', {
    class: 'input',
    type: 'search',
    name: 'search',
    placeholder: 'Search patient by name or phone',
    'aria-label': 'Search patients',
    'aria-keyshortcuts': '/',
    autocomplete: 'off',
  });
  const search = h('form', { class: 'input-group topbar-search', role: 'search', action: appUrl('patients.html') },
    icon('search'), searchInput);

  const accountButton = h('button', { class: 'account-button', type: 'button' },
    h('span', { class: 'avatar' }, initials(user.fullName)),
    h('span', { class: 'account-text' },
      h('span', { class: 'account-name' }, user.fullName),
      h('span', { class: 'account-role' }, user.isHeadDentist ? 'Head dentist' : ROLE_LABEL[user.role])),
    icon('chevron-down', { size: 'sm' }));

  const accountItems = [
    { label: 'My account', icon: 'user-circle', onSelect: () => openMyAccount(user) },
  ];
  if (user.role === 'Dentist') accountItems.push({ label: 'Working hours', icon: 'clock', href: appUrl('working-hours.html') });
  accountItems.push('separator', { element: languageSwitch({ withLabel: true }) }, 'separator', { label: 'Sign out', icon: 'logout', onSelect: signOut });

  const account = h('div', { class: 'topbar-account' }, accountButton);
  attachMenu(accountButton, accountItems);

  // "/" jumps to the patient search from anywhere (not while typing in a field).
  document.addEventListener('keydown', (event) => {
    if (event.key !== '/' || event.ctrlKey || event.metaKey || event.altKey) return;
    const target = event.target;
    if (target.closest('input, textarea, select, [contenteditable="true"], dialog[open]')) return;
    event.preventDefault();
    searchInput.focus();
  });

  const topbar = h('header', { class: 'topbar' },
    menuButton,
    h('span', { class: 'topbar-date' }, formatShortDate(todayIso())),
    search,
    account);

  return { topbar, menuButton };
}

function wirePhoneMenu(sidebar, menuButton) {
  let scrim = null;
  const close = () => {
    sidebar.classList.remove('is-open');
    menuButton.setAttribute('aria-expanded', 'false');
    if (scrim) { scrim.remove(); scrim = null; }
  };
  menuButton.addEventListener('click', () => {
    if (sidebar.classList.contains('is-open')) { close(); return; }
    sidebar.classList.add('is-open');
    menuButton.setAttribute('aria-expanded', 'true');
    scrim = h('div', { class: 'sidebar-scrim', onclick: close });
    document.body.append(scrim);
    const current = sidebar.querySelector('[aria-current="page"]') || sidebar.querySelector('.nav-item');
    if (current) current.focus();
  });
  document.addEventListener('keydown', (event) => {
    if (event.key === 'Escape' && sidebar.classList.contains('is-open')) { close(); menuButton.focus(); }
  });
}

function wireOfflineBanner(main) {
  let banner = null;
  window.addEventListener('diclin:offline', () => {
    if (banner) return;
    banner = h('div', { class: 'banner banner-danger', role: 'alert' },
      icon('alert-circle'),
      h('span', { class: 'banner-text' }, "Can't reach the server. Your last change may not be saved."),
      h('button', { class: 'btn-link', type: 'button', onclick: () => location.reload() }, 'Retry'));
    main.prepend(banner);
  });
  window.addEventListener('diclin:online', () => {
    if (banner) { banner.remove(); banner = null; }
  });
}

/** Wraps the page's <main id="main"> in the staff frame. */
export function renderStaffShell({ user, active }) {
  document.body.classList.add('app-staff');
  const main = document.getElementById('main');
  const sidebar = buildSidebar(user, active);
  const { topbar, menuButton } = buildTopbar(user);
  const staffMain = h('div', { class: 'staff-main' }, topbar);
  const shell = h('div', { class: 'staff-shell' }, sidebar, staffMain);

  main.before(h('a', { class: 'skip-link', href: '#main' }, 'Skip to content'));
  main.before(shell);
  staffMain.append(main);

  wirePhoneMenu(sidebar, menuButton);
  wireOfflineBanner(main);
}

/** Counter on a menu item (e.g. pending booking requests). 0 or less hides it. */
export function setNavCounter(key, count) {
  const link = navLinks.get(key);
  if (!link) return;
  let counter = link.querySelector('.counter');
  if (!count || count <= 0) { if (counter) counter.remove(); return; }
  if (!counter) {
    counter = h('span', { class: 'counter' });
    link.append(counter);
  }
  counter.textContent = count > 99 ? '99+' : String(count);
  counter.setAttribute('aria-label', `${count} waiting`);
}
