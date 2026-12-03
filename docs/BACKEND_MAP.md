# خريطة الباك اند — Diclin

> مرجع واحد لهيكل المشروع: أين يوجد كل شيء، كيف يمر الطلب بين الطبقات، ومن يستطيع استدعاء ماذا.
> حدّث هذا الملف مع كل وحدة جديدة.

**الحالة:** ✅ **الباك اند مكتمل** — المراحل 1–8 منتهية (30 نوفمبر 2026). التشغيل على جهاز جديد والربط مع الواجهة: [README.md](../README.md). المؤجَّل بقرار المستخدم في آخر هذا الملف.

---

## 1. الطبقات واتجاه الاعتماد

```
            ┌──────────────┐        ┌──────────────┐
            │  Diclin.Api  │        │  Diclin.Web  │   ← العرض: REST API  /  بوابات MVC
            └──────┬───────┘        └──────┬───────┘
                   │  يستدعي الـ Services فقط │
                   ▼                        ▼
            ┌─────────────────────────────────────┐
            │         Diclin.Application          │   ← DTOs، Services، واجهات، Mapping، استثناءات
            └──────────────┬──────────────────────┘
                           │ يعرّف الواجهات (IUserRepository...)
            ┌──────────────┴──────────────┐
            │    Diclin.Infrastructure    │   ← EF Core، Repositories، JWT، تشفير كلمات المرور
            └──────────────┬──────────────┘
                           ▼
            ┌─────────────────────────────┐
            │        Diclin.Domain        │   ← Entities + Enums (لا يعتمد على أي شيء)
            └─────────────────────────────┘
```

| القاعدة | السبب |
|---|---|
| الـ Controller لا يلمس `DbContext` ولا الـ Repository | كل منطق العمل في الـ Service، فيُختبر ويُعاد استخدامه من الـ API والـ MVC |
| الـ Application لا يعرف EF Core ولا HTTP | يمكن تغيير قاعدة البيانات أو الواجهة بدون لمس القواعد |
| الـ Service لا يرجع Entity أبداً، بل DTO | لا تخرج بيانات حساسة (مثل `PasswordHash`) بالخطأ |
| الأخطاء تُرمى كاستثناءات، لا `try/catch` في الـ Controllers | معالجة مركزية واحدة (القسم 4) |

---

## 2. خريطة المجلدات

```
diclin/
├── Diclin.Domain/
│   ├── Common/          BaseEntity (Id)، ValidationRules
│   ├── Entities/        21 جدول (User, Patient, Appointment, PatientPayment, StockMovement, ...)
│   └── Enums/           كل الـ Enums (تُخزَّن نصاً في قاعدة البيانات)
│
├── Diclin.Application/
│   ├── Common/
│   │   ├── Exceptions/  AppException وأنواعه الستة
│   │   ├── Paging/      PagingParams، PagedResult، PagedQuery، SortExtensions، FilterExpressions
│   │   └── Security/    JwtSettings، ClinicClaimTypes
│   ├── DTOs/            ملف لكل وحدة
│   ├── Interfaces/
│   │   ├── Persistence/ IGenericRepository، IUnitOfWork، IUserRepository، IRefreshTokenRepository، IPatientRepository، IDentistRepository، IAppointmentRepository، ITreatmentRepository، ITreatmentPlanRepository، IInvoiceRepository، IPurchaseOrderRepository، IQueueTicketRepository، IDentalRoomRepository، INotificationRepository، IDashboardRepository
│   │   └── Security/    IJwtTokenGenerator، IRefreshTokenFactory، IPasswordHasher، ICurrentUser
│   ├── Mapping/         AutoMapper Profile لكل وحدة (القسم 6)
│   ├── Services/        Service لكل وحدة: Auth/، Patients/، Appointments/ (+ BookingRules: كل أرقام الحجز)، Staff/، Treatments/ (الزيارات والخطط)، Billing/ (قائمة الخدمات، الفواتير والدفعات)، Inventory/ (المخزون وطلبات الشراء)، Queue/ (الطابور والغرف + QueueRules: كل أرقام الطابور)، Notifications/ (الإشعارات + NotificationRules، NotificationDispatcher)، Dashboards/ (لوحات الإحصائيات)
│   └── DependencyInjection.cs   AddApplication، AddJwtAuthService
│
├── Diclin.Infrastructure/
│   ├── Data/            ClinicDbContext، Configurations/، Migrations/، DbSeeder
│   ├── Repositories/    GenericRepository، UnitOfWork، Repositories الوحدات
│   ├── Security/        JwtTokenGenerator، RefreshTokenFactory، PasswordHasherService، CurrentUserService
│   └── DependencyInjection.cs   AddInfrastructure، AddJwtTokens، InitializeDatabaseAsync
│
├── Diclin.Api/
│   ├── Controllers/     Controller لكل وحدة
│   ├── ErrorHandling/   GlobalExceptionHandler، ErrorStatusCodes، ProblemDetailsSetup
│   ├── Security/        JwtAuthenticationSetup، AuthorizationPolicies، CorsSetup، SecurityHeadersMiddleware
│   ├── Versioning/      ApiVersioningSetup، ApiVersions (إصدارات الـ API)
│   ├── OpenApi/         OpenApiSetup (Swagger UI + زر Authorize)، شرح الـ DTOs ومعاملات البحث من تعليقات XML
│   ├── HealthChecks/    HealthEndpoints (/health/live، /health/ready، /health/details)
│   ├── Diclin.Api.http  طلبات جاهزة للتجربة من Visual Studio (+ http-client.env.json)
│   └── Program.cs
│
├── Diclin.Web/          بوابات MVC (Areas: Admin, Dentist, Secretary, Patient)
├── Diclin.Application.Tests/   اختبارات الـ Mapping
└── Diclin.Api.Tests/           تدقيق صلاحيات كل Endpoint (بدون تشغيل خادم)

tests/e2e/               (في جذر المستودع) 17 مجموعة اختبار شاملة + run_all.ps1 (أمر واحد) + cleanup.sql
tests/perf/              بيانات كبيرة (seed_large_data.sql) + قياس سرعة الـ Endpoints الثقيلة (perf_test.py)
```

---

## 3. رحلة الطلب (مثال: تسجيل الدخول)

```
POST /api/v1/auth/login  { phoneNumber, password }
  │
  ├─ GlobalExceptionHandler      يلتقط أي خطأ في كل ما يلي
  ├─ Serilog request logging     سطر سجل لكل طلب
  ├─ Authentication (JWT)        يقرأ "Authorization: Bearer ..." إن وُجد
  ├─ Authorization               [AllowAnonymous] هنا؛ باقي الـ Endpoints تتطلب دخول
  ├─ Rate limiter                5 محاولات/دقيقة لكل IP
  ├─ [ApiController] validation  LoginDto غير صالح → 400 تلقائياً
  │
  ▼
AuthController.Login          يستقبل ويرجع فقط
  ▼
AuthService.LoginAsync        القواعد: التحقق من كلمة المرور، إصدار التوكنات
  ├─ IUserRepository           ← UserRepository (EF Core)
  ├─ IPasswordHasher           ← PasswordHasherService
  ├─ IJwtTokenGenerator        ← JwtTokenGenerator
  ├─ IRefreshTokenRepository   ← RefreshTokenRepository
  ├─ IMapper                   User → CurrentUserDto
  └─ IUnitOfWork.SaveChanges   حفظ واحد في النهاية
  ▼
200 AuthResponseDto
```

---

## 4. الأخطاء — شكل موحّد لكل رد خطأ

```json
{ "status": 404, "title": "Not found", "detail": "...", "instance": "/api/v1/...",
  "errorCode": "not_found", "traceId": "f7164591...", "errors": { "Field": ["..."] } }
```

| الاستثناء (Application) | HTTP | errorCode | متى |
|---|---|---|---|
| `ValidationException` | 400 | `validation_failed` | إدخال غير صالح (يشمل أخطاء الـ DTO التلقائية) |
| `UnauthorizedException` | 401 | `unauthorized` | غير مسجّل أو بيانات دخول خاطئة |
| `ForbiddenException` | 403 | `forbidden` | مسجّل لكن لا يملك الصلاحية لهذا السجل |
| `NotFoundException` | 404 | `not_found` | السجل غير موجود |
| `ConflictException` | 409 | `conflict` | تعارض مع بيانات موجودة (رقم هاتف مكرر...) |
| `BusinessRuleException` | 422 | `business_rule_violation` | قاعدة في العيادة تمنع العملية |
| — | 429 | `too_many_requests` | تجاوز حد محاولات الدخول |
| أي خطأ آخر | 500 | `server_error` | رسالة عامة فقط؛ التفاصيل في `Logs/` مع نفس الـ `traceId` |

**السجلات:** `Diclin.Api/Logs/diclin-api-YYYYMMDD.log` و`Diclin.Web/Logs/...` — ملف يومي، آخر 14 يوماً، غير مرفوع على Git.

---

## 5. الأمان

