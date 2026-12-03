# خريطة الواجهات — Diclin

المرجع الوحيد لبناء الواجهة: كم شاشة، لمن، ماذا فيها، بأي ترتيب نبنيها، وكيف تتصرف في كل حالة.
كُتب من قرارات المرحلة الثانية (2.1–2.5) ومن الـ backend في [BACKEND_MAP.md](BACKEND_MAP.md) §7.

- **الحالة:** معتمد — 2026-12-02. يمكن تعديل أي جزء لاحقاً؛ عدّل هنا أولاً ثم ابنِ.
- **الألوان والخط والمسافات:** [frontend/css/tokens.css](../frontend/css/tokens.css)، ومرجعها الحي [frontend/design/tokens.html](../frontend/design/tokens.html).
- **كيف تُبنى صفحة:** [FRONTEND.md](FRONTEND.md) — الهيكل، الطبقات، القوالب، المكوّنات، قائمة الفحص. المكوّنات حيّة في [frontend/design/components.html](../frontend/design/components.html).
- **المرحلة القادمة:** الرابعة — بناء الشاشات بترتيب §12.

---

## 1. القرارات الأساسية

| القرار | التفاصيل |
|---|---|
| **اللغة** | كل الشاشات والنصوص والإشعارات **بالإنجليزية**، من اليسار لليمين (`lang="en"`, `dir="ltr"`). نصوص إشعارات الـ backend إنجليزية أصلاً. |
| **الوضع الليلي** | مؤجل. كل الألوان متغيرات CSS، فيضاف لاحقاً بإعادة تعريف طبقة الأدوار فقط. |
| **التقنية** | HTML / CSS / JavaScript عادي، ملف لكل صفحة، يتصل بالـ API (`/api/v1`) بـ JWT. |
| **3 أشكال فقط** | **صفحة**: مكان في القائمة له رابط ويُقضى فيه وقت. **لوحة جانبية**: تفاصيل أو نموذج متوسط والقائمة تبقى ظاهرة خلفها. **نافذة**: إجراء قصير (تأكيد أو 1–4 حقول). |
| **إخفاء أم تعطيل** | **نُخفي** ما لا يستطيع الدور فعله أبداً. **نعطّل مع السبب** ما هو ممنوع الآن فقط ("Opens at 9:30"). الـ backend هو الحارس الحقيقي؛ الواجهة للراحة فقط. |
| **الدور** | من `GET /auth/me` (الدور + `IsHeadDentist`). صفحة ليست للدور ← تحويل إلى صفحته الرئيسية (بدون رسالة خطأ). |
| **الألوان في الحالات** | اللون يقول ما يجب فعله: كهرماني = ينتظر إجراءً، أزرق = يحدث الآن، أخضر = تم، أحمر = مشكلة، رمادي = مغلق. الشارة دائماً نقطة + نص. |

## 2. الأدوار والصفحة الأولى بعد الدخول

| الدور | الصفحة الأولى |
|---|---|
| الزائر (بدون دخول) | `login.html` |
| المريض | `patient/appointments.html` |
| السكرتيرة | `queue.html` |
| الطبيب | `my-day.html` |
| الطبيب المسؤول | `my-day.html` (+ "All dentists") — ليس دوراً خامساً، بل طبيب بأقسام إضافية |
| المدير | `dashboard.html` |

## 3. العدد النهائي

| النوع | العدد |
|---|---|
| **صفحات** | **24** — الزائر 2، المريض 4، الطاقم 17، الخطأ 1 |
| **لوحات جانبية** | **12** |
| **قوالب نوافذ** | **6** (تغطي ~30 نافذة) |
| **مكوّنات مميزة** | جرس الإشعارات، مبدّل العائلة، البحث السريع عن مريض، جدول المواعيد بالطبيب، بطاقة يوم الزيارة، مخطط الأسنان |

---

## 4. الصفحات (24)

### الزائر (2)

| # | الملف | الصفحة | المحتوى | الـ API |
|---|---|---|---|---|
| 1 | `login.html` | Sign in | **تصميم المستخدم (معتمد في النموذج الأولي):** بطاقة صغيرة (360) في الوسط، توهّج أزرق متدرج كبير خلفها؛ الشعار دائرة كحلية بسن أبيض فوق **هالة دائرية بيضاء تخرج بانسياب من حافة البطاقة العليا**؛ السن يُرسم بخط يبدأ من نقطة عند الفتح، والضغط على الشعار يعيد الرسم؛ كلمة "Diclin" ضخمة باهتة **في أعلى الصفحة بالوسط** (الكمبيوتر 260px، الجوال 112px لتظهر كاملة والبطاقة تنزل تحتها). العنوان "Sign in". الهاتف + كلمة المرور (Show) + Remember this device. لا "نسيت كلمة المرور": "Ask the clinic's reception to set a new one". بعد الدخول: الصفحة السابقة (روابط من داخل الموقع فقط) أو الصفحة الرئيسية للدور. | `POST /auth/login` |
| 2 | `schedule.html` | Public schedule | اختيار الطبيب ثم أسبوعه: الفارغ والمحجوز (بدون أسماء). | `GET /dentists`, `GET /schedule` |

