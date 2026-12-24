# TODIR — خطة الإغلاق الهندسي المحلي قبل شراء السيرفر
**الحالة:** مقترح تنفيذ لصاحب المنتج، وليس شهادة جاهزية أو نتيجة اختبارات جديدة.
**التاريخ:** 24 ديسمبر 2026
**المستودع:** https://github.com/ahmedAbdelal96/todir-erp/tree/dev
**خط الأساس المؤكد من GitHub:** 939984d8bf0ab21dc5ca8a972410190315aee236

## 1. الهدف والقيود

إغلاق كل النواقص القابلة للتنفيذ محليًا في تجربة تجارية قابلة للتشغيل مع عميل أول. لا شراء سيرفر ولا نشر ولا GitHub Actions/CI. الاختبارات المحلية على الجهاز والبيئة المعتمدة هي وسيلة التحقق. لا إعادة بناء Control Plane أو أي وحدة مقبولة دون دليل خلل. لا مخططات موازية: بعد اعتماد هذه الخطة، سجّل المهام والنتائج في TODIR_COMMERCIAL_RELEASE_MASTER_PLAN.md وفي TODIR_REL4_CONTROL_PLANE_IMPLEMENTATION_PLAN.md عند المساس بالـ Control Plane. هذه الوثيقة مقترح handoff وليست بديلاً للوثائق المعتمدة.

اقرأ AGENTS.md والجذر وbackend/frontend AGENTS.md وPRODUCT_ENGINEERING_PRINCIPLES.md والمهارة المناسبة ومالك الوحدة قبل أي تنفيذ. اعمل على dev بعد مطابقة HEAD وorigin/dev والتغييرات القائمة. ابدأ كل مهمة بإعادة إنتاج الفشل المثبت إن أمكن؛ لا تكرر الاختبارات الباهظة المقبولة غير المتأثرة. استخدم عقود المالك وRLS وCAS وidempotency وaudit وOutbox/Inbox القائمة. migrations إضافية للأمام فقط؛ لا تعديل SQL تاريخي أو إضعاف اختبار. لا Reset ولا Seed جديد أو حذف بيانات في قاعدة Development الحالية. أي اختبار قاعدة نظيفة يجب أن يكون على هدف محلي معزول ومصرح به صراحةً، وليس على todir الحالية. لا بيانات حقيقية أو أسرار في fixtures أو logs أو artifacts.

### تعريف الإطلاق الأول المقترح
الشركات المصرية الصغيرة والمتوسطة للتجارة والتوزيع B2B بنظام Managed SaaS: Directory، Catalog/UOM، FinanceBase، Pricing، Tax، Sales، Purchasing، Inventory، Invoicing، Payments (يدوي/تحويل بنكي)، Ledger، Subledger، Accounting، Banking/Treasury بحسب العرض، الموافقات والمستخدمون والتقارير. ضم تبعيات الموديولات الفعلية من registry، بما فيها التبعيات غير الظاهرة للمستخدم؛ لا تعرض تبعية فنية على أنها وعد تجاري مستقل. الباقات تُدار من لوحة TODIR دون hardcoding للسعر أو الخصائص. يظل أي نطاق آخر محفوظًا وغير معروض للبيع كجاهز ما لم يثبت قبوله.

### حالات سجل القبول
CONFIRMED GAP = خلل أو نقص مؤكد من المصدر؛ VERIFY = تحقق لازم وليس ادعاء خلل؛ LOCAL PASS = إثبات محلي؛ BLOCKED EXTERNAL = اعتماد أو مزود/بيئة غير متاح، لا يُحوّل إلى PASS؛ EXCLUDED = قرار مالك منتج موثق مع منع التعرض غير المدعوم. ممنوع GO-LIVE أو شهادة إنتاج استنادًا إلى LOCAL PASS.

## 2. خريطة النواقص ومصادرها