| البند | القيمة |
|---|---|
| تسجيل الدخول | رقم الهاتف + كلمة المرور، لكل الأدوار |
| Access token | JWT، 15 دقيقة، HMAC-SHA256 |
| Refresh token | 64 بايت عشوائي، ساعة، يتجدد مع كل refresh (rotation)، يُخزَّن الـ hash فقط |
| إعادة استخدام refresh قديم | تُلغى كل جلسات المستخدم |
| تغيير كلمة المرور / الخروج | تُلغى الجلسات |
| الافتراضي | **كل Endpoint يتطلب دخول** إلا ما عليه `[AllowAnonymous]` |
| مسموح بدون دخول | login، refresh، logout، جدول المواعيد العام (بلا بيانات مرضى)، health checks |
| الأسرار | `Jwt:SecretKey` و`SeedAdmin` في `appsettings.Development.json` فقط (غير مرفوع) |

**Claims في التوكن:** `sub` (رقم المستخدم)، `name`، `role`، `dentist_id`، `is_head_dentist`، `secretary_id`، `patient_id`.

**السياسات (`AuthorizationPolicies`):**

| السياسة | الأدوار |
|---|---|
| `AdminOnly` | Admin |
| `DentistOnly` | Dentist |
| `SecretaryOrAdmin` | Secretary, Admin |
| `DentistOrSecretary` | Dentist, Secretary |
| `StaffOnly` | Admin, Dentist, Secretary |
| `PatientOnly` | Patient |

**قواعد رؤية المواعيد (تُطبَّق في المرحلة 6 عبر `ICurrentUser`):**
- الطبيب يرى مواعيده فقط.
- الطبيب المسؤول (`IsHeadDentist`) يرى مواعيد كل الأطباء.
- السكرتيرة ترى كل الأطباء ويمكنها اختيار طبيب معيّن.
- المريض يرى مواعيده فقط.
- الزائر يرى الجدول العام فقط (وقت + طبيب + محجوز/متاح).

---

## 6. الـ Mapping (AutoMapper 15.1.4)

كل ملف في `Diclin.Application/Mapping/` يبدأ بقائمة تحويلاته وما يُترك للـ Service عمداً.
`MappingProfilesTests.AllProfiles_AreValid` يفشل إذا بقي أي حقل بلا مصدر أو أُهمل حقل إدخال.

| Profile | قراءة (Entity → DTO) | كتابة (DTO → Entity) | يُترك للـ Service |
|---|---|---|---|
| `UserMappingProfile` | User → UserDto، StaffUserDto، CurrentUserDto | CreateUserDto، UpdateUserDto → User | PasswordHash، الدور، التفعيل، ملف الطبيب/السكرتيرة |
| `StaffMappingProfile` | Dentist → DentistDto، DentistScheduleDto؛ Secretary → SecretaryDto؛ DentistWorkingHours → WorkingDayDto | WorkingDayDto → DentistWorkingHours؛ SetHeadDentistDto → Dentist | — |
| `PatientMappingProfile` | Patient → PatientDto، PatientDetailsDto | Create/UpdatePatientDto → User + Patient | Password، NotificationPhoneNumber، Role |
| `AppointmentMappingProfile` | Appointment → AppointmentDto، PublicScheduleSlotDto | Request/Create/UpdateAppointmentDto → Appointment | EndTime لطلبات المريض، PatientId، تغيير الحالة |
| `TreatmentMappingProfile` | Treatment → TreatmentDto؛ TreatmentPlan → TreatmentPlanDto | Create/UpdateTreatmentDto، Create/UpdateTreatmentPlanDto | DentistId، بنود الفاتورة، ربط الخطة عند التعديل، الحالة و CompletedAt |
| `BillingMappingProfile` | Service، PatientInvoice (ملخص + تفاصيل)، PatientInvoiceItem، PatientPayment | Create/UpdateServiceDto، CreatePatientInvoiceItemDto، RecordPaymentDto | السعر الافتراضي، المجاميع، PaymentStatus، من سجّل الدفعة |
| `InventoryMappingProfile` | InventoryItem، StockMovement، PurchaseOrder، PurchaseOrderItem | Create/UpdateInventoryItemDto، AdjustStockDto، Create/UpdatePurchaseOrderDto، CreatePurchaseOrderItemDto | بنود الطلب وأسعارها، تغيير الحالة (ChangePurchaseOrderStatusDto)، الكمية (حركات فقط)، QuantityAfter |
| `QueueMappingProfile` | QueueTicket → QueueTicketDto؛ DentalRoom → DentalRoomDto | CreateDentalRoomDto، UpdateDentalRoomDto | PeopleAhead، الانتظار المتوقع، فاتورة التذكرة، حالة الغرفة، لوحة الدور |
| `NotificationMappingProfile` | Notification → NotificationDto | CreateNotificationDto | ScheduledAt، رقم الإرسال، الحالة |

**DTOs تُحسب في الـ Service ولا تُحوَّل:** `AvailableSlotDto`، لوحات الإحصائيات، `QueueDisplayDto`، `DentistQueueSummaryDto`، `MyQueueStatusDto`، `CheckInQrDto`، `AuthResponseDto`.

---

## 7. الـ Endpoints

### ✅ جاهز — Auth (`/api/v1/auth`)

| الطلب | الدخول | الوظيفة |
|---|---|---|
| `POST login` | بدون | رقم الهاتف + كلمة المرور → توكنين |
| `POST refresh` | بدون | توكنين جديدين، القديم يتوقف |
| `POST logout` | بدون | إنهاء هذه الجلسة |
| `POST change-password` | **الطاقم فقط** | تغيير كلمة المرور + إنهاء كل الجلسات. **المريض لا يغيّر كلمة مروره** (403): يطلبها من الاستقبال |
| `GET me` | مطلوب | المستخدم الحالي |

### ✅ جاهز — المرضى (`/api/v1/patients`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Staff | قائمة المرضى **النشطين** مقسّمة: `pageNumber`، `pageSize` (حد أقصى 50)، `searchTerm` (كل كلمة تطابق جزءاً من الاسم أو الهاتف)، `name`، `phoneNumber`، `sortBy` (`firstName` افتراضي، `lastName`، `dateOfBirth`، `createdAt`)، `sortDescending` |
| `GET /{patientId}` | Staff أو المريض | ملف المريض الكامل؛ المريض يفتح ملفه أو ملف من هو وليّ أمره فقط (وإلا 403) |
| `GET /me` | Patient | ملف المريض المسجّل |
| `GET /me/family` | Patient | **قائمة "احجز لـ"**: اسمي أولاً ثم أبنائي النشطون (للـ Dropdown في نموذج طلب الموعد) |
| `GET /archive` | Staff (طبيب، سكرتيرة، Admin) | قائمة **الأرشيف** بنفس خيارات البحث (+ `sortBy=archivedAt`) |
| `POST /{patientId}/archive` | Secretary/Admin | نقل إلى الأرشيف مع سبب اختياري |
| `POST /{patientId}/restore` | Secretary/Admin | إرجاع من الأرشيف |
| `POST /` | Secretary/Admin | تسجيل مريض → 201 |
| `PUT /{patientId}` | Secretary/Admin | تعديل البيانات الشخصية والطبية |
| `POST /{patientId}/login` | Secretary/Admin | تفعيل دخول المريض (هاتف + كلمة مرور) |
| `PUT /{patientId}/password` | Secretary/Admin | **كلمة مرور جديدة للمريض** (بطلب منه في الاستقبال أو بالهاتف): كلمة قوية، وتنتهي كل جلسات المريض المفتوحة. مريض بلا دخول ← استخدم تفعيل الدخول (422)؛ مؤرشف ← استرجعه أولاً (422) |
| `PUT /{patientId}/guardian` | Secretary/Admin | ربط المريض بوليّ أمر |
| `PUT /{patientId}/notification-phone` | Secretary/Admin | رقم إشعارات خاص أو العودة للافتراضي |

**قواعد المرضى (`PatientService`):**
- البالغ (18+) يحتاج رقم هاتف للدخول؛ القاصر يحتاج وليّ أمر ويمكن أن يكون بلا رقم.
- رقم **الدخول** لحساب واحد فقط (409). رقم **الإشعارات** يمكن أن يتكرر (مثلاً وليّ الأمر وأبناؤه).
- وليّ الأمر مريض بالغ آخر (422 إن كان قاصراً).
- رقم الإشعارات: الرقم الخاص إن وُجد، وإلا البالغ ← رقمه، القاصر ← رقم إشعارات وليّ أمره. إذا تغيّر رقم وليّ الأمر يتبعه التابعون تلقائياً.
- لا يمكن حذف رقم الدخول لمريض لديه كلمة مرور.
- **لا حذف للمرضى — أرشيف بدلاً منه** (`Patient.IsArchived` + فهرس):
  - المؤرشف يختفي من القائمة والبحث العاديين، يظهر في `/archive`، وملفه يبقى كاملاً للطاقم.
  - لا يستطيع الدخول، وتُنهى جلساته فوراً. لا يمكن تعديله أو اختياره وليّ أمر حتى يُستعاد.
  - لا يُؤرشف من لديه مواعيد قادمة (Pending/Approved) أو أبناء نشطون (422).
  - السبب: الأرشيف في نفس الجدول لأن المريض مرتبط بالمواعيد والزيارات والفواتير والدفعات؛ نقله لجداول أخرى يكسر هذه الروابط.

