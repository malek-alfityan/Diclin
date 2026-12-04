// i18n.js — picks the page language (English or Arabic) before anything is drawn.
// A plain script (not a module) in the <head> of every page, so the direction is
// right from the first paint:
//   <script src="js/core/i18n.js"></script>          (pages in patient/: "../js/core/i18n.js")
//
// English is the language the code is written in. When the visitor picked Arabic,
// this script also loads the dictionary (i18n-ar.js) and the translator
// (i18n-dom.js), which replaces the English text on the page as it appears.
// Decided 2026-12-04: Arabic is an option for every page, chosen per device.
// Used by: every page; core/format.js and ui/language.js read window.DiclinI18n.
//
// ─ Value reference ─
// LANG_KEY            = localStorage entry holding "ar" or "en" (missing = English)
// DiclinI18n.lang     = "en" or "ar"
// DiclinI18n.isArabic = true when the page is in Arabic (right to left)
// DiclinI18n.setLang  = saves the choice and reloads the page in that language
// DiclinI18n.t        = translates one English text (returns it unchanged in English);
//                       replaced by the real one when i18n-dom.js loads
// DiclinI18n.translateTree = translates a whole element (e.g. the printed invoice window)

(function () {
  var LANG_KEY = 'diclin.lang';
  var lang = 'en';
  try {
    if (localStorage.getItem(LANG_KEY) === 'ar') lang = 'ar';
  } catch (error) {
    // Storage blocked: stay in English.
  }

  var root = document.documentElement;
  root.lang = lang;
  root.dir = lang === 'ar' ? 'rtl' : 'ltr';

  window.DiclinI18n = {
    lang: lang,
    isArabic: lang === 'ar',
    setLang: function (next) {
      try { localStorage.setItem(LANG_KEY, next === 'ar' ? 'ar' : 'en'); } catch (error) { /* ignore */ }
      location.reload();
    },
    t: function (text) { return text; },
    translateTree: function () {},
  };

  if (lang !== 'ar') return;

  // Same folder as this file, whatever page folder loaded it.
  var here = document.currentScript.src.replace(/[^/]*$/, '');
  document.write('<script src="' + here + 'i18n-ar.js"><\/script><script src="' + here + 'i18n-dom.js"><\/script>');
})();
