// i18n-dom.js — the Arabic translator. Loaded by i18n.js only when the page is in Arabic,
// right after the dictionary (i18n-ar.js, window.DICLIN_AR).
//
// How it works: the pages keep writing English. This script watches the page
// (MutationObserver) and swaps every English text it knows for the Arabic one:
// text on the page and the placeholder, aria-label, title and alt attributes.
// Typed values (inputs, textareas) are never touched, and nothing inside
// translate="no" is changed (names and other data can opt out that way).
//
// Dictionary keys (i18n-ar.js):
//   "Save"                        exact text (spaces around it don't matter)
//   "Moved to {0}, {1}"           a pattern: {0}, {1} catch any text and are put in
//                                 the Arabic where its {0}, {1} are. A caught part is
//                                 translated too when the dictionary knows it
//                                 (a status, a weekday…).
// Texts joined with " · " are translated part by part when no key matches the whole,
// and lists joined with ", " too when every item is known.
// Messages from the server (errors, notifications) are in the same dictionary, so
// they show in Arabic too; one the dictionary doesn't know stays in English.
//
// The same English word can need two Arabic ones ("Admin" the role, "Admin" the menu
// group). An element with data-i18n="group" looks up "group:Admin" first.
//
// Number runs such as "0 / 4", "1–8", "09:00–17:00" or "INV-20261204-0001" would read backwards inside
// Arabic text, so they are wrapped in left-to-right isolate marks (U+2066…U+2069).
//
// ─ Value reference ─
// ATTRIBUTES  = attributes holding text people read or hear
// SKIP_TAGS   = elements whose text is never translated
// exact       = Map of normalised English → Arabic
// patterns    = [{ re, to, order, hint }] sorted most specific first