### ✅ جاهز — المواعيد (`/api/v1/appointments`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /today?dentistId=` | Staff | **مواعيد اليوم كاملة بدون Paging**، من أول موعد لآخر موعد |
| `GET /` | Staff | قائمة مقسّمة: `period=Daily\|Weekly\|Monthly` أو `fromDate`/`toDate` (حد 366 يوماً)، `dentistId`، `patientId`، `status`، `patientName`، `sortBy` (`date` افتراضي، `patientName`، `dentistName`، `status`، `createdAt`) |
| `GET /mine` | Patient | مواعيده ومواعيد أبنائه (نفس الفلاتر) |
| `GET /{appointmentId}` | مسجّل | موعد واحد إن كان مسموحاً له رؤيته |
| `POST /requests` | Patient | طلب موعد ← **Pending**؛ `patientId` = الاختيار من `GET /patients/me/family` (فارغ = لنفسه). الخادم يتحقق دائماً من الأبوّة (403) حتى لو عُدّل الطلب يدوياً |
| `POST /` | Staff | حجز مباشر ← Approved (أو Pending) |
| `PUT /{appointmentId}` | Staff | نقل/تعديل موعد Pending أو Approved |
| `POST /{appointmentId}/status` | مسجّل | موافقة / رفض / إلغاء / إنهاء (المريض: إلغاء فقط، **بسبب إلزامي**، والموعد المؤكد قبل **24 ساعة** على الأقل) |

**مسار الحالات:** `Pending → Approved | Rejected (سبب إلزامي) | Cancelled` ، `Approved → Completed (من يوم الموعد) | Cancelled`. غير ذلك ← 422.

**قواعد الحجز (`AppointmentService` + `BookingRules`):**
- الطبيب نشط ولديه دوام لذلك اليوم، والموعد داخل الدوام. المريض غير مؤرشف. التاريخ من اليوم حتى 90 يوماً.
- **لا تداخل أبداً:** لا يمكن أن يكون للطبيب موعدان (Pending/Approved/Completed) في نفس الوقت — يُفحص في طلب المريض وحجز الطاقم والتعديل (409). الموعد الملغى/المرفوض يحرّر وقته.
- **خارج الدوام ممنوع للجميع** بما فيهم السكرتيرة (422) — لذلك لا داعي لتقييد وقت دخول السكرتيرة.
- طلب المريض: لنفسه أو لابنه القاصر، يبدأ بعد 30 دقيقة على الأقل، مدته = مدة موعد الطبيب، حد 3 طلبات معلّقة **لكل مريض**.
- إلغاء المريض: السبب إلزامي؛ الموعد المؤكد فقط قبل 24 ساعة (`BookingRules.PatientCancelNotice`)، بعدها عبر العيادة.
- الأسبوع يبدأ السبت (`BookingRules.WeekStartDay`).
- **الإشعارات:** الموافقة ← رسالة داخل التطبيق + تذكير SMS قبل 24 ساعة وقبل ساعة (إن كان الوقت لم يمضِ). الرفض ← رسالة. الإلغاء/الرفض/الإنهاء/النقل ← حذف التذكيرات غير المرسلة (والنقل يعيد جدولتها). النصوص في `AppointmentMessages.cs`.

### ✅ جاهز — الأطباء ودوامهم (`/api/v1/dentists`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | مسجّل | الأطباء النشطون |
| `GET /{dentistId}/working-hours` | **بدون دخول** | دوام الطبيب الأسبوعي (اليوم غير الموجود = عطلة) |
| `GET /{dentistId}/available-slots?date=` | **بدون دخول** | المواعيد الفارغة في يوم |
| `GET /me/working-hours` | Dentist | دوامي |
| `PUT /me/working-hours` | Dentist | حفظ الدوام الأسبوعي كاملاً + مدة الموعد (10–240 دقيقة) |

### ✅ جاهز — الجدول العام (`/api/v1/schedule`) — بدون دخول

`GET /?dentistId=&fromDate=&toDate=` ← كل فترات أيام الدوام مع `isBooked`، افتراضياً 7 أيام، حد أقصى 31 يوماً. **لا يحتوي أي بيانات مرضى** (مختبر).

### ✅ جاهز — الطاقم (`/api/v1/users`) — Admin فقط

| الطلب | الوظيفة |
|---|---|
| `GET /` | قائمة الطاقم المقسّمة: `role` (Admin/Dentist/Secretary)، `isActive`، `searchTerm` (اسم أو هاتف)، `sortBy` (`firstName` افتراضي، `lastName`، `role`، `createdAt`) |
| `GET /{userId}` | حساب واحد مع ملفه (تخصص الطبيب، رقم الترخيص، طبيب مسؤول / تاريخ تعيين السكرتيرة) |
| `POST /` | إنشاء حساب طاقم → 201 (يُنشأ ملف Dentist أو Secretary تلقائياً) |
| `PUT /{userId}` | تعديل الاسم، البريد، رقم الدخول، بيانات الملف، وكلمة مرور جديدة اختيارية (تُنهي كل جلساته) |
| `POST /{userId}/deactivate` | تعطيل الحساب (لا يدخل، تُنهى جلساته) |
| `POST /{userId}/activate` | إعادة التفعيل |
| `PUT /api/v1/dentists/{dentistId}/head-dentist` | تعيين/إلغاء **الطبيب المسؤول** |

**قواعد الطاقم (`StaffService`):**
- المرضى لا يُنشؤون هنا (400) ولا يظهرون في القائمة (404) — مكانهم `/patients`.
- **الدور ثابت بعد الإنشاء** (تحويل طبيب لسكرتيرة يترك مواعيده وزياراته في المكان الخطأ — أنشئ حساباً جديداً).
- رقم الدخول لحساب واحد فقط (409). كلمة المرور قوية (8+، كبير، صغير، رقم، رمز).
- **لا حذف للطاقم — تعطيل** (المواعيد والزيارات والدفعات مرتبطة بهم). لا يمكنك تعطيل نفسك (لذلك يبقى Admin واحد على الأقل دائماً)، ولا تعطيل طبيب لديه مواعيد قادمة (422). الطبيب المعطّل يختفي من قائمة الحجز.
- يمكن أن يكون أكثر من طبيب مسؤول؛ فقط الطبيب النشط. التغيير يصل لتوكن الطبيب عند التجديد التالي (15 دقيقة كحد أقصى).

### ✅ جاهز — الزيارات (`/api/v1/treatments`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Staff | زيارات مقسّمة: `patientId`، `dentistId`، `treatmentPlanId`، `fromDate`/`toDate` (حد 366 يوماً)، `sortBy` (`visitDate` — الأحدث أولاً افتراضياً، `patientName`، `dentistName`) |
| `GET /mine` | المريض | زياراته وزيارات من هو وليّ أمرهم |
| `GET /{treatmentId}` | مسجّل دخول | زيارة واحدة مع الخدمات (بنود فاتورتها)؛ المريض: لنفسه/لتابعيه فقط (403) |
| `POST /` | الطبيب | تسجيل زيارة ← 201 |
| `PUT /{treatmentId}` | الطبيب كاتبها أو الطبيب المسؤول | تعديل التشخيص والملاحظات وربط الخطة (المسؤول يصحّح السجل إذا غادر الطبيب العيادة) |

**سير تسجيل الزيارة (`TreatmentService.CreateAsync`) بالترتيب:**
1. الطبيب من التوكن (`dentist_id`) — لا يُرسل من الواجهة. غير الطبيب ← 403.
2. المريض موجود (404) وغير مؤرشف (422).
3. الموعد (اختياري؛ فارغ = حالة طارئة/بدون موعد): لنفس المريض (400)، لنفس الطبيب (403)، Approved أو Completed، يومه اليوم أو قبله (422)، وليس له زيارة مسجلة (409 — زيارة واحدة لكل موعد).
4. الخطة (اختيارية): لنفس المريض (400) وغير ملغاة (422). الخطة المكتملة تقبل **زيارات المتابعة الدورية** وتبقى Completed.
5. الخدمات: كل بند = خدمة **فعّالة** + رقم السن (حد 50 بنداً). السعر = سعر القائمة الآن، أو سعر يكتبه الطبيب (خصم مثلاً).
6. الحفظ في **عملية واحدة** (`SaveChangesAsync` مرة واحدة — إما يُحفظ كل شيء أو لا شيء):
   - صف الزيارة (`VisitDate` = الآن UTC).
   - الموعد Approved ← **Completed** وتُحذف تذكيراته غير المرسلة.
   - الخطة Planned ← **InProgress**.
   - إذا وُجدت خدمات: **فاتورة** واحدة رقمها `INV-yyyyMMdd-0001` (تسلسل يومي)، المجموع = مجموع البنود، المدفوع 0، الحالة Unpaid. بدون خدمات ← بدون فاتورة.
