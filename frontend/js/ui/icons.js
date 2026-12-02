// icons.js — draws one icon from the sprite icons/icons.svg.
// Used by: everything that shows an icon.
//
//   icon('calendar')                 → decorative 20px icon (hidden from screen readers)
//   icon('refresh', { size: 'sm' })  → 16px
//   icon('x', { label: 'Close' })    → icon that IS the meaning (read out as "Close")
//
// Names are the Tabler names without the "i-" prefix (see design/tokens.html → Icons).
//
// ─ Value reference ─
// SPRITE_URL = full URL of icons/icons.svg, worked out from this file's location so it
//              works from any page folder (patient/, design/)

const SVG_NS = 'http://www.w3.org/2000/svg';
const SPRITE_URL = new URL('../../icons/icons.svg', import.meta.url).href;

export function icon(name, { size = 'md', label = '' } = {}) {
  const svg = document.createElementNS(SVG_NS, 'svg');
  svg.setAttribute('class', size === 'md' ? 'icon' : `icon icon-${size}`);
  if (label) {
    svg.setAttribute('role', 'img');
    svg.setAttribute('aria-label', label);
  } else {
    svg.setAttribute('aria-hidden', 'true');
  }
  const use = document.createElementNS(SVG_NS, 'use');
  use.setAttribute('href', `${SPRITE_URL}#i-${name}`);
  svg.append(use);
  return svg;
}
