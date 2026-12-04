// error.js — one page for two problems (docs/en/SCREENS.md §4 #24):
//   notfound   = the address points to no page (a mistyped or edited URL)
//   unexpected = the server failed (HTTP 500) or the page itself crashed while loading
// Not here:
//   - "not allowed"     → auth.js sends the user to their own home page
//   - a session that ended → the sign-in page, with a friendly note (login.html?reason=expired),
//     and back to the same page after signing in
//   - no connection     → a banner inside the page ("Can't reach the server")
// Used by: anyone (no sign-in needed).   API: none.
//
// ─ Value reference ─
// CASES  = what each code shows: icon, title, text
// code   = the ?code= value; unknown values fall back to "notfound"
// user   = the saved signed-in user, or null → decides where the main button goes

import { currentUser, homeUrlFor } from '../core/auth.js';
import { appUrl } from '../core/config.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';

const CASES = {
  notfound: {
    icon: 'alert-circle',
    title: 'Page not found',
    text: "This page doesn't exist or was moved. Check the address, or go back to your home page.",
  },
  unexpected: {
    icon: 'alert-triangle',
    title: 'Something went wrong',
    text: "That's on our side, not yours. Try again in a moment; if it keeps happening, tell the clinic's reception.",
  },
};

const code = new URLSearchParams(location.search).get('code');

// Old links to ?code=expired: the sign-in page handles that now.
if (code === 'expired') location.replace(appUrl('login.html?reason=expired'));

const errorCase = CASES[code] || CASES.notfound;
const user = currentUser();
document.title = `${errorCase.title} · Diclin`;

const primary = user
  ? h('a', { class: 'btn btn-primary', href: homeUrlFor(user) }, icon('arrow-back-up'), 'Go to my home page')
  : h('a', { class: 'btn btn-primary', href: appUrl('login.html') }, icon('lock'), 'Sign in');

replaceChildren(
  document.getElementById('error-box'),
  h('span', { class: 'empty-state-icon' }, icon(errorCase.icon)),
  h('h1', { class: 'empty-state-title' }, errorCase.title),
  h('p', { class: 'empty-state-text' }, errorCase.text),
  h('div', { class: 'btn-row', style: 'justify-content: center' },
    primary,
    code === 'unexpected' ? h('button', { class: 'btn btn-secondary', type: 'button', onclick: () => history.back() }, 'Try again') : null),
);
