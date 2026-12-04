# Diclin — الباك اند لعيادة أسنان

> [English](README.md) · **العربية**

واجهة REST مبنية بـ ASP.NET Core 10 لعيادة أسنان: المرضى والعائلات، المواعيد، طابور الانتظار، الزيارات وخطط العلاج،
الفواتير والدفعات، المخزون وطلبات الشراء، الإشعارات ولوحات الإحصائيات.
الواجهة الأمامية (HTML / CSS / JavaScript) تتصل بهذا الـ API بـ JSON وتوكن دخول JWT.

## التوثيق

لكل ملف نسخة إنجليزية في `docs/en` ونسخة عربية في `docs/ar`.

| الملف | English | العربية |
|---|---|---|
| خريطة الباك اند — كل وحدة وقاعدة و endpoint | [docs/en/BACKEND_MAP.md](docs/en/BACKEND_MAP.md) | [docs/ar/BACKEND_MAP.md](docs/ar/BACKEND_MAP.md) |
| خريطة الواجهات — كل صفحة ومن يراها وحالاتها | [docs/en/SCREENS.md](docs/en/SCREENS.md) | [docs/ar/SCREENS.md](docs/ar/SCREENS.md) |
| دليل الواجهة — الهيكل والقواعد والمكوّنات | [docs/en/FRONTEND.md](docs/en/FRONTEND.md) | [docs/ar/FRONTEND.md](docs/ar/FRONTEND.md) |

توثيق الـ API التفاعلي: `http://localhost:5009/swagger` (في التطوير).

---

## ماذا يحتوي

| المجال | أهم الميزات |
|---|---|
| الحسابات والأمان | دخول JWT (توكن دخول 15 دقيقة، وتوكن تجديد ساعة يتبدّل مع كل تجديد)، الأدوار Admin / Dentist / Secretary / Patient، الطبيب الرئيسي، حد 5 محاولات دخول في الدقيقة |
| المرضى | بحث مقسّم لصفحات، أولياء الأمور والتابعون ("العائلة")، أرشفة بدل الحذف، رقم إشعارات |
| المواعيد | طلبات المريض وموافقة السكرتيرة، حجز الطاقم، لا تداخل، ساعات عمل الطبيب، الأوقات الفارغة، جدول عام، تذكير قبل 24 ساعة وقبل ساعة |
| الطابور والغرف | "وصلت" تؤكده السكرتيرة، الأولوية حسب وقت الموعد، بدون موعد والحالات الطارئة، حالة الغرفة (مشغولة ← تعقيم ← متاحة)، إبلاغ بالتأخير |
| الزيارات | السجل الطبي، خطط العلاج، زيارات المتابعة، الخدمات تصبح فاتورة الزيارة |
| الفواتير | فواتير، دفعات جزئية، استرجاع من المدير، فواتير الاستقبال يراجعها الطبيب، رصيد المريض، دفتر الصندوق |
| المخزون | مخزون مع سجل حركات كامل، قائمة النواقص، طلبات شراء بموافقة المدير واستلام كامل / جزئي |
| الإشعارات | صندوق داخل التطبيق، SMS (مرسل يكتب في السجل فقط حتى يُختار مزوّد)، رسائل يدوية، زر تذكير المراجعة كل 6 أشهر |
| لوحات الإحصائيات | للعيادة (المدير يرى المال، والسكرتيرة ترى صندوق اليوم) ولكل طبيب |
| المنصة | إصدارات الـ API (`/api/v1`)، Swagger UI، فحوص الصحة، CORS، headers أمان، شكل أخطاء موحّد، سجلات Serilog |

## البنية

```
diclin/
├── Diclin.Domain           entities and enums (no dependencies)
├── Diclin.Application      DTOs, business services (all rules), AutoMapper profiles, interfaces
├── Diclin.Infrastructure   EF Core (SQL Server), repositories, migrations, JWT, SMS sender, background worker
├── Diclin.Api              REST controllers (no business logic), security, Swagger, versioning, health checks
├── Diclin.Application.Tests  AutoMapper profile tests
└── Diclin.Api.Tests        permission audit of every endpoint
tests/e2e                   17 end-to-end suites + one-command runner
tests/perf                  large data set + speed check
```

الطلب يمر هكذا: **Controller** (يستقبل ويرجع) ← **Service** (القواعد) ← **Repository** (EF Core) ← SQL Server.
كل Controller يبدأ بملخص وكتلة "Value reference" تشرح متغيراته.

