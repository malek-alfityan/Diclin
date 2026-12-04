# Screen map — Diclin

> **English** · [العربية](../ar/SCREENS.md)

The single reference for building the front end: how many screens, for whom, what is on each, in what order we build
them, and how each behaves in every state.
Written from the phase 2 decisions (2.1–2.5) and from the backend in [BACKEND_MAP.md](BACKEND_MAP.md) §7.

- **Status:** approved — 2026-12-02. Any part can change later; change it here first, then build.
- **Colors, type and spacing:** [frontend/css/tokens.css](../../frontend/css/tokens.css), with its live reference [frontend/design/tokens.html](../../frontend/design/tokens.html).
- **How to build a page:** [FRONTEND.md](FRONTEND.md) — structure, layers, templates, components, checklist. The components are live in [frontend/design/components.html](../../frontend/design/components.html).
- **Next phase:** phase 4 — build the screens in the order of §12.

---

## 1. Core decisions

| Decision | Details |
|---|---|
| **Language** | Every screen, text and notification is **in English**, left to right (`lang="en"`, `dir="ltr"`). Backend notification texts are English already. (An Arabic option was added later — see the change log and [FRONTEND.md](FRONTEND.md) §9.1.) |
| **Dark mode** | Postponed. Every color is a CSS variable, so it can be added later by redefining the role layer only. |
| **Technology** | Plain HTML / CSS / JavaScript, one file per page, talking to the API (`/api/v1`) with a JWT. |
| **Only 3 shapes** | **Page**: a place in the menu with its own link where time is spent. **Side panel**: details or a medium form while the list stays visible behind it. **Dialog**: a short action (a confirmation or 1–4 fields). |
| **Hide or disable** | **Hide** what the role can never do. **Disable with the reason** what is only blocked right now ("Opens at 9:30"). The backend is the real guard; the UI is for comfort only. |
| **Role** | From `GET /auth/me` (role + `IsHeadDentist`). A page that is not for the role → redirect to the role's home page (no error message). |
| **Colors in states** | The color says what to do: amber = waiting for an action, blue = happening now, green = done, red = a problem, gray = closed. A badge is always a dot + text. |

## 2. Roles and the first page after sign-in

| Role | First page |
|---|---|
| Visitor (not signed in) | `login.html` |
| Patient | `patient/appointments.html` |
| Secretary | `queue.html` |
| Dentist | `my-day.html` |
| Head dentist | `my-day.html` (+ "All dentists") — not a fifth role, but a dentist with extra sections |
| Admin | `dashboard.html` |

## 3. Final count

| Type | Count |
|---|---|
| **Pages** | **24** — visitor 2, patient 4, staff 17, error 1 |
| **Side panels** | **12** |
| **Dialog templates** | **6** (covering ~30 dialogs) |
| **Special components** | Notification bell, family switcher, quick patient search, appointment grid by dentist, visit-day card, dental chart |

---

## 4. Pages (24)

### Visitor (2)

| # | File | Page | Content | API |
|---|---|---|---|---|
| 1 | `login.html` | Sign in | **User's design (approved in the prototype):** a small card (360) in the center with a large soft blue glow behind it; the logo is a navy circle with a white tooth on **a white circular halo that flows out of the card's top edge**; the tooth is drawn as a line starting from a dot on load, and clicking the logo redraws it; a huge faded "Diclin" **at the top center of the page** (desktop 260px, mobile 112px so it shows whole, with the card below it). Title "Sign in". Phone + password (Show) + Remember this device. No "Forgot password": "Ask the clinic's reception to set a new one". After sign-in: the previous page (links inside the site only) or the role's home page. | `POST /auth/login` |
| 2 | `schedule.html` | Public schedule | Pick a dentist, then their week: free and booked (no names). | `GET /dentists`, `GET /schedule` |

### Patient (4) — designed mobile first