| ID | النقص/التحقق | الحالة والدليل | مصدر |
|---|---|---|---|
| LC-00A | صلاحية خط الأساس، سلامة المستودع، اختبار البناء المحلي | VERIFY؛ CI ليس بوابة. ملاحظة CA2026 المرصودة في IndustryProfileApplication.cs:307 يُعاد التحقق منها بالـ SDK المحلي؛ لا تُعامل كفشل بيئتك | backend/Core/IndustryProfiles/IndustryProfileApplication.cs، Directory.Build.props |
| LC-00B | بيانات ومستندات/أسرار في مستودع عام | VERIFY؛ 33 XLSX تحت docs/files و11 log في الشجرة، لم يُقرأ محتواها؛ تحديد ما إذا كانت بيانات حقيقية | docs/files وdocs/enterprise-analysis/evidence؛ فحص التاريخ |
| LC-01A | انطلاق منصة بيع جديدة دون Development seed | VERIFY؛ --bootstrap-control-plane-operator موجود بالفعل، لكنه يفترض tenant وهوية Active مسبقة؛ إثبات المسار الكامل وضرورة إضافة حل إن لم يوجد | backend/DbMigrator/Program.cs:142–186؛ ControlPlaneDevelopmentSeed.cs |
| LC-01B | دورة إدارة المشغّلين | CONFIRMED UI GAP/VERIFY؛ صفحة /admin/operators تعرض وتعدل الموجودين، ووظيفة SQL تتيح منح صلاحية لهوية موجودة في سياق الشركة المالكة. ليس هناك مسار إنشاء/دعوة واضح من الواجهة المفحوصة؛ CLI آمن مقبول بعد قرار المالك | ControlPlaneOperatorDirectory.cs، ControlPlaneOperatorAuthority.cs، admin-operators-page.tsx، forward-fix-control-plane-operator-tenant-context.sql |
| LC-02A | شاشة Migration التجريبية | CONFIRMED GAP؛ job-imp-001، اسم ملف ثابت، أعداد 1000/980/20 وأعمدة تجريبية؛ المسار مسجل | frontend/modules/migration/pages/import-wizard-page.tsx، routes.tsx؛ R4-07 |
| LC-02B | إعداد العميل وبيانات البدء | VERIFY؛ D-04 أثبت رحلة Trade محدودة عن طريق APIs، لكن مصفوفة setup/import الأوسع ما زالت مفتوحة. عدم كتابة بيانات الوحدات من seller | admin-setup-readiness-section.tsx، D04IntegratedOnboardingAcceptanceTests.cs، R4-06 إلى R4-10 |
| LC-03A | صدق الباقات والخصائص والمزودات | CONFIRMED CONSTRAINT؛ limit مستخدمين فقط؛ reference payment sandbox؛ ETA Sandbox mapping غير معتمدة؛ لا وعد خصائص وهمي | control-plane-admin-api.md، ReferencePaymentProvider.cs، ComplianceModuleExtensions.cs، UnconfiguredEtaDocumentMappingProfile.cs |
| LC-03B | Compliance boundaries وطابور الرسائل التاريخية | Source-confirmed مخالفة direct Npgsql في Services/Controllers مع validator؛ الطابور السابق مسجل تاريخيًا لا دليل على تصفيته | ComplianceService.cs، ComplianceModuleExtensions.cs، RepositoryStructureValidator.cs، master plan §21 |
| LC-04A | التصدير الكامل من كل المالكين | CONFIRMED GAP؛ Platform/Directory/Catalog نشط فقط؛ باقي المالكين unavailable | TenantDataExportContracts.cs، NpgsqlTenantDataExportOrchestrator.cs، contributions |
| LC-04B | تصدير طويل التشغيل، lease، الملفات، الاستعادة بعد reload | CONFIRMED SOURCE RISK؛ request ينفذ التصدير، 32MiB وذاكرة، claim يحفظ token لكن final/failure لا تشترط token، بوابة expired تحتفظ job بذاكرة الواجهة | NpgsqlTenantDataExportOrchestrator.cs:57,78,90,151,198؛ NpgsqlGeneratedTenantExportFileStore.cs؛ expired-tenant-admin-portal.tsx |
| LC-05A | إنهاء تجاري قابل للاستئناف وإلغاء التكاملات | CONFIRMED GAP؛ endpoint يحظر ثم يلغي الجلسات وsupport ثم ينهي customer في خطوات منفصلة، لا إلغاء شامل لأصحاب التكاملات ولا انتقال subscription/trial مباشر داخل endpoint. تحديد semantics قبل التنفيذ | PlatformHostingExtensions.cs:1266–1288؛ ControlPlaneCustomerService.cs:166–194؛ Payments webhook |
| LC-06 | مصالحة محاسبية واستلام العميل | VERIFY؛ R1-02 وD-04 المحليان يثبتان نطاقًا محددًا ولا يثبتان جميع العملاء/التبعيات؛ فروقات تاريخية Development محفوظة وليست دليلاً على فساد المنتج لجميع الشركات | Rel1FinancialAcceptanceTests.cs، D04IntegratedOnboardingAcceptanceTests.cs، master plan §19 |
| LC-07 | قبول نهائي للوحة وERP بعد التغييرات | VERIFY؛ FE1–5 وA/B/C/D1/D2 evidence قائم، لا نعيد التنفيذ. FE5 اختباران لا يثبتان جميع مسارات end-to-end الكاملة | control-plane-fe1-fe2.spec.ts؛ fe3-fe4؛ fe5-final؛ ControlPlane...AcceptanceTests |
| LC-08 | Release preparation محلي | VERIFY؛ الأدوات/runbooks موجودة؛ لا حزمة إنتاج معتمدة. إعداد manifest/final candidate وhand-off، واختبارات recovery/backup/secret locally إن توفرت الأدوات والهدف | release-manifest.mjs، release-gates.mjs، deploy/rollback/tenant-offboarding runbooks |