## المتطلبات

- Windows مع **.NET 10 SDK** (Visual Studio 2026 أو أداة `dotnet`)
- **SQL Server LocalDB** (يأتي مع Visual Studio؛ قاعدة البيانات تُنشأ تلقائياً)
- للاختبارات فقط: **Python 3** و**sqlcmd**

## أول تشغيل على جهاز جديد

1. انسخ المستودع (clone).
2. أنشئ الإعدادات المحلية (لا تُرفع على Git أبداً):
   ```powershell
   Copy-Item diclin\Diclin.Api\appsettings.Development.example.json diclin\Diclin.Api\appsettings.Development.json
   ```
3. عدّل `diclin\Diclin.Api\appsettings.Development.json`:
   - `SeedAdmin` — أول حساب مدير (رقم هاتف وكلمة مرور قوية: 8 أحرف أو أكثر فيها حرف كبير وصغير ورقم ورمز).
   - `Jwt:SecretKey` — نص عشوائي من 32 حرفاً على الأقل. لتوليده:
     ```powershell
     -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 48 | ForEach-Object { [char]$_ })
     ```
   - `Cors:AllowedOrigins` — مطلوب فقط عندما تأتي الصفحات من عنوان آخر، مثل Live Server في VS Code على
     `http://localhost:5500` (الافتراضي). الصفحات التي يقدّمها الـ API نفسه لا تحتاج شيئاً هنا.
4. شغّل الـ API (في Visual Studio: اجعل **Diclin.Api** مشروع البدء، والملف الشخصي **http**، ثم F5)، أو:
   ```powershell
   dotnet run --project diclin\Diclin.Api --launch-profile http
   ```
   في أول تشغيل بوضع Development ينشئ الـ API قاعدة البيانات `DiclinDb`، ويطبّق كل الـ migrations، وينشئ
   المدير من `SeedAdmin`.
5. افتح `http://localhost:5009/` (Visual Studio يفتحه مع F5): الـ API يقدّم الواجهة أيضاً، فالصفحات والـ API
   على عنوان واحد ومنفذ واحد. سجّل الدخول برقم المدير وكلمة مروره.
6. للـ API وحده، افتح `http://localhost:5009/swagger`، واستدعِ `POST /api/v1/auth/login` برقم المدير وكلمة مروره،
   ثم اضغط **Authorize** والصق قيمة `accessToken`.

طلبات جاهزة لـ Visual Studio موجودة في `diclin\Diclin.Api\Diclin.Api.http` (اختر بيئة `dev`؛ بيانات دخول المدير
توضع في `diclin\Diclin.Api\http-client.env.json.user`، وGit يتجاهله).

## استعمال الـ API من الواجهة

| الموضوع | كيف يعمل |
|---|---|
| الصفحات | يقدّمها الـ API من مجلد `frontend` على `http://localhost:5009/` (النسخة المنشورة: من `wwwroot`؛ و`FrontEnd:RootPath` يغيّر ذلك) |
| العنوان الأساسي | `/api/v1/...` على نفس العنوان (الإصدار جزء من الرابط)؛ ومن Live Server (:5500) تستدعي الصفحات `http://localhost:5009/api/v1` |
| تسجيل الدخول | `POST /api/v1/auth/login` `{ "phoneNumber", "password" }` ← `accessToken`، `refreshToken`، `user` (الدور والأرقام) |
| الطلبات | الـ header `Authorization: Bearer <accessToken>` |
| انتهاء التوكن (401) | `POST /api/v1/auth/refresh` `{ "refreshToken" }` ← زوج جديد (توكن التجديد القديم يتوقف) |
| تسجيل الخروج | `POST /api/v1/auth/logout` `{ "refreshToken" }` |
| القوائم | `pageNumber`، `pageSize` (حد أقصى 50)، `sortBy`، `sortDescending`، `searchTerm` ← `{ items, totalCount, totalPages, ... }` |
| الأخطاء | دائماً بنفس الشكل: `{ title, status, detail, errorCode, traceId, errors? }` (400 تحقق، 401، 403، 404، 409 تعارض، 422 قاعدة عمل، 429 محاولات دخول كثيرة) |
| الـ Enums | تُرسل وتُستقبل نصاً: `"Approved"`، `"Cash"`، `"PendingConfirmation"` |
| التواريخ والأوقات | التواريخ `yyyy-MM-dd`؛ الأوقات تُرسل `HH:mm` (والردود تعرض `HH:mm:ss`)؛ اللحظات بتوقيت UTC وتنتهي بـ `Z` (`"2026-11-30T10:14:34Z"`)، فيعرض `new Date(value)` في JavaScript الوقت المحلي الصحيح |
| CORS | لا حاجة له للصفحات التي يقدّمها الـ API؛ أي عنوان واجهة آخر (Live Server) يجب أن يُكتب في `Cors:AllowedOrigins`؛ لا تُستعمل cookies |
| سياسة الأمان | الصفحات تحمّل السكربتات والأنماط والخطوط والصور وطلبات الـ API من نفس الموقع فقط (بلا سكربتات مضمّنة)؛ `/design` موجود في Development فقط |