| # | File | Page | Content | API |
|---|---|---|---|---|
| 3 | `patient/appointments.html` | **My appointments** (home) | Right under the bar: **the next appointment card**, which on the day becomes **the queue card** with "I've arrived" (§11). Then upcoming and past (cards, not a table), and a Book button. A small notice only if money is owed. | `GET /appointments/mine`, `GET /queue/me`, `POST /queue/arrival`, `POST /appointments/{id}/status` (cancel with a reason) |
| 4 | `patient/book.html` | **Book appointment** | **One screen**, pre-filled: for whom (skipped if no dependents) → dentist (last dentist visited pre-selected) → day → free times. Reason optional. | `GET /patients/me/family`, `GET /dentists`, `GET /dentists/{id}/available-slots`, `POST /appointments/requests` |
| 5 | `patient/record.html` | **Medical record** | Visits and treatment plans (visit details in a side panel). Later: a read-only dental chart. | `GET /treatments/mine`, `GET /treatment-plans/mine` |
| 6 | `patient/bills.html` | **Bills & payments** | **Balance at the top**, then invoices and payments. | `GET /invoices/balance`, `GET /invoices/mine`, `GET /payments/mine` |

### Staff (17)

| # | File | Page | For | Content | Main API |
|---|---|---|---|---|---|
| 7 | `queue.html` | **Queue** | Secretary (home), Admin | One list of all patients with the dentist's name: in rooms, waiting, waiting for confirmation, not here yet, finished today with their invoices, and the rooms. Refresh button + "Updated 2 min ago". | `GET /queue/board` + actions `/queue/tickets/*`, `/queue/check-in`, `/queue/delay-notice`, `POST /rooms/{id}/status` |
| 8 | `my-day.html` | **My day** | Dentist (home), head dentist | The patient in my room (Start / Record visit / Done / Estimate), who is waiting for me (Call), today's appointments, open plans, invoices to review, Delay notice. Head dentist: an "All dentists" switch. | `GET /dashboards/dentist`, `GET /queue/board?dentistId=` |
| 9 | `dashboard.html` | **Dashboard** | Admin (home) and head dentist, **both with money** (clinic owner's decision, 4 December 2026) | Right now (waiting, rooms), things waiting for a decision (purchase orders to approve, invoices to review, low stock — each card is a link), money, income per dentist, period switch. | `GET /dashboards/clinic`, `GET /dashboards/dentist?dentistId=` |
| 10 | `appointments.html` | **Appointments** | Secretary, dentist (own only), head dentist, Admin | **Dentist picker above the grid**; week/day: "+ Free" → booking panel pre-filled (two clicks), booked = name + badge → appointment details, days off "Off". A pending requests tab. A regular dentist has no picker. | `GET /schedule` (≤31 days) + `GET /appointments`, `POST /appointments`, `PUT /appointments/{id}`, `POST /appointments/{id}/status` |
| 11 | `patients.html` | **Patients** | All staff | Search (name/phone), sort, archive tab. No results → "Register new patient" with the typed number. | `GET /patients`, `GET /patients/archive` |
| 12 | `patient.html?id=` | **Patient record** | All staff | Tabs: Details, **Dental chart**, Appointments, Visits, Plans, Invoices & balance, Family, Notifications (secretary/admin). Medical history at the top for the dentist. Archived → an "Archived · Restore" bar and all editing hidden. | `GET /patients/{id}` + each tab's list by `patientId` |
| 13 | `patient-form.html?id=` | **New / Edit patient** | Secretary, Admin | **Contact & login at the top** (phone, notification number, Set password button), then Personal, then Medical history, then read-only facts as text (patient number, registration date). A minor: guardian required, phone optional. | `POST /patients`, `PUT /patients/{id}` |
| 14 | `visit.html?appointmentId=` | **Record visit** | Dentist, head dentist | Diagnosis, notes, plan, services with the tooth (a number field now, the chart later). If the secretary entered the services: instead of the table "Reception already entered N services · Review invoice". After saving: **Book follow-up**. | `POST /treatments`, `PUT /treatments/{id}`, `GET /services` |
| 15 | `working-hours.html` | **Working hours** | Dentist (from the avatar menu) | The week + appointment length (10–240 minutes). | `GET/PUT /dentists/me/working-hours` |
| 16 | `invoices.html` | **Invoices** | All staff | Tabs: All, With balance, **To review** (default for the dentist). | `GET /invoices`, `GET /invoices/to-review` + invoice actions |
| 17 | `cash.html` | **Today's cash** (secretary) / **Cash book** (admin) | Secretary, Admin | Secretary: today's totals by method + refunded + net, then **today's movements** (refunds negative and red). Admin: any period. | `GET /dashboards/clinic`, `GET /payments` |
| 18 | `inventory.html` | **Inventory** | All staff (the dentist fully too) | Items, Low stock filter, movement history tab. | `GET /inventory`, `GET /inventory/movements`, `POST/PUT /inventory`, `POST /inventory/{id}/adjustments` |
| 19 | `purchase-orders.html` | **Purchase orders** | All staff | The list by status. | `GET /purchase-orders`, `POST /purchase-orders` |
| 20 | `purchase-order.html?id=` | **Purchase order** | All staff | Lines and note, actions by status and role, **full/partial receiving** (a table with the delivered quantity per line). | `GET/PUT /purchase-orders/{id}`, `/status`, `/receive` |
| 21 | `notifications.html` | **Notifications** | Secretary, Admin | The log and its filters, manual message, stop a scheduled one, **Check-up recall** (preview then send). | `/notifications`, `/notifications/checkup-recall` |
| 22 | `staff.html` | **Staff** | Admin | The list (role, active). The role is chosen only at creation. Deactivate: not shown on your own account, and disabled with the reason for a dentist with upcoming appointments. Head dentist for dentists. | `/users`, `PUT /dentists/{id}/head-dentist` |
| 23 | `settings.html` | **Settings** | Admin | Two tabs: **Services & prices** (no delete — deactivate), **Rooms** (no archiving while in use). | `/services`, `/rooms` |

### System (1)

| # | File | Content |
|---|---|---|
| 24 | `error.html` | Two cases: **not found** (`?code=notfound`, a wrong or edited link) and **unexpected error** (`?code=unexpected`, the server returned 500 or the page broke while loading). An expired session is not here: the sign-in page with a friendly message. Forbidden → redirect to the home page. |

---

## 5. Side panels (12)

| # | Panel | Opened from |
|---|---|---|
| 1 | Appointment details and actions | Appointments, Queue, patient record |
| 2 | Book / move an appointment (with time picking) | Appointments, patient record, Record visit (Book follow-up) |
| 3 | Check-in walk-in / emergency (patient, dentist, place in the queue) | Queue |
| 4 | Today's services from reception → `PendingReview` invoice | Queue (after Done) |
| 5 | Invoice details (lines + payments) | Invoices, Queue, patient record, Bills (patient) |
| 6 | Visit details | Patient record, Medical record (patient) |
| 7 | Treatment plan: view / create / edit | Patient record, My day |
| 8 | Inventory item and its movements | Inventory |
| 9 | Add / edit item | Inventory |
| 10 | Add / edit staff member | Staff |
| 11 | Check-up recall preview | Notifications |
| 12 | **My account** (staff) / **My details** (patient) | Avatar menu |

**My account:** what can be changed at the top (Change password — `POST /auth/change-password`, staff only), then the data **as plain text, not disabled fields** + "Ask the admin to change these". Dentist: specialty, license number and a Working hours link. Patient (My details): no password change, "Ask reception to change your password".

## 6. Dialog templates (6)

| Template | Dialogs |
|---|---|
| **Confirm** | Approve an appointment, confirm arrival, restore from archive, approve an invoice review, submit / approve a purchase order, Delay notice, deactivate / activate staff |
| **Confirm + reason** (reason required) | Reject an appointment, cancel an appointment (patient or clinic), archive a patient, Leave the queue, move an appointment holder in the queue, cancel a purchase order |
| **Amount** | Record a payment (amount + method, not above the remaining amount), refund (amount + reason) |
| **Password** | **Set password for a patient**, Enable login (phone + password), Change password for staff |
| **Pick** | Call → available room, link a guardian, notification number, Estimate (minutes), patient's place in the queue |
| **Short form** | Adjust stock quantity, add / remove an invoice line, manual message, add / edit a service or room |

## 7. Special components

| Component | Behavior |
|---|---|
| **Notification bell** (patient) | No inbox page. Desktop: a popover, clicking a message opens it in place. Mobile: a bottom sheet. Scroll for older ones, "Mark all as read". `GET /notifications/mine`, `/unread-count`, `/read`, `/mine/read-all`. Dentists do not see notifications. |
| **Family switcher** (patient) | Chips `[All] [Me] [Omar]` above My appointments, Medical record and Bills — shown only to those with dependents. |
| **Quick patient search** (staff) | In the top bar, by name or phone; the result opens the record. |
| **Appointment grid by dentist** | §4 #10. The patient sees the same shape with free times only and booked ones gray with no names. |
| **Visit-day card** | §11. |
| **2D dental chart** | SVG with FDI numbering (11–48), 5 surfaces per tooth, a color per condition, a note per entry, history per tooth, no delete. A tab in the patient record (the dentist edits, the secretary reads) + tooth picking in Record visit. **3D later**, for explaining only. **Needs new backend work (§13).** |

---

## 8. Permissions: who sees what

👁 reads · ✏️ acts · — does not see

| Page | Secretary | Dentist | Head dentist | Admin |
|---|---|---|---|---|
| Queue | ✏️ home | — (their queue is in My day) | — | ✏️ |
| My day | — | ✏️ home | ✏️ + all dentists | — |
| Dashboard | — (her cash box is in Today's cash) | — | 👁 with money | 👁 with money |
| Appointments | ✏️ all dentists | ✏️ own | ✏️ all | ✏️ all |
| Patients | ✏️ | 👁 | 👁 | ✏️ |
| Patient record | ✏️ | 👁 + chart, visits and plans | same as dentist for all patients | ✏️ |
| Patient form | ✏️ | — | — | ✏️ |
| Record visit | — | ✏️ | ✏️ | — |
| Working hours | — | ✏️ | ✏️ | — |
| Invoices | ✏️ | 👁 + review own invoices | 👁 + review all | ✏️ + refund |
| Today's cash / Cash book | ✏️ today | — | — | 👁 any period |
| Inventory | ✏️ | ✏️ | ✏️ | ✏️ |
| Purchase orders | ✏️ submit and receive | ✏️ own drafts | ✏️ own drafts | ✏️ + approve |
| Notifications | ✏️ | — | — | ✏️ |
| Staff, Settings | — | — | — | ✏️ |

### Buttons on the most used pages

**Patient record**

| Button | Secretary | Dentist | Admin |
|---|---|---|---|
| Edit, Set password, Enable login | ✓ | | ✓ |
| Guardian, Notification number | ✓ | | ✓ |
| Archive / Restore | ✓ | | ✓ |
| Book appointment | ✓ | ✓ | ✓ |
| Record visit, New plan | | ✓ | |
| Edit dental chart | | ✓ | |
| Notifications tab | ✓ | | ✓ |

**Appointments**

| Button | Secretary | Dentist | Admin |
|---|---|---|---|
| New, Move | ✓ | ✓ for self | ✓ |
| Approve, Reject, Cancel, Complete | ✓ | ✓ own appointments | ✓ |
| Dentist picker | ✓ | (head dentist only) | ✓ |

**Invoices**

| Button | Secretary | Dentist | Admin |
|---|---|---|---|
| Record payment | ✓ | | ✓ |
| Enter today's services | ✓ | | ✓ |
| Correct lines | before review only | ✓ own invoices | ✓ |
| Review | | ✓ own invoices (head dentist: all) | ✓ |
| Refund | | | ✓ |

**Queue and My day**

| Button | Secretary | Dentist | Admin |
|---|---|---|---|
| Confirm arrival, Check-in walk-in | ✓ | | ✓ |
| Move in queue, Leave | ✓ | | ✓ |
| Call, Start, Done, Requeue | ✓ | ✓ own patients | ✓ |
| Estimate | | ✓ | |
| Delay notice, Room ready | ✓ | ✓ | ✓ |

**Purchase orders**

| Button | Secretary | Dentist | Admin |
|---|---|---|---|
| New draft | ✓ | ✓ | ✓ |
| Edit draft | ✓ any draft | ✓ own drafts | ✓ |
| Submit, Return to draft | ✓ | | ✓ |
| **Approve** | | | ✓ |
| Receive, Cancel | ✓ | | ✓ |

---

## 9. Navigation

**Patient:** a top bar (logo, bell, avatar) + the family switcher. On mobile a **bottom bar**: Appointments · Book · Record · Bills. On desktop the items move to the top bar.

**Staff:** a side menu on the **left** + a top bar (page title, quick patient search, avatar menu: My account, Working hours for dentists, Sign out). Counters (②) for what waits for an action.

**Logo (staff and patient):** clicking the clinic logo always goes to **the role's home page** (§2) — user's request, 2026-12-02. `index.html` sends a signed-in user to their home page, and anyone else to the sign-in page.

| Secretary (8) | Dentist (6) | Admin (11, grouped) |
|---|---|---|
| Queue | My day | Dashboard |
| Appointments (pending requests) | Appointments | **Operations:** Queue · Appointments · Patients |
| Patients | Patients | **Finance:** Invoices · Cash book |
| Invoices | Invoices (to review) | **Stock:** Inventory · Purchase orders (to approve) |
| Today's cash | Inventory | **Admin:** Notifications · Staff · Settings |
| Inventory | Purchase orders | |
| Purchase orders | Head dentist: + Dashboard (with money) | |
| Notifications | | |

## 10. Main workflows

**1. Booking by the patient**
Book (Pending) → a counter on Appointments for the secretary → Approve, or Reject with a reason → a message in the bell + SMS reminders 24 hours and 1 hour before.

**2. Visit day**
1. "I've arrived" is visible from the morning and becomes active from 30 minutes before the appointment until 15 after (My appointments).
2. It shows in Queue under "To confirm".
3. The secretary ✓ Confirms after seeing them → they join the queue, the patient sees "2 ahead".
4. Call → an available room → the room is busy, the patient sees its name.
5. The dentist Starts → Record visit with the services → the invoice.
6. Done → the room is **sterilizing**, the patient is in "Finished today" with their invoice.
7. The secretary records the payment → it shows in Today's cash.
8. Room ready → the room is available.

Alternative to step 5: the secretary enters today's services after Done → an invoice waiting for review, the patient pays right away, the dentist reviews it later from Invoices → To review.

**3. Walk-in / emergency:** Check-in walk-in (patient, dentist, place) → continues from step 4.

**4. New patient:** New patient → (adult) Enable login → the patient signs in and sees their appointments.

**5. Low stock:** Low stock → a purchase order draft with a note → Submit → a counter for the admin → Approve → Receive full/partial → stock updates automatically.

**6. Check-up recall:** Notifications → Check-up recall → preview (who and how many) → Send (in-app + SMS).

---

## 11. States

### Shared by every screen

| State | Behavior |
|---|---|
| Loading | A skeleton in the shape of the content. The pressed button: a spinner + it stays disabled until the request ends (no double payment). |
| Empty | Title + one line + a button (an invitation, not an apology). Queue example: "No one is waiting" + "Check in a walk-in". |
| 400 / 422 | The message under the field; the backend message as it is. |
| 409 | A specific message + automatic refresh (example: "This time was just booked", then the times refresh). |
| 403 | Redirect to the home page + a short message. |
| 401 | Refresh the token silently (`POST /auth/refresh`); if that fails → Sign in with "For your safety, sign in again to pick up where you left off." then back to the same page after sign-in ("expired" and "signed out" are never shown to the user). |
| 500 | While loading the page: `error.html?code=unexpected`. During an action (save, pay…): an error message with Retry, and the page stays as it is. |
| Offline | A "Can't reach the server" bar + Retry. |
| Success | A short message that disappears on its own ("Payment recorded" — no "successfully"). |
| Stale data | The queue does not refresh automatically (backend decision): Refresh + "Updated 2 min ago", and it refreshes after every action. |

### Specific

**Visit-day card (My appointments):**
1. "Opens at 9:30" (button visible but inactive)
2. "I've arrived" (active — `GET /queue/me` says when)
3. "Waiting for reception to confirm"
4. "2 ahead · ~15 min"
5. "Go to Room 2" — **in a strong color**, the only state that asks for movement now
6. "In treatment"
7. "Done · View invoice"

| Screen | State |
|---|---|
| Book | A day with no times: "No free times on Sunday · Next free: Tuesday 10:00" (picked with one click). 3 pending requests: booking disabled with the reason. |
| Queue | All rooms busy: Call disabled "All rooms are busy". A room sterilizing: a prominent Ready button. |
| Patients | No results: "No patient matches …" + Register new patient with the typed number. |
| Archived patient record | An "Archived on … · Restore" bar, editing hidden. |
| Record visit | Services from reception: "Reception already entered N services · Review invoice". |
| Inventory | Below the minimum: a red Low stock badge + a quick filter. |
| Staff | Deactivate a dentist with appointments: disabled "Has N upcoming appointments". |
| Settings → Rooms | Archive a busy room: disabled "Room is in use". |

---

## 12. Build order

| Wave | Content | Why here |
|---|---|---|
| **0. Foundation** | Structure, API connection (token and refresh, error shape), components, the six templates, `login`, `error` | Every screen is built from them |
| **1. Clinic setup** | Staff, Settings, Working hours, My account | Without them there are no dentists, hours or services |
| **2. Patients** | Patients, patient record, patient form, the password, login and guardian dialogs | Every workflow starts with a patient |
| **3. Appointments** | Appointments grid, booking panel, approve and reject, public `schedule` | The queue runs on today's appointments |
| **4. Visit day** ⭐ | Queue, My day, Record visit (tooth number field), Invoices, Today's cash | **The clinic can run a full day** |
| **5. Patient app** | The four pages + the bell + the family switcher | The clinic works without it |
| **6. Inventory** | Inventory, Purchase orders | Independent of the patient flow |
| **7. Administration** | Dashboard, Cash book, Notifications, refunds | Depends on the data of everything before |
| **8. Dental chart** | 2D instead of the tooth number field | Waits for the backend |

---

## 13. Backend work linked to the front end

| Work | Status | Details |
|---|---|---|
| **Dental records** (2D chart) | Not started — needed before wave 8 | A new table (patient, FDI tooth number, surface, condition, note, dentist, date, no delete) + fetching a patient's chart + adding an entry + correcting it. |
| **Secretary's cash box = today only** | **Postponed** (user's decision 2026-12-02) | `BillingService.SearchPaymentsAsync`: for the secretary with no dates → today; another date (even with `patientId`) → 403; admin unchanged; e2e tests. Until it is built: the UI shows today only. |
| Outdated comment | Minor | `UpdatePatientDto` says the patient edits their contact details, and there is no endpoint for that. |
| Front-end port and CORS | ✅ Solved (2026-12-02) | Port 5500 became free, so the front end runs on `http://localhost:5500`, which is already allowed in `Cors:AllowedOrigins`. No backend change needed. |

## 14. Change log

| Date | Change |
|---|---|
| 2026-12-02 | First version: 24 pages, 12 panels, 6 dialog templates (phase 2, 2.1–2.5). |
| 2026-12-02 | Phase 3: Inter font, spacing, layouts, components, icons, motion (Valley + hiding the patient bar on scroll down), field error style, messages at the top of the screen on mobile. The logo goes to the home page. The guide is in [FRONTEND.md](FRONTEND.md). |
| 2026-12-02 | Phase 4, wave 0: `login.html` with the user's design, `error.html` with two cases. An expired session became a friendly message on the sign-in page instead of an error page. |
| 2026-12-02 | Final Sign in design after rounds on the prototype: a smaller card, a white circular halo behind the logo, Diclin at the top of the page, the title "Sign in". |
| 2026-12-03 | Sign in shows whole without scrolling: the top space and the size of the word Diclin shrink with the window height. |
| 2026-12-03 | Phase 4, wave 1: Staff, Settings, Working hours, My account. Tested on the API as admin (except Working hours: needs a dentist sign-in). My account for the admin says "Change your name, phone number or email from Staff" (to revisit later). |
| 2026-12-03 | Phase 4, wave 2: `patients.html` (Patients and Archive tabs with counts, search, sort, cards on mobile, "Register {phone}" when nothing matches), `patient.html` (header and menu, archive and medical history bars, 8 tabs, password, login, notification number, guardian and archive dialogs), `patient-form.html` (register and edit, guardian for a minor, sticky save bar). Tested on the API: registering an adult and a minor, login, notification number, editing, archive and restore, and blocking the archive of a guardian with an active dependent. The Book appointment button is disabled until wave 3. |
| 2026-12-03 | Phase 4, wave 3: `appointments.html` (Schedule and Requests tabs with counts, dentist picker, a week starting Saturday and a day view, Free to book, a daily agenda on mobile), the book and move panel (patient search, length, days, free times, "Next free", 409 message), the appointment details panel (approve, reject and cancel with a reason, move, Mark completed from the appointment day), and the public `schedule.html` without sign-in (4 weeks, Free/Booked/Off, a free time opens Sign in). The Book button in the patient record works now, and its appointment rows open the details. Tested on the API. |
| 2026-12-03 | Phase 4, wave 4: `queue.html` (rooms with "Room is ready", To confirm, In rooms, Waiting, Not here yet, Finished today, Call, Move, Leave and Delay notice dialogs, and the Check in walk-in panel), `my-day.html` (my patient in the room with the medical history, How long?, Waiting for me, today's appointments, invoices to review, open plans), `visit.html` (diagnosis, notes and plan, services table, a notice when reception entered the services), `invoices.html` (All, With balance and To review, the invoice panel with Record payment, Mark reviewed and Refund for the admin, Enter today's services), `cash.html` (Today's cash for the secretary and Cash book for the admin with a period). Tested read-only with test secretary and dentist accounts, with no writes to the database. |
| 2026-12-03 | Phase 4, wave 5 (patient app): the patient top bar uses the same navy gradient as staff, and on mobile a menu button opens a side menu (the four pages, My details, Sign out). The bell shows the unread count and opens the notifications panel with Mark all as read. `patient/appointments.html` (top card: Go to room, in the queue with how many are ahead and the wait, Arrival sent, I've arrived, the next appointment with Change time and Cancel; a "You owe" bar; Coming up with Cancel or Withdraw request with a reason; Past with the rejection or cancellation reason), `patient/book.html` (For for dependents, dentist, 4 weeks with days off gray, free times, Fully booked with Next free, summary, Send request), `patient/record.html` (Visits and Treatment plans, the visit panel with its services from the invoice), `patient/bills.html` (amount owed, Invoices and Payments, invoice panel, `?open=`). Tested read-only with the test patient account. Not tried: cancelling, I've arrived, actually sending the request, and the family buttons (the test patient has no dependents). |
| 2026-12-03 | Phase 4, wave 6: `inventory.html` (Low stock bar with "Order low-stock items", Items, Low stock and History tabs with counts, search, "Show archived items", the item panel with the last 5 changes and See all, Archive and Restore, the Change stock dialog: Used, Damaged or expired and Correction with Add/Remove and an "After saving" line, Add/Edit item panel), `purchase-orders.html` (All, Drafts, Waiting for approval, Ordered, Received and Cancelled tabs, a bar and menu counter for the admin with waiting orders, the order panel with a step per status and buttons by role, Receive delivery full or partial with closing the rest, the New/Edit order panel with "Add all low-stock items", `?new=low` and `?open=`). Tested with test data using the secretary and dentist accounts: adding items, a duplicate name, Change stock of every kind and its errors, Archive and Restore, See all, an order from low-stock items, Send for approval, Return to draft and Edit, and the dentist's draft. The orders list from the API does not return item names, so they are taken from Inventory. Then with a test admin account (Test Admin): the menu counter and the waiting bar, Approve, and Receive delivery partial then full with its errors, the stock increase and Delivery lines in History. |
| 2026-12-04 | Phase 4, wave 7: `dashboard.html` for the admin and the head dentist (Right now, Waiting for a decision with six cards opening the related page, period picker Today, This week, This month and Pick dates, Appointments, In the box today, Money: Collected, Refunded, Billed, Owed by patients and Net received by payment method, a Dentists table with Billed), `my-income.html` for dentists (Billed, Collected and Still owed, Work, and the head dentist picks any dentist `?dentistId=`; added to the menu), `notifications.html` for the secretary and admin (Sent and scheduled with patient, type, status and date filters, a failed SMS bar and a details panel, New message in-app or SMS and now or later, Check-up recall). `purchase-orders.html` opens the tab from `#waiting` and `#ordered`. Tested read-only: Dashboard with Test Admin, Notifications with Test Admin, My income with Test Dentist. After running the backend from `diclin_backend`, Collected 20.00 and Still owed 10.00 showed correctly (an older build had been running), and "—" shows if the number does not arrive. Not tried: the head dentist view (no test account for it), and sending a message, Stop and Recall (database writes). |
| 2026-12-04 | Unified status names (user's decision): appointments on every screen use the backend words, Pending (orange), Approved (blue), Completed, Cancelled and Rejected (gray, since closed is not a problem); a cancelled plan is gray; a stopped message is Stopped in the patient record as in Notifications. Changed: Appointments, patient record, patient app (instead of Waiting for approval, Confirmed and Not approved), Dashboard, Notifications types. The dental chart (wave 8) is postponed by the user's decision. |
| 2026-12-04 | My account (user's decision): the word Staff in the admin's sentence became a link to `staff.html` to edit their name, phone and email there. Phone and email are not shown in the panel because `GET /auth/me` does not send them, and the backend is unchanged. |
| 2026-12-04 | Full review (read-only): every page for every role (secretary, dentist, admin and patient) was opened at 1280 and 375 wide (and the patient app at 320 too): no errors, no horizontal scrolling, and forbidden pages send each role to its home page. A regular dentist opens Queue for their own patients only (intended). Every link and imported file exists. 3 unused imports and the unused `readForm` function were removed, and the printed invoice text color now comes from the palette. Not checked: `visit.html` (needs an appointment today), and the head dentist view. |
| 2026-12-04 | Tests with test data (with the user's permission): Notifications: sending an in-app message, and a scheduled message then Stop (it became Stopped and its button disappeared). Patient app: a booking request, the secretary's approval from Requests, then the patient's cancellation with a reason (more than 24 hours). The booking page sentence was corrected ("Pending" instead of "Waiting for approval"). Check-up recall had no due patients, so nothing was sent. Not tried: I've arrived, blocking cancellation within 24 hours, and Record visit (needs an appointment today, and the test dentist has no working hours), and the head dentist view. |
| 2026-12-04 | A full day with test data (with the user's permission, settings restored afterwards): refusing to cancel today's appointment from the app (less than 24 hours), I've arrived from half an hour before the appointment, Confirm arrival in Queue, then Call, Start, Record visit (saving the visit locks the form and issues the invoice), Done and Room is ready. Head dentist view: Dashboard with money and Billed per dentist, and My income with the dentist picker (`?dentistId=`). Fix: "Since" for rooms shows the date when it is not today ("1 Jan, 03:00" instead of "03:00"). |
| 2026-12-04 | Arabic language option (user's decision, "Arabic" boards in the prototype): for staff and patients, the switch is on the sign-in page and the account menu and is saved on the device, Western digits, and backend messages are translated in the front end with no backend change. The whole page is RTL and the CSS uses logical properties. Tested in Arabic with Test Admin: every staff page with no visible English text other than data, and switching back to English. Then the patient app with the test patient account (the four pages, the bottom bar and the side menu from the right, and the switch). |