### المريض (4) — التصميم يبدأ من الجوال

| # | الملف | الصفحة | المحتوى | الـ API |
|---|---|---|---|---|
| 3 | `patient/appointments.html` | **My appointments** (الرئيسية) | تحت الشريط مباشرة: **بطاقة الموعد القادم**، تصبح يوم الموعد **بطاقة الطابور** مع "I've arrived" (§11). ثم القادمة والسابقة (بطاقات، لا جدول)، وزر Book. تنبيه صغير فقط إذا كان عليه مبلغ. | `GET /appointments/mine`, `GET /queue/me`, `POST /queue/arrival`, `POST /appointments/{id}/status` (إلغاء بسبب) |
| 4 | `patient/book.html` | **Book appointment** | **شاشة واحدة** معبّأة مسبقاً: لمن (تُتخطى إن لم يكن له أبناء) ← الطبيب (آخر طبيب زاره مختار) ← اليوم ← الأوقات الفارغة. السبب اختياري. | `GET /patients/me/family`, `GET /dentists`, `GET /dentists/{id}/available-slots`, `POST /appointments/requests` |
| 5 | `patient/record.html` | **Medical record** | الزيارات وخطط العلاج (تفاصيل الزيارة في لوحة جانبية). لاحقاً: مخطط الأسنان للقراءة. | `GET /treatments/mine`, `GET /treatment-plans/mine` |
| 6 | `patient/bills.html` | **Bills & payments** | **الرصيد في الأعلى**، ثم الفواتير والدفعات. | `GET /invoices/balance`, `GET /invoices/mine`, `GET /payments/mine` |

### الطاقم (17)

| # | الملف | الصفحة | لمن | المحتوى | الـ API الأساسي |
|---|---|---|---|---|---|
| 7 | `queue.html` | **Queue** | السكرتيرة (الرئيسية)، المدير | قائمة واحدة لكل المرضى مع اسم الطبيب: في الغرف، المنتظرون، بانتظار التأكيد، لم يصلوا بعد، انتهوا اليوم مع فواتيرهم، والغرف. زر Refresh + "Updated 2 min ago". | `GET /queue/board` + إجراءات `/queue/tickets/*`, `/queue/check-in`, `/queue/delay-notice`, `POST /rooms/{id}/status` |
| 8 | `my-day.html` | **My day** | الطبيب (الرئيسية)، المسؤول | مريض غرفتي (Start / Record visit / Done / Estimate)، من ينتظرني (Call)، مواعيد اليوم، الخطط المفتوحة، فواتير للمراجعة، Delay notice. المسؤول: مبدّل "All dentists". | `GET /dashboards/dentist`, `GET /queue/board?dentistId=` |
| 9 | `dashboard.html` | **Dashboard** | المدير (الرئيسية) والمسؤول، **كلاهما مع المال** (قرار صاحب العيادة 4 ديسمبر 2026) | الآن (منتظرون، غرف)، أشياء تنتظر قراراً (طلبات شراء للموافقة، فواتير للمراجعة، نواقص — كل بطاقة رابط)، المال، دخل كل طبيب، مبدّل الفترة. | `GET /dashboards/clinic`, `GET /dashboards/dentist?dentistId=` |
| 10 | `appointments.html` | **Appointments** | السكرتيرة، الطبيب (مواعيده فقط)، المسؤول، المدير | **اختيار الطبيب فوق الجدول**؛ أسبوع/يوم: "+ Free" ← لوحة الحجز معبّأة (ضغطتان)، المحجوز = اسم + شارة ← تفاصيل الموعد، أيام العطلة "Off". تبويب الطلبات المعلّقة. الطبيب العادي بدون اختيار. | `GET /schedule` (≤31 يوماً) + `GET /appointments`, `POST /appointments`, `PUT /appointments/{id}`, `POST /appointments/{id}/status` |
| 11 | `patients.html` | **Patients** | كل الطاقم | بحث (اسم/هاتف)، ترتيب، تبويب الأرشيف. بلا نتائج ← "Register new patient" بالرقم المكتوب. | `GET /patients`, `GET /patients/archive` |
| 12 | `patient.html?id=` | **ملف المريض** | كل الطاقم | تبويبات: Details، **Dental chart**، Appointments، Visits، Plans، Invoices & balance، Family، Notifications (سكرتيرة/مدير). التاريخ الطبي في الأعلى للطبيب. مؤرشف ← شريط "Archived · Restore" وكل التعديل مخفي. | `GET /patients/{id}` + قوائم كل تبويب بـ `patientId` |
| 13 | `patient-form.html?id=` | **New / Edit patient** | السكرتيرة، المدير | **Contact & login في الأعلى** (الهاتف، رقم الإشعارات، زر Set password)، ثم Personal، ثم Medical history، ثم حقائق للقراءة كنص (رقم المريض، تاريخ التسجيل). القاصر: وليّ الأمر إلزامي والهاتف اختياري. | `POST /patients`, `PUT /patients/{id}` |
| 14 | `visit.html?appointmentId=` | **Record visit** | الطبيب، المسؤول | التشخيص، الملاحظات، الخطة، الخدمات مع السن (حقل رقم الآن، المخطط لاحقاً). إن أدخلت السكرتيرة الخدمات: بدل الجدول "Reception already entered N services · Review invoice". بعد الحفظ: **Book follow-up**. | `POST /treatments`, `PUT /treatments/{id}`, `GET /services` |
| 15 | `working-hours.html` | **Working hours** | الطبيب (من قائمة الصورة الشخصية) | الأسبوع + مدة الموعد (10–240 دقيقة). | `GET/PUT /dentists/me/working-hours` |
| 16 | `invoices.html` | **Invoices** | كل الطاقم | تبويبات: All، With balance، **To review** (افتراضي للطبيب). | `GET /invoices`, `GET /invoices/to-review` + إجراءات الفاتورة |
| 17 | `cash.html` | **Today's cash** (السكرتيرة) / **Cash book** (المدير) | السكرتيرة، المدير | السكرتيرة: مجاميع اليوم حسب الطريقة + المسترجع + الصافي، ثم **حركات اليوم** (الاسترجاع بالسالب والأحمر). المدير: أي فترة. | `GET /dashboards/clinic`, `GET /payments` |
| 18 | `inventory.html` | **Inventory** | كل الطاقم (الطبيب كاملاً أيضاً) | المواد، فلتر Low stock، تبويب سجل الحركات. | `GET /inventory`, `GET /inventory/movements`, `POST/PUT /inventory`, `POST /inventory/{id}/adjustments` |
| 19 | `purchase-orders.html` | **Purchase orders** | كل الطاقم | القائمة حسب الحالة. | `GET /purchase-orders`, `POST /purchase-orders` |
| 20 | `purchase-order.html?id=` | **Purchase order** | كل الطاقم | البنود والملاحظة، الإجراءات حسب الحالة والدور، **الاستلام كامل/جزئي** (جدول بالكمية الواصلة لكل بند). | `GET/PUT /purchase-orders/{id}`, `/status`, `/receive` |
| 21 | `notifications.html` | **Notifications** | السكرتيرة، المدير | السجل وفلاتره، رسالة يدوية، إيقاف المجدول، **Check-up recall** (معاينة ثم إرسال). | `/notifications`, `/notifications/checkup-recall` |
| 22 | `staff.html` | **Staff** | المدير | القائمة (الدور، نشط). الدور يُختار عند الإنشاء فقط. Deactivate: لا يظهر على حسابه، ومعطّل مع السبب لطبيب له مواعيد قادمة. Head dentist للأطباء. | `/users`, `PUT /dentists/{id}/head-dentist` |
| 23 | `settings.html` | **Settings** | المدير | تبويبان: **Services & prices** (لا حذف — إيقاف)، **Rooms** (لا أرشفة وهي مشغولة). | `/services`, `/rooms` |