هذه القائمة تشمل النواقص المثبتة من مراجعة الشجرة والكود الحساس والوثائق والاختبارات، وليست static audit سطرًا بسطر لكل 3779 مدخل أو تشغيلًا جديدًا على الجهاز. أي خلل جديد يثبت أثناء القبول يدخل نفس السجل ولا يعاد فتح نطاق واسع دون سبب.

## 3. ترتيب التنفيذ النهائي

### LC-00 — تثبيت خط الأساس وحماية الشغل (P0)

**المطلوب:**
- سجل SHA والفرع، حالة الشجرة، إصدارات .NET/Node/pnpm/PostgreSQL، API/Worker/RabbitMQ/MinIO وجدول التهيئة المحلي دون طباعة الأسرار.
- فحص البناء المحلي بالمجال المناسب. إصلاح CA2026 إن أعاد إنتاجه الـ SDK المحلي؛ لا عمل على GitHub workflows ولا اعتبار CI مطلوبًا.
- فحص ArchitectureTests على الكود الحالي (المخالفة المعمارية المعروفة في Compliance لا تختفي بمجرد اجتياز Api build). فحص الاختبارات الأمنية بتوصيل قاعدة الاختبار المصرح بها لا اعتبار test setup failure نجاحًا.
- فحص ملفات ومخرجات المستودع العام، الأسرار والتاريخ بواسطة أدوات موثوقة محليًا. لا تحذف التاريخ أو تغير visibility أو تدور credentials دون إذن. إذا تأكد تعرض معلومات سرية، أوقف نشرها واطلب موافقة المالك لمعالجة التعرض.
- حدد الباقات والنطاق الأول عبر capability/limit/dependency matrix؛ حالة كل وظيفة Available/Not configured/Excluded. ضع سياسة مبدئية للتجربة، حد المستخدمين، انتهاء الاشتراك، إيقاف إداري، خروج واستعادة العميل. سياسة الاحتفاظ والحذف تتطلب اعتمادًا مستقلًا.

**القبول:** سجل baseline موثق، اختبارات محلية معروفة النتائج، قائمة defects قابلة للإعادة، مصفوفة نطاق وقرارات مالك المنتج. لا commit على عمل غير مكتمل إلا بتكليف صريح.

### LC-01 — تشغيل TODIR نفسه وإدارة المشغّلين (P0)

**backend أولًا:** تحقق من بدء التشغيل بقاعدة نظيفة معزولة بعد canonical migrations دون Development seed: منصة seller مستقلة، شركة/هوية المالك الأول، command bootstrap المقيد، كلمة مرور أولية آمنة مرة واحدة، تغييرها، MFA، recovery. لا تخترع bootstrap موازيًا؛ أكمِل فقط الفجوة المثبتة. تحقق من إمكان إضافة موظف seller عبر owner identity + grant بصلاحيات محددة؛ لا تتحول هوية عميل إلى Operator، لا self-grant، حماية مسار recovery عند فقد آخر صاحب صلاحيات إدارة. شرط الاعتماد الثنائي للدعم يختبر بمشغلين مختلفين؛ تحديد سياسة تشغيل واضحة إذا كان المالك واحدًا. لا تخفيف MFA أو separation.

**frontend بعد العقد:** إتاحة إضافة/دعوة مشغّل seller حقيقي عبر المسار الآمن إذا اعتمدها المالك؛ وإلا runbook/CLI كافٍ لعرض Managed SaaS. الحفاظ على قائمة وتعديل المشغلين الحاليين والـ audit. عدم إدخال الهوية أو UUID عشوائيًا في شاشة المستخدم.

**القبول:** تشغيل من blank DB، مستخدم seller أول + ثاني، صلاحيات مختلفة، رفض عميل A وB للـ /admin، إلغاء صلاحية وجلسة حالية، MFA وrecovery وتدقيق، عدم وجود حسابات تجريبية. إثبات ليس فقط أن شاشة operator directory تظهر. إذا كانت البيئة الحالية لا تسمح باختبار قاعدة معزولة، سجل BLOCKED LOCAL TARGET ولا تستخدم قاعدة التطوير الحالية للـ reset.

### LC-02 — إعداد الشركة الحقيقي واستيراد البيانات (P0)