7. بنود الفاتورة لا تُعدّل من الزيارة؛ تصحيحها من `/invoices/{id}/items` (طبيب الزيارة أو Admin). تغيير سعر الخدمة لاحقاً لا يغيّر الفواتير القديمة (كل بند يحفظ سعره).
- **القراءة:** كل الأطباء والسكرتيرة يقرؤون كل الزيارات (السجل الطبي يلزم من يعالج المريض) — قيد "الطبيب يرى مواعيده فقط" خاص بالجدول. ملف المؤرشف يُقرأ ولا تُضاف له زيارات.
- **مال زيارة طبيب آخر (قرار المستخدم 4 ديسمبر):** الطبيب العادي يرى خدمات زيارة غيره وأسنانها، لكن `invoiceId` و`invoiceTotal` وأسعار البنود (`price`) تأتي `null`. الطبيب الرئيسي والسكرتيرة والـ Admin والمريض يرون كل شيء.
- **لا حذف للزيارات** — جزء من السجل الطبي والمالي.

### ✅ جاهز — خطط العلاج (`/api/v1/treatment-plans`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Staff | خطط مقسّمة: `patientId`، `dentistId`، `status`، `sortBy` (`createdAt` — الأحدث أولاً، `title`، `status`، `estimatedCost`) |
| `GET /mine` | المريض | خططه وخطط تابعيه |
| `GET /{treatmentPlanId}` | مسجّل دخول | خطة واحدة (المريض: لنفسه/تابعيه) — زياراتها: `GET /treatments?treatmentPlanId=` |
| `POST /` | الطبيب | خطة جديدة ← Planned. التكلفة 0 + خدمة مختارة ← التكلفة = سعر الخدمة |
| `PUT /{treatmentPlanId}` | الطبيب منشئها أو الطبيب المسؤول | تعديل + تقديم الحالة |

**حالات الخطة:** `Planned → InProgress | Completed | Cancelled` ، `InProgress → Completed | Cancelled`. لا رجوع للخلف (422). Completed/Cancelled = خطة مغلقة للتعديل (422). المكتملة تقبل زيارات متابعة؛ الملغاة لا تقبل زيارات. علاج جديد = خطة جديدة. Completed يضع `CompletedAt`. أول زيارة تنقل Planned ← InProgress تلقائياً.

### ✅ جاهز — قائمة الخدمات والأسعار (`/api/v1/services`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /?includeInactive=false` | Staff | الخدمات مرتبة بالاسم (قائمة صغيرة بدون Paging) |
| `GET /{serviceId}` | Staff | خدمة واحدة |
| `POST /` | Admin | إضافة خدمة — الاسم فريد (409) |
| `PUT /{serviceId}` | Admin | تعديل الاسم/السعر، أو `isActive=false` لإيقافها (لا حذف — بنود الفواتير القديمة تشير إليها) |

### ✅ جاهز — الفواتير (`/api/v1/invoices`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Staff (**الطبيب العادي: فواتيره فقط**) | فواتير مقسّمة: `patientId`، `paymentStatus` (Unpaid/PartiallyPaid/Paid)، `hasBalance=true` (عليها مبلغ)، `fromDate`/`toDate`، `searchTerm` (رقم الفاتورة أو اسم المريض)، `sortBy` (`issueDate` الأحدث أولاً، `totalAmount`، `remainingAmount`، `patientName`) |
| `GET /mine` | المريض | فواتيره وفواتير تابعيه |
| `GET /balance?patientId=` | مسجّل دخول | **رصيد ملف المريض**: المفوتر، المدفوع، المتبقي، عدد الفواتير المفتوحة (المريض: بدون id = نفسه، أو id تابع؛ **الطبيب العادي: محسوب على فواتيره فقط**) |
| `GET /{invoiceId}` | مسجّل دخول | الفاتورة مع البنود وسجل الدفعات (**الطبيب العادي: فواتيره فقط، غيرها 403**) |
| `POST /{invoiceId}/payments` | Secretary، Admin | تسجيل دفعة كاملة أو جزئية |
| `POST /{invoiceId}/refunds` | Admin | استرجاع مبلغ / تصحيح دفعة خاطئة (السبب إجباري) |
| `POST /{invoiceId}/items` | طبيب الزيارة، Admin | إضافة بند منسي |
| `DELETE /{invoiceId}/items/{itemId}` | طبيب الزيارة، Admin | حذف بند خاطئ |

**قواعد الفواتير (`BillingService`):**
- الفاتورة تُنشأ فقط عند تسجيل زيارة فيها خدمات. لا حذف للفواتير.
- **الدفعة:** أكبر من 0 (400) ولا تتجاوز المتبقي (422 — لا دفع زائد). كل دفعة صف مستقل: المبلغ، الطريقة، الوقت، **من سجّلها**، مربوط بالفاتورة **وبملف المريض**.
- **الدفعات لا تُعدّل ولا تُحذف.** الخطأ يصحّحه الـ Admin بـ **استرجاع** = صف دفعة **سالب** مع سبب، لا يتجاوز المدفوع. فيبقى السجل كاملاً (من دفع، ومن صحّح، ولماذا).
- **تصحيح البنود:** طبيب الزيارة أو Admin فقط (السكرتيرة والأطباء الآخرون 403). لا يمكن أن يصبح المجموع أقل من المدفوع (422 — استرجع أولاً)، وتبقى الفاتورة ببند واحد على الأقل.
- **إعادة الحساب بعد كل تغيير** من الصفوف نفسها، لا من أرقام ترسلها الواجهة: المجموع = مجموع البنود، المدفوع = مجموع الدفعات، الحالة Unpaid/PartiallyPaid/Paid، `PaidAt` = لحظة اكتمال الدفع (تُمسح إذا رجعت جزئية).
- المريض المؤرشف: فواتيره تُقرأ وتُدفع (تحصيل الديون القديمة).
- **من يقرأ المال (قرار المستخدم 4 ديسمبر):** السكرتيرة والـ Admin و**الطبيب الرئيسي** يقرؤون كل الفواتير والأرصدة والدفعات. **الطبيب العادي** يقرأ مال عمله فقط: الفواتير التي `DentistId` فيها هو (القائمة، الصفحة، رصيد المريض محسوباً عليها، والدفعات عليها). التسجيل يبقى للسكرتيرة والـ Admin، والاسترجاع للـ Admin.

### ✅ جاهز — سجل الدفعات (`/api/v1/payments`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Staff (السكرتيرة، Admin، الطبيب الرئيسي: الكل؛ **الطبيب العادي: الدفعات على فواتيره فقط**) | دفتر الصندوق مقسّم: `patientId`، `paymentMethod` (Cash/Card/BankTransfer)، `recordedByUserId`، `fromDate`/`toDate`، `sortBy` (`paidAt` الأحدث أولاً، `amount`). الاسترجاع يظهر بالسالب |
| `GET /mine` | المريض | دفعاته ودفعات تابعيه |

### ✅ جاهز — المخزون (`/api/v1/inventory`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Staff | المواد مقسّمة: `lowStockOnly=true` (**قائمة النواقص**)، `includeInactive`، `searchTerm`، `sortBy` (`name` افتراضي، `quantity`، `updatedAt`) |
| `GET /{inventoryItemId}` | Staff | مادة واحدة |
| `POST /` | Staff (**الطبيب أيضاً**) | إضافة مادة — الكمية الافتتاحية تُكتب **كأول حركة** في سجلها |
| `PUT /{inventoryItemId}` | Staff (**الطبيب أيضاً**) | تعديل الاسم/الوحدة/الحد الأدنى/السعر، و`isActive=false` = **أرشفة** (و`true` = استرجاع). **الكمية لا تُعدّل هنا** |
| `POST /{inventoryItemId}/adjustments` | Staff (الطبيب أيضاً: استهلاك، تالف، جرد) | تغيير الكمية بحركة واحدة |
| `GET /movements` | Staff | **سجل حركات المخزون** مقسّم: `inventoryItemId`، `movementType`، `performedByUserId`، `fromDate`/`toDate` (الأحدث أولاً) |

**قواعد المخزون (`InventoryService`):**
- **كل تغيير في الكمية = صف StockMovement واحد**: النوع، التغيير (+/−)، الكمية بعده، السبب، **من** و**متى**. الحركات لا تُعدّل ولا تُحذف. كل تغيير يمر من مكان واحد في الكود (`ApplyMovement`)، لذلك الكمية = مجموع الحركات دائماً (تحققت من ذلك في قاعدة البيانات).
- الأنواع: `Usage` استهلاك (سالب)، `Damaged` تالف (سالب + سبب)، `Adjustment` جرد (± + سبب)، `PurchaseReceived` يُكتب **فقط** عند استلام طلب شراء (400 إذا كُتب يدوياً).
- الكمية لا تنزل تحت 0 (422). **الطبيب يسجّل كل أنواع الحركات** لأنه من يستعمل المواد (قرار المستخدم)؛ إضافة المواد وتعديلها وأرشفتها واسترجاعها ورؤية الأرشيف (`includeInactive=true`) للطاقم كله، **الطبيب أيضاً** (قرار المستخدم 1 ديسمبر).
- اسم المادة فريد (409). لا حذف — أرشفة: المؤرشفة تختفي من القائمة ومن طلبات الشراء الجديدة، وتبقى في السجل.