### النظام (1)

| # | الملف | المحتوى |
|---|---|---|
| 24 | `error.html` | حالتان: **غير موجود** (`?code=notfound`، رابط خاطئ أو معدَّل) و**خطأ غير متوقع** (`?code=unexpected`، الخادم رجع 500 أو الصفحة تعطلت أثناء التحميل). انتهاء الجلسة ليس هنا: صفحة الدخول برسالة ودّية. الممنوع ← تحويل للصفحة الرئيسية. |

---

## 5. اللوحات الجانبية (12)

| # | اللوحة | تُفتح من |
|---|---|---|
| 1 | تفاصيل الموعد وإجراءاته | Appointments، Queue، ملف المريض |
| 2 | حجز موعد / نقله (مع اختيار الوقت) | Appointments، ملف المريض، Record visit (Book follow-up) |
| 3 | Check-in walk-in / emergency (المريض، الطبيب، المكان في الدور) | Queue |
| 4 | خدمات اليوم من الاستقبال ← فاتورة `PendingReview` | Queue (بعد Done) |
| 5 | تفاصيل الفاتورة (البنود + الدفعات) | Invoices، Queue، ملف المريض، Bills (المريض) |
| 6 | تفاصيل الزيارة | ملف المريض، Medical record (المريض) |
| 7 | خطة العلاج: عرض / إنشاء / تعديل | ملف المريض، My day |
| 8 | مادة مخزون وحركاتها | Inventory |
| 9 | إضافة / تعديل مادة | Inventory |
| 10 | إضافة / تعديل موظف | Staff |
| 11 | معاينة Check-up recall | Notifications |
| 12 | **My account** (الطاقم) / **My details** (المريض) | قائمة الصورة الشخصية |

**My account:** القابل للتعديل في الأعلى (Change password — `POST /auth/change-password`، للطاقم فقط)، ثم البيانات **نصاً عادياً لا حقولاً معطّلة** + "Ask the admin to change these". الطبيب: تخصصه ورقم ترخيصه ورابط Working hours. المريض (My details): بلا تغيير كلمة مرور، "Ask reception to change your password".

## 6. قوالب النوافذ (6)

