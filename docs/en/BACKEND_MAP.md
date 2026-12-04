# Backend map — Diclin

> **English** · [العربية](../ar/BACKEND_MAP.md)

> One reference for the project structure: where everything is, how a request passes through the layers, and who can call what.
> Update this file with every new module.

**Status:** ✅ **The backend is complete** — phases 1–8 finished (30 November 2026). Running on a new machine and connecting the front end: [README.md](../../README.md). What was postponed by the user's decision is at the end of this file.

---

## 1. Layers and dependency direction

```
            ┌──────────────┐
            │  Diclin.Api  │   ← presentation: REST API (the front end in frontend/ calls it)
            └──────┬───────┘
                   │  calls the Services only
                   ▼
            ┌─────────────────────────────────────┐
            │         Diclin.Application          │   ← DTOs, Services, interfaces, Mapping, exceptions
            └──────────────┬──────────────────────┘
                           │ defines the interfaces (IUserRepository...)
            ┌──────────────┴──────────────┐
            │    Diclin.Infrastructure    │   ← EF Core, Repositories, JWT, password hashing
            └──────────────┬──────────────┘
                           ▼
            ┌─────────────────────────────┐
            │        Diclin.Domain        │   ← Entities + Enums (depends on nothing)
            └─────────────────────────────┘
```

| Rule | Why |
|---|---|
| A Controller never touches `DbContext` or a Repository | All business logic is in the Service, so it is tested and reused from any front end (the API now, an app later) |
| Application knows nothing about EF Core or HTTP | The database or the front end can change without touching the rules |
| A Service never returns an Entity, only a DTO | No sensitive data (such as `PasswordHash`) leaks by mistake |
| Errors are thrown as exceptions, no `try/catch` in Controllers | One central handler (section 4) |

---

## 2. Folder map

```
diclin/
├── Diclin.Domain/
│   ├── Common/          BaseEntity (Id), ValidationRules
│   ├── Entities/        21 tables (User, Patient, Appointment, PatientPayment, StockMovement, ...)
│   └── Enums/           every Enum (stored as text in the database)
│
├── Diclin.Application/
│   ├── Common/
│   │   ├── Exceptions/  AppException and its six types
│   │   ├── Paging/      PagingParams, PagedResult, PagedQuery, SortExtensions, FilterExpressions
│   │   └── Security/    JwtSettings, ClinicClaimTypes
│   ├── DTOs/            one file per module
│   ├── Interfaces/
│   │   ├── Persistence/ IGenericRepository, IUnitOfWork, IUserRepository, IRefreshTokenRepository, IPatientRepository, IDentistRepository, IAppointmentRepository, ITreatmentRepository, ITreatmentPlanRepository, IInvoiceRepository, IPurchaseOrderRepository, IQueueTicketRepository, IDentalRoomRepository, INotificationRepository, IDashboardRepository
│   │   └── Security/    IJwtTokenGenerator, IRefreshTokenFactory, IPasswordHasher, ICurrentUser
│   ├── Mapping/         one AutoMapper Profile per module (section 6)
│   ├── Services/        one Service per module: Auth/, Patients/, Appointments/ (+ BookingRules: every booking number), Staff/, Treatments/ (visits and plans), Billing/ (service list, invoices and payments), Inventory/ (stock and purchase orders), Queue/ (queue and rooms + QueueRules: every queue number), Notifications/ (notifications + NotificationRules, NotificationDispatcher), Dashboards/ (statistics dashboards)
│   └── DependencyInjection.cs   AddApplication, AddJwtAuthService
│
├── Diclin.Infrastructure/
│   ├── Data/            ClinicDbContext, Configurations/, Migrations/, DbSeeder
│   ├── Repositories/    GenericRepository, UnitOfWork, module Repositories
│   ├── Security/        JwtTokenGenerator, RefreshTokenFactory, PasswordHasherService, CurrentUserService
│   └── DependencyInjection.cs   AddInfrastructure, AddJwtTokens, InitializeDatabaseAsync
│
├── Diclin.Api/
│   ├── Controllers/     one Controller per module
│   ├── ErrorHandling/   GlobalExceptionHandler, ErrorStatusCodes, ProblemDetailsSetup
│   ├── Security/        JwtAuthenticationSetup, AuthorizationPolicies, CorsSetup, SecurityHeadersMiddleware
│   ├── Versioning/      ApiVersioningSetup, ApiVersions (API versions)
│   ├── OpenApi/         OpenApiSetup (Swagger UI + Authorize button), DTO and query parameter descriptions from XML comments
│   ├── HealthChecks/    HealthEndpoints (/health/live, /health/ready, /health/details)
│   ├── Diclin.Api.http  ready-made requests to try from Visual Studio (+ http-client.env.json)
│   └── Program.cs
│
├── Diclin.Application.Tests/   Mapping tests
└── Diclin.Api.Tests/           permission audit of every Endpoint (without running a server)

tests/e2e/               (at the repository root) 17 end-to-end suites + run_all.ps1 (one command) + cleanup.sql
tests/perf/              large data set (seed_large_data.sql) + speed check of the heavy Endpoints (perf_test.py)
```

---

## 3. A request's journey (example: sign-in)

```
POST /api/v1/auth/login  { phoneNumber, password }
  │
  ├─ GlobalExceptionHandler      catches any error in everything below
  ├─ Serilog request logging     one log line per request
  ├─ Authentication (JWT)        reads "Authorization: Bearer ..." if present
  ├─ Authorization               [AllowAnonymous] here; other Endpoints require sign-in
  ├─ Rate limiter                5 attempts/minute per IP
  ├─ [ApiController] validation  invalid LoginDto → 400 automatically
  │
  ▼
AuthController.Login          only receives and returns
  ▼
AuthService.LoginAsync        the rules: check the password, issue the tokens
  ├─ IUserRepository           ← UserRepository (EF Core)
  ├─ IPasswordHasher           ← PasswordHasherService
  ├─ IJwtTokenGenerator        ← JwtTokenGenerator
  ├─ IRefreshTokenRepository   ← RefreshTokenRepository
  ├─ IMapper                   User → CurrentUserDto
  └─ IUnitOfWork.SaveChanges   one save at the end
  ▼
200 AuthResponseDto
```

---

## 4. Errors — one shape for every error response

```json
{ "status": 404, "title": "Not found", "detail": "...", "instance": "/api/v1/...",
  "errorCode": "not_found", "traceId": "f7164591...", "errors": { "Field": ["..."] } }
```

