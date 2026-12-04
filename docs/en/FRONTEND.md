# Front-end guide — Diclin

> **English** · [العربية](../ar/FRONTEND.md)

How the front end was built and how to build any new page. It complements [SCREENS.md](SCREENS.md) (what we build) and [BACKEND_MAP.md](BACKEND_MAP.md) (the API).

- **Technology:** plain HTML / CSS / JavaScript, native browser ES modules. **No framework, no npm, no build step.**
- **Language:** everything the user sees is in English, left to right, with an Arabic option (§9.1). Code comments are in English.
- **Live visual reference:** `frontend/design/` — open it before you build anything (see §2).

---

## 1. Running it

The front end is static files; any simple server is enough. The documented way: **Live Server in VS Code**.

1. Open the project folder `diclin_proj` in VS Code (with the Live Server extension by Ritwick Dey installed).
2. Click **Go Live** in the status bar. The browser opens on its own at `http://localhost:5500/`, and `index.html` sends you to the sign-in page or to your home page.

The settings are in [.vscode/settings.json](../../.vscode/settings.json): root `frontend`, port 5500, host `localhost`. **Do not change them** — the API accepts only this address (`Cors:AllowedOrigins`). If port 5500 is busy (for example by the Python server below), Live Server does not start or the requests reach the other server: stop the other server first, and never run both ways together.

Alternative without VS Code (from the project folder, then open `http://localhost:5500/` **with the word `localhost`, not `127.0.0.1`**):

```powershell
python -m http.server 5500 --bind 127.0.0.1 -d frontend
```

Links keep the `.html` extension (`/login.html`) in both ways; neither server supports links without it.

**Connecting to the API:**
- The default address is `http://localhost:5009/api/v1` in [js/core/config.js](../../frontend/js/core/config.js). To change it for one page without editing code: `<meta name="diclin-api" content="https://…/api/v1">`.
- The API accepts browser requests only from the addresses listed in `Cors:AllowedOrigins`, and the default there is `http://localhost:5500`. That is why the front end runs on 5500. If you run it on another port, add its address there.

## 2. Reference pages (`frontend/design/`)

| Page | What it shows |
|---|---|
| `tokens.html` | Colors, type, spacing, icons, gradients — straight from `tokens.css` |
| `components.html` | Every component live: buttons, fields and their errors, tables, dialogs, side panel, messages |
| `staff-shell.html?role=Secretary\|Dentist\|HeadDentist\|Admin` | The staff layout for each role |
| `patient-shell.html?tab=…` | The patient layout (open it at mobile width: Valley and hiding the bar) |

Tools:
- `check_contrast.py` — checks the contrast of 33 text/background pairs in `tokens.css`: `python -I frontend/design/check_contrast.py frontend/css/tokens.css`. Run it after any color change.
- `build_sprite.py` — builds `icons/icons.svg` from Tabler icons (§8).

## 3. Folder structure

```
frontend/
├── index.html            ← sends a signed-in user to their home page, anyone else to sign-in
├── login.html … *.html   ← staff and visitor pages (names in SCREENS.md §4)
├── patient/*.html        ← the four patient pages
├── css/
│   ├── tokens.css        ← every value: colors, type, spacing, sizes, motion (6 layers)
│   ├── base.css          ← basics: font, headings, focus ring
│   ├── components.css    ← every shared component
│   └── layout.css        ← the three layouts: staff, patient, sign-in
├── js/
│   ├── core/             ← config · session · api · auth · format
│   ├── ui/               ← dom · icons · toast · dialog · drawer · forms · menu
│   ├── shell/            ← staff-shell · patient-shell
│   └── pages/            ← one file per page
├── icons/icons.svg       ← only the icons in use (+ LICENSE-tabler.txt)
├── fonts/                ← Inter 400/500/600 (+ Inter-LICENSE.txt)
└── design/               ← reference pages and tools (not used in production)
```

## 4. Layers — top to bottom only

```
pages/*.js  →  shell/ + ui/  →  core/  →  API
```

| Rule | Why |
|---|---|
| **A page never writes `fetch`.** Every request goes through `api.get/post/put/del` from `core/api.js`. | One place for the token, its refresh and error handling — like Controller → Service in the backend. |
| **`ui/` knows nothing about the API.** | Components only display; the page decides what to request. |
| **No hard-coded colors or numbers in pages.** Everything is `var(--…)` from `tokens.css`. | Changing one number changes the whole system; the contrast check stays valid. |
| **No page-specific CSS** unless necessary; if you need a new component, add it to `components.css`. | The system stays consistent. |

### CSS load order (the same on every page)

```html
<link rel="stylesheet" href="css/tokens.css">
<link rel="stylesheet" href="css/base.css">
<link rel="stylesheet" href="css/components.css">
<link rel="stylesheet" href="css/layout.css">   <!-- last: layouts adjust some components -->
```

