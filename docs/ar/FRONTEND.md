# دليل الواجهة — Diclin

> [English](../en/FRONTEND.md) · **العربية**

كيف بُنيت الواجهة وكيف تُبنى أي صفحة جديدة. مكمّل لـ [SCREENS.md](SCREENS.md) (ماذا نبني) و[BACKEND_MAP.md](BACKEND_MAP.md) (الـ API).

- **التقنية:** HTML / CSS / JavaScript عادي، ES modules من المتصفح نفسه. **بدون framework، بدون npm، بدون خطوة build.**
- **اللغة:** كل ما يراه المستخدم بالإنجليزية، من اليسار لليمين. التعليقات في الكود بالإنجليزية. خيار العربية في §9.1. لهذا الملف نسخة إنجليزية في [docs/en](../en/FRONTEND.md).
- **المرجع البصري الحي:** `frontend/design/` — افتحه قبل أن تبني أي شيء (انظر §2).

---

## 1. التشغيل

الواجهة ملفات ثابتة؛ أي خادم بسيط يكفي. الطريقة المعتمدة: **Live Server في VS Code**.

1. افتح مجلد المشروع `diclin_proj` في VS Code (إضافة Live Server من Ritwick Dey مثبّتة).
2. اضغط **Go Live** في الشريط السفلي. يفتح المتصفح وحده على `http://localhost:5500/`، و`index.html` يحوّلك إلى صفحة الدخول أو إلى صفحتك الرئيسية.

الإعدادات في [.vscode/settings.json](../../.vscode/settings.json): الجذر `frontend`، المنفذ 5500، العنوان `localhost`. **لا تغيّرها** — الـ API يقبل هذا العنوان فقط (`Cors:AllowedOrigins`). إن كان المنفذ 5500 مشغولاً (مثلاً بخادم Python أدناه) لا يبدأ Live Server أو تصل الطلبات للخادم الآخر: أوقف الخادم الآخر أولاً، ولا تشغّل الطريقتين معاً.

بديل دون VS Code (من مجلد المشروع، ثم افتح `http://localhost:5500/` **بكلمة `localhost` وليس `127.0.0.1`**):

```powershell
python -m http.server 5500 --bind 127.0.0.1 -d frontend
```

الروابط تبقى بامتداد `.html` (`/login.html`) في الطريقتين؛ كلا الخادمين لا يدعم الروابط بدونه.

**الربط بالـ API:**
- العنوان الافتراضي `http://localhost:5009/api/v1` في [js/core/config.js](../../frontend/js/core/config.js). لتغييره لصفحة دون تعديل الكود: `<meta name="diclin-api" content="https://…/api/v1">`.
- الـ API لا يقبل طلبات المتصفح إلا من العناوين المكتوبة في `Cors:AllowedOrigins`، والافتراضي هناك `http://localhost:5500`. لذلك تعمل الواجهة على 5500. إن شغّلتها على منفذ آخر، أضف عنوانه هناك.

## 2. صفحات المرجع (`frontend/design/`)

| الصفحة | ماذا تعرض |
|---|---|
| `tokens.html` | الألوان، الخط، المسافات، الأيقونات، التدرجات — من `tokens.css` مباشرة |
| `components.html` | كل المكوّنات حيّة: الأزرار، الحقول وأخطاؤها، الجداول، النوافذ، اللوحة الجانبية، الرسائل |
| `staff-shell.html?role=Secretary\|Dentist\|HeadDentist\|Admin` | هيكل الطاقم لكل دور |
| `patient-shell.html?tab=…` | هيكل المريض (افتحه بعرض الجوال: Valley وإخفاء الشريط) |

أدوات:
- `check_contrast.py` — يفحص تباين 33 زوجاً من النص والخلفية في `tokens.css`: `python -I frontend/design/check_contrast.py frontend/css/tokens.css`. شغّله بعد أي تعديل لون.
- `build_sprite.py` — يبني `icons/icons.svg` من أيقونات Tabler (§8).

## 3. هيكل المجلدات

