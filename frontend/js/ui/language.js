// language.js — the English / العربية switch (design: "Arabic option" boards in the
// Diclin prototype canvas, approved 2026-12-04).
// Used by: pages/login.js and pages/schedule.js (top corner), the account menus of both
// shells (ui/menu.js) and the patient phone side menu (shell/patient-shell.js).
//
//   languageSwitch()                   → the two buttons, for a page corner
//   languageSwitch({ withLabel: true }) → with the "اللغة · Language" line above (menus)
//
// Each button names its language in that language, so anyone can find theirs.
// Pressing the other language saves the choice on this device and reloads the page.
//
// ─ Value reference ─
// LANGUAGES = [code, name written in that language]

import { h } from './dom.js';
import { icon } from './icons.js';

const LANGUAGES = [['en', 'English'], ['ar', 'العربية']];

export function languageSwitch({ withLabel = false, extraClass = '' } = {}) {
  const current = window.DiclinI18n.lang;
  const group = h('div', { class: `lang-switch ${extraClass}`.trim(), role: 'group', 'aria-label': 'اللغة · Language', translate: 'no' },
    LANGUAGES.map(([code, name]) => h('button', {
      class: 'lang-option',
      type: 'button',
      lang: code,
      'aria-pressed': code === current ? 'true' : 'false',
      onclick: () => { if (code !== current) window.DiclinI18n.setLang(code); },
    }, name)));
  if (!withLabel) return group;
  return h('div', { class: 'lang-block', translate: 'no' },
    h('div', { class: 'lang-block-label' }, icon('world', { size: 'sm' }), 'اللغة · Language'),
    group);
}