| القالب | النوافذ |
|---|---|
| **Confirm** | موافقة على موعد، تأكيد الوصول، استرجاع من الأرشيف، اعتماد مراجعة فاتورة، إرسال / موافقة طلب شراء، Delay notice، تعطيل / تفعيل موظف |
| **Confirm + reason** (السبب إلزامي) | رفض موعد، إلغاء موعد (المريض أو العيادة)، أرشفة مريض، Leave من الطابور، نقل صاحب موعد في الدور، إلغاء طلب شراء |
| **Amount** | تسجيل دفعة (المبلغ + الطريقة، لا يتجاوز المتبقي)، استرجاع (المبلغ + السبب) |
| **Password** | **Set password للمريض**، Enable login (هاتف + كلمة مرور)، Change password للموظف |
| **Pick** | Call ← غرفة متاحة، ربط وليّ أمر، رقم الإشعارات، Estimate (دقائق)، مكان المريض في الدور |
| **Short form** | تعديل كمية المخزون، إضافة / حذف بند فاتورة، رسالة يدوية، إضافة / تعديل خدمة أو غرفة |

## 7. مكوّنات مميزة

| المكوّن | السلوك |
|---|---|
| **جرس الإشعارات** (المريض) | لا صفحة صندوق. الكمبيوتر: مربع منبثق، الضغط على رسالة يفتحها مكانها. الجوال: لوحة من الأسفل. التمرير لعرض الأقدم، "Mark all as read". `GET /notifications/mine`, `/unread-count`, `/read`, `/mine/read-all`. الأطباء لا يرون الإشعارات. |
| **مبدّل العائلة** (المريض) | شرائح `[All] [Me] [Omar]` أعلى My appointments و Medical record و Bills — يظهر فقط لمن له أبناء. |
| **بحث سريع عن مريض** (الطاقم) | في الشريط العلوي، بالاسم أو الهاتف، النتيجة تفتح الملف. |
| **جدول المواعيد بالطبيب** | §4 رقم 10. المريض يرى نفس الشكل بالفارغ فقط والمحجوز رمادي بلا أسماء. |
| **بطاقة يوم الزيارة** | §11. |
| **مخطط الأسنان 2D** | SVG بترقيم FDI (11–48)، 5 أسطح لكل سن، لون لكل حالة، ملاحظة لكل سجل، تاريخ لكل سن، لا حذف. تبويب في ملف المريض (الطبيب يعدّل، السكرتيرة تقرأ) + اختيار السن في Record visit. **3D لاحقاً** للشرح فقط. **يحتاج backend جديداً (§13).** |

---

## 8. الصلاحيات: من يرى ماذا

👁 يقرأ · ✏️ يعمل · — لا يرى

