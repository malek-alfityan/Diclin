// dom.js — a tiny helper to build elements safely.
// Used by: every ui/ module, shells and pages.
//
// Why: text from the API (patient names, reasons, notes) must never be put into
// innerHTML — a name like "<img onerror=…>" would run as code. h() always sets
// text with textContent, so data stays data.
//
//   h('button', { class: 'btn btn-primary', type: 'button', onclick: save }, 'Save')
//   h('span', { class: 'badge badge-success' }, statusLabel)
//
// ─ Value reference ─
// attrs.class        = class names
// attrs.dataset      = { id: 5 } → data-id="5"
// attrs.on<event>    = event listener (onclick, oninput, …)
// attrs.<other>      = set as an attribute; false / null / undefined are skipped
// children           = strings (become text), nodes, arrays, or null (skipped)

export function h(tag, attrs = {}, ...children) {
  const element = document.createElement(tag);
  Object.entries(attrs || {}).forEach(([key, value]) => {
    if (value === false || value === null || value === undefined) return;
    if (key === 'class') {
      element.className = value;
    } else if (key === 'dataset') {
      Object.assign(element.dataset, value);
    } else if (key.startsWith('on') && typeof value === 'function') {
      element.addEventListener(key.slice(2), value);
    } else if (value === true) {
      element.setAttribute(key, '');
    } else {
      element.setAttribute(key, String(value));
    }
  });
  append(element, children);
  return element;
}

function append(parent, children) {
  children.flat(Infinity).forEach((child) => {
    if (child === null || child === undefined || child === false) return;
    parent.append(child instanceof Node ? child : document.createTextNode(String(child)));
  });
}

/** Removes every child, then adds the new ones. */
export function replaceChildren(parent, ...children) {
  parent.replaceChildren();
  append(parent, children);
}