| Exception (Application) | HTTP | errorCode | When |
|---|---|---|---|
| `ValidationException` | 400 | `validation_failed` | Invalid input (including automatic DTO errors) |
| `UnauthorizedException` | 401 | `unauthorized` | Not signed in, or wrong credentials |
| `ForbiddenException` | 403 | `forbidden` | Signed in but not allowed for this record |
| `NotFoundException` | 404 | `not_found` | The record does not exist |
| `ConflictException` | 409 | `conflict` | Conflicts with existing data (duplicate phone number...) |
| `BusinessRuleException` | 422 | `business_rule_violation` | A clinic rule blocks the operation |
| — | 429 | `too_many_requests` | Too many sign-in attempts |
| Any other error | 500 | `server_error` | A general message only; the details are in `Logs/` with the same `traceId` |

**Logs:** `Diclin.Api/Logs/diclin-api-YYYYMMDD.log` — one file per day, the last 14 days, not committed to Git.

---

## 5. Security

| Item | Value |
|---|---|
| Sign-in | Phone number + password, for every role |
| Access token | JWT, 15 minutes, HMAC-SHA256 |
| Refresh token | 64 random bytes, 1 hour, renewed on every refresh (rotation), only the hash is stored |
| Reusing an old refresh token | All of the user's sessions are revoked |
| Password change / sign-out | Sessions are revoked |
| Default | **Every Endpoint requires sign-in** except those marked `[AllowAnonymous]` |
| Allowed without sign-in | login, refresh, logout, the public appointment schedule (no patient data), health checks |
| Secrets | `Jwt:SecretKey` and `SeedAdmin` only in `appsettings.Development.json` (not committed) |

**Claims in the token:** `sub` (user id), `name`, `role`, `dentist_id`, `is_head_dentist`, `secretary_id`, `patient_id`.

**Policies (`AuthorizationPolicies`):**

| Policy | Roles |
|---|---|
| `AdminOnly` | Admin |
| `DentistOnly` | Dentist |
| `SecretaryOrAdmin` | Secretary, Admin |
| `DentistOrSecretary` | Dentist, Secretary |
| `StaffOnly` | Admin, Dentist, Secretary |
| `PatientOnly` | Patient |

**Appointment visibility rules (applied in phase 6 through `ICurrentUser`):**
- A dentist sees their own appointments only.
- The head dentist (`IsHeadDentist`) sees every dentist's appointments.
- The secretary sees all dentists and can pick one.
- A patient sees their own appointments only.
- A visitor sees the public schedule only (time + dentist + booked/free).

---

## 6. Mapping (AutoMapper 15.1.4)

Every file in `Diclin.Application/Mapping/` starts with a list of its mappings and what is deliberately left to the Service.
`MappingProfilesTests.AllProfiles_AreValid` fails if any field has no source or an input field is ignored.

| Profile | Read (Entity → DTO) | Write (DTO → Entity) | Left to the Service |
|---|---|---|---|
| `UserMappingProfile` | User → UserDto, StaffUserDto, CurrentUserDto | CreateUserDto, UpdateUserDto → User | PasswordHash, role, activation, dentist/secretary profile |
| `StaffMappingProfile` | Dentist → DentistDto, DentistScheduleDto; Secretary → SecretaryDto; DentistWorkingHours → WorkingDayDto | WorkingDayDto → DentistWorkingHours; SetHeadDentistDto → Dentist | — |
| `PatientMappingProfile` | Patient → PatientDto, PatientDetailsDto | Create/UpdatePatientDto → User + Patient | Password, NotificationPhoneNumber, Role |
| `AppointmentMappingProfile` | Appointment → AppointmentDto, PublicScheduleSlotDto | Request/Create/UpdateAppointmentDto → Appointment | EndTime for patient requests, PatientId, status change |
| `TreatmentMappingProfile` | Treatment → TreatmentDto; TreatmentPlan → TreatmentPlanDto | Create/UpdateTreatmentDto, Create/UpdateTreatmentPlanDto | DentistId, invoice lines, linking the plan on edit, status and CompletedAt |
| `BillingMappingProfile` | Service, PatientInvoice (summary + details), PatientInvoiceItem, PatientPayment | Create/UpdateServiceDto, CreatePatientInvoiceItemDto, RecordPaymentDto | Default price, totals, PaymentStatus, who recorded the payment |
| `InventoryMappingProfile` | InventoryItem, StockMovement, PurchaseOrder, PurchaseOrderItem | Create/UpdateInventoryItemDto, AdjustStockDto, Create/UpdatePurchaseOrderDto, CreatePurchaseOrderItemDto | Order lines and their prices, status change (ChangePurchaseOrderStatusDto), quantity (movements only), QuantityAfter |
| `QueueMappingProfile` | QueueTicket → QueueTicketDto; DentalRoom → DentalRoomDto | CreateDentalRoomDto, UpdateDentalRoomDto | PeopleAhead, expected wait, the ticket's invoice, room status, the queue board |
| `NotificationMappingProfile` | Notification → NotificationDto | CreateNotificationDto | ScheduledAt, sending number, status |

**DTOs computed in the Service, not mapped:** `AvailableSlotDto`, the statistics dashboards, `QueueDisplayDto`, `DentistQueueSummaryDto`, `MyQueueStatusDto`, `CheckInQrDto`, `AuthResponseDto`.

---

## 7. Endpoints

### ✅ Ready — Auth (`/api/v1/auth`)

| Request | Sign-in | Purpose |
|---|---|---|
| `POST login` | None | Phone number + password → two tokens |
| `POST refresh` | None | Two new tokens, the old one stops working |
| `POST logout` | None | Ends this session |
| `POST change-password` | **Staff only** | Changes the password + ends every session. **A patient cannot change their password** (403): they ask reception |
| `GET me` | Required | The current user |

### ✅ Ready — Patients (`/api/v1/patients`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Staff | Paged list of **active** patients: `pageNumber`, `pageSize` (max 50), `searchTerm` (each word matches part of the name or phone), `name`, `phoneNumber`, `sortBy` (`firstName` default, `lastName`, `dateOfBirth`, `createdAt`), `sortDescending` |
| `GET /{patientId}` | Staff or the patient | The full patient record; a patient opens only their own record or that of someone they are guardian of (otherwise 403) |
| `GET /me` | Patient | The signed-in patient's record |
| `GET /me/family` | Patient | **"Book for" list**: my name first, then my active dependents (for the dropdown in the appointment request form) |
| `GET /archive` | Staff (dentist, secretary, Admin) | The **archive** list with the same search options (+ `sortBy=archivedAt`) |
| `POST /{patientId}/archive` | Secretary/Admin | Move to the archive with an optional reason |
| `POST /{patientId}/restore` | Secretary/Admin | Restore from the archive |
| `POST /` | Secretary/Admin | Register a patient → 201 |
| `PUT /{patientId}` | Secretary/Admin | Edit personal and medical data |
| `POST /{patientId}/login` | Secretary/Admin | Enable the patient's sign-in (phone + password) |
| `PUT /{patientId}/password` | Secretary/Admin | **A new password for the patient** (at their request at reception or by phone): a strong password, and every open session of the patient ends. A patient without sign-in → use enable login (422); archived → restore first (422) |
| `PUT /{patientId}/guardian` | Secretary/Admin | Link the patient to a guardian |
| `PUT /{patientId}/notification-phone` | Secretary/Admin | A custom notification number, or back to the default |