**النطاق:**
- إزالة أو استبدال /migration الوهمي. الأفضل توجيه المستخدم إلى imports المالكين الحالية بدل محرك migration مكرر. إذا احتاج المالك صفحة موحدة فلتجمع روابط وحالات owner imports الحقيقية فقط.
- ملف تشغيل أول عميل: Legal Entity/Branch والعملة والمنطقة الزمنية، بيانات ضريبية وفق اعتماد، الترقيم، المخازن والوحدات، الدليل/الأصناف، شجرة الحسابات، أرصدة افتتاحية مخزون وAR/AP/GL، خزائن وبنوك، أدوار وموافقات.
- راجع لكل مرحلة endpoint/permission/preview/commit/replay/readback. لا واجهات تستعرض نجاحًا وهميًا. استخدم existing owner import CSV/XLSX والـ opening flows، لا تخترع وصول بيع مباشر لبيانات الشركة من Control Plane ولا تحسب readiness بالواجهة.
- عند نقص مسار owner فعلي: إصلاح العقد/backend واختباره ثم ربط UI. إذا unsupported، إخفاء/إظهار Not configurable بوضوح مع بديل فعلي معتمد.
- seller Customer 360 يعرض ما اكتمل وما ينقص ويقدم handoff آمن للمالك؛ tenant admin يقوم بعمله في ERP الخاص به.

**القبول:** ملف اصطناعي فعلي يحتوي صفوفًا سليمة وخاطئة، Mapping ومخرجات حقيقية، منع تكرار الاستيراد، تنزيل أخطاء إن مدعوم، إثبات الاستمرار بعد reload؛ لا /migration الوهمي أو أعداد ثابتة. إعداد tenant نظيف من A إلى Z بالنطاق الأول عبر UI/owner API/CLI المعتمد، مع قراءة النهائية والرفض العابر للشركات. إعادة استخدام D-04 بدل كتابة نظام إعداد جديد؛ توسعة الدلتا فقط.

### LC-03 — صدق المنتج والتكاملات والأمان والمعمارية (P0)

- Control Plane يبيع خصائص مدعومة فقط. خطة منشورة immutable؛ الاعتماد على Registry/Dependency Closure، actual activation وsigned entitlement؛ الحد المدعوم users لا تخترع حد مستندات أو عدد مخازن/فروع ما لم توجد آلية enforcement. راجع expiry/downgrade وسباق seat cap وإعادة التفعيل بالموجود. الحالات السابقة B01–B10 وC تُعاد فقط إن تغيرت.
- Manual collection مقبول؛ لا تكامل دفع حقيقي ولا بوابة دفع وهمية. ReferencePaymentProvider Sandbox لا يجوز أن ينفذ أو يظهر كدفع حقيقي في mode تجاري. فحص endpoints وواجهاتها ومزودي الرسائل والاتصالات والـ AI والـ POS المادي والبنوك: unavailable أو gated server-side ما لم تُعتمد فعليًا. لا تستبدل منع UI بمنع API.
- Compliance: انقل persistence المباشر إلى repositories المالك الصحيح دون كسر contracts أو audit أو RLS، تحقق من validators الحالية. لا تعدّل الاختبار ليقبل مخالفة. حافظ على local ETA lifecycle evidence. Mapping الحالية unconfigured، baseURL preprod، configuration Sandbox؛ لا تدّعي إنتاجًا. إذا كان official ETA ضمن العرض الأول فلا بد من mapping versioned مع محتوى اعتمده مختص وإجراء تكامل اختبار رسمي عند توفر الصلاحيات. محليًا جهز fixtures صناعية وvalidation، sign/submit/cancel/reconcile وUnknown/idempotency مع مزود محاكاة معزول، وفشل مغلق عند عدم الاعتماد.
- الطوابير التاريخية: سجّل inventory read-only واربط الهويات بـ Outbox/Inbox/submissions. لا purge ولا replay عشوائي ولا تشغيل اتصال خارجي. أي disposition يحتاج اعتماد owner وبيانات تاريخية؛ لا تخلط مع اختبار رسائل جديدة.
- تحقق من أدوار A/B، RLS، حماية الملفات، session/permission/cache/revocation، replay، CSRF وحدود API بالمجال المتأثر.

**القبول:** Architecture/Security targeted pass على البيئة المحلية الصحيحة، اختبارات منع عرض/تنفيذ provider غير مؤهل، package grants/access truthful، قائمة واضحة للـ external blockers؛ لا إعلان قبول ضريبي أو قانوني.

### LC-04 — Complete Customer Data Export (P0؛ backend ثم frontend)