## 5. Code rules

1. **A header comment in every JS file** (like the Controllers rule): what it does, who uses it, which endpoints, then a **Value reference** for every important variable:
   ```js
   // queue.js — Secretary home: today's queue for all dentists.
   // Used by: Secretary, Admin.   API: GET /queue/board, POST /queue/tickets/{id}/…
   // ─ Value reference ─
   // board       = last GET /queue/board response
   // dentistId   = dentist filter above the list; null = all dentists
   ```
2. **Clear names:** `recordPaymentButton`, not `btn2`. Files in lowercase with hyphens: `patient-form.js`.
3. **Never `innerHTML` with data.** Build elements with `h()` from `ui/dom.js` (it sets text with `textContent`), so a patient name like `<img onerror=…>` stays text.
4. **Every user-facing text in English**, in sentence case, a button starts with a verb (Save, Approve), no "successfully" and no "please".
5. **When changing a screen:** update `SCREENS.md` first, then build.

## 6. Page template

### Staff page

```html
<!doctype html>
<html lang="en" dir="ltr">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>Queue · Diclin</title>
  <link rel="stylesheet" href="css/tokens.css">
  <link rel="stylesheet" href="css/base.css">
  <link rel="stylesheet" href="css/components.css">
  <link rel="stylesheet" href="css/layout.css">
</head>
<body>
  <main id="main" class="page">
    <div class="page-header">
      <div class="page-header-text"><h1>Queue</h1></div>
      <div class="page-actions"><button class="btn btn-primary" type="button">Check in walk-in</button></div>
    </div>
    <!-- content -->
  </main>
  <script type="module" src="js/pages/queue.js"></script>
</body>
</html>
```

```js
// js/pages/queue.js
import { requireRole } from '../core/auth.js';
import { renderStaffShell } from '../shell/staff-shell.js';

const user = await requireRole(['Secretary', 'Admin']);   // not signed in → sign-in; wrong role → their home page
renderStaffShell({ user, active: 'queue' });
// … load data with api.get, render with h() …
```

### Patient page

The same with `<body>` and `<main id="main" class="patient-page">`, `requireRole(['Patient'])`, and `renderPatientShell({ user, active: 'appointments', unreadCount, onBell })`. For the family: `renderFamilySwitcher(container, people, onChange)`.

## 7. Components — quick reference

### CSS (`components.css`)

| Component | Classes |
|---|---|
| Buttons | `btn` + `btn-primary` · `btn-secondary` · `btn-ghost` · `btn-approve` · `btn-reject` · `btn-danger`; `btn-sm` · `btn-lg` · `btn-icon` · `btn-block` |
| Fields | `field` › `field-label` + `input` / `select` / `textarea` + `field-help`; `input-group` (search icon or Show button); `check`, `switch` |
| States | `badge` + `badge-success` · `-warning` · `-danger` · `-info` · `-neutral`; `counter` (`counter-urgent`); `avatar` |
| Cards | `card`, `stat-grid` › `stat-card` (`stat-card-hero` for one card only) |
| In-page navigation | `tabs` › `tab[aria-selected]`; `chip-filter[aria-pressed]` (filtering), `chip-person[aria-pressed]` (a person) |
| Table | `table-wrap` › `table`; `th[aria-sort]` › `table-sort`; `table-actions`; `pagination`; on mobile `list-cards` › `list-card` |
| Read only | `details` (dl: dt / dd) — **no disabled fields for data** |
| Messages | `banner` + `banner-info` · `-warning` · `-danger` (a lasting state); toasts from JS |
| Loading and empty | `skeleton` (`skeleton-row`, `skeleton-circle`), `empty-state` |
| Layout | `page-header`, `page-actions`, `section`, `form-grid`, `btn-row` |

### JS (`ui/`)

| Function | Use |
|---|---|
| `h(tag, attrs, ...children)` | Build an element safely |
| `icon(name, { size, label })` | An icon from `icons.svg` (`size: 'sm' | 'md' | 'lg'`) |
| `showToast(message, { type, actionLabel, onAction })` | A message after an event; an error stays until closed |
| `confirmDialog({ title, message, confirmLabel, cancelLabel, tone })` | Returns `true/false` |
| `reasonDialog({ …, reasonLabel })` | Returns the reason or `null`; does not accept an empty reason |
| `formDialog({ title, fields, onSubmit })` | Base of the amount, password and pick templates; API errors show under the fields |
| `openDrawer({ title, body, actions, wide, isDirty, onClose })` | Side panel; asks before closing an unsaved edit |
| `field({...})`, `passwordField({...})` | A full field (label + help + error slot) |
| `showFieldErrors(form, error.fields)`, `clearFieldErrors(form)` | Field errors; clear them on the first edit |
| `withLoading(button, action)` | The button is busy until the request ends (**required for the payment button**) |
| `attachMenu(button, items)` | A dropdown menu with keyboard support |
| `setNavCounter(key, count)` | A counter on an item in the staff menu |