### ✅ جاهز — طلبات الشراء (`/api/v1/purchase-orders`)

**من:** الطبيب يقرأ الطلبات ويكتب **مسودة مع ملاحظة للسكرتيرة** (طلب تزويد: "القفازات قاربت على الانتهاء") ويعدّل مسوداته فقط. السكرتيرة تعدّل أي مسودة وترسل وتستلم وتلغي. الموافقة للـ Admin.

| الطلب | الوظيفة |
|---|---|
| `GET /` | طلبات مقسّمة: `status`، `fromDate`/`toDate`، `searchTerm` (رقم الطلب)، `sortBy` (`createdAt` الأحدث أولاً، `status`، `orderNumber`) |
| `GET /{purchaseOrderId}` | طلب واحد مع البنود والمجموع |
| `POST /` | طلب جديد Draft برقم `PO-yyyyMMdd-0001` |
| `PUT /{purchaseOrderId}` | استبدال الملاحظات والبنود — **Draft فقط** (422) |
| `POST /{purchaseOrderId}/status` | Submitted، Draft (إرجاع)، Ordered (موافقة Admin)، Cancelled — **ليس للاستلام** (400) |
| `POST /{purchaseOrderId}/receive` | **استلام شحنة**: `mode=Full` (كل المتبقي) أو `mode=Partial` + `lines[{purchaseOrderItemId, receivedQuantity}]` (0 = غير متوفر الآن)، `closeRemaining`، `notes` |

**سير الطلب:** `Draft → Submitted → Ordered → (PartiallyReceived →)* Received` ؛ `Draft → Cancelled` ؛ `Submitted → Draft (إرجاع للتعديل) | Cancelled` ؛ `Ordered → Cancelled` (قبل أي استلام). Received و Cancelled نهائيتان.
- **Submitted → Ordered = موافقة الـ Admin على الصرف** (السكرتيرة 403).
- البنود: مواد فعّالة فقط، كمية ≥ 1، **كل مادة مرة واحدة** في الطلب (400)، حد 100 بند. سعر الوحدة = المكتوب أو سعر المادة الحالي.
- **الاستلام كامل أو جزئي** (اختيار في الواجهة: Radio button / Dropdown) — لأن بعض المواد قد لا تكون متوفرة عند المورد:
  - **كامل:** كل بند يستلم كل الكمية المتبقية ← Received.
  - **جزئي:** تُكتب الكمية الواصلة لكل بند (0 = غير متوفرة الآن). كل بند يحفظ `ReceivedQuantity` و`RemainingQuantity`.
    - إذا وصل كل شيء ← Received، وإلا ← **PartiallyReceived** وتنتظر بقية الكمية في شحنة قادمة.
    - `closeRemaining=true` ← يُغلق الطلب Received والباقي يُعتبر غير متوفر (لا يُضاف للمخزون).
  - لا يمكن استلام أكثر من المتبقي لبند (422). الإغلاق بدون استلام أي شيء ← استخدم الإلغاء (422). الطلب المستلَم جزئياً لا يُلغى.
  - كل شحنة: لكل بند وصل حركة `PurchaseReceived` مربوطة برقم الطلب (+ ملاحظة الشحنة)، ويصبح سعر المادة = آخر سعر شراء. `ReceivedCost` = تكلفة ما وصل فعلاً.

### ✅ جاهز — الطابور (`/api/v1/queue`)

**الفكرة:** طابور اليوم لكل طبيب، بدون أرقام: المريض يرى "أمامك X" والوقت المتوقع. **لا شاشة عامة** (الجوالات تكفي)، و**التحديث يدوي** (بعد كل ضغطة زر أو زر تحديث، لا Polling ولا SignalR).

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /board?dentistId=` | Staff | **الصفحة الرئيسية للسكرتيرة**: **قائمة واحدة** لكل المرضى وبجانب كل مريض **اسم طبيبه** (من في الغرف أولاً ثم المنتظرون حسب مكانهم؛ "أمامه X" والانتظار يُحسبان داخل طابور طبيبه)، وصول بانتظار التأكيد، مواعيد اليوم التي لم تصل بعد (حسب الوقت)، من انتهى اليوم مع فاتورته، الغرف. `dentistId` فلتر اختياري. الطبيب: مرضاه فقط (المسؤول: الكل) |
| `GET /me` | المريض | حالته وحالة تابعيه اليوم: الحالة، أمامك X، الانتظار، اسم الغرفة عند المناداة، وهل يمكنه ضغط "وصلت" |
| `POST /arrival` | المريض | **"وصلت"** — من 30 دقيقة قبل الموعد حتى 15 بعده (422 خارجها) ← `PendingConfirmation` |
| `POST /tickets/{id}/confirm` | Staff | **✓ تأكيد السكرتيرة** أنه موجود فعلاً ← يدخل الدور |
| `POST /tickets/{id}/leave` | Staff | **✗ / اعتذر / خرج** مع سبب. `cancelAppointment=true` (افتراضي) يلغي الموعد؛ للرفض (ليس في العيادة) `false` فيبقى الموعد ويستطيع الضغط مرة أخرى |
| `POST /check-in` | Staff | السكرتيرة تفعّل مباشرة: صاحب موعد نسي (بدون اختيار مكان)، أو **بدون موعد / طارئ** مع `dentistId` ومكان يختاره الطاقم: `placeAfterTicketId` أو `plannedTime` (بدونهما = آخر الدور) |
| `PUT /tickets/{id}/position` | Staff | نقل مريض منتظر (`placeAfterTicketId` أو `plannedTime`). **صاحب الموعد يُنقل فقط مع سبب إجباري** (مثل حالة طارئة) وإلا 400؛ يُحفظ السبب ومن نقله ومتى، ويُكتب في الـ Log |
| `POST /tickets/{id}/call` | Staff | مناداة لغرفة **متاحة** (غيرها 422) ← الغرفة مشغولة |
| `POST /tickets/{id}/start` | Staff | المريض عند الطبيب |
| `POST /tickets/{id}/done` | Staff (السكرتيرة **و**الطبيب) | **"انتهى"**: يخرج من الدور، الغرفة ← **تعقيم**، الموعد ← Completed، والرد فيه فاتورة اليوم لتسجيل الدفع |
| `POST /tickets/{id}/requeue` | Staff | نودي ولم يدخل ← يعود للانتظار وتتحرر الغرفة |
| `PUT /tickets/{id}/estimate` | الطبيب | **مدة هذه الحالة** بالدقائق (تغيّر انتظار كل من بعده) |
| `POST /delay-notice` | Staff | **"إبلاغ بالتأخير"**: إشعار داخل التطبيق للمنتظرين ولمن مواعيدهم لاحقة اليوم ولم يصلوا |

**الترتيب (`QueueRules`):**
- صاحب موعد وصل في وقته أو متأخراً حتى **15 دقيقة** ← مكانه = **وقت موعده**. تأخر أكثر ← مكانه = **وقت وصوله** (وقت تأكيد السكرتيرة، لا وقت الضغط).
- بدون موعد / طارئ ← المكان الذي تختاره السكرتيرة أو الطبيب، فلا يزاحم أصحاب المواعيد.
- تأخر الطبيب لا يغيّر الترتيب. **الانتظار المتوقع** = ما تبقى من حالة الغرفة (تقدير الطبيب − الوقت الذي مضى) + تقديرات من قبلك.

**حالات التذكرة:** `PendingConfirmation → Waiting → Called → InService → Done` ، `Called → Waiting` (requeue) ، أي حالة نشطة ← `Left` (مع السبب).
- **منع التلاعب:** الضغط على "وصلت" من البيت لا يفيد: لا يدخل الدور إلا بتأكيد السكرتيرة، والتأخير يُحسب من لحظة التأكيد.
- الطبيب يتعامل مع مرضاه فقط (403)، السكرتيرة والـ Admin والطبيب المسؤول مع الكل. طابور اليوم فقط يُعدّل.

### ✅ جاهز — الغرف (`/api/v1/rooms`)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /?includeInactive=` | Staff | الغرف وحالتها والطبيب الحالي |
| `POST /` | Admin | غرفة جديدة (اسم فريد 409) |
| `PUT /{roomId}` | Admin | إعادة تسمية أو **أرشفة** (`isActive=false`) — ليس وهي مشغولة |
| `POST /{roomId}/status` | Staff | **"جاهزة"** (تعقيم ← متاحة) أو بدء التعقيم (متاحة ← تعقيم) |