الجزء الأكبر غير الكامل. استخدم ITenantExportDatasetContribution وITenantDataExportOrchestrator وPlatform Files؛ لا SQL عابر للوحدات، ولا full DB dump للعميل.

**LC-04-BE:**
1. owner dataset matrix: Platform & Directory & Catalog (including archived) ثم Sales/Purchasing/Inventory/Invoicing/Payments/Banking/Ledger/Subledger/Accounting ونطاق التقارير/المستندات، ثم بقية كل الوحدات المنفذة التي تملك بيانات العميل؛ تُحسب التغطية حسب البيانات الموجودة وملكية الوحدة وتاريخها، وليس فقط الباقة الحالية أو وضع الوحدة الحالي. عرّف الحالات included/empty/not applicable/unavailable/failed بصدق؛ لا تعرض Complete قبل اكتمال جميع datasets الواجبة. لا تسرّب secrets أو password hashes أو بيانات seller أو شركة أخرى. موافقة مالك/مختص على حدود البيانات الحساسة، التدقيق، retention.
2. آلية durable asynchronous export job عبر Worker/scheduling القائمة، طلب قصير يرجع JobId، retry واستئناف بعد انقطاع/crash، claim مع lease/fencing token يتحقق عند الكتابة أو الفشل أو اكتمال العملية؛ اختبار stale worker وconcurrent requests. idempotency ومعالجة temporary objects/orphans.
3. streaming/partitioned private ZIP أو آلية كبيرة مع حدود تشغيل قابلة للقياس، لا 32MiB memory bottleneck لجميع البيانات. تحقق من consistency boundary بين datasets؛ manifest يعرض schema/version/time basis والعدد والحجم والدigest والمفقود؛ صحة المسار والحماية. المرفقات الأصلية والروابط المهمة إذا داخل نطاق export، مع checksums وفحص عدم الوصول لملف شركة ثانية.
4. list/history/status/download owner API حسب صلاحية company admin، استرداد الطلب بعد reload، تنزيل محدد زمنيًا وسياسة clean-up/retention مصرح بها، no presigned bypass للـ hard block. عدم فرض سياسة قانونية من Agent.
5. tests: export A وB على ملفات صناعية؛ archived records وlarge dataset فوق الحد القديم؛ manifest/count/checksum reconcile لكل owner؛ retry على storage unavailable؛ duplicate/stale writes؛ kill/restart Worker؛ cancel/retry حسب السياسة؛ expired designated admin مسموح بالحدود المعتمدة، ordinary admin/user غير مصرح ممنوع، hard block ممنوع، إلغاء access بعد إصدار job، audit. استخدم private S3 local/MinIO معتمد فعليًا؛ لا SUCCESS مزيف إذا storage config غير متاح.

**LC-04-FE:** بوابة صاحب الشركة: طلب ومتابعة وتنزيل ومراجعة تاريخ التصديرات، حالات waiting/running/failed/partial/completed، عداد تقدم حقيقي فقط، دليل coverage وحالات استرجاع بعد refresh، retry وربط MFA. تأكد من دعم العربية/الإنجليزية والموبايل. لا تعرض زر تحميل تسمية complete للأرشيف الجزئي. لا تضف seller access لملفات بيانات الشركة.

**القبول:** owner coverage matrix مكتملة للنطاق وmanifest reconciled، بيانات كبيرة ومرفقات حقيقية، cross-tenant denial، operation retry/fencing، local runtime and browser evidence. اختبارات لـ modules خارج العرض حسب مالكي بياناتها، أو تسجيل سبب not applicable الحقيقي وليس حذفها من التغطية.

### LC-05 — إغلاق دورة العميل والتكاملات الخارجية (P0)

تعريف مستقل لحالات انتهاء مدة اشتراك، suspension تجاري، hard administrative block، commercial exit، reinstatement. اتفاقات العميل والديون/التحصيلات والـ audit facts لا تحذف أو تعدل تاريخيًا لمجرد انتهاء الاشتراك. قرر هل إنهاء العميل ينهي subscription/trial أو يجمد/يحفظ الالتزام المالي بحسب policy؛ تمنع scheduled renewals/entitlement generation غير المقصودة. لا تجعل FormerCustomer badge وحدها دليل نهاية الترخيص.