```
frontend/
├── index.html            ← يوجّه المستخدم المسجّل لصفحته الرئيسية، وغيره لصفحة الدخول
├── login.html … *.html   ← صفحات الطاقم والزائر (أسماؤها في SCREENS.md §4)
├── patient/*.html        ← صفحات المريض الأربع
├── css/
│   ├── tokens.css        ← كل القيم: ألوان، خط، مسافات، أحجام، حركة (6 طبقات)
│   ├── base.css          ← الأساسيات: الخط، العناوين، حلقة التركيز
│   ├── components.css    ← كل المكوّنات المشتركة
│   └── layout.css        ← الهياكل الثلاثة: الطاقم، المريض، الدخول
├── js/
│   ├── core/             ← config · session · api · auth · format
│   ├── ui/               ← dom · icons · toast · dialog · drawer · forms · menu
│   ├── shell/            ← staff-shell · patient-shell
│   └── pages/            ← ملف لكل صفحة
├── icons/icons.svg       ← الأيقونات المستعملة فقط (+ LICENSE-tabler.txt)
├── fonts/                ← Inter 400/500/600 (+ Inter-LICENSE.txt)
└── design/               ← صفحات المرجع والأدوات (لا تُستعمل في الإنتاج)
```

## 4. الطبقات — الاتجاه من الأعلى للأسفل فقط

```
pages/*.js  →  shell/ + ui/  →  core/  →  API
```

| القاعدة | السبب |
|---|---|
| **الصفحة لا تكتب `fetch` أبداً.** كل طلب عبر `api.get/post/put/del` من `core/api.js`. | مكان واحد للتوكن وتجديده وتحويل الأخطاء — مثل Controller → Service في الـ backend. |
| **`ui/` لا يعرف شيئاً عن الـ API.** | المكوّنات تعرض فقط؛ الصفحة تقرر ماذا تطلب. |
| **لا ألوان ولا أرقام مكتوبة في الصفحات.** كل شيء `var(--…)` من `tokens.css`. | تغيير رقم واحد يغيّر النظام كله؛ فحص التباين يبقى صحيحاً. |
| **لا CSS خاص بصفحة** إلا عند الضرورة، وإن احتجت مكوّناً جديداً أضفه في `components.css`. | يبقى النظام متناسقاً. |

### ترتيب تحميل CSS (ثابت في كل صفحة)

```html
<link rel="stylesheet" href="css/tokens.css">
<link rel="stylesheet" href="css/base.css">
<link rel="stylesheet" href="css/components.css">
<link rel="stylesheet" href="css/layout.css">   <!-- الأخير: الهياكل تعدّل بعض المكوّنات -->
```

## 5. قواعد كتابة الكود

1. **رأس توضيحي في كل ملف JS** (مثل قاعدة الـ Controllers): ماذا يفعل، من يستعمله، أي endpoints، ثم **Value reference** لكل متغير مهم:
   ```js
   // queue.js — Secretary home: today's queue for all dentists.
   // Used by: Secretary, Admin.   API: GET /queue/board, POST /queue/tickets/{id}/…
   // ─ Value reference ─
   // board       = last GET /queue/board response
   // dentistId   = dentist filter above the list; null = all dentists
   ```
2. **أسماء واضحة:** `recordPaymentButton` لا `btn2`. الملفات بحروف صغيرة وشرطة: `patient-form.js`.
3. **لا `innerHTML` مع بيانات أبداً.** ابنِ العناصر بـ `h()` من `ui/dom.js` (يضع النص بـ `textContent`)، فاسم مريض مثل `<img onerror=…>` يبقى نصاً.
4. **كل نص للمستخدم بالإنجليزية**، بصيغة الجمل (Sentence case)، الزر يبدأ بفعل (Save، Approve)، بلا "successfully" وبلا "please".
5. **عند تغيير شاشة:** عدّل `SCREENS.md` أولاً، ثم ابنِ.

## 6. قالب صفحة

### صفحة طاقم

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