**دورة الغرفة:** متاحة ← **مشغولة** (بالمناداة فقط) ← **تعقيم** (بزر "انتهى") ← متاحة (زر "جاهزة"). الغرفة المشغولة لا تُحرَّر يدوياً (422).

### ✅ جاهز — الخدمات من الاستقبال ومراجعة الطبيب (ضمن `/api/v1/invoices`)

| الطلب | من | الوظيفة |
|---|---|---|
| `POST /` | Secretary، Admin | السكرتيرة تُدخل خدمات اليوم (بعد "انتهى") ← فاتورة `PendingReview`؛ **المريض يدفع فوراً** |
| `GET /to-review` | Staff | فواتير بانتظار المراجعة (الطبيب: فواتيره، المسؤول/Admin: الكل) |
| `POST /{invoiceId}/review` | طبيب الفاتورة، المسؤول، Admin | الطبيب يراجع (ويصحّح البنود إن لزم) ثم يعتمد ← `Reviewed` |

- فاتورة واحدة لكل مريض + طبيب في اليوم (409).
- قبل المراجعة تستطيع السكرتيرة تصحيح البنود؛ بعدها الطبيب أو Admin فقط.
- **لا ازدواج:** عند تسجيل الطبيب الزيارة تُربط بفاتورة الاستقبال؛ إذا أرسل خدمات أيضاً ← 422 "راجعها في الفاتورة".
- فواتير الزيارات: `ReviewStatus = NotRequired`. كل فاتورة تحفظ الطبيب، الموعد، من أنشأها ومن راجعها ومتى.

### ✅ جاهز — الإشعارات (`/api/v1/notifications`) — Secretary و Admin (المريض: صندوقه فقط)

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /` | Secretary، Admin | سجل الإشعارات مقسّم: `patientId`، `type`، `channel` (InApp/Sms)، `status` (Scheduled/Sent/Failed/Cancelled)، `fromDate`/`toDate` (الأحدث أولاً) |
| `POST /` | Secretary، Admin | **رسالة يدوية**: `channels` = InApp و/أو Sms، الآن أو `scheduledAt` (حد 90 يوماً) — صف لكل قناة |
| `POST /{id}/cancel` | Secretary، Admin | إيقاف إشعار مجدول قبل إرساله (تذكير أو رسالة) |
| `GET /checkup-recall` | Secretary، Admin | **معاينة** تذكير المراجعة: من سيصله والعدد الكلي (الأقدم زيارةً أولاً) |
| `POST /checkup-recall` | Secretary، Admin | **زر تذكير المراجعة**: داخل التطبيق **و** SMS لكل من في المعاينة |
| `GET /mine` | المريض | صندوقه وصندوق تابعيه (داخل التطبيق فقط، الأحدث أولاً) |
| `GET /mine/unread-count` | المريض | عدد غير المقروء (أيقونة الجرس) |
| `POST /{id}/read` ، `POST /mine/read-all` | المريض | تعليم كمقروء |

**قواعد الإشعارات (`NotificationService`، `NotificationRules`):**
- **الأطباء لا يرون الإشعارات** (قرار المستخدم)؛ عندهم فقط "إبلاغ بالتأخير" من الطابور.
- **تذكير المراجعة ليس تلقائياً** — زر عند السكرتيرة. يصل لمن: غير مؤرشف، آخر زيارة له **أقدم من 6 أشهر**، ليس لديه موعد قادم، ولم يصله تذكير خلال **آخر 30 يوماً** (الضغط مرتين لا يزعج أحداً). المريض الذي لم يزر العيادة أبداً لا يدخل القائمة.
- **كل النصوص بالإنجليزية.**

**الإرسال في الخلفية (`NotificationDispatcher` + `NotificationDispatchWorker`):**
- مهمة خلفية في **الـ API فقط** (حتى لا تُرسل بوابات MVC نفس الرسالة مرتين) كل `Notifications:DispatchIntervalSeconds` (60 ثانية، وفي التطوير 10)؛ `WorkerEnabled=false` يوقفها.
- كل دورة: الإشعارات المجدولة التي حان وقتها (50 كحد): داخل التطبيق ← Sent. SMS ← إلى **رقم الإشعارات وقت الإرسال** (للطفل: رقم وليّ أمره) ويُحفظ الرقم المستخدم.
- فشل الإرسال ← إعادة المحاولة **3 مرات** بفارق 5 دقائق ثم Failed مع السبب. بدون رقم ← Failed.
- تذكير موعد أُلغي أو بدأ ← **Cancelled** ولا يُرسل.
- **SMS حالياً تجريبي** (`LogOnlySmsSender`): يُكتب في الـ Log بدل الإرسال، والرقم مخفي عدا آخر 3 أرقام. عند اختيار مزوّد (Twilio أو شركة محلية) نضيف كلاساً واحداً يطبّق `ISmsSender` ونسجّله بدل التجريبي — لا شيء آخر يتغير.

### ✅ جاهز — لوحات الإحصائيات (`/api/v1/dashboards`)

الفترة: `period=Daily|Weekly|Monthly` (الأسبوع يبدأ السبت) أو `fromDate`/`toDate` (حد سنة). بدون فترة = اليوم. **كل الأرقام تُحسب في SQL** (`IDashboardRepository`: GROUP BY / SUM / COUNT) بدون تحميل الصفوف.

| الطلب | من | الوظيفة |
|---|---|---|
| `GET /clinic` | Admin، Secretary، الطبيب المسؤول | **الآن** (منتظرون، وصول للتأكيد، في الغرف، الغرف متاحة/مشغولة/تعقيم)، مواعيد الفترة حسب الحالة، طلبات الحجز المنتظرة، المرضى الجدد، **المستحقون لتذكير المراجعة**، فواتير للمراجعة، النواقص، طلبات شراء للموافقة/للاستلام، **صندوق اليوم** (محصّل حسب الطريقة، مسترجَع، صافي)، عمل كل طبيب (مواعيد مكتملة + زيارات) |
| `GET /dentist?dentistId=` | الطبيب (لنفسه)؛ المسؤول و Admin: أي طبيب | مواعيده اليوم، من ينتظره ومن في غرفته، مواعيد وزيارات الفترة، عدد مرضاه، خططه المفتوحة، فواتيره للمراجعة، **مال فواتيره**: `billedAmount` (مفوتر الفترة)، `collectedAmount` (المحصّل في الفترة بعد الاسترجاع)، `outstandingAmount` (المتبقي عليها الآن) |

**من يرى المال (قرار المستخدم، وتعديل 4 ديسمبر):**
- **Admin والطبيب الرئيسي:** كل شيء — صندوق اليوم، و`money` (دفعات الفترة حسب الطريقة، المسترجَع، المفوتر، **الديون كلها**) ودخل كل طبيب.
- **السكرتيرة:** **صندوق اليوم فقط** (`money = null`، ودخل الأطباء مخفي).
- **الطبيب العادي:** مال مواعيده فقط في لوحته (المفوتر، المحصّل، المتبقي على فواتيره)؛ لا يفتح لوحة العيادة ولا لوحة طبيب آخر (403).

### ✅ المرحلة 7.1 — إصدارات الـ API (Asp.Versioning 10.2)

- **الإصدار جزء من الرابط:** كل Controller عليه `[ApiVersion(ApiVersions.V1)]` و`[Route("api/v{version:apiVersion}/...")]`. الروابط لم تتغير للواجهة: `/api/v1/patients` كما هي.
- **كل رد** فيه الـ header **`api-supported-versions: 1.0`** (و`api-deprecated-versions` عند إيقاف إصدار لاحقاً).
- **إصدار غير موجود** (`/api/v9/...`) أو رابط بدون إصدار (`/api/patients`) = مسار غير موجود ← **404** بنفس شكل أخطائنا (`errorCode: not_found`). الزائر بدون تسجيل دخول يأخذ **401** أولاً، فلا يكشف شيئاً عن المسارات.
- **مستند OpenAPI لكل إصدار:** `/openapi/v1.json` (في التطوير فقط)، والروابط فيه حقيقية `/api/v1/...` (ليست `{version}`). صفحة Swagger تأتي في 7.2.
- **إضافة v2 لاحقاً:** نضيف `V2` في `ApiVersions`، ونعلّم الـ Endpoint الجديد بـ `[ApiVersion(ApiVersions.V2)]`، ونترك القديم يعمل للتطبيقات القديمة.
- **فحص:** طلب لكل Controller (17) على `/api/v1` + سلوك الإصدارات + المستند ← 27/27.

**التجربة من Visual Studio:** `Diclin.Api/Diclin.Api.http` فيه طلبات جاهزة (تسجيل دخول الـ Admin والتوكن يُعاد استخدامه تلقائياً). اختر البيئة `dev`؛ رقم وكلمة مرور الـ Admin في `http-client.env.json.user` (محلي، Git يتجاهله).

### ✅ المرحلة 7.2 — توثيق الـ API (OpenAPI + Swagger UI)

- **الصفحة:** `http://localhost:5009/swagger` — **في التطوير فقط** (قرار المستخدم). في الإنتاج لا الصفحة ولا المستند موجودان (الزائر يأخذ 401 كأي مسار غير موجود).
- **المستند:** `/openapi/v1.json` لكل إصدار (من Asp.Versioning)، وفي الصفحة قائمة لاختيار الإصدار.
- **زر Authorize:** سجّل الدخول من `POST /api/v1/auth/login`، انسخ `accessToken`، اضغط Authorize والصقه (بدون كلمة Bearer). يبقى محفوظاً بعد تحديث الصفحة. الـ Endpoints المحمية عليها قفل 🔒، والعامة (login، refresh، الجدول العام) بدون قفل.
- **الشرح من الكود نفسه** (`GenerateDocumentationFile` في Api و Application):
  - وصف كل Endpoint من `/// <summary>` في الـ Controller.
  - وصف كل DTO وكل حقل فيه من تعليقات مشروع Application (`DtoXmlCommentsSchemaTransformer`).
  - وصف كل معامل بحث (pageSize، sortBy...) من حقله في الـ DTO (`QueryParameterDescriptionTransformer`) — وليس نص الـ Endpoint مكرراً.
