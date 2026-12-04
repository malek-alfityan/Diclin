// login.js — the sign-in page (docs/en/SCREENS.md §4 #1). Wave 0 of phase 4.
// Used by: everyone who is not signed in.   API: POST /auth/login.
//
// Design (the user's, approved in the prototype 2026-12-02): a small card with a large
// blue glow behind it; the logo badge sits on a round white halo rising out of the
// card's top edge; the tooth is drawn as a line from a dot (click the logo to replay);
// "Diclin" huge and faded at the top of the page (smaller on phones).
//
// Messages (English, no "expired" wording shown to the user):
//   ?reason=expired → "For your safety, sign in again to pick up where you left off."
//                     (no "expired" / "signed out" wording — the user's decision)
//   401             → "That phone number and password don't match."
//   429             → "Too many tries. Wait a minute, then try again." (backend limit: 5 per minute)
//   status 0        → "Can't reach the clinic's server. Check the connection and try again."
//
// ─ Value reference ─
// params.back   = the page the user was on before signing in (only paths inside this
//                 site are accepted, so a link can't send the user to another website)
// params.reason = "expired" when api.js signed the user out after the session ended
// form          = the sign-in form; its fields are named like the API (phoneNumber, password)

import { signIn, currentUser, homeUrlFor } from '../core/auth.js';
import { APP_ROOT } from '../core/config.js';
import { h, replaceChildren } from '../ui/dom.js';
import { icon } from '../ui/icons.js';
import { showFieldErrors, clearFieldErrors, withLoading } from '../ui/forms.js';
import { languageSwitch } from '../ui/language.js';

// English / العربية in the top corner (approved "Arabic option · Sign in" board).
document.getElementById('main').prepend(languageSwitch({ extraClass: 'lang-switch-corner' }));

const params = new URLSearchParams(location.search);
const form = document.getElementById('sign-in-form');
const phoneInput = document.getElementById('phone');
const passwordInput = document.getElementById('password');
const notice = document.getElementById('notice');

/** Only same-site paths are allowed as "back" targets (no open redirect). */
function safeBackUrl() {
  const back = params.get('back');
  if (!back || !back.startsWith('/') || back.startsWith('//')) return null;
  const url = new URL(back, location.origin);
  return url.origin === location.origin && url.href.startsWith(APP_ROOT.href) ? url.href : null;
}

function showNotice(tone, iconName, text) {
  notice.hidden = false;
  notice.className = `banner banner-${tone}`;
  notice.setAttribute('role', tone === 'danger' ? 'alert' : 'status');
  replaceChildren(notice, icon(iconName), h('span', { class: 'banner-text' }, text));
}

// Already signed in (and not sent here because the session ended)? Go straight home.
const savedUser = currentUser();
if (savedUser && params.get('reason') !== 'expired') {
  location.replace(safeBackUrl() || homeUrlFor(savedUser));
}

if (params.get('reason') === 'expired') {
  showNotice('info', 'lock', 'For your safety, sign in again to pick up where you left off.');
}

// The tooth draws itself from a dot (CSS does the motion; here we measure each line).
const logo = document.getElementById('auth-logo');
logo.querySelectorAll('.tooth-line').forEach((line) => {
  line.style.setProperty('--tooth-length', String(Math.ceil(line.getTotalLength())));
});
function drawTooth() {
  logo.classList.remove('is-drawing');
  void logo.offsetWidth; // restart the CSS animation
  logo.classList.add('is-drawing');
}
drawTooth();
logo.addEventListener('click', drawTooth); // the logo replays the drawing

// Show / hide password.
const toggle = document.getElementById('toggle-password');
toggle.addEventListener('click', () => {
  const show = passwordInput.type === 'password';
  passwordInput.type = show ? 'text' : 'password';
  toggle.textContent = show ? 'Hide' : 'Show';
  toggle.setAttribute('aria-pressed', String(show));
  passwordInput.focus();
});

form.addEventListener('input', () => {
  clearFieldErrors(form);
  if (notice.classList.contains('banner-danger')) notice.hidden = true;
});

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const phoneNumber = phoneInput.value.trim();
  const password = passwordInput.value;

  // Quick checks before calling the server.
  const missing = {};
  if (!phoneNumber) missing.phoneNumber = 'Enter your phone number.';
  if (!password) missing.password = 'Enter your password.';
  if (Object.keys(missing).length) {
    showFieldErrors(form, missing);
    return;
  }

  const button = document.getElementById('sign-in-button');
  try {
    const user = await withLoading(button, () => signIn(phoneNumber, password, document.getElementById('remember').checked));
    location.replace(safeBackUrl() || homeUrlFor(user));
  } catch (error) {
    if (error.status === 401) {
      showNotice('danger', 'alert-circle', "That phone number and password don't match. Check them and try again.");
      passwordInput.select();
    } else if (error.status === 429) {
      showNotice('danger', 'clock', 'Too many tries. Wait a minute, then try again.');
    } else if (error.status === 400 && Object.keys(error.fields).length) {
      showFieldErrors(form, error.fields);
    } else if (error.status === 0) {
      showNotice('danger', 'alert-triangle', "Can't reach the clinic's server. Check the connection and try again.");
    } else {
      showNotice('danger', 'alert-triangle', "Something went wrong on our side. Try again in a moment.");
    }
  }
});

// Mouse and keyboard: start in the phone field. Touch screens: don't pop the keyboard up uninvited.
if (!window.matchMedia('(pointer: coarse)').matches) phoneInput.focus();