- inventory لكل provider credential/binding/webhook/payment link/notification device/session أو owner external operation. فصل callback المالي المتأخر الذي قد يلزم لتسوية أثر سابق عن عملية تشغيل جديدة؛ لا تمنع reconciliation مشروعًا بلا قرار مالية معتمد. owner contracts للتعليق/الإلغاء/إعادة الضبط، late/replayed events، لا استعادة credential أو Support grant تلقائيًا.
- آلية offboarding operation durable ومدققة بوضوح، أو إعادة استخدام lifecycle coordinator قائم إن موجود. validate customer/tenant/expected version قبل الآثار المتعددة قدر الإمكان. حظر fail-closed، كل خطوة idempotent، استكمال بعد failure/network restart، لا success بينما action required ناقصة. إثبات عدم تفعيل شركة أخرى. تعامل مع provisioning بدون اتفاق نشط، وحالة scheduled renewal أثناء الخروج.
- بعد complete export، ابحث عن سياسة آمنة: انتهاء الاشتراك يسمح designated admin فقط بخدمات محددة؛ hard block يبقى authoritative، مسار تسليم بيانات عند خروج/نزاع وفق قرار قانوني/مالك موثق. لا bypass للحظر ولا حذف بيانات.
- Frontend Customer 360: state/risk/failed step/retry, lifecycle audit, نتيجة كل خطوة فعلية؛ operations تعرض حالة job/error اللازمة للـ support دون لوحة observability ثانية. صفحة portal محدودة تستعيد/تحدث الحالة بعد renewal كما تسمح السياسة.
- اختبارات A/B: stale customer version لا يسبب أثر غير متوقع؛ partial failure، retry exact same key، worker concurrent renewal، old web/mobile tokens، support requests، callback credential، payment link، restore/reinstate بأذونات صحيحة. عدم double revocation أو duplicate effects.

**القبول:** lifecycle end-to-end حقيقي، كل effect مطلوب معروف ومثبت، بيانات العميل محفوظة، B لا يتأثر، no secret leakage، audit محفوظ. لا ادعاء external credential revocation عبر provider لم يُفعّل؛ أثبت local boundary مع fixtures ومزود اختباري وسجّل external proof المطلوب.

### LC-06 — قبول تجاري ومالي للنطاق الأول (P0، إعادة استخدام الأدلة السابقة)

- لا نعيد R1-02/D-04 أو EOE P1–P7 كاملين. راجع الدليل من HEAD واحصر الأثر الناتج عن LC-02/03/04/05. نفّذ رحلة متكاملة لشركة test-owned واحدة مع B للعزل: باقة وتفعيل وصلاحيات وإعداد وأرصدة افتتاحية، مشتريات واستلام وفاتورة مورد وسداد، مبيعات وتسليم وفاتورة عميل وقبض، partial settlement/return/correction، خزائن وبنوك، خصم/ضريبة من fixture معتمدة للاختبار، جرد/تسوية، التقارير وميزان المراجعة والأرباح.
- reconciliation بين inventory valuation والـ ledger، AR/AP وSubledger وcontrol accounts، tax snapshots وcash/bank بالـ owner API. لا balancing journals أو تعديل posted facts أو إصلاح historical development بأثر جانبي. الفروقات التاريخية المسجلة تظل مرئية ومصنفة، disposition محاسب قبل استيراد/تسليم بيانات العميل المعنية.
- طبق سياسات numbering/approval/role/period lock والتسوية، document correction، document printing Arabic/English. المالك البشري يراجع workflows الفعلية. لا أرقام ضرائب أو اعتماد رسمي دون مختص.

**القبول:** exact values/expected vs actual؛ كل المخرجات المرتبطة تتوافق ضمن سياسة التقريب المعتمدة، مع سجل fixture IDs وcleanup آمن، لا فارق غير مفسر في السيناريو، وأي اعتماد خارج البيئة المحلية يسجل خارجيًا.

### LC-07 — قبول Control Plane + ERP كمنتج واحد (P0؛ Frontend real-stack عقب آخر تعديل)

رحلة browser + API تربط inquiry → customer → plan draft/published/private → trial أو paid contract → company setup → entitlement activation → operational ERP → partial collection/reversal/renewal → expiration → authorized portal/export → reinstatement → safe offboarding. لا تضف خطط تلقائية/checkout أو recurring billing engine. اختبر إعادة التحميل/التنقل، role-filtered navigation، API authorization حتى لو زر مخفي، idempotency، stale/409، انتهاء صلاحية session، MFA، منع كشف temporary password بعد العرض الأول، فصل عملتين في dashboard، no fabricated KPIs، counts من persisted records؛ support request منفصل/approval/revoke وoperations alerts. اختبر admin desktop RTL/LTR/mobile 390px، وشاشة tenant admin وعمليات التشغيل الأساسية (keyboard/print/error/empty/loading). تحقق من التشغيل بعد تعديل app-shell الأخير بدل الاكتفاء بلقطات.