**Patient rules (`PatientService`):**
- An adult (18+) needs a phone number to sign in; a minor needs a guardian and can have no number.
- A **sign-in** number belongs to one account only (409). A **notification** number can repeat (for example a guardian and their children).
- A guardian is another adult patient (422 if a minor).
- Notification number: the custom number if set, otherwise an adult → their own number, a minor → their guardian's notification number. If the guardian's number changes, the dependents follow automatically.
- The sign-in number cannot be removed for a patient who has a password.
- **No deleting patients — archive instead** (`Patient.IsArchived` + an index):
  - An archived patient disappears from the normal list and search, shows in `/archive`, and their record stays complete for staff.
  - They cannot sign in, and their sessions end at once. They cannot be edited or chosen as a guardian until restored.
  - A patient with upcoming appointments (Pending/Approved) or active dependents cannot be archived (422).
  - Why: the archive stays in the same table because a patient is linked to appointments, visits, invoices and payments; moving them to other tables would break those links.

### ✅ Ready — Appointments (`/api/v1/appointments`)

| Request | Who | Purpose |
|---|---|---|
| `GET /today?dentistId=` | Staff | **Today's full appointments without paging**, from the first to the last |
| `GET /` | Staff | Paged list: `period=Daily\|Weekly\|Monthly` or `fromDate`/`toDate` (max 366 days), `dentistId`, `patientId`, `status`, `patientName`, `sortBy` (`date` default, `patientName`, `dentistName`, `status`, `createdAt`) |
| `GET /mine` | Patient | Their appointments and their dependents' (same filters) |
| `GET /{appointmentId}` | Signed in | One appointment if they may see it |
| `POST /requests` | Patient | Appointment request → **Pending**; `patientId` = the choice from `GET /patients/me/family` (empty = for themselves). The server always checks guardianship (403) even if the request is edited by hand |
| `POST /` | Staff | Direct booking → Approved (or Pending) |
| `PUT /{appointmentId}` | Staff | Move/edit a Pending or Approved appointment |
| `POST /{appointmentId}/status` | Signed in | Approve / reject / cancel / complete (patient: cancel only, **with a required reason**, and a confirmed appointment at least **24 hours** before) |

**Status flow:** `Pending → Approved | Rejected (reason required) | Cancelled`, `Approved → Completed (from the appointment day) | Cancelled`. Anything else → 422.

**Booking rules (`AppointmentService` + `BookingRules`):**
- The dentist is active and has working hours that day, and the appointment fits inside them. The patient is not archived. The date is from today up to 90 days ahead.
- **Never an overlap:** a dentist can never have two appointments (Pending/Approved/Completed) at the same time — checked on patient requests, staff bookings and edits (409). A cancelled/rejected appointment frees its time.
- **Outside working hours is blocked for everyone**, the secretary included (422) — so there is no need to restrict the secretary's booking times.
- Patient request: for themselves or their minor child, starts at least 30 minutes from now, length = the dentist's appointment length, at most 3 pending requests **per patient**.
- Patient cancellation: reason required; a confirmed appointment only 24 hours before (`BookingRules.PatientCancelNotice`), after that through the clinic.
- The week starts on Saturday (`BookingRules.WeekStartDay`).
- **Notifications:** approval → an in-app message + SMS reminders 24 hours and 1 hour before (if the time has not passed). Rejection → a message. Cancel/reject/complete/move → unsent reminders are deleted (and a move reschedules them). The texts are in `AppointmentMessages.cs`.

### ✅ Ready — Dentists and their hours (`/api/v1/dentists`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Signed in | Active dentists |
| `GET /{dentistId}/working-hours` | **No sign-in** | The dentist's weekly hours (a missing day = day off) |
| `GET /{dentistId}/available-slots?date=` | **No sign-in** | The free slots in a day |
| `GET /me/working-hours` | Dentist | My hours |
| `PUT /me/working-hours` | Dentist | Save the whole weekly schedule + appointment length (10–240 minutes) |

### ✅ Ready — Public schedule (`/api/v1/schedule`) — no sign-in

`GET /?dentistId=&fromDate=&toDate=` → every slot of the working days with `isBooked`, 7 days by default, at most 31 days. **Contains no patient data** (tested).

### ✅ Ready — Staff (`/api/v1/users`) — Admin only

| Request | Purpose |
|---|---|
| `GET /` | Paged staff list: `role` (Admin/Dentist/Secretary), `isActive`, `searchTerm` (name or phone), `sortBy` (`firstName` default, `lastName`, `role`, `createdAt`) |
| `GET /{userId}` | One account with its profile (dentist's specialty, license number, head dentist / secretary's hire date) |
| `POST /` | Create a staff account → 201 (a Dentist or Secretary profile is created automatically) |
| `PUT /{userId}` | Edit the name, email, sign-in number, profile data, and an optional new password (ends all their sessions) |
| `POST /{userId}/deactivate` | Deactivate the account (cannot sign in, sessions end) |
| `POST /{userId}/activate` | Reactivate |
| `PUT /api/v1/dentists/{dentistId}/head-dentist` | Set/unset the **head dentist** |

**Staff rules (`StaffService`):**
- Patients are not created here (400) and do not appear in the list (404) — their place is `/patients`.
- **The role is fixed after creation** (turning a dentist into a secretary would leave their appointments and visits in the wrong place — create a new account).
- A sign-in number belongs to one account only (409). A strong password (8+, upper, lower, digit, symbol).
- **No deleting staff — deactivate** (appointments, visits and payments are linked to them). You cannot deactivate yourself (so at least one Admin always remains), nor a dentist with upcoming appointments (422). A deactivated dentist disappears from the booking list.
- There can be more than one head dentist; active dentists only. The change reaches the dentist's token on the next refresh (15 minutes at most).

### ✅ Ready — Visits (`/api/v1/treatments`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Staff | Paged visits: `patientId`, `dentistId`, `treatmentPlanId`, `fromDate`/`toDate` (max 366 days), `sortBy` (`visitDate` — newest first by default, `patientName`, `dentistName`) |
| `GET /mine` | Patient | Their visits and those of their dependents |
| `GET /{treatmentId}` | Signed in | One visit with its services (its invoice lines); a patient: own/dependents' only (403) |
| `POST /` | Dentist | Record a visit → 201 |
| `PUT /{treatmentId}` | The dentist who wrote it, or the head dentist | Edit the diagnosis, notes and plan link (the head dentist corrects the record if the dentist left the clinic) |