const user = await requireRole(['Secretary', 'Admin']);   // غير مسجّل → الدخول؛ دور خاطئ → صفحته الرئيسية
renderStaffShell({ user, active: 'queue' });
// … load data with api.get, render with h() …
```

### صفحة مريض

نفس الشيء مع `<body>` و`<main id="main" class="patient-page">`، و`requireRole(['Patient'])`، و`renderPatientShell({ user, active: 'appointments', unreadCount, onBell })`. للعائلة: `renderFamilySwitcher(container, people, onChange)`.

## 7. المكوّنات — مرجع سريع

### CSS (`components.css`)

| المكوّن | الأصناف |
|---|---|
| أزرار | `btn` + `btn-primary` · `btn-secondary` · `btn-ghost` · `btn-approve` · `btn-reject` · `btn-danger`؛ `btn-sm` · `btn-lg` · `btn-icon` · `btn-block` |
| حقول | `field` › `field-label` + `input` / `select` / `textarea` + `field-help`؛ `input-group` (أيقونة بحث أو زر Show)؛ `check`، `switch` |
| حالات | `badge` + `badge-success` · `-warning` · `-danger` · `-info` · `-neutral`؛ `counter` (`counter-urgent`)؛ `avatar` |
| بطاقات | `card`، `stat-grid` › `stat-card` (`stat-card-hero` لبطاقة واحدة فقط) |
| تنقل داخلي | `tabs` › `tab[aria-selected]`؛ `chip-filter[aria-pressed]` (فلترة)، `chip-person[aria-pressed]` (شخص) |
| جدول | `table-wrap` › `table`؛ `th[aria-sort]` › `table-sort`؛ `table-actions`؛ `pagination`؛ على الجوال `list-cards` › `list-card` |
| قراءة فقط | `details` (dl: dt / dd) — **لا حقول معطّلة للبيانات** |
| رسائل | `banner` + `banner-info` · `-warning` · `-danger` (وضع مستمر)؛ التوست من JS |
| تحميل وفراغ | `skeleton` (`skeleton-row`، `skeleton-circle`)، `empty-state` |
| تخطيط | `page-header`، `page-actions`، `section`، `form-grid`، `btn-row` |

### JS (`ui/`)

| الدالة | الاستعمال |
|---|---|
| `h(tag, attrs, ...children)` | بناء عنصر بأمان |
| `icon(name, { size, label })` | أيقونة من `icons.svg` (`size: 'sm' | 'md' | 'lg'`) |
| `showToast(message, { type, actionLabel, onAction })` | رسالة بعد حدث؛ الخطأ يبقى حتى يُغلق |
| `confirmDialog({ title, message, confirmLabel, cancelLabel, tone })` | يرجع `true/false` |
| `reasonDialog({ …, reasonLabel })` | يرجع السبب أو `null`؛ لا يقبل سبباً فارغاً |
| `formDialog({ title, fields, onSubmit })` | أساس قوالب المبلغ وكلمة المرور والاختيار؛ أخطاء الـ API تظهر تحت الحقول |
| `openDrawer({ title, body, actions, wide, isDirty, onClose })` | لوحة جانبية؛ تسأل قبل إغلاق تعديل غير محفوظ |
| `field({...})`، `passwordField({...})` | حقل كامل (عنوان + مساعدة + مكان الخطأ) |
| `showFieldErrors(form, error.fields)`، `clearFieldErrors(form)` | أخطاء الحقول؛ امسحها عند أول تعديل |
| `withLoading(button, action)` | الزر مشغول حتى ينتهي الطلب (**إلزامي لزر الدفع**) |
| `attachMenu(button, items)` | قائمة منسدلة بلوحة المفاتيح |
| `setNavCounter(key, count)` | عدّاد على بند في قائمة الطاقم |

### `core/`

| الدالة | الاستعمال |
|---|---|
| `api.get(path, query)` / `post` / `put` / `del` | كل الطلبات؛ تخطئ بـ `ApiError` (`status`، `message`، `fields`، `code`) |
| `requireRole(roles)` | أول سطر في كل صفحة محمية؛ `HEAD_DENTIST` لصفحات المسؤول |
| `signIn(phone, password, remember)` / `signOut()` | صفحة الدخول وقائمة الحساب |
| `formatMoney`، `formatDate`، `formatShortDate`، `formatTime`، `formatDateTime`، `formatRelative`، `todayIso`، `initials` | كل الأرقام والتواريخ بشكل واحد |

## 8. الأيقونات

- Tabler Icons outline v3.55.0 (MIT) — 55 أيقونة الآن في `icons/icons.svg`.
- **لإضافة أيقونة:** نزّل ملف SVG الخاص بها من `https://unpkg.com/@tabler/icons@3.55.0/icons/outline/<name>.svg` إلى مجلد مع البقية، ثم:
  `python -I frontend/design/build_sprite.py <مجلد-الأيقونات> frontend/icons/icons.svg`
- **مؤجّل:** حذف الأيقونات غير المستعملة بعد بناء الشاشات (قرار المستخدم).
- ⚠️ لا تكتب `--` داخل تعليق في `icons.svg` (ممنوع في XML والمتصفح يتجاهل الملف كله)، ولا `display:none` على جذره.