**القبول:** بعد آخر تغيير فعلي، شغل فقط FE1–5 والاختبارات الجديدة التي تأثرت؛ مجموعات A/B/C/D1/D2 integration ذات الصلة، وplaywright على API + Worker + PostgreSQL + broker (+ storage عند التصدير). توثيق source SHA وأسماء tests وresults/screenshots؛ لا قبول على mocks فقط أو tests skipped. القبول اليدوي لصاحب المنتج/مستخدم ممثل يسجل فعليًا، بما فيه screen reader إذا في نطاق البيع.

### LC-08 — حزمة الاستعداد للنشر والتحقق المحلي النهائي (P0)

- تحقق من النسخة النهائية على جهازك، لا CI: build للمشاريع المتأثرة والحل عند الحاجة، unit/integration/security/architecture، module manifests، migration policy، API drift، localization، frontend typecheck/build، اختبارات real-stack affected بعد آخر تعديل. اتبع AGENTS وتعليمات الموارد، sequential كي لا توقف الذاكرة compiler أو test.
- أمثلة الأوامر من repo: dotnet build backend/Backend.sln؛ dotnet test backend/Tests/Architecture/ArchitectureTests.csproj؛ dotnet test backend/Tests/Security/SecurityTests.csproj (مع اتصال اختبار معتمد)؛ pnpm run architecture:modules؛ pnpm run database:policy؛ pnpm run database:migration-policy؛ pnpm run architecture:frontend؛ pnpm run api:drift؛ pnpm --dir frontend exec tsc --noEmit --project tsconfig.json --singleThreaded؛ pnpm --dir frontend build؛ اختبارات Integration/Playwright المحددة بالاسم. لا تستخدم أوامر generic test إذا كانت تخالف البيئة/AGENTS. لا تفترض توفر الأدوات.
- محليًا، تحقق من restore في target مستقل آمن إن الموارد تسمح، بما يشمل database + private objects، checksums وbusiness owner reconciliation، ورفض الدخول عبر credentials القديمة بحسب policy. استخدم scripts backup.ps1 / restore-verify.ps1 / verify-file-recovery.ps1 وmixed-owner-workload.ps1 الموجودة، لا تخلق محرك DR ثانٍ ولا توقف shared services. قياسات محلية baseline وليست SLA.
- اعمل release candidate source manifest بالـ SHA النظيفة وSemVer بعد موافقة المالك، migrations + package hashes. أدوات فحص dependencies/secrets/SAST إن متاحة محليًا؛ أي scanner/images/registry غير متاح يسجل تحديدًا ولا يزور نتيجة. بناء صور محلية ممكن فقط لو Docker وأدوات معتمدة وموارد كافية ومصرح بها؛ عدم شراء سيرفر ليس سببًا لتعطيل الأعمال البرمجية المستقلة، لكنه ليس وعدًا بتشغيل Docker على جهاز ضعيف. لا نشر إلى main أو تغيير repo settings تلقائيًا.
- حفظ version/release notes، مسار startup/shutdown/backup/restore/incident/support/rollback، onboarding workbook، تعريف ما يبيعه TODIR وما لا يبيعه، جدول local pass مقابل external pending، التكليف بالـ owners. commit/push على origin/dev بإذن المالك فقط والتحقق من remote SHA والشجرة النظيفة. لا GO-LIVE الآن.

## 4. ما لن نعيد بناءه بلا دليل

الـ Modular Monolith، Platform Kernel، الـ financial kernel، نظام auth/RLS/transaction/outbox القائم، مستودعات الوحدات، لوحة FE1–FE5، CRM التجاري وإدارة الباقات والتحصيل، محرك notifications، generic import أو billing engine جديد، القطاع المتقدم أو modules 30–34 لمجرد الإطلاق. أي optional module يُحفظ ويعرض في النطاق الموافق عليه فقط، لا يلزم شراء بوابة دفع أو تشغيل تكاملات حية إذا لا تباع.

## 5. بوابات تحتاج قرارًا/اعتمادًا منفصلًا (لا تجعلها مهام كود مفتوحة بلا نهاية)
- بيانات ضريبية وMapping ETA والـ taxpayer credentials والتوقيع واعتماد مزود رسمي حسب نطاق العميل، مراجعة محاسب مختص للالتزامات الفعلية والفروقات المعنية.
- Privacy/terms/DPA/retention/legal hold/authorized erasure/incident notice مع مختص. يمكن إعداد مسودة/متطلبات قبل السيرفر، لا يجوز اعتبار ذلك اعتمادًا قانونيًا تلقائيًا.
- اختيار provider/topology وتكلفة السيرفر، النطاق/DNS/TLS/secrets/state backend/registry، restore destination off-host، security scanning/SBOM للصور النهائية، isolated staging/non-Development runtime، A→B migrations/rollback، private storage scanning/HTTPS/CSRF/role tests، operational alert delivery، load/capacity/RPO/RTO/SLO المعتمدة. لا SLA قبل القياس.
- تجربة العميل الأول ومحاسبه وموظفيه على بياناته بموافقته، واعتماد cutover وأرصدة البداية. لا تعمل بيانات عميل حقيقي على Development.