**Recording a visit (`TreatmentService.CreateAsync`), in order:**
1. The dentist comes from the token (`dentist_id`) — not sent by the front end. Not a dentist → 403.
2. The patient exists (404) and is not archived (422).
3. The appointment (optional; empty = emergency/walk-in): for the same patient (400), for the same dentist (403), Approved or Completed, on today or earlier (422), and without a recorded visit (409 — one visit per appointment).
4. The plan (optional): for the same patient (400) and not cancelled (422). A completed plan accepts **periodic follow-up visits** and stays Completed.
5. Services: each line = an **active** service + a tooth number (max 50 lines). Price = the list price now, or a price the dentist writes (a discount, for example).
6. Saved in **one operation** (`SaveChangesAsync` once — everything is saved or nothing):
   - The visit row (`VisitDate` = now UTC).
   - An Approved appointment → **Completed**, and its unsent reminders are deleted.
   - A Planned plan → **InProgress**.
   - If there are services: one **invoice** numbered `INV-yyyyMMdd-0001` (daily sequence), total = sum of lines, paid 0, status Unpaid. No services → no invoice.
7. Invoice lines are not edited from the visit; they are corrected from `/invoices/{id}/items` (the visit's dentist or Admin). Changing a service price later does not change old invoices (each line keeps its price).
- **Reading:** every dentist and the secretary read every visit (whoever treats the patient needs the medical record) — the "a dentist sees own appointments only" limit is for the schedule. An archived record can be read, but no visits are added.
- **Money of another dentist's visit (user's decision 4 December):** a regular dentist sees the services and teeth of someone else's visit, but `invoiceId`, `invoiceTotal` and line prices (`price`) come back `null`. The head dentist, the secretary, the Admin and the patient see everything.
- **No deleting visits** — part of the medical and financial record.