- **الـ Enums كنص** (`Approved` لا `1`) كما يرسلها الـ API.
- **الردود:** كل `ProducesResponseType` يظهر (200، 400، 403، 404، 409، 422...) مع شكل الخطأ الموحّد.
- **تنظيف:** حذف `PagingParams.SkipCount` (غير مستخدم وكان يظهر كمعامل بحث وهمي).
- **فحص:** المستند والصفحة والأقفال والأوصاف والـ Enums (13/13)، والإنتاج بدون توثيق (2/2)، وإعادة فحص الإصدارات (27/27).

### ✅ المرحلة 8.5 — التسليم

- **[README.md](../README.md)** في جذر المستودع (بالإنجليزية، للـ GitHub): ما هو المشروع، الطبقات، المتطلبات، **خطوات أول تشغيل على جهاز جديد** (نسخ ملفات الإعدادات، توليد مفتاح الـ JWT، التشغيل، Swagger)، **دليل الربط مع الواجهة** (تسجيل الدخول والتجديد، الأخطاء، الـ Paging، الـ Enums، التواريخ، CORS)، Health، الاختبارات، مرجع الإعدادات، السجلات، والمؤجَّل.
- **جُرّبت خطوات الـ README على نسخة نظيفة** من المستودع وقاعدة بيانات جديدة فارغة: الـ API أنشأ القاعدة وطبّق كل الـ Migrations وأنشأ الـ Admin، وتسجيل الدخول نجح.
- **إصلاح وُجد أثناء كتابة دليل الواجهة:** التواريخ مع الوقت كانت تخرج من الـ API **بدون `Z`** (مثل `2026-11-29T19:02:23`)، فتقرأها JavaScript كتوقيت محلي ← فرق 3 ساعات في الأردن. أُضيف `UtcDateTimeConverter` لكل حقول `DateTime` (بما فيها الاختيارية): تُقرأ من القاعدة كـ UTC فتخرج `...Z`. بدون تغيير في الجداول. أُعيد تشغيل كل الاختبارات بعده.
- **القرارات المعلّقة:** طلب المستخدم إبقاء كل شيء كما هو — Diclin.Web يبقى، لا إبطال للزيارات حالياً، قاعدة الـ 24 ساعة على المؤكد فقط، وتواريخ الإنشاء/التعديل تبقى تُضبط في الـ Services.

### ✅ المرحلة 8.3 — الأداء مع بيانات كبيرة (`tests/perf`)

- **البيانات:** `seed_large_data.sql` يُدخل في 5 ثوانٍ ما يعادل سنتين لعيادة مزدحمة: 20,000 مريض، 60,000 موعد، 40,000 زيارة وفاتورة (+60,000 بند)، 30,000 دفعة، 50,000 إشعار، 10,000 حركة مخزون. وتُحذف بـ `cleanup.sql` (20 ثانية).
- **القياس:** `perf_test.py` يقيس 25 Endpoint ثقيلاً (طلب تمهيدي + 5 مرات، الوسيط والأبطأ). المعيار: ≤ 300ms = OK.
- **النتيجة: الـ 25 كلها OK** — أغلبها أقل من 50ms، والأبطأ لوحة العيادة لسنة كاملة (209ms) والبحث بجزء من رقم فاتورة (168ms).
- **فهارس جديدة** بناءً على اقتراحات SQL Server نفسه (Migration `AddDateIndexesForDashboards`): المواعيد حسب التاريخ وحسب (الحالة + التاريخ)، الدفعات حسب تاريخ الدفع، الفواتير حسب تاريخ الإصدار وحسب (الطبيب + التاريخ). التحسن: دفعات آخر 30 يوماً 31ms ← 6ms، لوحة العيادة الشهرية 172 ← 139ms، السنوية 258 ← 209ms.
- **إصلاح وُجد أثناء المراجعة:** حالة مراجعة الفاتورة (`ReviewStatus`) كانت تُحفظ **رقماً** بخلاف قاعدة المشروع (كل الحالات نصاً) لأنها لم تُضف لقائمة `StoreAsText`. أُضيفت، وMigration `StoreInvoiceReviewStatusAsText` يحوّل القيم الموجودة (0 ← NotRequired، 1 ← PendingReview، 2 ← Reviewed) — جُرّب على صف حقيقي.
- **البحث النصي** ("يحتوي على") لا يستفيد من الفهارس، لكنه أقل من 200ms مع 20,000 مريض؛ إن كبرت العيادة كثيراً فالخطوة التالية Full-Text Search.

### ✅ المرحلة 8.2 — المراجعة الأمنية

| الفحص | النتيجة |
|---|---|
| **صلاحية كل Endpoint** (110) | مشروع جديد `Diclin.Api.Tests` يقرأ كل الـ Controllers ويتأكد: العامة **بالضبط 6** (login، refresh، logout، الجدول العام، دوام الطبيب وأوقاته الفارغة)، و"أي مستخدم مسجّل" **بالضبط 9** (بعد جعل تغيير كلمة المرور للطاقم فقط) (كل منها يفحص الملكية داخل الـ Service)، والباقي بصلاحية دور مسجّلة، وكل Controller له إصدار. أي Endpoint جديد يصبح عاماً أو بلا صلاحية بالخطأ ← **يفشل الاختبار** (جرّبت ذلك فعلاً). |
| **أسرار في تاريخ Git** | كلمة مرور الـ Admin ومفتاح الـ JWT **غير موجودين** في أي commit؛ لم يُرفع أي ملف حسّاس أبداً؛ قيم `SecretKey` المرفوعة فقط: فارغ و"CHANGE-ME". |
| **ثغرات المكتبات** | كل المشاريع السبعة: **لا مكتبات فيها ثغرات معروفة**. |
| **تقوية الـ JWT** | `ValidAlgorithms = HS256` فقط: توكن بدون توقيع (`alg: none`) أو بمفتاح آخر أو بمحتوى معدّل أو بانتهاء معدّل ← 401 (مُختبر). |
| **CORS للواجهة** | `Cors:AllowedOrigins` في الإعدادات (التطوير: `http://localhost:5500` و`http://127.0.0.1:5500` لـ Live Server؛ الإنتاج: فارغ حتى يُحدَّد عنوان الواجهة). GET/POST/PUT/DELETE، أي Header، **بدون Cookies**، والواجهة تقرأ `api-supported-versions`. `*` **مرفوض عند التشغيل** (التطبيق لا يقوم). موقع غير مسموح لا يأخذ أي إذن. |
| **Headers أمان** | على كل رد (حتى الأخطاء): `X-Content-Type-Options: nosniff`، `X-Frame-Options: DENY`، `Referrer-Policy: no-referrer`، `Content-Security-Policy` (عدا صفحة Swagger)، `Cache-Control: no-store` على `/api`. لا يُعلن عن الخادم (بدون `Server: Kestrel`). **HSTS** في الإنتاج. |

- مجموعة اختبار جديدة `security` (13/13) أُضيفت إلى `run_all.ps1`، واختبارات الوحدة صارت مشروعين (Mapping 7/7 + الصلاحيات 5/5).

### ✅ المرحلة 8.1 — الاختبارات داخل المشروع (`tests/e2e`)

- **الـ 16 مجموعة** انتقلت من المجلد المؤقت إلى `tests/e2e` في المستودع، مع `prep_staff.py` و`cleanup.sql` و[README](../tests/e2e/README.md).
- **أمر واحد يشغّل كل شيء** (PowerShell):
  ```powershell
  powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1
  ```
  أو جزء منها: `-Only queue,billing -SkipBuild`.
