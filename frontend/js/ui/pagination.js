// pagination.js — "1–20 of 248" and the page buttons under a table (docs/en/SCREENS.md §8, table).
// Used by: every paged list (patients, staff, invoices, …).
//
//   renderPagination(footer, pagedResult, (page) => load(page));
//
// ─ Value reference ─
// pagedResult = the backend PagedResult: { items, pageNumber, pageSize, totalCount, totalPages }
// onPage(n)   = called with the page the user picked
// window      = at most 5 page numbers around the current one, so the bar stays short

import { h } from './dom.js';
import { icon } from './icons.js';
import { formatNumber } from '../core/format.js';

export function renderPagination(footer, pagedResult, onPage) {
  const { pageNumber, pageSize, totalCount, totalPages } = pagedResult;
  if (!totalCount) { footer.hidden = true; return; }
  footer.hidden = false;

  const first = (pageNumber - 1) * pageSize + 1;
  const last = Math.min(pageNumber * pageSize, totalCount);
  const start = Math.max(1, Math.min(pageNumber - 2, totalPages - 4));
  const end = Math.min(totalPages, start + 4);

  const pageButton = (page, content, label) => h('button', {
    class: 'btn btn-secondary btn-sm',
    type: 'button',
    'aria-label': label || `Page ${page}`,
    'aria-current': page === pageNumber && !label ? 'page' : null,
    disabled: page < 1 || page > totalPages ? true : null, // Previous on page 1, Next on the last page
    onclick: () => { if (page !== pageNumber) onPage(page); },
  }, content);

  const pages = [];
  for (let page = start; page <= end; page += 1) pages.push(pageButton(page, String(page)));

  const parts = [h('span', { class: 'tabular' }, `${formatNumber(first)}–${formatNumber(last)} of ${formatNumber(totalCount)}`)];
  if (totalPages > 1) { // replaceChildren would print a null as the text "null"
    parts.push(h('div', { class: 'pagination-pages' },
      pageButton(pageNumber - 1, icon('chevron-left', { size: 'sm' }), 'Previous page'),
      pages,
      pageButton(pageNumber + 1, icon('chevron-right', { size: 'sm' }), 'Next page')));
  }
  footer.replaceChildren(...parts);
}