| الصفحة | السكرتيرة | الطبيب | المسؤول | المدير |
|---|---|---|---|---|
| Queue | ✏️ الرئيسية | — (طابوره في My day) | — | ✏️ |
| My day | — | ✏️ الرئيسية | ✏️ + كل الأطباء | — |
| Dashboard | — (صندوقها في Today's cash) | — | 👁 مع المال | 👁 مع المال |
| Appointments | ✏️ كل الأطباء | ✏️ مواعيده | ✏️ الكل | ✏️ الكل |
| Patients | ✏️ | 👁 | 👁 | ✏️ |
| ملف المريض | ✏️ | 👁 + مخطط وزيارات وخطط | نفس الطبيب لكل المرضى | ✏️ |
| نموذج المريض | ✏️ | — | — | ✏️ |
| Record visit | — | ✏️ | ✏️ | — |
| Working hours | — | ✏️ | ✏️ | — |
| Invoices | ✏️ | 👁 + مراجعة فواتيره | 👁 + مراجعة الكل | ✏️ + استرجاع |
| Today's cash / Cash book | ✏️ اليوم | — | — | 👁 أي فترة |
| Inventory | ✏️ | ✏️ | ✏️ | ✏️ |
| Purchase orders | ✏️ إرسال واستلام | ✏️ مسوداته | ✏️ مسوداته | ✏️ + موافقة |
| Notifications | ✏️ | — | — | ✏️ |
| Staff، Settings | — | — | — | ✏️ |

### الأزرار في الصفحات الأكثر استعمالاً

**ملف المريض**

| الزر | السكرتيرة | الطبيب | المدير |
|---|---|---|---|
| Edit، Set password، Enable login | ✓ | | ✓ |
| Guardian، Notification number | ✓ | | ✓ |
| Archive / Restore | ✓ | | ✓ |
| Book appointment | ✓ | ✓ | ✓ |
| Record visit، New plan | | ✓ | |
| تعديل Dental chart | | ✓ | |
| تبويب Notifications | ✓ | | ✓ |

**Appointments**

| الزر | السكرتيرة | الطبيب | المدير |
|---|---|---|---|
| New، Move | ✓ | ✓ لنفسه | ✓ |
| Approve، Reject، Cancel، Complete | ✓ | ✓ لمواعيده | ✓ |
| اختيار الطبيب | ✓ | (المسؤول فقط) | ✓ |

**Invoices**

| الزر | السكرتيرة | الطبيب | المدير |
|---|---|---|---|
| Record payment | ✓ | | ✓ |
| Enter today's services | ✓ | | ✓ |
| تصحيح البنود | قبل المراجعة فقط | ✓ فواتيره | ✓ |
| Review | | ✓ فواتيره (المسؤول: الكل) | ✓ |
| Refund | | | ✓ |

**Queue و My day**

| الزر | السكرتيرة | الطبيب | المدير |
|---|---|---|---|
| Confirm arrival، Check-in walk-in | ✓ | | ✓ |
| Move in queue، Leave | ✓ | | ✓ |
| Call، Start، Done، Requeue | ✓ | ✓ مرضاه | ✓ |
| Estimate | | ✓ | |
| Delay notice، Room ready | ✓ | ✓ | ✓ |

**Purchase orders**

| الزر | السكرتيرة | الطبيب | المدير |
|---|---|---|---|
| New draft | ✓ | ✓ | ✓ |
| Edit draft | ✓ أي مسودة | ✓ مسوداته | ✓ |
| Submit، Return to draft | ✓ | | ✓ |
| **Approve** | | | ✓ |
| Receive، Cancel | ✓ | | ✓ |

---

## 9. التنقل

**المريض:** شريط علوي (الشعار، الجرس، الصورة الشخصية) + مبدّل العائلة. على الجوال **شريط سفلي**: Appointments · Book · Record · Bills. على الكمبيوتر تنتقل البنود للشريط العلوي.

**الطاقم:** قائمة جانبية على **اليسار** + شريط علوي (عنوان الصفحة، البحث السريع عن مريض، قائمة الصورة الشخصية: My account، Working hours للطبيب، Sign out). العدّادات (②) لما ينتظر إجراءً.

**الشعار (الطاقم والمريض):** الضغط على شعار العيادة ينقل دائماً إلى **الصفحة الرئيسية للدور** (§2) — طلب المستخدم، 2026-12-02. و`index.html` يوجّه المستخدم المسجّل لصفحته الرئيسية، وغيره لصفحة الدخول.

| السكرتيرة (8) | الطبيب (6) | المدير (11، مجموعات) |
|---|---|---|
| Queue | My day | Dashboard |
| Appointments (طلبات معلّقة) | Appointments | **Operations:** Queue · Appointments · Patients |
| Patients | Patients | **Finance:** Invoices · Cash book |
| Invoices | Invoices (للمراجعة) | **Stock:** Inventory · Purchase orders (للموافقة) |
| Today's cash | Inventory | **Admin:** Notifications · Staff · Settings |
| Inventory | Purchase orders | |
| Purchase orders | المسؤول: + Dashboard (مع المال) | |
| Notifications | | |

## 10. مسارات العمل الأساسية

**1. حجز من المريض**
Book (Pending) ← عدّاد على Appointments عند السكرتيرة ← Approve أو Reject بسبب ← إشعار في الجرس + تذكير SMS قبل 24 ساعة وقبل ساعة.

**2. يوم الزيارة**
1. "I've arrived" ظاهر من الصباح، يتفعّل قبل الموعد بـ 30 دقيقة حتى 15 بعده (My appointments).
2. يظهر في Queue تحت "To confirm".
3. السكرتيرة ✓ Confirm بعد أن تراه ← يدخل الدور، المريض يرى "2 ahead".
4. Call ← غرفة متاحة ← الغرفة مشغولة، المريض يرى اسمها.
5. الطبيب Start ← Record visit بالخدمات ← الفاتورة.
6. Done ← الغرفة **قيد التعقيم**، المريض في "Finished today" مع فاتورته.
7. السكرتيرة تسجّل الدفعة ← تظهر في Today's cash.
8. Room ready ← الغرفة متاحة.

بديل الخطوة 5: السكرتيرة تُدخل خدمات اليوم بعد Done ← فاتورة بانتظار المراجعة، المريض يدفع فوراً، الطبيب يراجعها لاحقاً من Invoices ← To review.

**3. بدون موعد / طارئ:** Check-in walk-in (المريض، الطبيب، المكان) ← يكمل من الخطوة 4.

**4. مريض جديد:** New patient ← (بالغ) Enable login ← يدخل المريض ويرى مواعيده.

**5. نقص في المخزون:** Low stock ← مسودة طلب شراء مع ملاحظة ← Submit ← عدّاد عند المدير ← Approve ← Receive كامل/جزئي ← المخزون يتحدث تلقائياً.

**6. تذكير المراجعة:** Notifications ← Check-up recall ← معاينة (من وكم) ← Send (داخل التطبيق + SMS).

---

## 11. الحالات

### الموحّدة لكل شاشة

| الحالة | السلوك |
|---|---|
| تحميل | Skeleton بشكل المحتوى. الزر المضغوط: مؤشر + يتوقف حتى ينتهي الطلب (لا دفعة مكررة). |
| فارغة | عنوان + سطر + زر (دعوة لا اعتذار). مثال Queue: "No one is waiting" + "Check in a walk-in". |
| 400 / 422 | الرسالة تحت الحقل؛ رسالة الـ backend كما هي. |
| 409 | رسالة محددة + تحديث تلقائي (مثال: "This time was just booked" ثم تتحدث الأوقات). |
| 403 | تحويل إلى الصفحة الرئيسية + رسالة قصيرة. |
| 401 | تجديد التوكن بصمت (`POST /auth/refresh`)؛ إن فشل ← Sign in مع "For your safety, sign in again to pick up where you left off." ثم العودة لنفس الصفحة بعد الدخول (لا تظهر "expired" ولا "signed out" للمستخدم). |
| 500 | عند تحميل الصفحة: `error.html?code=unexpected`. عند إجراء (حفظ، دفع…): رسالة خطأ مع Retry، والصفحة تبقى كما هي. |
| لا اتصال | شريط "Can't reach the server" + Retry. |
| نجاح | رسالة قصيرة تختفي وحدها ("Payment recorded" — بلا "successfully"). |
| بيانات قديمة | الطابور لا يتحدث تلقائياً (قرار الـ backend): Refresh + "Updated 2 min ago"، ويتحدث بعد كل إجراء. |

### الخاصة

**بطاقة يوم الزيارة (My appointments):**
1. "Opens at 9:30" (الزر ظاهر غير فعّال)
2. "I've arrived" (فعّال — `GET /queue/me` يقول متى)
3. "Waiting for reception to confirm"
4. "2 ahead · ~15 min"
5. "Go to Room 2" — **بلون بارز**، الحالة الوحيدة التي تطلب حركة الآن
6. "In treatment"
7. "Done · View invoice"

| الشاشة | الحالة |
|---|---|
| Book | يوم بلا أوقات: "No free times on Sunday · Next free: Tuesday 10:00" (يُختار بضغطة). 3 طلبات معلّقة: الحجز معطّل مع السبب. |
| Queue | كل الغرف مشغولة: Call معطّل "All rooms are busy". غرفة قيد التعقيم: زر Ready بارز. |
| Patients | بلا نتائج: "No patient matches …" + Register new patient بالرقم المكتوب. |
| ملف المريض المؤرشف | شريط "Archived on … · Restore"، التعديل مخفي. |
| Record visit | خدمات من الاستقبال: "Reception already entered N services · Review invoice". |
| Inventory | تحت الحد الأدنى: شارة حمراء Low stock + فلتر سريع. |
| Staff | Deactivate لطبيب له مواعيد: معطّل "Has N upcoming appointments". |
| Settings → Rooms | أرشفة غرفة مشغولة: معطّلة "Room is in use". |

---

## 12. ترتيب البناء

| الدفعة | المحتوى | لماذا هنا |
|---|---|---|
| **0. الأساس** | الهيكل، الاتصال بالـ API (التوكن وتجديده، شكل الأخطاء)، المكوّنات، القوالب الست، `login`، `error` | كل الشاشات تُبنى منها |
| **1. تجهيز العيادة** | Staff، Settings، Working hours، My account | بدونها لا أطباء ولا دوام ولا خدمات |
| **2. المرضى** | Patients، ملف المريض، نموذج المريض، نوافذ كلمة المرور والدخول ووليّ الأمر | كل المسارات تبدأ بمريض |
| **3. المواعيد** | Appointments بالجدول، لوحة الحجز، الموافقة والرفض، `schedule` العام | الطابور يعمل على مواعيد اليوم |
| **4. يوم الزيارة** ⭐ | Queue، My day، Record visit (حقل رقم للسن)، Invoices، Today's cash | **العيادة تستطيع تشغيل يوم كامل** |
| **5. تطبيق المريض** | الصفحات الأربع + الجرس + مبدّل العائلة | العيادة تعمل بدونه |
| **6. المخزون** | Inventory، Purchase orders | مستقل عن مسار المريض |
| **7. الإدارة** | Dashboard، Cash book، Notifications، الاسترجاع | تعتمد على بيانات كل ما سبق |
| **8. مخطط الأسنان** | 2D بدل حقل رقم السن | ينتظر الـ backend |

---

## 13. أعمال الـ backend المرتبطة بالواجهة

| العمل | الحالة | التفاصيل |
|---|---|---|
| **سجلات الأسنان** (مخطط 2D) | لم يبدأ — يلزم قبل الدفعة 8 | جدول جديد (المريض، رقم السن FDI، السطح، الحالة، الملاحظة، الطبيب، التاريخ، بلا حذف) + جلب مخطط المريض + إضافة سجل + تصحيحه. |
| **صندوق السكرتيرة = اليوم فقط** | **مؤجل** (قرار المستخدم 2026-12-02) | `BillingService.SearchPaymentsAsync`: للسكرتيرة بلا تواريخ ← اليوم، تاريخ آخر (حتى مع `patientId`) ← 403؛ المدير بلا تغيير؛ اختبارات e2e. حتى يُبنى: الواجهة تعرض اليوم فقط. |
| تعليق قديم | بسيط | `UpdatePatientDto` يقول إن المريض يعدّل بيانات تواصله، ولا يوجد endpoint لذلك. |
| منفذ الواجهة و CORS | ✅ محلول (2026-12-02) | المنفذ 5500 صار متاحاً، فالواجهة تعمل على `http://localhost:5500` وهو المسموح أصلاً في `Cors:AllowedOrigins`. لا حاجة لتعديل الـ backend. |

## 14. سجل التغييرات

| التاريخ | التغيير |
|---|---|
| 2026-12-02 | الإصدار الأول: 24 صفحة، 12 لوحة، 6 قوالب نوافذ (المرحلة الثانية 2.1–2.5). |
| 2026-12-02 | المرحلة الثالثة: الخط Inter، المسافات، الهياكل، المكوّنات، الأيقونات، الحركة (Valley + إخفاء شريط المريض عند النزول)، شكل خطأ الحقول، الرسائل أعلى الشاشة على الجوال. الشعار ينقل للصفحة الرئيسية. الدليل في [FRONTEND.md](FRONTEND.md). |
| 2026-12-02 | المرحلة الرابعة، الدفعة 0: `login.html` بتصميم المستخدم، `error.html` بحالتين. انتهاء الجلسة صار رسالة ودّية في صفحة الدخول بدل صفحة خطأ. |
| 2026-12-02 | تصميم Sign in النهائي بعد جولات على النموذج الأولي: بطاقة أصغر، هالة بيضاء دائرية خلف الشعار، Diclin أعلى الصفحة، العنوان "Sign in". |
| 2026-12-03 | Sign in يظهر كاملاً بلا تمرير: المسافة العليا وحجم كلمة Diclin يصغران مع ارتفاع النافذة. |
| 2026-12-03 | المرحلة الرابعة، الدفعة 1: Staff، Settings، Working hours، My account. اختُبرت على الـ API كمدير (ما عدا Working hours: تحتاج دخول طبيب). My account للمدير يقول "Change your name, phone number or email from Staff" (للمراجعة لاحقاً). |
| 2026-12-03 | المرحلة الرابعة، الدفعة 2: `patients.html` (تبويبا Patients و Archive بالعدد، بحث، ترتيب، بطاقات على الجوال، "Register {phone}" عند عدم وجود نتيجة)، `patient.html` (الرأس والقائمة، شريطا الأرشيف والتاريخ الطبي، 8 تبويبات، نوافذ كلمة المرور والدخول ورقم الإشعارات ووليّ الأمر والأرشفة)، `patient-form.html` (تسجيل وتعديل، وليّ الأمر للقاصر، شريط حفظ ثابت). اختُبرت على الـ API: تسجيل بالغ وقاصر، الدخول، رقم الإشعارات، التعديل، الأرشفة والاسترجاع، ومنع أرشفة وليّ أمر له تابع نشط. زر Book appointment معطّل حتى الدفعة 3. |
| 2026-12-03 | المرحلة الرابعة، الدفعة 3: `appointments.html` (تبويبا Schedule و Requests بالعدد، اختيار الطبيب، أسبوع يبدأ السبت ويوم، Free للحجز، أجندة يومية على الجوال)، لوحة الحجز والنقل (بحث المريض، المدة، الأيام، الأوقات الحرة، "Next free"، رسالة 409)، لوحة تفاصيل الموعد (موافقة، رفض وإلغاء بسبب، نقل، Mark completed من يوم الموعد)، و`schedule.html` العامة بلا دخول (4 أسابيع، Free/Booked/Off، الوقت الحر يفتح Sign in). زر Book في ملف المريض صار يعمل، وصفوف مواعيده تفتح التفاصيل. اختُبرت على الـ API. |
| 2026-12-03 | المرحلة الرابعة، الدفعة 4: `queue.html` (الغرف مع "Room is ready"، To confirm، In rooms، Waiting، Not here yet، Finished today، نوافذ Call و Move و Leave و Delay notice، ولوحة Check in walk-in)، `my-day.html` (مريضي في الغرفة مع التاريخ الطبي، How long?، Waiting for me، مواعيد اليوم، فواتير للمراجعة، الخطط المفتوحة)، `visit.html` (التشخيص والملاحظات والخطة، جدول الخدمات، تنبيه عند إدخال الاستقبال للخدمات)، `invoices.html` (All و With balance و To review، لوحة الفاتورة مع Record payment و Mark reviewed و Refund للمدير، Enter today's services)، `cash.html` (Today's cash للسكرتيرة و Cash book للمدير بفترة). اختُبرت للقراءة فقط بحسابَي سكرتيرة وطبيب تجريبيين، بلا كتابة في قاعدة البيانات. |
| 2026-12-03 | المرحلة الرابعة، الدفعة 5 (تطبيق المريض): الشريط العلوي للمريض صار بتدرّج الكحلي نفسه للموظفين، وعلى الجوال زر قائمة يفتح قائمة جانبية (الصفحات الأربع، My details، Sign out). الجرس يعرض عدد غير المقروء ويفتح لوحة الإشعارات مع Mark all as read. `patient/appointments.html` (البطاقة العليا: Go to room، في الطابور مع عدد من قبلك والانتظار، Arrival sent، I've arrived، الموعد القادم مع Change time و Cancel؛ شريط "You owe"؛ Coming up مع Cancel أو Withdraw request بسبب؛ Past مع سبب الرفض أو الإلغاء)، `patient/book.html` (For للتابعين، الطبيب، 4 أسابيع بأيام العطلة رمادية، الأوقات الحرة، Fully booked مع Next free، ملخص، Send request)، `patient/record.html` (Visits و Treatment plans، لوحة الزيارة بخدماتها من الفاتورة)، `patient/bills.html` (المبلغ المستحق، Invoices و Payments، لوحة الفاتورة، `?open=`). اختُبرت للقراءة فقط بحساب المريض التجريبي. لم تُجرَّب: الإلغاء، I've arrived، الإرسال الفعلي للطلب، وأزرار العائلة (المريض التجريبي بلا تابعين). |
| 2026-12-03 | المرحلة الرابعة، الدفعة 6: `inventory.html` (شريط Low stock مع "Order low-stock items"، تبويبات Items و Low stock و History بالعدد، بحث، "Show archived items"، لوحة المادة مع آخر 5 تغييرات و See all، Archive و Restore، نافذة Change stock: Used و Damaged or expired و Correction مع Add/Remove وسطر "After saving"، لوحة Add/Edit item)، `purchase-orders.html` (تبويبات All و Drafts و Waiting for approval و Ordered و Received و Cancelled، شريط وعدّاد القائمة للمدير بالطلبات المنتظرة، لوحة الطلب بخطوة لكل حالة وأزرار حسب الدور، Receive delivery كامل أو جزئي مع إغلاق الباقي، لوحة New/Edit order مع "Add all low-stock items"، `?new=low` و`?open=`). اختُبرت ببيانات تجريبية بحسابَي السكرتيرة والطبيب: إضافة المواد، الاسم المكرر، Change stock بأنواعه وأخطائه، Archive و Restore، See all، طلب من المواد الناقصة، Send for approval و Return to draft و Edit، ومسودة الطبيب. قائمة الطلبات من الـ API لا تُرجع أسماء المواد، فتُؤخذ من Inventory. ثم بحساب مدير تجريبي (Test Admin): عدّاد القائمة وشريط الانتظار، Approve، و Receive delivery جزئي ثم كامل مع أخطائه، وزيادة المخزون وسطور Delivery في History. |
| 2026-12-04 | المرحلة الرابعة، الدفعة 7: `dashboard.html` للمدير والطبيب الرئيسي (Right now، Waiting for a decision بست بطاقات تفتح الصفحة المعنية، اختيار الفترة Today و This week و This month و Pick dates، Appointments، In the box today، Money: Collected و Refunded و Billed و Owed by patients و Net received حسب طريقة الدفع، جدول Dentists مع Billed)، `my-income.html` للأطباء (Billed و Collected و Still owed، Work، والطبيب الرئيسي يختار أي طبيب `?dentistId=`؛ أُضيفت للقائمة)، `notifications.html` للسكرتيرة والمدير (Sent and scheduled مع فلاتر المريض والنوع والحالة والتاريخ وشريط SMS الفاشلة ولوحة التفاصيل، New message بالتطبيق أو SMS والآن أو لاحقاً، Check-up recall). `purchase-orders.html` يفتح التبويب من `#waiting` و`#ordered`. اختُبرت للقراءة فقط: Dashboard بحساب Test Admin، Notifications بحساب Test Admin، My income بحساب Test Dentist. بعد تشغيل الـ backend من `diclin_backend` ظهرت Collected 20.00 و Still owed 10.00 صحيحة (كانت نسخة أقدم تعمل)، وتظهر "—" إن لم يصل الرقم. لم تُجرَّب: عرض الطبيب الرئيسي (لا حساب تجريبي له)، وإرسال رسالة و Stop و Recall (كتابة في قاعدة البيانات). |
| 2026-12-04 | توحيد أسماء الحالات (قرار المستخدم): المواعيد في كل الشاشات بكلمات الـ backend، Pending (برتقالي) و Approved (أزرق) و Completed و Cancelled و Rejected (رمادي، فالمغلق ليس مشكلة)؛ إلغاء الخطة رمادي؛ الرسالة الموقوفة Stopped في ملف المريض كما في Notifications. تغيّرت: Appointments، ملف المريض، تطبيق المريض (بدل Waiting for approval و Confirmed و Not approved)، Dashboard، أنواع Notifications. مخطط الأسنان (الدفعة 8) مؤجل بقرار المستخدم. |
| 2026-12-04 | My account (قرار المستخدم): كلمة Staff في جملة المدير صارت رابطاً إلى `staff.html` ليعدّل اسمه وهاتفه وإيميله من هناك. الهاتف والإيميل لا يظهران في اللوحة لأن `GET /auth/me` لا يرسلهما، ولا تغيير في الـ backend. |
| 2026-12-04 | مراجعة شاملة (قراءة فقط): كل صفحة لكل دور (السكرتيرة والطبيب والمدير والمريض) فُتحت بعرض 1280 و375 (وتطبيق المريض 320 أيضاً): لا أخطاء، ولا تمرير أفقي، والصفحات الممنوعة تعيد كل دور لصفحته الرئيسية. الطبيب العادي يفتح Queue لمرضاه فقط (مقصود). كل الروابط والملفات المستوردة موجودة. حُذفت 3 استيرادات غير مستعملة ودالة `readForm` غير المستعملة، ولون نص الفاتورة المطبوعة صار من لوحة الألوان. لم تُفحص: `visit.html` (تحتاج موعداً اليوم)، وعرض الطبيب الرئيسي. |