- **ماذا يفعل:** Build مرة واحدة ← لكل مجموعة: تشغيل API جديد (يصفّر حد تسجيل الدخول) ← الاختبار ← إيقاف الـ API ← حذف بيانات الاختبار. ثم: نسخة **Production** على المنفذ 5019 (التوثيق مخفي، وقاعدة بيانات معطّلة ← ready = 503)، واختبارات الـ Mapping. في النهاية جدول نتائج، و**exit code 1** إذا فشل أي شيء.
- **بيانات الاختبار:** أرقام `0788xxxxxx` ومواد/غرف باسم `ZTest ...`، و`cleanup.sql` يحذفها فقط (لا يلمس الـ Admin ولا الخدمات ولا الغرف الأساسية). مخرجات آخر تشغيل في `tests/e2e/out` (غير مرفوعة).
- **لا أسرار في الاختبارات:** تقرأ بيانات الـ Admin من `appsettings.Development.json` المحلي ولا تطبع كلمة المرور.

### ✅ المرحلة 7.4 — الفحص الشامل (Regression)

أُعيد تشغيل **كل** اختبارات المشروع على النظام بعد تغييرات المرحلة 7 — كل مجموعة على API يُشغَّل من جديد وقاعدة بيانات نظيفة، ثم تُحذف بياناتها:

| المجموعة | النتيجة | | المجموعة | النتيجة |
|---|---|---|---|---|
| تسجيل الدخول | 15/15 | | الفواتير والدفعات | 37/37 |
| المرضى | 27/27 | | المخزون وطلبات الشراء | 63/63 |
| الأرشيف | 17/17 | | الطابور والغرف | 67/67 |
| المواعيد | 47/47 | | لوحات الإحصائيات | 22/22 |
| قواعد المواعيد | 16/16 | | الإشعارات | 25/25 |
| حجز الأبناء | 4/4 | | إصدارات الـ API | 27/27 |
| الطاقم | 29/29 | | Swagger | 13/13 |
| الزيارات والخطط | 51/51 | | Health checks | 9/9 |

**المجموع: 469 فحصاً ناجحاً** + Health مع قاعدة بيانات معطّلة (2/2) + التوثيق مخفي في الإنتاج (2/2) + اختبارات الـ Mapping (7/7). **صفر أخطاء** في سجل التشغيل لكل المجموعات، وقاعدة البيانات نظيفة بعد كل واحدة.

- اختبارات المواعيد القديمة كانت تعتمد على حسابات طاقم تُدخل بـ SQL وأرقام أطباء ثابتة (1، 2): أصبحت تُنشأ عبر الـ API وتُقرأ أرقامها الحقيقية، وفحص الإشعارات صار عبر `/notifications` بدل SQL.
- فشلت 3 فحوص في أول تشغيل بسبب **افتراضات في الاختبارات** لا أخطاء في النظام: موعد "غداً" يقع في الشهر التالي يوم 30 نوفمبر، واختبار الطاقم يسجّل الدخول 7 مرات في دقيقة (حد المحاولات 5 يعمل كما يجب). صُحّح الاختباران ونجحا.

### ✅ المرحلة 7.3 — فحص صحة النظام (Health checks)

| الرابط | من | ماذا يفحص | الرد |
|---|---|---|---|
| `GET /health/live` | الكل | هل التطبيق شغّال؟ (لا يفحص شيئاً آخر) | `{"status":"Healthy"}` |
| `GET /health/ready` | الكل | هل يستطيع خدمة الطلبات؟ (قاعدة البيانات تجيب) | `{"status":"Healthy"}` أو **503** `Unhealthy` |
| `GET /health/details` | **Admin فقط** | كل الفحوص: قاعدة البيانات + مهمة الإشعارات، زمن كل فحص، وصف قصير | تقرير كامل |

- **الروابط العامة تعرض الحالة فقط** — بدون أسماء الفحوص أو الأزمنة أو الرسائل (لا تفاصيل للغرباء). حتى تقرير الـ Admin بدون نص استثناء أو Stack trace (التفاصيل في الـ Log).
- **الأكواد:** Healthy و Degraded ← 200، Unhealthy ← 503 (ما تتوقعه أدوات الاستضافة والمراقبة).
- **فحص قاعدة البيانات** (`AddDbContextCheck<ClinicDbContext>`، وسم `ready`).
- **فحص مهمة الإشعارات** (`NotificationWorkerHealthCheck`): كل دورة للمهمة تسجّل وقتها في `NotificationWorkerStatus`. آخر دورة ناجحة خلال 3 فترات ← Healthy؛ أكثر ← **Degraded** (التذكيرات قد تتأخر لكن الـ API يعمل)؛ المهمة موقوفة في الإعدادات ← Healthy مع "disabled".
- **إصلاح في المهمة الخلفية:** عند وجود أكثر من 50 إشعاراً مستحقاً كانت تنتظر الدقيقة التالية بدل إرسال الدفعة التالية فوراً (`continue` داخل `do-while`) — صُحّح.
- الروابط غير مرقّمة بإصدار ولا تظهر في Swagger.
- **فحص:** الحالة السليمة والصلاحيات (9/9)، وتشغيل نسخة بقاعدة بيانات معطّلة: live = 200 و ready = 503 (2/2).

### ✅ المرحلة 6 منتهية

كل وحدات العمل جاهزة. **المرحلة 7 منتهية:** ✅ 7.1 Versioning ✅ 7.2 Swagger ✅ 7.3 Health checks ✅ 7.4 الفحص الشامل. التالي: المرحلة 8.

---

**للعودة إليها لاحقاً (طلب المستخدم — مُتّفق عليها ولم تُبنَ):** إضافات المخزون:
1. تنبيه النواقص وقرب الانتهاء **داخل صفحة المخزون فقط** (بدون إشعار).
2. **الموردون:** يديرهم الـ Admin والسكرتيرة، أرشفة لا حذف، المورد إجباري عند إرسال طلب الشراء، ومورد افتراضي اختياري لكل مادة.
3. **تواريخ الانتهاء لكل دفعة** (مادة "لها تاريخ انتهاء"، الخصم من الأقرب انتهاءً أولاً FEFO، تنبيه المنتهي وما ينتهي خلال 30 يوماً).
4. **وصفة مواد لكل خدمة** يحددها الـ Admin، تُخصم تلقائياً عند تسجيل الزيارة، والطبيب يعدّلها قبل الحفظ ويصحّحها لاحقاً، **بدون القفازات** (تُجرد يدوياً لكل علبة)، ولا تُمنع الزيارة إذا نقص المخزون (يُخصم الموجود + تحذير).

**مؤجّل بقرار المستخدم (عند بدء الاستخدام الفعلي):** الدفعة المقدّمة/العربون — رصيد مقدّم للمريض يُخصم تلقائياً من فواتير زياراته القادمة.

---

**لغة النظام:** كل النصوص التي يراها المستخدم أو تُرسل له بالإنجليزية (رسائل الأخطاء، الإشعارات، رسائل المواعيد والتأخير — `AppointmentMessages`، `QueueMessages`). هذا الملف فقط بالعربية للشرح.

---

## 8. قواعد كتابة الكود

1. **كل Controller** يبدأ بـ `<summary>` يشرح وظيفته ومساره وكل Endpoint فيه، ثم كتلة **مرجع القيم**:
   ```csharp
   // ───── Value reference ─────
   // appointmentId     = رقم الموعد من الرابط
   // savedAppointment  = الموعد النهائي بعد الحفظ (يُرجع للعميل)
   ```
2. **أسماء واضحة** تدل على الاستخدام: `savedAppointment` لا `x`، `pagedPatients` لا `list`.
3. **كل Service** يرمي `AppException` المناسب، ولا يرجع `null` للأخطاء.
4. **كل كتابة** تنتهي بـ `IUnitOfWork.SaveChangesAsync` مرة واحدة.
5. **القوائم الكبيرة** تستخدم `PagingParams` + `PagedResult<T>`.
6. **الأسرار** لا تدخل Git أبداً.

---

## 9. التشغيل

| الأمر | الوظيفة |
|---|---|
| `dotnet run --project diclin/Diclin.Api` | تشغيل الـ API على `http://localhost:5009` — صفحة التوثيق: `/swagger` |
| `dotnet run --project diclin/Diclin.Web` | تشغيل البوابات على `http://localhost:5084` |
| `dotnet test diclin/Diclin.Application.Tests` | اختبارات الـ Mapping |
| `powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1` | **كل الاختبارات الشاملة** (16 مجموعة + الإنتاج + الوحدة) |
| `dotnet ef migrations add <Name> --project diclin/Diclin.Infrastructure --startup-project diclin/Diclin.Api --output-dir Data/Migrations` | Migration جديد |
| `sqllocaldb stop MSSQLLocalDB -k` ثم `sqllocaldb start MSSQLLocalDB` | إذا علقت LocalDB (SQL error 121) |

**أول تشغيل على جهاز جديد:** انسخ `appsettings.Development.example.json` إلى `appsettings.Development.json` في `Diclin.Api` و`Diclin.Web` واملأ `SeedAdmin` و`Jwt:SecretKey` (32 حرفاً على الأقل). عنوان واجهتك (إن لم يكن Live Server على 5500) يُضاف في `Cors:AllowedOrigins`.