## 9. السلوكيات الجاهزة (لا تعِد بناءها في الصفحات)

| السلوك | أين |
|---|---|
| تجديد التوكن عند 401 مرة واحدة ثم إعادة الطلب؛ وإلا صفحة الدخول "Your session expired" | `core/api.js` |
| شريط "Can't reach the server" عند انقطاع الاتصال | `staff-shell.js` (حدث `diclin:offline`) |
| التوكنات في `sessionStorage`، أو `localStorage` عند "Remember this device" | `core/session.js` |
| الشعار ينقل للصفحة الرئيسية للدور | الهيكلان |
| `/` ينقل للبحث عن مريض (الطاقم) | `staff-shell.js` |
| My account / My details تُفتح بحدث `diclin:open-account` (الصفحة تستمع وتفتح اللوحة) | الهيكلان |
| شريط المريض: Valley، الإخفاء عند النزول، الإظهار عند أقل صعود | `patient-shell.js` |
| الحركة تتوقف لمن فعّل "تقليل الحركة" | `tokens.css` |
| أزرار 44px على الشاشات اللمسية | `tokens.css` |

## 9.1 اللغة العربية (قرار المستخدم 2026-12-04)

- الصفحات تُكتب بالإنجليزية فقط. `core/i18n.js` (أول سكربت في `<head>` لكل صفحة) يقرأ `diclin.lang` من `localStorage`، ويضبط `<html lang dir>`، وفي العربية يحمّل `core/i18n-ar.js` (القاموس) ثم `core/i18n-dom.js` (المترجم).
- المترجم يراقب الصفحة ويبدّل كل نص إنجليزي يعرفه، ومعه `placeholder` و`aria-label` و`title` و`alt`. رسائل الـ backend تُترجم من القاموس نفسه.
- **لكل نص جديد في الواجهة:** أضف مفتاحه في `i18n-ar.js`. النص المركّب يُكتب كقالب: `"{0} patients": "{0} مرضى"`. النصوص المفصولة بـ " · " والقوائم المفصولة بـ ", " تُترجم جزءاً جزءاً.
- البيانات (الأسماء وغيرها) لا تحتاج شيئاً: ما لا يعرفه القاموس يبقى كما هو. لمنع الترجمة نهائياً: `translate="no"`. الكلمة بمعنيين: `data-i18n="group"` يبحث عن `"group:Admin"` أولاً.
- CSS: استعمل الخصائص المنطقية (`margin-inline-start`، `inset-inline-end`، `text-align: start`) لا left/right. ما لا يُحل بها في كتلة RTL آخر `layout.css` (منها قلب أيقونات الأسهم).
- الخط العربي IBM Plex Sans Arabic (`fonts/`، رخصة OFL) بالأوزان 400 و500 و600، للحروف العربية فقط عبر `unicode-range`، فلا يُحمَّل في الصفحات الإنجليزية.
- الأرقام غربية، والتواريخ بـ `ar-JO-u-nu-latn` (أسماء الأشهر الأردنية)، والعملة "د.أ." (`core/format.js`).
- مفتاح اللغة `ui/language.js`: في صفحة الدخول، وصفحة الأوقات العامة، وقائمة الحساب، والقائمة الجانبية للمريض.

## 10. قائمة فحص قبل اعتبار صفحة جاهزة

- [ ] مطابقة لوصفها في `SCREENS.md` (المحتوى، الأزرار لكل دور، الحالات الخاصة).
- [ ] `requireRole` بالأدوار الصحيحة؛ الأزرار المخفية لكل دور حسب SCREENS.md §8.
- [ ] الحالات الأربع: تحميل (skeleton)، فارغة (empty-state)، خطأ (toast أو banner)، نجاح (toast).
- [ ] أخطاء 400/422 تحت حقولها؛ 409 برسالة محددة.
- [ ] زر واحد `btn-primary`؛ الأزرار التي ترسل طلباً تستعمل `withLoading`.
- [ ] تعمل بعرض 390px (جوال) و1280px، بلا تمرير أفقي.
- [ ] تعمل بلوحة المفاتيح فقط (Tab، Enter، Esc) وحلقة التركيز ظاهرة.
- [ ] لا أخطاء في الـ console.
- [ ] رأس الملف و Value reference مكتوبان.
- [ ] كل نص جديد له مفتاح في `i18n-ar.js`، والصفحة تعمل بالعربية (RTL) بلا نص إنجليزي ظاهر غير البيانات.