## 6. تعريف LOCAL ENGINEERING COMPLETE — بوابة شراء السيرفر

- [ ] كل P0 محلي إما PASS بدليل حقيقي على آخر مصدر أو ثبت أنه خارج نطاق البيع بقرار enforced؛ no unresolved source gap.
- [ ] seller bootstrap + operators + شركة جديدة بدون mock/demo seed، صلاحيات وعزل ومصادر حقيقة.
- [ ] client onboarding + real import + finance reconciliation على النطاق الأول.
- [ ] complete applicable owner export + attachment integrity + durable retry/lease.
- [ ] lifecycle expiry/suspend/offboard/reinstate + external access owner controls.
- [ ] all affected local build/static/architecture/security/integration/browser acceptance؛ لا CI requirement.
- [ ] unsupported provider paths ممنوعة الإنتاج، no simulated claims؛ tax/legal/provider obligations مسجلة.
- [ ] source release manifest وrunbooks وevidence وclean dev SHA؛ لا أسرار أو بيانات خاصة مؤكدة في المصدر.
- [ ] deployment gate register منفصل، كل بند له owner وprerequisite وnext action.
- [ ] مالك المنتج يوافق على إعلان LOCAL ENGINEERING COMPLETE فقط.

بعد هذه البوابة، ابدأ مهمة منفصلة لشراء وتجهيز السيرفر ثم deployment acceptance وGO-LIVE. لا تدّعِ أن مشروع جاهز للنشر الإنتاجي أو بيع نطاق أوسع بمجرد اكتمال هذه الخطة.

### سجل التحقق والإغلاق المحلي — Control Plane Commercial & Operational Closure (2026-12-24)

- **تم إغلاقه وتوثيقه في REL4 (`TODIR_REL4_CONTROL_PLANE_IMPLEMENTATION_PLAN.md`):**
  - **CP-01 (`customer.assign` vs `operator.manage` + Last Admin Guard):** إضافة `GET /api/v1/admin/operators/assignees`، وتحديث صفحات الاستفسارات والعملاء والتحصيل والدعم لاستخدامه، وإضافة حماية آخر مسؤول نشط (`409 control_plane.last_operator_admin_protected` عبر migration `112`).
  - **CP-04 / CP-05 (إزالة حد الـ 100 سجل وحقول Tenant UUID الخام):** إرجاع `customerName`/`planName`/`planNameAr` مع العقود، وإضافة `GET /api/v1/admin/subscriptions/{subscriptionId}` لإلغاء `fallbackSub`، ومنع طلب `Tenant ID` كـ UUID يدوي في نوافذ التجربة والاشتراك.
  - **CP-07 (استعادة التصدير الجزئي وعزل Lease):** إضافة `lease_token` fencing في `NpgsqlTenantDataExportOrchestrator.cs` و`GET /api/v1/platform/tenant-commercial/{tenantId}/exports` لاستعادة حالة التصدير عند إعادة التحميل.
  - **CP-08 (إزالة المعالج الوهمي `/migration`):** استبدال `job-imp-001` و`SAMPLE_SOURCE_COLUMNS` بمركز موحد مرتبط بالوحدات المالكة الفعلية وفق الصلاحيات.
- **المتبقي خارج الإغلاق التجاري الكامل للإنتاج (`Blocked / External`):** `LC-04A` (مساهمات التصدير لبقية الوحدات)، `LC-05A` (سياسة إلغاء ربط التكاملات الخارجية عند الإنهاء)، وبوابات الإنتاج في القسم 5 و`LC-08`.

## 7. تعليمات التسليم للـ Coding Agent في كل Mission

ابدأ بـ LC-00 وحدها، لا تبدأ المهمة التالية تلقائيًا. اقرأ الوثائق والمهارات ذات الصلة. اعرض discovery وevidence baseline وaffected owners ثم نفذ الفجوة المؤكدة. إذا كان هناك مانع خارجي استمر في المستقل ضمن نفس المرحلة. أضف evidence إلى سجل master/REL4 الحالي وليس ملف roadmap موازي. قبل التسليم: exact files, source vs runtime proof, tests command/status/count, verified SHA, bugs fixed, unresolved reason, sanitized fixtures, no false PASS, no CI, no server purchase. لا تعدّل البيانات التاريخية، لا تضعف الاختبارات، لا تغير architecture أو mock a success.