Swagger يعرض كل endpoint بحقوله وشرحه والأدوار المسموحة (أيقونة القفل) والأخطاء الممكنة.

## الصحة

| الرابط | من | الرد |
|---|---|---|
| `/health/live` | الجميع | التطبيق يعمل |
| `/health/ready` | الجميع | قاعدة البيانات تجيب (503 إن لم تجب) |
| `/health/details` | المدير | كل الفحوص (قاعدة البيانات، مهمة الإشعارات) مع أزمنتها |

## الاختبارات

```powershell
# Every end-to-end suite + production checks + unit tests (about 10 minutes)
powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1

# Only some suites
powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1 -Only queue,billing -SkipBuild

# Unit tests only
dotnet test diclin\Diclin.sln
```

أوقف الـ API في Visual Studio قبل تشغيل اختبارات e2e (فهي تشغّل نسخها الخاصة على المنفذين 5009 و5019).
بيانات الاختبار تستعمل أرقاماً `0788xxxxxx` وتُحذف بعد كل مجموعة. التفاصيل: [tests/e2e/README.md](tests/e2e/README.md)؛
وقياس السرعة مع بيانات كبيرة: [tests/perf/README.md](tests/perf/README.md).

## مرجع الإعدادات (`diclin/Diclin.Api`)

| الإعداد | أين | المعنى |
|---|---|---|
| `ConnectionStrings:ClinicDb` | appsettings.json | قاعدة بيانات SQL Server (LocalDB افتراضياً) |
| `Jwt:SecretKey` | appsettings.Development.json / متغير بيئة | مفتاح التوقيع، 32 حرفاً أو أكثر، إلزامي عند التشغيل |
| `Jwt:Issuer`، `Jwt:Audience`، `AccessTokenMinutes`، `RefreshTokenMinutes` | appsettings.json | إعدادات التوكن (15 / 60 دقيقة) |
| `SeedAdmin` | appsettings.Development.json | أول مدير، يُنشأ في Development فقط |
| `Cors:AllowedOrigins` | appsettings*.json | عناوين الواجهة الأخرى (Live Server)؛ `*` مرفوض |
| `FrontEnd:RootPath` | appsettings*.json (اختياري) | مجلد الواجهة؛ فارغ = `wwwroot`، وإلا مجلد `frontend` في المستودع |
| `Notifications:WorkerEnabled`، `DispatchIntervalSeconds` | appsettings*.json | إرسال التذكيرات / SMS في الخلفية |
| `AutoMapper:LicenseKey` | appsettings / متغير بيئة | مفتاح ترخيص AutoMapper اختياري (يُكتب تحذير في السجل بدونه) |

في الإنتاج ضع الأسرار في متغيرات البيئة (مثل `Jwt__SecretKey`)، ولا تضعها أبداً في ملفات على Git.
Swagger ومستند OpenAPI موجودان في Development فقط؛ و HSTS والتحويل إلى HTTPS يعملان في الإنتاج.

## السجلات

`diclin\Diclin.Api\Logs\diclin-api-YYYYMMDD.log` — ملف لكل يوم، يُحفظ 14 يوماً، ولا يُرفع. الأخطاء التي تُرجع
للمستخدمين لا تحتوي تفاصيل داخلية أبداً؛ والـ `traceId` في رد الخطأ يوصلك إلى السطر الكامل في السجل.

## مؤجّل عن قصد

- الدفعات المقدّمة (العربون) — عندما تبدأ العيادة باستعمال النظام.
- إضافات المخزون (الموردون، تواريخ الانتهاء لكل دفعة، المواد لكل خدمة، التنبيهات في صفحة المخزون).
- مزوّد SMS حقيقي (يكفي استبدال `LogOnlySmsSender`).