(function () {
  var dictionary = window.DICLIN_AR || {};
  var ATTRIBUTES = ['placeholder', 'aria-label', 'title', 'alt'];
  var SKIP_TAGS = { SCRIPT: 1, STYLE: 1, TEXTAREA: 1, CODE: 1, PRE: 1 };

  var exact = new Map();
  var patterns = [];

  function normalise(text) {
    return text.replace(/\s+/g, ' ').trim();
  }

  function escapeRegExp(text) {
    return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  }

  Object.keys(dictionary).forEach(function (key) {
    var english = normalise(key);
    if (!/\{\d+\}/.test(english)) {
      exact.set(english, dictionary[key]);
      return;
    }
    var order = [];
    var literals = english.split(/\{(\d+)\}/);
    var source = '^';
    literals.forEach(function (piece, index) {
      if (index % 2 === 1) { order.push(Number(piece)); source += '(.*?)'; } else { source += escapeRegExp(piece); }
    });
    source += '$';
    var hint = literals.filter(function (piece, index) { return index % 2 === 0; })
      .sort(function (a, b) { return b.length - a.length; })[0];
    if (hint.trim().length < 2) return; // "{0}{1}" would match every text
    patterns.push({ re: new RegExp(source), to: dictionary[key], order: order, hint: hint, weight: english.replace(/\{\d+\}/g, '').length });
  });
  patterns.sort(function (a, b) { return b.weight - a.weight; });

  /** English text → Arabic, or null when the dictionary has nothing for it. */
  function translate(text, depth) {
    depth = depth || 0;
    var key = normalise(text);
    if (!key || !/[A-Za-z]/.test(key)) return null;
    if (exact.has(key)) return exact.get(key);
    // Before the patterns, which would otherwise catch the whole list in one {0}.
    if (key.indexOf(', ') !== -1) {
      // A list such as "Sat, Sun, Mon": only when every item is known, so a name
      // with a comma in it is never half translated.
      var items = key.split(', ').map(function (item) { return translate(item, depth + 1); });
      if (items.every(function (item) { return item !== null; })) return items.join('، ');
    }
    for (var i = 0; i < patterns.length; i += 1) {
      var pattern = patterns[i];
      if (pattern.hint && key.indexOf(pattern.hint) === -1) continue;
      var match = pattern.re.exec(key);
      if (!match) continue;
      var caught = {};
      pattern.order.forEach(function (placeholder, index) { caught[placeholder] = match[index + 1]; });
      return pattern.to.replace(/\{(\d+)\}/g, function (all, number) {
        var value = caught[number] === undefined ? '' : caught[number];
        var inner = depth < 2 ? translate(value, depth + 1) : null;
        return inner === null ? value : inner;
      });
    }
    if (key.indexOf(' · ') !== -1) {
      var parts = key.split(' · ');
      var done = parts.map(function (part) { return translate(part, depth + 1); });
      if (done.some(function (part) { return part !== null; })) {
        return parts.map(function (part, index) { return done[index] === null ? part : done[index]; }).join(' · ');
      }
    }
    return null;
  }

  function optedOut(element) {
    return !element || (element.closest && element.closest('[translate="no"]'));
  }

  function skipped(element) {
    return !element || SKIP_TAGS[element.tagName] || optedOut(element);
  }

  var NUMBER_RUN = /(?:[A-Za-z]+-)?\d[\d:.,]*(?:\s*[\u2013\-\/]\s*\d[\d:.,]*)+/g;
  function isolateNumbers(text) {
    if (text.indexOf('\u2066') !== -1 || !/\d\s*[\u2013\-\/]\s*\d/.test(text)) return text;
    return text.replace(NUMBER_RUN, '\u2066$&\u2069');
  }

  // What this script last wrote into a node or attribute. When the observer sees that
  // same value come back it is our own change, so it is left alone. Without this an
  // Arabic text that still holds English (a name) could be translated again and again.
  var written = new WeakMap();
  var writtenAttributes = new WeakMap();

  function translateText(node) {
    var parent = node.parentElement;
    if (skipped(parent)) return;
    var value = node.data;
    if (written.get(node) === value) return;
    var context = parent.getAttribute('data-i18n');
    var arabic = context && exact.has(context + ':' + normalise(value)) ? exact.get(context + ':' + normalise(value)) : translate(value);
    if (arabic === null) {
      var isolated = isolateNumbers(value);
      if (isolated !== value) { written.set(node, isolated); node.data = isolated; }
      return;
    }
    arabic = isolateNumbers(arabic);
    var lead = value.match(/^\s*/)[0];
    var trail = value.match(/\s*$/)[0];
    var next = (lead ? ' ' : '') + arabic + (trail ? ' ' : '');
    if (next !== value) { written.set(node, next); node.data = next; }
  }

  function translateAttribute(element, name) {
    // A textarea's placeholder is still translated; only its typed text is not.
    if (optedOut(element) || element.tagName === 'SCRIPT' || element.tagName === 'STYLE') return;
    var value = element.getAttribute(name);
    if (!value) return;
    var mine = writtenAttributes.get(element);
    if (mine && mine[name] === value) return;
    var arabic = translate(value);
    if (arabic !== null && arabic !== value) {
      if (!mine) { mine = {}; writtenAttributes.set(element, mine); }
      mine[name] = arabic;
      element.setAttribute(name, arabic);
    }
  }

  function translateElement(element) {
    for (var i = 0; i < ATTRIBUTES.length; i += 1) {
      if (element.hasAttribute(ATTRIBUTES[i])) translateAttribute(element, ATTRIBUTES[i]);
    }
    if (element.tagName === 'INPUT' && (element.type === 'button' || element.type === 'submit') && element.value) {
      var arabic = translate(element.value);
      if (arabic !== null) element.value = arabic;
    }
  }

  function translateTree(node) {
    if (node.nodeType === 3) { translateText(node); return; }
    if (node.nodeType !== 1) return;
    translateElement(node);
    if (SKIP_TAGS[node.tagName]) return;
    var walker = (node.ownerDocument || document).createTreeWalker(node, 5 /* elements and text */);
    var current = walker.nextNode();
    while (current) {
      if (current.nodeType === 3) translateText(current);
      else translateElement(current);
      current = walker.nextNode();
    }
  }

  var observer = new MutationObserver(function (mutations) {
    mutations.forEach(function (mutation) {
      if (mutation.type === 'childList') {
        mutation.addedNodes.forEach(translateTree);
      } else if (mutation.type === 'characterData') {
        translateText(mutation.target);
      } else if (mutation.type === 'attributes') {
        translateAttribute(mutation.target, mutation.attributeName);
      }
    });
  });

  translateTree(document.documentElement);
  observer.observe(document.documentElement, {
    subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ATTRIBUTES,
  });

  window.DiclinI18n.t = function (text) {
    var arabic = translate(String(text));
    return arabic === null ? text : arabic;
  };
  window.DiclinI18n.translateTree = translateTree;
})();
