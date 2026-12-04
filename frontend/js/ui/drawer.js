// drawer.js — the side panel (docs/en/SCREENS.md §5): details and medium forms
// while the list stays visible behind. Built on <dialog> like the dialogs, so
// focus stays inside and Esc closes it.
// Used by: appointment details, booking, invoice details, inventory item, …
//
//   const drawer = openDrawer({
//     title: 'Appointment · Sara Mohammad',
//     body: [ …nodes… ],
//     actions: [ rejectButton, approveButton ],   // right-aligned, primary last
//     wide: false,                                // true = 640px (booking, today's services)
//     isDirty: () => formChanged,                 // ask before closing unsaved work
//   });
//   drawer.close();
//
// ─ Value reference ─
// isDirty()   = returns true while the form has unsaved changes → "Discard changes?" before closing
// onClose()   = runs after the drawer has closed (e.g. refresh the list)

import { h } from './dom.js';
import { icon } from './icons.js';
import { confirmDialog } from './dialog.js';

export function openDrawer({ title, body = [], actions = [], wide = false, isDirty = () => false, onClose }) {
  const titleId = `drawer-title-${Math.random().toString(36).slice(2, 8)}`;
  const closeButton = h('button', { class: 'btn btn-icon btn-sm', type: 'button', 'aria-label': 'Close panel' }, icon('x', { size: 'sm' }));
  const titleElement = h('h2', { class: 'drawer-title', id: titleId }, title);
  const bodyElement = h('div', { class: 'drawer-body' }, body);
  const footer = actions.length ? h('div', { class: 'drawer-footer' }, actions) : null;

  const drawer = h(
    'dialog',
    { class: `drawer${wide ? ' drawer-wide' : ''}`, 'aria-labelledby': titleId },
    h('div', { class: 'drawer-header' }, titleElement, closeButton),
    bodyElement,
    footer,
  );

  async function requestClose() {
    if (isDirty()) {
      const discard = await confirmDialog({
        title: 'Discard changes?',
        message: "Your changes in this panel haven't been saved.",
        confirmLabel: 'Discard',
        cancelLabel: 'Keep editing',
        tone: 'danger',
      });
      if (!discard) return;
    }
    drawer.close();
  }

  closeButton.addEventListener('click', requestClose);
  drawer.addEventListener('cancel', (event) => {
    event.preventDefault(); // Esc → same check as the close button
    requestClose();
  });
  drawer.addEventListener('click', (event) => {
    if (event.target === drawer) requestClose(); // click on the dimmed backdrop
  });
  drawer.addEventListener('close', () => {
    drawer.remove();
    onClose && onClose();
  });

  document.body.append(drawer);
  drawer.showModal();

  return {
    element: drawer,
    body: bodyElement,
    setTitle: (text) => { titleElement.textContent = text; },
    close: () => drawer.close(),
  };
}