### ✅ Ready — Treatment plans (`/api/v1/treatment-plans`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Staff | Paged plans: `patientId`, `dentistId`, `status`, `sortBy` (`createdAt` — newest first, `title`, `status`, `estimatedCost`) |
| `GET /mine` | Patient | Their plans and their dependents' |
| `GET /{treatmentPlanId}` | Signed in | One plan (patient: own/dependents') — its visits: `GET /treatments?treatmentPlanId=` |
| `POST /` | Dentist | A new plan → Planned. Cost 0 + a chosen service → cost = the service price |
| `PUT /{treatmentPlanId}` | The dentist who created it, or the head dentist | Edit + advance the status |

**Plan statuses:** `Planned → InProgress | Completed | Cancelled`, `InProgress → Completed | Cancelled`. No going back (422). Completed/Cancelled = closed for editing (422). A completed plan accepts follow-up visits; a cancelled one accepts no visits. A new treatment = a new plan. Completed sets `CompletedAt`. The first visit moves Planned → InProgress automatically.

### ✅ Ready — Service list and prices (`/api/v1/services`)

| Request | Who | Purpose |
|---|---|---|
| `GET /?includeInactive=false` | Staff | Services sorted by name (a small list, no paging) |
| `GET /{serviceId}` | Staff | One service |
| `POST /` | Admin | Add a service — unique name (409) |
| `PUT /{serviceId}` | Admin | Edit the name/price, or `isActive=false` to stop it (no delete — old invoice lines point to it) |

### ✅ Ready — Invoices (`/api/v1/invoices`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Staff (**regular dentist: own invoices only**) | Paged invoices: `patientId`, `paymentStatus` (Unpaid/PartiallyPaid/Paid), `hasBalance=true` (money owed), `fromDate`/`toDate`, `searchTerm` (invoice number or patient name), `sortBy` (`issueDate` newest first, `totalAmount`, `remainingAmount`, `patientName`) |
| `GET /mine` | Patient | Their invoices and their dependents' |
| `GET /balance?patientId=` | Signed in | **Patient account balance**: billed, paid, remaining, number of open invoices (patient: no id = themselves, or a dependent's id; **regular dentist: computed on own invoices only**) |
| `GET /{invoiceId}` | Signed in | The invoice with its lines and payment history (**regular dentist: own invoices only, others 403**) |
| `POST /{invoiceId}/payments` | Secretary, Admin | Record a full or partial payment |
| `POST /{invoiceId}/refunds` | Admin | Refund an amount / correct a wrong payment (reason required) |
| `POST /{invoiceId}/items` | The visit's dentist, Admin | Add a forgotten line |
| `DELETE /{invoiceId}/items/{itemId}` | The visit's dentist, Admin | Remove a wrong line |

**Invoice rules (`BillingService`):**
- An invoice is created only when a visit with services is recorded. No deleting invoices.
- **Payment:** above 0 (400) and not above the remaining amount (422 — no overpayment). Each payment is its own row: amount, method, time, **who recorded it**, linked to the invoice **and to the patient's account**.
- **Payments are never edited or deleted.** A mistake is corrected by the Admin with a **refund** = a **negative** payment row with a reason, not above what was paid. So the record stays complete (who paid, who corrected, and why).
- **Correcting lines:** the visit's dentist or Admin only (secretary and other dentists 403). The total can never drop below what was paid (422 — refund first), and the invoice keeps at least one line.
- **Recalculated after every change** from the rows themselves, not from numbers the front end sends: total = sum of lines, paid = sum of payments, status Unpaid/PartiallyPaid/Paid, `PaidAt` = the moment payment completed (cleared if it goes back to partial).
- An archived patient: their invoices can be read and paid (collecting old debts).
- **Who reads money (user's decision 4 December):** the secretary, the Admin and **the head dentist** read every invoice, balance and payment. **A regular dentist** reads only the money of their own work: invoices where `DentistId` is them (the list, the page, the patient balance computed on them, and the payments on them). Recording stays with the secretary and Admin, and refunds with the Admin.

### ✅ Ready — Payment log (`/api/v1/payments`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Staff (secretary, Admin, head dentist: all; **regular dentist: payments on own invoices only**) | Paged cash book: `patientId`, `paymentMethod` (Cash/Card/BankTransfer), `recordedByUserId`, `fromDate`/`toDate`, `sortBy` (`paidAt` newest first, `amount`). Refunds show as negative |
| `GET /mine` | Patient | Their payments and their dependents' |

### ✅ Ready — Inventory (`/api/v1/inventory`)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Staff | Paged items: `lowStockOnly=true` (**low-stock list**), `includeInactive`, `searchTerm`, `sortBy` (`name` default, `quantity`, `updatedAt`) |
| `GET /{inventoryItemId}` | Staff | One item |
| `POST /` | Staff (**dentist too**) | Add an item — the opening quantity is written **as the first movement** in its history |
| `PUT /{inventoryItemId}` | Staff (**dentist too**) | Edit name/unit/minimum/price, and `isActive=false` = **archive** (and `true` = restore). **The quantity is not edited here** |
| `POST /{inventoryItemId}/adjustments` | Staff (dentist too: usage, damaged, stock count) | Change the quantity with one movement |
| `GET /movements` | Staff | **Stock movement history**, paged: `inventoryItemId`, `movementType`, `performedByUserId`, `fromDate`/`toDate` (newest first) |

**Inventory rules (`InventoryService`):**
- **Every quantity change = one StockMovement row**: type, change (+/−), quantity after, reason, **who** and **when**. Movements are never edited or deleted. Every change goes through one place in the code (`ApplyMovement`), so quantity = sum of movements, always (verified in the database).
- Types: `Usage` (negative), `Damaged` (negative + reason), `Adjustment` stock count (± + reason), `PurchaseReceived` is written **only** when a purchase order is received (400 if written by hand).
- The quantity never drops below 0 (422). **The dentist records every movement type** because they use the items (user's decision); adding, editing, archiving and restoring items and seeing the archive (`includeInactive=true`) is for all staff, **the dentist too** (user's decision 1 December).
- Item names are unique (409). No delete — archive: an archived item disappears from the list and from new purchase orders, and stays in the history.

### ✅ Ready — Purchase orders (`/api/v1/purchase-orders`)

**Who:** a dentist reads orders and writes a **draft with a note for the secretary** (a supply request: "gloves are running low") and edits only their own drafts. The secretary edits any draft, submits, receives and cancels. Approval is the Admin's.

| Request | Purpose |
|---|---|
| `GET /` | Paged orders: `status`, `fromDate`/`toDate`, `searchTerm` (order number), `sortBy` (`createdAt` newest first, `status`, `orderNumber`) |
| `GET /{purchaseOrderId}` | One order with its lines and total |
| `POST /` | A new Draft order numbered `PO-yyyyMMdd-0001` |
| `PUT /{purchaseOrderId}` | Replace the notes and lines — **Draft only** (422) |
| `POST /{purchaseOrderId}/status` | Submitted, Draft (send back), Ordered (Admin approval), Cancelled — **not for receiving** (400) |
| `POST /{purchaseOrderId}/receive` | **Receive a delivery**: `mode=Full` (everything remaining) or `mode=Partial` + `lines[{purchaseOrderItemId, receivedQuantity}]` (0 = not available now), `closeRemaining`, `notes` |

**Order flow:** `Draft → Submitted → Ordered → (PartiallyReceived →)* Received`; `Draft → Cancelled`; `Submitted → Draft (sent back for edits) | Cancelled`; `Ordered → Cancelled` (before anything is received). Received and Cancelled are final.
- **Submitted → Ordered = the Admin approves the spending** (secretary 403).
- Lines: active items only, quantity ≥ 1, **each item once** per order (400), at most 100 lines. Unit price = the written one or the item's current price.
- **Full or partial receiving** (a choice in the UI: radio button / dropdown) — because some items may not be available at the supplier:
  - **Full:** every line receives all of its remaining quantity → Received.
  - **Partial:** the delivered quantity is written per line (0 = not available now). Each line keeps `ReceivedQuantity` and `RemainingQuantity`.
    - If everything arrived → Received, otherwise → **PartiallyReceived**, and the rest waits for a later delivery.
    - `closeRemaining=true` → the order closes as Received and the rest counts as unavailable (not added to stock).
  - A line cannot receive more than its remaining quantity (422). Closing without receiving anything → use cancel (422). A partially received order cannot be cancelled.
  - Each delivery: for each delivered line a `PurchaseReceived` movement linked to the order number (+ the delivery note), and the item's price becomes the last purchase price. `ReceivedCost` = the cost of what actually arrived.

### ✅ Ready — Queue (`/api/v1/queue`)

**The idea:** today's queue per dentist, without numbers: the patient sees "X ahead of you" and the expected time. **No public screen** (phones are enough), and **refresh is manual** (after every button press or a refresh button, no polling and no SignalR).

| Request | Who | Purpose |
|---|---|---|
| `GET /board?dentistId=` | Staff | **The secretary's home page**: **one list** of all patients with **their dentist's name** next to each (those in rooms first, then the waiting ones by their place; "X ahead" and the wait are computed inside their dentist's queue), arrivals waiting for confirmation, today's appointments not arrived yet (by time), those finished today with their invoice, the rooms. `dentistId` is an optional filter. A dentist: own patients only (head dentist: all) |
| `GET /me` | Patient | Their status and their dependents' today: status, X ahead, wait, the room name when called, and whether they can press "I've arrived" |
| `POST /arrival` | Patient | **"I've arrived"** — from 30 minutes before the appointment until 15 after (422 outside it) → `PendingConfirmation` |
| `POST /tickets/{id}/confirm` | Staff | **✓ The secretary confirms** they are really there → they join the queue |
| `POST /tickets/{id}/leave` | Staff | **✗ / excused / left** with a reason. `cancelAppointment=true` (default) cancels the appointment; for a refusal (not in the clinic) `false` keeps the appointment and they can press again |
| `POST /check-in` | Staff | The secretary activates directly: an appointment holder who forgot (no place chosen), or a **walk-in / emergency** with `dentistId` and a place chosen by staff: `placeAfterTicketId` or `plannedTime` (neither = end of the queue) |
| `PUT /tickets/{id}/position` | Staff | Move a waiting patient (`placeAfterTicketId` or `plannedTime`). **An appointment holder is moved only with a required reason** (such as an emergency), otherwise 400; the reason, who moved them and when are saved and written to the log |
| `POST /tickets/{id}/call` | Staff | Call to an **available** room (otherwise 422) → the room becomes busy |
| `POST /tickets/{id}/start` | Staff | The patient is with the dentist |
| `POST /tickets/{id}/done` | Staff (secretary **and** dentist) | **"Done"**: leaves the queue, the room → **sterilizing**, the appointment → Completed, and the response holds today's invoice for recording the payment |
| `POST /tickets/{id}/requeue` | Staff | Called but did not come in → back to waiting and the room is freed |
| `PUT /tickets/{id}/estimate` | Dentist | **This case's length** in minutes (changes the wait of everyone after) |
| `POST /delay-notice` | Staff | **"Delay notice"**: an in-app notification to those waiting and to those with later appointments today who have not arrived |

**Ordering (`QueueRules`):**
- An appointment holder who arrived on time or up to **15 minutes** late → their place = **their appointment time**. Later than that → their place = **their arrival time** (the secretary's confirmation time, not the press time).
- Walk-in / emergency → the place chosen by the secretary or the dentist, so they do not push out appointment holders.
- A dentist's delay does not change the order. **Expected wait** = what remains of the room's current case (the dentist's estimate − the time passed) + the estimates of those ahead of you.

**Ticket statuses:** `PendingConfirmation → Waiting → Called → InService → Done`, `Called → Waiting` (requeue), any active status → `Left` (with the reason).
- **No cheating:** pressing "I've arrived" from home does not help: nobody joins the queue without the secretary's confirmation, and lateness is counted from the moment of confirmation.
- A dentist handles their own patients only (403); the secretary, the Admin and the head dentist handle everyone. Only today's queue can be changed.

### ✅ Ready — Rooms (`/api/v1/rooms`)

| Request | Who | Purpose |
|---|---|---|
| `GET /?includeInactive=` | Staff | Rooms, their status and the current dentist |
| `POST /` | Admin | A new room (unique name, 409) |
| `PUT /{roomId}` | Admin | Rename or **archive** (`isActive=false`) — not while busy |
| `POST /{roomId}/status` | Staff | **"Ready"** (sterilizing → available) or start sterilizing (available → sterilizing) |

**Room cycle:** available → **busy** (by calling only) → **sterilizing** (by the "Done" button) → available (the "Ready" button). A busy room cannot be freed by hand (422).

### ✅ Ready — Services from reception and dentist review (part of `/api/v1/invoices`)

| Request | Who | Purpose |
|---|---|---|
| `POST /` | Secretary, Admin | The secretary enters today's services (after "Done") → a `PendingReview` invoice; **the patient pays right away** |
| `GET /to-review` | Staff | Invoices waiting for review (dentist: own invoices, head dentist/Admin: all) |
| `POST /{invoiceId}/review` | The invoice's dentist, head dentist, Admin | The dentist reviews (and corrects the lines if needed), then approves → `Reviewed` |

- One invoice per patient + dentist per day (409).
- Before review the secretary can correct the lines; after it, only the dentist or Admin.
- **No duplicates:** when the dentist records the visit it is linked to the reception invoice; if they also send services → 422 "review it in the invoice".
- Visit invoices: `ReviewStatus = NotRequired`. Every invoice keeps the dentist, the appointment, who created it and who reviewed it and when.

### ✅ Ready — Notifications (`/api/v1/notifications`) — Secretary and Admin (patient: their inbox only)

| Request | Who | Purpose |
|---|---|---|
| `GET /` | Secretary, Admin | Paged notification log: `patientId`, `type`, `channel` (InApp/Sms), `status` (Scheduled/Sent/Failed/Cancelled), `fromDate`/`toDate` (newest first) |
| `POST /` | Secretary, Admin | **Manual message**: `channels` = InApp and/or Sms, now or `scheduledAt` (max 90 days) — one row per channel |
| `POST /{id}/cancel` | Secretary, Admin | Stop a scheduled notification before it is sent (a reminder or a message) |
| `GET /checkup-recall` | Secretary, Admin | **Preview** of the check-up recall: who will receive it and the total (oldest visit first) |
| `POST /checkup-recall` | Secretary, Admin | **The check-up recall button**: in-app **and** SMS to everyone in the preview |
| `GET /mine` | Patient | Their inbox and their dependents' (in-app only, newest first) |
| `GET /mine/unread-count` | Patient | Unread count (the bell icon) |
| `POST /{id}/read`, `POST /mine/read-all` | Patient | Mark as read |

**Notification rules (`NotificationService`, `NotificationRules`):**
- **Dentists do not see notifications** (user's decision); they only have "Delay notice" from the queue.
- **The check-up recall is not automatic** — a button for the secretary. It reaches those who: are not archived, whose last visit is **older than 6 months**, have no upcoming appointment, and have not received a recall in **the last 30 days** (pressing twice bothers no one). A patient who never visited the clinic is not in the list.
- **All texts are in English.**

**Background sending (`NotificationDispatcher` + `NotificationDispatchWorker`):**
- A background job in **the API only** (so no other project added later sends the same message twice) every `Notifications:DispatchIntervalSeconds` (60 seconds, 10 in development); `WorkerEnabled=false` stops it.
- Each cycle: scheduled notifications that are due (50 at most): in-app → Sent. SMS → to **the notification number at sending time** (for a child: their guardian's number) and the number used is saved.
- A failed send → retried **3 times** 5 minutes apart, then Failed with the reason. No number → Failed.
- A reminder for an appointment that was cancelled or started → **Cancelled** and not sent.
- **SMS is a test sender for now** (`LogOnlySmsSender`): it writes to the log instead of sending, with the number hidden except the last 3 digits. When a provider is chosen (Twilio or a local company) we add one class implementing `ISmsSender` and register it instead of the test one — nothing else changes.

### ✅ Ready — Statistics dashboards (`/api/v1/dashboards`)

Period: `period=Daily|Weekly|Monthly` (the week starts Saturday) or `fromDate`/`toDate` (max one year). No period = today. **Every number is computed in SQL** (`IDashboardRepository`: GROUP BY / SUM / COUNT) without loading the rows.

| Request | Who | Purpose |
|---|---|---|
| `GET /clinic` | Admin, Secretary, head dentist | **Right now** (waiting, arrivals to confirm, in rooms, rooms available/busy/sterilizing), the period's appointments by status, waiting booking requests, new patients, **patients due for a check-up recall**, invoices to review, low stock, purchase orders to approve/receive, **today's cash box** (collected by method, refunded, net), each dentist's work (completed appointments + visits) |
| `GET /dentist?dentistId=` | Dentist (self); head dentist and Admin: any dentist | Their appointments today, who is waiting for them and who is in their room, the period's appointments and visits, number of their patients, their open plans, their invoices to review, **their invoices' money**: `billedAmount` (billed in the period), `collectedAmount` (collected in the period after refunds), `outstandingAmount` (still owed on them now) |

**Who sees money (user's decision, changed 4 December):**
- **Admin and the head dentist:** everything — today's cash box, and `money` (the period's payments by method, refunded, billed, **all debts**) and each dentist's income.
- **The secretary:** **today's cash box only** (`money = null`, and dentists' income hidden).
- **A regular dentist:** only the money of their own appointments in their dashboard (billed, collected, still owed on their invoices); they cannot open the clinic dashboard or another dentist's (403).

### ✅ Phase 7.1 — API versions (Asp.Versioning 10.2)

- **The version is part of the URL:** every Controller has `[ApiVersion(ApiVersions.V1)]` and `[Route("api/v{version:apiVersion}/...")]`. The URLs did not change for the front end: `/api/v1/patients` as before.
- **Every response** has the header **`api-supported-versions: 1.0`** (and `api-deprecated-versions` when a version is retired later).
- **A version that does not exist** (`/api/v9/...`) or a URL without a version (`/api/patients`) = a route that does not exist → **404** in our error shape (`errorCode: not_found`). A visitor who is not signed in gets **401** first, so nothing is revealed about the routes.
- **An OpenAPI document per version:** `/openapi/v1.json` (development only), with real URLs `/api/v1/...` (not `{version}`). The Swagger page comes in 7.2.
- **Adding v2 later:** add `V2` to `ApiVersions`, mark the new Endpoint with `[ApiVersion(ApiVersions.V2)]`, and leave the old one working for old apps.
- **Check:** a request per Controller (17) on `/api/v1` + version behavior + the document → 27/27.

**Trying it from Visual Studio:** `Diclin.Api/Diclin.Api.http` has ready-made requests (the Admin sign-in, and the token is reused automatically). Choose the `dev` environment; the Admin's number and password go in `http-client.env.json.user` (local, ignored by Git).

### ✅ Phase 7.2 — API documentation (OpenAPI + Swagger UI)

- **The page:** `http://localhost:5009/swagger` — **development only** (user's decision). In production neither the page nor the document exists (a visitor gets 401 like any missing route).
- **The document:** `/openapi/v1.json` per version (from Asp.Versioning), with a version picker on the page.
- **Authorize button:** sign in with `POST /api/v1/auth/login`, copy the `accessToken`, click Authorize and paste it (without the word Bearer). It stays saved after a page refresh. Protected Endpoints have a lock 🔒, public ones (login, refresh, the public schedule) have none.
- **Descriptions come from the code itself** (`GenerateDocumentationFile` in Api and Application):
  - Each Endpoint's description from the `/// <summary>` in the Controller.
  - Each DTO and each of its fields from the Application project's comments (`DtoXmlCommentsSchemaTransformer`).
  - Each query parameter (pageSize, sortBy...) from its DTO field (`QueryParameterDescriptionTransformer`) — not the Endpoint text repeated.
- **Enums as text** (`Approved`, not `1`), as the API sends them.
- **Responses:** every `ProducesResponseType` shows (200, 400, 403, 404, 409, 422...) with the shared error shape.
- **Clean-up:** removed `PagingParams.SkipCount` (unused, and it showed as a fake query parameter).
- **Check:** the document, the page, the locks, the descriptions and the Enums (13/13), production without documentation (2/2), and the versions re-checked (27/27).

### ✅ Phase 8.5 — Hand-over

- **[README.md](../../README.md)** at the repository root (in English, for GitHub, with an Arabic copy [README.ar.md](../../README.ar.md)): what the project is, the layers, the requirements, **first-run steps on a new machine** (copying the settings files, generating the JWT key, running, Swagger), **a front-end connection guide** (sign-in and refresh, errors, paging, Enums, dates, CORS), Health, tests, a configuration reference, logs, and what was postponed.
- **The README steps were tried on a clean copy** of the repository with a new empty database: the API created the database, applied every migration and created the Admin, and sign-in worked.
- **A fix found while writing the front-end guide:** date-times left the API **without a `Z`** (like `2026-11-29T19:02:23`), so JavaScript read them as local time → a 3-hour difference in Jordan. A `UtcDateTimeConverter` was added for every `DateTime` field (optional ones included): they are read from the database as UTC, so they leave as `...Z`. No table changes. Every test was run again afterwards.
- **Pending decisions:** the user asked to keep everything as it is — no voiding of visits for now, the 24-hour rule on confirmed appointments only, and created/updated dates stay set in the Services.

### ✅ Phase 8.3 — Performance with a large data set (`tests/perf`)

- **The data:** `seed_large_data.sql` inserts in 5 seconds the equivalent of two years for a busy clinic: 20,000 patients, 60,000 appointments, 40,000 visits and invoices (+60,000 lines), 30,000 payments, 50,000 notifications, 10,000 stock movements. Removed with `cleanup.sql` (20 seconds).
- **The measurement:** `perf_test.py` measures 25 heavy Endpoints (a warm-up request + 5 runs, median and slowest). The bar: ≤ 300ms = OK.
- **Result: all 25 OK** — most under 50ms; the slowest are the clinic dashboard for a whole year (209ms) and search by part of an invoice number (168ms).
- **New indexes** based on SQL Server's own suggestions (migration `AddDateIndexesForDashboards`): appointments by date and by (status + date), payments by payment date, invoices by issue date and by (dentist + date). Improvement: last 30 days of payments 31ms → 6ms, monthly clinic dashboard 172 → 139ms, yearly 258 → 209ms.
- **A fix found during the review:** the invoice review status (`ReviewStatus`) was stored **as a number**, against the project rule (every status as text), because it was not added to the `StoreAsText` list. It was added, and migration `StoreInvoiceReviewStatusAsText` converts existing values (0 → NotRequired, 1 → PendingReview, 2 → Reviewed) — tried on a real row.
- **Text search** ("contains") does not use indexes, but it stays under 200ms with 20,000 patients; if the clinic grows a lot, the next step is Full-Text Search.

### ✅ Phase 8.2 — Security review

| Check | Result |
|---|---|
| **Permission of every Endpoint** (110) | A new project `Diclin.Api.Tests` reads every Controller and checks: public ones are **exactly 6** (login, refresh, logout, the public schedule, a dentist's hours and free slots), "any signed-in user" ones are **exactly 9** (after making password change staff only) (each checks ownership inside the Service), the rest have a registered role permission, and every Controller has a version. Any new Endpoint that becomes public or unprotected by mistake → **the test fails** (actually tried). |
| **Secrets in Git history** | The Admin password and the JWT key are **not in any commit**; no sensitive file was ever committed; the only committed `SecretKey` values: empty and "CHANGE-ME". |
| **Library vulnerabilities** | All seven projects: **no libraries with known vulnerabilities**. |
| **JWT hardening** | `ValidAlgorithms = HS256` only: a token without a signature (`alg: none`), with another key, with edited content or an edited expiry → 401 (tested). |
| **CORS for the front end** | `Cors:AllowedOrigins` in settings (development: `http://localhost:5500` and `http://127.0.0.1:5500` for Live Server; production: empty until the front-end address is set). GET/POST/PUT/DELETE, any header, **no cookies**, and the front end can read `api-supported-versions`. `*` is **refused at startup** (the app does not start). A site that is not allowed gets no permission. |
| **Security headers** | On every response (errors too): `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Content-Security-Policy` (except the Swagger page), `Cache-Control: no-store` on `/api`. The server is not announced (no `Server: Kestrel`). **HSTS** in production. |

- A new test suite `security` (13/13) was added to `run_all.ps1`, and the unit tests became two projects (Mapping 7/7 + permissions 5/5).

### ✅ Phase 8.1 — Tests inside the project (`tests/e2e`)

- **The 16 suites** moved from the temporary folder to `tests/e2e` in the repository, with `prep_staff.py`, `cleanup.sql` and a [README](../../tests/e2e/README.md).
- **One command runs everything** (PowerShell):
  ```powershell
  powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1
  ```
  or part of them: `-Only queue,billing -SkipBuild`.
- **What it does:** build once → for each suite: start a fresh API (resets the sign-in limit) → the test → stop the API → delete the test data. Then: a **Production** copy on port 5019 (documentation hidden, and a broken database → ready = 503), and the Mapping tests. At the end a results table, and **exit code 1** if anything failed.
- **Test data:** phones `0788xxxxxx` and items/rooms named `ZTest ...`, and `cleanup.sql` deletes only those (it does not touch the Admin, the services or the base rooms). Output of the last run is in `tests/e2e/out` (not committed).
- **No secrets in the tests:** they read the Admin's data from the local `appsettings.Development.json` and never print the password.

### ✅ Phase 7.4 — Full regression check

**Every** test of the project was run again on the system after the phase 7 changes — each suite on a freshly started API and a clean database, then its data is deleted:

| Suite | Result | | Suite | Result |
|---|---|---|---|---|
| Sign-in | 15/15 | | Invoices and payments | 37/37 |
| Patients | 27/27 | | Inventory and purchase orders | 63/63 |
| Archive | 17/17 | | Queue and rooms | 67/67 |
| Appointments | 47/47 | | Statistics dashboards | 22/22 |
| Appointment rules | 16/16 | | Notifications | 25/25 |
| Booking for dependents | 4/4 | | API versions | 27/27 |
| Staff | 29/29 | | Swagger | 13/13 |
| Visits and plans | 51/51 | | Health checks | 9/9 |

**Total: 469 passing checks** + Health with a broken database (2/2) + documentation hidden in production (2/2) + the Mapping tests (7/7). **Zero errors** in the run log for every suite, and the database clean after each one.

- The old appointment tests relied on staff accounts inserted with SQL and fixed dentist ids (1, 2): they are now created through the API and read their real ids, and the notification check goes through `/notifications` instead of SQL.
- 3 checks failed on the first run because of **assumptions in the tests**, not errors in the system: a "tomorrow" appointment falls in the next month on 30 November, and the staff test signed in 7 times in a minute (the 5-attempt limit works as it should). Both tests were fixed and passed.

### ✅ Phase 7.3 — System health checks

| URL | Who | What it checks | Response |
|---|---|---|---|
| `GET /health/live` | Everyone | Is the app running? (checks nothing else) | `{"status":"Healthy"}` |
| `GET /health/ready` | Everyone | Can it serve requests? (the database answers) | `{"status":"Healthy"}` or **503** `Unhealthy` |
| `GET /health/details` | **Admin only** | Every check: the database + the notification job, each check's time, a short description | Full report |

- **Public URLs show the status only** — no check names, timings or messages (no details for strangers). Even the Admin report has no exception text or stack trace (the details are in the log).
- **Codes:** Healthy and Degraded → 200, Unhealthy → 503 (what hosting and monitoring tools expect).
- **Database check** (`AddDbContextCheck<ClinicDbContext>`, tag `ready`).
- **Notification job check** (`NotificationWorkerHealthCheck`): each cycle of the job records its time in `NotificationWorkerStatus`. The last successful cycle within 3 intervals → Healthy; more → **Degraded** (reminders may be late, but the API works); the job turned off in settings → Healthy with "disabled".
- **A fix in the background job:** with more than 50 due notifications it waited for the next minute instead of sending the next batch at once (`continue` inside `do-while`) — fixed.
- The URLs are not versioned and do not appear in Swagger.
- **Check:** the healthy state and permissions (9/9), and running a copy with a broken database: live = 200 and ready = 503 (2/2).

### ✅ Phase 6 finished

Every business module is ready. **Phase 7 finished:** ✅ 7.1 Versioning ✅ 7.2 Swagger ✅ 7.3 Health checks ✅ 7.4 Full check. Next: phase 8.

---

**To come back to later (user's request — agreed and not built):** inventory additions:
1. Low-stock and near-expiry alerts **inside the inventory page only** (no notification).
2. **Suppliers:** managed by the Admin and the secretary, archive not delete, a supplier is required when submitting a purchase order, and an optional default supplier per item.
3. **Expiry dates per batch** (an item "has an expiry date", use the nearest expiry first — FEFO, alerts for expired items and those expiring within 30 days).
4. **A materials recipe per service** set by the Admin, deducted automatically when a visit is recorded; the dentist edits it before saving and corrects it later, **without gloves** (counted by hand per box), and the visit is not blocked if stock is short (what exists is deducted + a warning).

**Postponed by the user's decision (when real use starts):** advance payments/deposits — a prepaid balance for the patient, deducted automatically from their next visits' invoices.

---

**System language:** every text the user sees or is sent is in English (error messages, notifications, appointment and delay messages — `AppointmentMessages`, `QueueMessages`). The front end adds an Arabic option. This file has an Arabic copy in [docs/ar](../ar/BACKEND_MAP.md).

---

## 8. Code rules

1. **Every Controller** starts with a `<summary>` explaining its purpose, its route and each Endpoint in it, then a **value reference** block:
   ```csharp
   // ───── Value reference ─────
   // appointmentId     = the appointment id from the URL
   // savedAppointment  = the final appointment after saving (returned to the client)
   ```
2. **Clear names** that show their use: `savedAppointment`, not `x`; `pagedPatients`, not `list`.
3. **Every Service** throws the right `AppException` and never returns `null` for errors.
4. **Every write** ends with `IUnitOfWork.SaveChangesAsync` once.
5. **Large lists** use `PagingParams` + `PagedResult<T>`.
6. **Secrets** never go into Git.

---

## 9. Running

| Command | Purpose |
|---|---|
| `dotnet run --project diclin/Diclin.Api` | Run the API on `http://localhost:5009` — documentation page: `/swagger` |
| `dotnet test diclin/Diclin.Application.Tests` | Mapping tests |
| `powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1` | **Every end-to-end test** (16 suites + production + unit) |
| `dotnet ef migrations add <Name> --project diclin/Diclin.Infrastructure --startup-project diclin/Diclin.Api --output-dir Data/Migrations` | A new migration |
| `sqllocaldb stop MSSQLLocalDB -k` then `sqllocaldb start MSSQLLocalDB` | If LocalDB hangs (SQL error 121) |

**First run on a new machine:** copy `appsettings.Development.example.json` to `appsettings.Development.json` in `Diclin.Api` and fill in `SeedAdmin` and `Jwt:SecretKey` (at least 32 characters). Your front-end address (if it is not Live Server on 5500) goes in `Cors:AllowedOrigins`.