### `core/`

| Function | Use |
|---|---|
| `api.get(path, query)` / `post` / `put` / `del` | Every request; fails with `ApiError` (`status`, `message`, `fields`, `code`) |
| `requireRole(roles)` | The first line of every protected page; `HEAD_DENTIST` for head-dentist pages |
| `signIn(phone, password, remember)` / `signOut()` | Sign-in page and the account menu |
| `formatMoney`, `formatDate`, `formatShortDate`, `formatTime`, `formatDateTime`, `formatRelative`, `todayIso`, `initials` | Every number and date in one format |

## 8. Icons

- Tabler Icons outline v3.55.0 (MIT) — 55 icons now in `icons/icons.svg`.
- **To add an icon:** download its SVG from `https://unpkg.com/@tabler/icons@3.55.0/icons/outline/<name>.svg` into a folder with the others, then:
  `python -I frontend/design/build_sprite.py <icons-folder> frontend/icons/icons.svg`
- **Postponed:** removing unused icons after the screens are built (user's decision).
- ⚠️ Do not write `--` inside a comment in `icons.svg` (not allowed in XML, and the browser ignores the whole file), and no `display:none` on its root.

## 9. Built-in behaviors (do not rebuild them in pages)

| Behavior | Where |
|---|---|
| Refresh the token once on 401 and retry the request; otherwise the sign-in page "Your session expired" | `core/api.js` |
| A "Can't reach the server" bar when the connection drops | `staff-shell.js` (`diclin:offline` event) |
| Tokens in `sessionStorage`, or `localStorage` with "Remember this device" | `core/session.js` |
| The logo goes to the role's home page | Both layouts |
| `/` jumps to the patient search (staff) | `staff-shell.js` |
| My account / My details open with the `diclin:open-account` event (the page listens and opens the panel) | Both layouts |
| Patient bar: Valley, hide on scroll down, show on the slightest scroll up | `patient-shell.js` |
| Motion stops for users who turned on "reduce motion" | `tokens.css` |
| 44px buttons on touch screens | `tokens.css` |

## 9.1 Arabic language (user's decision 2026-12-04)

- Pages are written in English only. `core/i18n.js` (the first script in every page's `<head>`) reads `diclin.lang` from `localStorage`, sets `<html lang dir>`, and in Arabic loads `core/i18n-ar.js` (the dictionary) then `core/i18n-dom.js` (the translator).
- The translator watches the page and replaces every English text it knows, along with `placeholder`, `aria-label`, `title` and `alt`. Backend messages are translated from the same dictionary.
- **For every new text in the UI:** add its key to `i18n-ar.js`. A composed text is written as a template: `"{0} patients": "{0} مرضى"`. Texts separated by " · " and lists separated by ", " are translated piece by piece.
- Data (names and so on) needs nothing: what the dictionary does not know stays as it is. To block translation entirely: `translate="no"`. A word with two meanings: `data-i18n="group"` looks up `"group:Admin"` first.
- CSS: use logical properties (`margin-inline-start`, `inset-inline-end`, `text-align: start`), not left/right. Whatever they cannot solve goes in the RTL block at the end of `layout.css` (including flipping arrow icons).
- The Arabic font is IBM Plex Sans Arabic (`fonts/`, OFL license) in weights 400, 500 and 600, for Arabic letters only through `unicode-range`, so it is not loaded on English pages.
- Digits are Western, dates use `ar-JO-u-nu-latn` (Jordanian month names), and the currency is "د.أ." (`core/format.js`).
- The language switch is `ui/language.js`: on the sign-in page, the public schedule page, the account menu, and the patient side menu.

## 10. Checklist before a page is done

- [ ] Matches its description in `SCREENS.md` (content, buttons per role, special states).
- [ ] `requireRole` with the right roles; buttons hidden per role as in SCREENS.md §8.
- [ ] The four states: loading (skeleton), empty (empty-state), error (toast or banner), success (toast).
- [ ] 400/422 errors under their fields; 409 with a specific message.
- [ ] One `btn-primary`; buttons that send a request use `withLoading`.
- [ ] Works at 390px (mobile) and 1280px wide, with no horizontal scrolling.
- [ ] Works with the keyboard only (Tab, Enter, Esc) and the focus ring is visible.
- [ ] No errors in the console.
- [ ] The file header and Value reference are written.
- [ ] Every new text has a key in `i18n-ar.js`, and the page works in Arabic (RTL) with no visible English text other than data.
