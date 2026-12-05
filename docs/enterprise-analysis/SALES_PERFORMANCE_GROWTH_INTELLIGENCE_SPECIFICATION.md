# مواصفة ذكاء أداء المبيعات وأولويات النمو

## حالة الوثيقة

```yaml
spec_id: "AN-SALES-01"
status: "NotComplete"
version: 5
owner_module: "analysis"
business_area: "sales"
analysis_code: "sales-intelligence"
label_ar: "ذكاء أداء المبيعات وأولويات النمو"
label_en: "Sales Performance & Growth Intelligence"
intended_user_roles:
  - "مالك النشاط"
  - "مدير المبيعات"
  - "محلل تجاري مصرّح له"
primary_decision_question: "أين ينمو نشاط البيع أو يتراجع، وما الذي يساهم ماديًا في التغير، وما أول ما ينبغي مراجعته؟"
measurable_business_outcome: "يصل المدير إلى تغير المبيعات الصافي، ومساهميه، وأولويات المراجعة مع أدلة قابلة للفتح دون إعادة الحساب في الواجهة."
supported_legal_entities: "كل كيان قانوني يسمح به التفويض وعقد مصدر Invoicing."
supported_branch_scope: "عقد typed صريح: EntityWide أو SelectedBranches أو UnassignedBranchDocuments؛ القائمة الفارغة ليست كل الفروع."
source_owner_contract_versions:
  - "Invoicing finalized sales analysis read capability v2 — مقترح ويتطلب اعتماد المالك"
  - "Directory party visibility contract — قائم"
  - "Catalog product/UOM identity contract — قائم عند توفر المنتج"
  - "FinBase financial context snapshot — قائم داخل InvoiceComplianceSnapshotContract"
  - "Pricing/Tax/Ledger snapshots — محفوظة في الفاتورة، وليست مصدرًا بديلًا للتحليل"
output_schema_version: 2
engine_version: "analysis-engine-v2"
implementation_readiness: "NOT_COMPLETE"
runtime_verification: "PASS_FOR_EXECUTABLE_SALES_AND_COLLECTIONS_SCOPE; FINAL_GATE_LIMITS_REMAIN"
```

هذه المواصفة تسجل إغلاق P5-SALES-05 للجزء التنفيذي الخلفي القابل للإثبات فقط. التنفيذ الخلفي additive ومثبت ببوابات unit/PostgreSQL/runtime، لكن الحالة العامة تبقى `NOT COMPLETE`: توجد قرارات مالك لم تُعتمد، وقيد API عام خارج Sales، ولا يجوز إعلان `MODULE COMPLETE` أو بدء الواجهة قبل إغلاقها.

## P5-SALES-05 final closure record — 2026-12-03

- The corrected implementation is definition `sales-intelligence@3` and defaults to `DocumentDate`; `PostingDate` is explicitly rejected by POS because POS does not own a proven posting-date contract.
- The real deterministic fixture proves 2,200 EGP exactly: finalized non-POS Invoicing facts plus anonymous and named POS, less the completed POS return; the named POS-origin invoice, refund/credit-note duplicate, failed checkout and unsupported states do not add revenue.
- Invoicing and POS expose independent population denominators, line/document counts, per-currency net amounts, exclusions and durable row markers. Analysis reconciles each source before publishing recommendations and fails closed on incomplete lineage, duplicate conflicts, unsupported filters or missing source proof.
- Recommendations reserve mandatory evidence by canonical `sourceType|sourceItemId`, deduplicate identities, then fill the remaining sample deterministically under the hard 500-row limit. The real persisted run emitted five recommendations with one persisted return evidence row and zero unresolved references; the skew regression fixture proved 109 mandatory identities and 500 bounded evidence rows.
- The clean Development Seed Collections v3 regression remains exact: 622,815 EGP gross open/due/overdue debit, 30,550 EGP open credit, 592,265 EGP signed net open/due, 39 evidence rows, 35 recommendations and zero unresolved references.
- Tenant/legal-entity/branch scope is enforced by the existing owner capabilities; branchless documents require trusted tenant/legal-entity scope. Currency totals remain separated and use decimal arithmetic. Correction lineage is persisted only when the owner relationship is cardinality-safe.

This is `NOT COMPLETE` for final product acceptance. Remaining gates are listed in the evidence, acceptance matrix and handoff: Finance date/correction approval, Product recommendation policy approval, Security permission/source-scope approval, Service multi-charge identity approval, a corrected or explicitly waived generic API rate-limit fixture, and a clean seeded migration/seed rerun strategy for already-populated immutable fixtures. No frontend source was changed and no P4 or new analytical capability was started.

## P5-SALES local acceptance-only follow-up — 2026-12-04

## P5-SALES final local scope closure — 2026-12-04

The implementation now applies a single configurable fact budget to the complete Sales run: current and comparison periods, invoice and POS source sessions, and all pages. The supported local configuration sets `TODIR_SALES_ANALYSIS_MAX_FACTS=10000`; the analyzer default is also 10,000 and supplied values remain bounded to 1..1,000,000. Exceeding it raises `analysis.sales_population_limit` before result, evidence or recommendation publication. This is a bounded operational guard, not a production-capacity claim.

Fresh local evidence completed mixed-channel workloads at 1,000, 5,000 and 10,000 generated invoice documents with 1,056, 5,252 and 10,497 actual source facts respectively. Each run completed through the real API/AnalysisWorker path with the 500 evidence cap and zero unresolved references. A configured 500-fact run rejected 1,056 facts with no partial publication. The full artifact and phase measurements are in [sales-performance-matrix.md](evidence/collections-acceptance/sales-performance-matrix.md).

The same local browser acceptance now covers historical reads, same-key idempotency, cancellation and legal-entity isolation in addition to the retained exact Sales oracle. Historical FX and durable change tracking remain explicitly deferred; unproven historical origin remains `UnknownLegacyOrigin`; Service multi-charge billing remains a separately governed dependency. These choices do not change the approved formulas, thresholds, public API shape or canonical Collections v3 result.

This follow-up records the executable local recovery evidence without reopening the approved Sales contract. On disposable migrated PostgreSQL clones, the deterministic multiline cursor and RepeatableRead finalization snapshot tests passed **2/2**, and the rebuilt Analysis PostgreSQL suite passed **37/37**. The real local API + AnalysisWorker + PostgreSQL Sales run `01a2407d-eee3-7b97-bd13-af50045bdfd7` completed with **2,200 EGP** (`AnonymousPos=500`, `NamedPos=700`, `UnknownLegacyOrigin=1,000`), **7 evidence rows**, **5 analyzer-generated recommendations**, **0 unresolved recommendation evidence references**, and one persisted `Accepted` review.

The real-stack Playwright acceptance test passed **1/1** with no mocked authentication or financial responses and verified explicit execution, exact reconciliation, evidence linkage, review persistence, Arabic RTL desktop/mobile, English LTR desktop and no mobile overflow. The exact Collections v3 oracle remains **622,815 / 30,550 / 592,265 EGP**, **39 evidence**, **35 recommendations**, and **0 unresolved references**. No new high-cardinality performance certification is claimed after the low-disk recovery attempt; historical bounded measurements remain local/non-production evidence. Overall status remains `NOT COMPLETE` because external Subledger regressions, owner-deferred source/policy rows and complete fresh performance certification remain open.

## 1. قرار الجاهزية المختصر

القرار الموصى به هو تنفيذ التحليل فوق **حقائق فواتير العملاء النهائية المملوكة لـInvoicing**، وليس فوق عروض الأسعار أو أوامر المبيعات أو جداول Sales مباشرة. هذا يشمل الفواتير المباشرة التي لا تملك Sales Order، وفواتير التحويل من Quotation/Sales Order، وCredit Notes وDebit Notes النهائية، بشرط أن يثبت عقد المصدر اكتمال القنوات المشمولة.

التحليل يملك النتائج المشتقة والتوصيات والمراجعات فقط. لا يملك invoice totals، ولا يعيد حساب الضريبة، ولا يملك الإيراد المحاسبي، ولا يقرر التحصيل أو التسعير أو الربحية.

الوثيقة جاهزة لمراجعة المالك وتسليم عقد الخلفية للواجهة، لكنها لا تصبح قبولًا إنتاجيًا كاملًا قبل إغلاق حواجز المصدر التالية:

1. اعتماد Invoicing لعقد قراءة bulk ثابت snapshot/watermark للفواتير النهائية وخطوطها وتصحيحاتها.
2. اعتماد Finance Owner لأساس الفترة (`document_date` أو `posting_date`) ولتعريف المبيعات الصافي بعد التصحيحات.
3. إثبات اكتمال القنوات المشمولة، خصوصًا POS والمشروعات والخدمات، أو إعلانها صراحة كقنوات غير مشمولة.
4. اعتماد سياسة materiality النسخة الأولى، بدل دفن أرقام عشوائية داخل الكود.
5. إغلاق P4-D الهندسي السابق موثق، لكن قبول هذه المواصفة لا يساوي قبول P5 أو قبولًا ماليًا.

## A. نطاق العمل والحدود التجارية

### A.1 ما يجيب عنه التحليل

- صافي المبيعات المفوترة في فترة مكتملة مقارنة بالفترة السابقة المتساوية.
- مقدار التغير المطلق ونسبته عندما يكون خط الأساس صالحًا.
- العملاء الذين يساهمون في النمو أو التراجع.
- المنتجات التي تساهم في النمو أو التراجع، مع فصل الأسطر غير المصنفة.
- تركّز المبيعات لدى أكبر العملاء.
- أثر Credit Notes وDebit Notes المؤهلة في الفترة.
- توصيات مراجعة مرتبة، محددة السبب، مرتبطة بأدلة الفاتورة والخط.
- ملخص تنفيذي جاهز للعرض بالعربية والإنجليزية.

### A.2 ما لا يدّعيه التحليل

- ليس تقرير Revenue أو Profit أو Gross Margin أو Cash Collection.
- لا يحسب قيمة الطلبات أو عروض الأسعار على أنها مبيعات مفوترة.
- لا يثبت سببًا سببيًا للتغير؛ المساهمة وصفية وليست إثباتًا للسبب.
- لا يصف العميل بأنه «فُقد» لمجرد انخفاض مشترياته.
- لا يتنبأ بالمبيعات، ولا يتنبأ بالتسرب، ولا يقرر سعرًا، ولا يقترح ربحية من دون تكلفة معتمدة.
- لا ينشئ Credit Note أو Sales Order أو مهمة تحصيل تلقائيًا.
- لا يجمع عملات مختلفة في رقم واحد من دون تحويل تاريخي معتمد ومثبت.
- لا يخفي نقص البيانات في صورة صفر، ولا يحوّل عدم وجود خط أساس إلى نمو بنسبة لا نهائية.

### A.3 متى تكون «لا توجد توصيات» هي النتيجة الصحيحة

تظهر حالة `لا توجد توصيات موثوقة حاليًا` عندما تكون الفترة بلا مبيعات مؤهلة، أو لا توجد مقارنة صالحة، أو لا تتجاوز أي مساهمة سياسة الأهمية، أو يكون مصدر المنتجات/التصحيحات غير مكتمل، أو تكون العملة مختلطة بلا أساس تحويل معتمد. اكتمال التشغيل لا يبرر اختراع توصية.

## B. فحص المصدر الفعلي وملكية الحقيقة

### B.1 ما تم التحقق منه في Invoicing

تمت مراجعة `InvoiceAggregate`, `InvoicingService`, `InvoicingRepository`, `InvoiceSourceRequestMapper`, `InvoiceComplianceSnapshotContract` و`invoicing-schema.sql`.

| الحقيقة | المصدر الفعلي | نتيجة الفحص |
|---|---|---|
| وثيقة العميل النهائية | `business_invoicing.invoice` مع `direction='Receivable'` و`lifecycle_state='Finalized'` | موجودة ومملوكة لـInvoicing |
| خطوط الفاتورة | `invoice_line` و`InvoiceFrozenLineContract` | تشمل المنتج/الوحدة عند توفرهما، الكمية، السعر، الخصم، الصافي والضريبة والإجمالي |
| الخصم | `line_discount` و`invoice_discount_allocation` و`InvoiceTotals.DiscountAmount` | يثبت الخصم السطري وتوزيع خصم المستند |
| الشحنات/المصاريف | `invoice_charge`, `invoice_charge_allocation`, `InvoiceTotals.ChargeAmount` | تُوزع على الخطوط، ويحدد `TaxTreatment` ما يدخل أساس الضريبة |
| الضريبة | Tax Engine ثم `invoice_tax_component` و`InvoiceFrozenTaxComponentContract` | لا يجوز إعادة حسابها في Analysis |
| الإجماليات | `net_total`, `taxable_total`, `discount_total`, `charge_total`, `tax_total`, `gross_total` | تُحفظ عند finalization بعد الحساب المملوك لـInvoicing |
| السياق المالي | `InvoiceFrozenFinancialContextContract` داخل compliance snapshot | يثبت العملة الأساسية، عملة المعاملة، سعر الصرف، سياسة التقريب والنسخ |
| علاقة التصحيح | `invoice_relationship` بأنواع `Credits`, `Debits`, `Corrects`, `Replaces`, `OriginatesFrom` | علاقة typed وليست نصًا عامًا |
| مصدر المستند | `source_module`, `source_document_id`, `source_purpose`, `source_idempotency_key` | يدعم Sales ومصادر أخرى حسب migrations، ويجب أن يثبت العقد اكتمالها |
| رقم المستند والتثبيت | `document_number`, `invoice_finalization_record`, `finalized_at`, `finalized_by` | يمنع اعتبار المسودة مبيعات نهائية |
| التاريخ | `document_date`, `posting_date`, `tax_date`, `supply_date` | أربعة معانٍ مختلفة؛ لا يجوز اختيار واحد من اسم الحقل فقط |
| ثبات الماضي | immutability trigger وsnapshots بعد finalization | الفاتورة النهائية لا تُعدّل؛ التصحيح مستند جديد |

### B.2 معنى حقول المبلغ بعد تتبع الحساب

مسار الحساب الفعلي في `InvoicingService.CalculateAsync` هو، بصورة مبسطة:

1. السعر النهائي هو Pricing snapshot أو سعر override موثق، مضروبًا في الكمية.
2. يطرح خصم الخط، ثم يوزع خصم المستند على أساس الخطوط.
3. توزع الشحنات حسب الأساس والفئة؛ الشحنة الخاضعة تدخل Tax Engine، وغير الخاضعة تضاف إلى الصافي غير الخاضع.
4. يستدعى Tax Engine batch مع `PriceMode`, `TaxDate`, `SupplyDate`, `PostingDate`, العملة والسياق.
5. `InvoiceTotals.NetAmount` هو مجموع line net بعد الخصومات ومعالجة الشحنات قبل الضريبة. `TaxAmount` منفصل، و`GrossAmount` هو إجمالي الصافي والضريبة على مستوى النتائج.
6. `RoundingPolicy` من FinBase يؤثر في تخصيص الخصم والشحنات وحساب الخطوط. `RoundingAdjustment` محفوظ في العقد، ولا يجوز إسقاط residual إذا أصبح غير صفري في تنفيذ لاحق.

بناءً على ذلك، «صافي المبيعات المفوترة قبل الضريبة» في هذه المواصفة يعني `NetAmount` النهائي المملوك لـInvoicing، وليس مجموع السعر الخام، وليس `GrossAmount`، وليس صافي الربح، وليس قيد Ledger. يجب أن يعيد عقد المصدر أيضًا `ChargeAmount`, `DiscountAmount`, `TaxAmount` و`RoundingAdjustment` حتى يستطيع الاختبار المستقل تصنيف أي فرق.

### B.3 نتيجة التحقق من الفجوة الحالية

الحالي يملك snapshot كاملًا لكل فاتورة منفردة عبر `IInvoiceComplianceSnapshotCapability`، لكنه لا يملك عقدًا bulk خاصًا بتحليل المبيعات. لا يجوز لـAnalysis الاستعلام مباشرة من `business_invoicing`، ولا يكفي استدعاء endpoint صفحة الفواتير؛ فهو paginated UI read وليس snapshot analytics export.

لذلك فإن عقد `IInvoicingSalesAnalysisReadCapability` أدناه **مطلوب جديد مملوك لـInvoicing**. هذه فجوة مصدر، وليست مبررًا لنسخ جداول Invoicing داخل Analysis.

## C. السكان التجاري المؤهل

### C.1 population الإصدار الأول

يدخل في `sales-intelligence` كل مستند يحقق الشروط التالية:

- Tenant وLegal Entity من السياق الموثوق، مع scope تحقق backend.
- `direction = Receivable`.
- `lifecycle_state = Finalized`.
- `document_type` واحد من `Invoice`, `CreditNote`, `DebitNote`.
- التاريخ المختار يقع في الفترة الحالية أو المقارنة.
- currency وfinancial snapshot مكتملان.
- الخطوط والإجمالي والتصحيح قابلة للمصالحة.

### C.2 قواعد الاستبعاد

- Draft وCancelledDraft مستبعدان دائمًا.
- الفواتير Payable مستبعدة من تحليل المبيعات.
- الفاتورة الملغاة/المصححة لا تُستبعد أو تُعاد صياغتها بالحدس؛ يعيد عقد المصدر حالة finality وعلاقات `Replaces/Corrects`، وتحدد policy النسخة طريقة المعالجة.
- لا يدخل Quotation أو Sales Order أو Delivery كقيمة مبيعات مفوترة.
- لا يدخل Payment أو Settlement كقيمة مبيعات.
- لا يدخل Invoice مرتين بسبب انضمام Sales Order وQuotation وInvoice؛ هو fact واحد، وعلاقات المصدر metadata فقط.

### C.3 التصحيحات والمرتجعات

- `Invoice`: إشارة موجبة.
- `DebitNote`: إشارة موجبة.
- `CreditNote`: إشارة سالبة.
- قيمة الإشارة تُطبق على `NetAmount`، مع حفظ قيمة التصحيح الموجبة في evidence لتفسير المستند.
- Credit Note الصادر بسبب Sales Return يدخل مرة واحدة باعتباره المستند المالي النهائي. لا تُجمع معه قيمة return request أو حركة Inventory.
- التصحيح المؤرخ في فترة لاحقة يؤثر في فترة مستنده، ويظهر كـcross-period correction warning؛ لا يعيد كتابة نتيجة الفترة السابقة.
- لا يُعاد احتساب التصحيح كنسبة من إجمالي الفاتورة الأصلية؛ يستخدم الصافي المجمد في مستند التصحيح وعلاقته typed.

### C.4 قنوات المصدر

Direct invoice بدون Sales Order يجب أن يدخل population. Source modules مثل `sales`, `pos`, `projects`, `service` يمكن أن تظهر في provenance عندما تكون مدعومة في عقد Invoicing، لكن وجود migration أو module لا يثبت اكتمال القناة. يعيد العقد `includedSourceModules`, `excludedSourceModules`, counts وamounts وwarnings؛ إذا كانت قناة مادية غير معروفة فالنتيجة `PartialWithWarnings` أو `NotReady` حسب أثرها، لا `Complete`.

### C.5 الأسطر الحرة والهوية الناقصة

- `product_variant_id = null` لا يسقط قيمة الفاتورة من customer/total metrics.
- يذهب صافي الخط إلى bucket ثابت `unattributed-product`، مع وصف snapshot، ويظهر نقص تغطية product contribution.
- إذا كانت هوية العميل أو snapshot غير صالحة، لا تُخفى القيمة؛ يحتفظ العقد بـopaque party reference، وتُحجب توصيات customer-specific حتى تتحسن جودة المصدر.
- تغيّر اسم العميل أو المنتج بعد finalization لا يغيّر النتيجة؛ تستخدم snapshots والهوية الأصلية مع label تاريخي.

## D. الفترات والحقيقة الزمنية

### D.1 الافتراضي المقترح

الافتراضي التجاري هو آخر شهر تقويمي مكتمل مقارنة بالشهر التقويمي المكتمل السابق، حسب timezone للـLegal Entity:

```text
current:    [first_day_of_last_completed_month, first_day_of_current_month)
comparison: [first_day_of_previous_month, first_day_of_last_completed_month)
```

الحد الأدنى شامل، والحد الأعلى حصري. لا يدخل الشهر الحالي غير المكتمل إلا بطلب صريح ونسخة تعريف أخرى؛ الإصدار الأول لا يدعم ذلك.

### D.2 أساس التاريخ

المقترح التجاري الإصدار الأول هو `document_date` لأنه يجيب عن نشاط الفوترة التجاري. يجب أن يحمل العقد `date_basis` ويتيح اختبار `posting_date`، لأن المصالحة المالية قد تحتاج posting date. لا يجوز تنفيذ هذا القرار من دون اعتماد Finance Owner؛ أي فرق بين Document وPosting date يظهر في جودة النتيجة.

- Backdated finalization: تدخل حسب التاريخ المختار، مع warning إذا كان `finalized_at` خارج الفترة.
- Tax date وSupply date لا يغيران فترة المبيعات، لكنهما جزء من evidence المالية.
- `known_at_utc` هو وقت استخراج المصدر، وليس ادعاء historical knowledge-time.
- لا يعيد التحليل بناء «ما كان معروفًا وقتها»؛ ذلك مؤجل لعقد زمني مستقل.
- تحفظ الحدود الفعلية، timezone، date basis، extraction time، source watermark وsnapshot id داخل run/filter/result.

## E. العملة والتقريب

### E.1 الوضع الافتراضي

الوضع الافتراضي `SeparateCurrencies`: كل KPI ومساهمة وتوصية مرتبطة بعملة transaction، ولا توجد خانة إجمالي عبر العملات. في شاشة executive تظهر مجموعات مستقلة لكل عملة.

### E.2 التحويل الاختياري

لا يسمح `BaseCurrencyAggregate` إلا إذا أعاد كل fact approved historical exchange-rate snapshot مناسبًا للـbusiness date، ووافق Finance Owner على purpose/rounding. لا تستخدم Analysis سعرًا حاليًا، ولا تنشئ FX table، ولا تعيد تفسير invoice تاريخية.

عند غياب conversion evidence لبعض الصفوف:

- تُعرض العملات المتاحة منفصلة.
- لا يتحول المبلغ المفقود إلى صفر.
- تمنع recommendation التي تتطلب مقارنة إجمالي عبر العملات.
- تظهر `conversion_coverage` و`missing_conversion_count` وسبب النقص.

### E.3 التقريب

كل الحسابات الداخلية decimal. تجمع المبالغ غير المقربة من snapshot حسب policy المصدر، ثم يطبق التقريب فقط في مستوى العرض أو في formula version الموثقة. لا يجمع Analysis line display strings، ولا يكرر Tax/FinBase rounding.

## F. كتالوج المقاييس والصيغ

كل metric له code ثابت وversion. الصيغ التالية مقترحة للإصدار الأول وتحتاج اعتماد المصدر/Finance قبل التنفيذ.

| code | الاسم العربي | الاسم الإنجليزي | الصيغة والحدود |
|---|---|---|---|
| `invoiced_net_before_corrections` | صافي المبيعات المفوترة قبل التصحيحات | Invoiced net before corrections | مجموع `Invoice.NetAmount` النهائي الموجب قبل Credit/Debit Notes، مع العملة والفترة؛ لا يعني GrossAmount ولا يشمل الضريبة |
| `eligible_credit_net` | صافي التصحيحات الدائنة المؤهلة | Eligible credit net | مجموع `NetAmount` الموجب في CreditNote؛ يُطرح في المبيعات الموقعة، وعلاقته الأصلية صالحة |
| `eligible_debit_net` | صافي التصحيحات المدينة المؤهلة | Eligible debit net | مجموع `NetAmount` الموجب في DebitNote؛ يُضاف في المبيعات الموقعة، وعلاقته الأصلية صالحة |
| `net_invoiced_sales` | صافي المبيعات المفوترة | Net invoiced sales | `invoiced_net_before_corrections - eligible_credit_net + eligible_debit_net` |
| `comparison_net_invoiced_sales` | صافي مبيعات فترة المقارنة | Comparison net invoiced sales | نفس الصيغة ونفس العملة ونفس `date_basis` في فترة المقارنة |
| `absolute_change` | التغير المطلق | Absolute change | `current_net - comparison_net` |
| `percentage_change` | نسبة التغير | Percentage change | `absolute_change / abs(comparison_net) * 100` فقط إذا كان خط الأساس موجبًا؛ وإلا `null` مع reason |
| `customer_contribution` | مساهمة العميل | Customer contribution | `current_customer_net - comparison_customer_net`؛ مجموع كل العملاء، بما في ذلك `unattributed-customer`، يساوي `absolute_change` ضمن currency |
| `product_contribution` | مساهمة المنتج | Product contribution | `current_product_net - comparison_product_net`؛ المنتج غير المصنف bucket مستقل ولا يسقط من الإجمالي |
| `customer_concentration_top5` | تركّز أكبر خمسة عملاء | Top-five customer concentration | مقياس وصفي: `top5_positive_contribution / total_positive_contribution` حيث `top5` يأخذ أكبر `min(5,n)` عملاء؛ يحفظ `n`, unknown-customer contribution وcompleteness، ولا يصبح توصية بمفرده |

الاسم السابق `gross_invoiced_sales_before_corrections` ملغى لأنه يخلط «قبل التصحيح» مع `GrossAmount` الشامل للضريبة. كل DTO يستخدم `net`, `tax`, `gross` بأسماء واضحة، ويستخدم هذا التحليل `NetAmount` للقياس.

### F.1 المصالحة المستقلة

لكل currency وperiod يجب أن يتحقق:

```text
Σ signed document NetAmount = net_invoiced_sales
Σ customer contribution = absolute_change
Σ product contribution + unattributed product contribution = absolute_change
HeaderNetAmount - Σ line NetAmount = declared RoundingAdjustment residual
invoiced_net_before_corrections - eligible_credit_net + eligible_debit_net = net_invoiced_sales
```

التعريف المالي هو: `invoiced_net_before_corrections = Σ Invoice.NetAmount`، و`eligible_credit_net = Σ CreditNote.NetAmount`، و`eligible_debit_net = Σ DebitNote.NetAmount`، وكلها مبالغ مصدر موجبة قبل تطبيق الإشارة. في عقد Analysis تكون Invoice موجبة، وDebitNote موجبة، وCreditNote سالبة؛ لذلك تكون المعادلة الموقعة أعلاه صحيحة لكل currency وperiod. `GrossAmount` وTaxAmount وDiscountAmount وChargeAmount ليست بدائل لهذه القاعدة.

أي residual لا يساوي `RoundingAdjustment` المجمد، أو فرق يتجاوز دقة `numeric(20,6)`، أو نقص في خط/رأس إلزامي، يجعل النتيجة `NotReady` ولا يُخفى في warning عام. لا تضيف Analysis الشحنات أو الخصومات مرة ثانية: `NetAmount` النهائي يتضمن المعالجة المملوكة لـInvoicing، بينما `ChargeAmount` و`DiscountAmount` حقائق مصالحة تفسيرية.

## G. قواعد التوصيات

التوصيات deterministic، لا confidence percentage مصطنعة، ولا causation. تعتمد كل قاعدة على `SalesMaterialityPolicyV1` version محفوظ في definition snapshot. قيم fixtures أدناه test policy وليست default إنتاجيًا.

### G.1 سياسة الأهمية المقترحة للاختبار

```yaml
absolute_floor: "per-currency policy; no universal EGP floor"
relative_change_threshold: 20%
contribution_share_threshold: 5%
concentration_threshold: 60%
correction_floor: "per-currency policy; missing policy suppresses the rule"
max_recommendations: 25
max_persisted_evidence: 500
```

لا تتحول هذه القيم إلى constants قبل اعتماد Finance/Product Owner؛ يمكن أن تكون policy legal-entity scoped وversioned، لكن لا يسمح للعميل بتعديلها داخل filter عشوائي.

### G.2 قواعد الإصدار الأول

| rule code | السؤال | الأهلية | الإجراء المقترح | suppression |
|---|---|---|---|---|
| `customer-material-decline` | أي عميل انخفضت مساهمته ماديًا؟ | baseline وcurrent موجبان، absolute delta ≤ `-floor`، نسبة الانخفاض ≥ policy، currency واحدة، completeness صالحة | مراجعة فواتير العميل، التصحيحات، وتغير المزيج قبل التواصل | baseline صفر/سالب، هوية ناقصة، مصدر غير مكتمل، لا دليل فاتورة |
| `customer-material-growth` | أي عميل ساهم في النمو؟ | delta ≥ floor، نسبة النمو ≥ policy، لا تعتمد على baseline صفر إلا كـ`new-positive-base` منفصل | مراجعة سبب النمو واستدامته، دون اعتباره ربحًا أو causal success | عملة مختلطة، correction-only change غير واضح، missing identity |
| `product-material-decline` | أي منتج ساهم في التراجع؟ | product identity موجودة، delta سالب مادي، line evidence مكتمل | مراجعة توفر المنتج، المزيج، والتسعير في workflow الأصلي | free-text only، UOM غير صالح، product coverage ناقص |
| `product-material-growth` | أي منتج ساهم في النمو؟ | product identity موجودة، delta موجب مادي، contribution share كافٍ | مراجعة الاستمرارية والقدرة على التوريد؛ لا تنشئ سعرًا أو مخزونًا | لا availability/cost claim، product identity ناقصة |
| `customer-concentration` | هل يعتمد النشاط على عدد قليل من العملاء؟ | المقياس الوصفي يحسب `top5/totalPositive`، لكن التوصية تحتاج minimum eligible customer population معتمدًا إضافة إلى threshold؛ لا يكفي `min(5,n)` وحده | مراجعة تنويع القاعدة فقط عند اكتمال population وpolicy | `n` دون الحد المعتمد، unknown identity، currency mixed، denominator ≤0، أو missing policy |
| `eligible-correction-pattern` | هل التصحيحات المادية تستدعي مراجعة؟ | corrections ≥ floor، relation صالح، reason/snapshot موجود، ratio أو count يتجاوز policy | مراجعة سبب التصحيح وجودة العملية، دون تغيير الأصل | relationship ناقص، تصحيح غير نهائي، source incomplete |

### G.3 الترتيب وعدم التناقض

- الأولوية تبدأ بـmaterial decline ثم correction pattern ثم concentration ثم growth، مع ربط priority بالسياسة لا بالانطباع.
- داخل القاعدة: `absImpact DESC`, ثم `subjectStableId ASC`, ثم `ruleCode ASC` لضمان الحتمية.
- لا تُنشأ توصيتان متناقضتان لنفس subject/rule family في نفس run.
- customer وproduct contributions قد يصفان نفس التغير؛ لا تجمعهما كخسارتين.
- `impact.amount` هو observed delta فقط. أي `recovery opportunity` افتراضية تبقى `not_estimated` في V1.
- review هو Accept/Reject/Defer للتوصية، وليس اعتمادًا ماليًا ولا تنفيذًا.

## H. عقد نتيجة الأعمال المجهز للواجهة

الواجهة تستلم business conclusions جاهزة، ولا تحسب totals أو contributions أو rules.

```json
{
  "definitionCode": "sales-intelligence",
  "definitionVersion": 1,
  "outputSchemaVersion": 1,
  "scope": { "legalEntityId": "opaque", "branchScope": { "kind": "EntityWide", "branchIds": [] }, "currencyMode": "SeparateCurrencies" },
  "period": {
    "dateBasis": "DocumentDate",
    "businessTimezone": "Africa/Cairo",
    "current": { "fromInclusive": "2026-11-01", "toExclusive": "2026-12-01" },
    "comparison": { "fromInclusive": "2026-10-01", "toExclusive": "2026-11-01" }
  },
  "summaryByCurrency": [{
    "currency": "EGP",
    "currentNet": "10000.00",
    "comparisonNet": "9000.00",
    "absoluteChange": "1000.00",
    "percentageChange": "11.111111",
    "percentageState": "Available"
  }],
  "changes": [],
  "concentration": [],
  "recommendations": [],
  "quality": {
    "state": "Complete|PartialWithWarnings|NotReady",
    "includedSourceModules": [],
    "excludedSourceModules": [],
    "missingProductIdentityCount": 0,
    "missingConversionCount": 0,
    "warnings": []
  },
  "sourceWatermarks": [],
  "knownAtUtc": "2026-12-01T10:00:00Z",
  "publishedAtUtc": "2026-12-01T10:00:05Z",
  "limitations": []
}
```

الـAPI يعيد amounts كـdecimal strings في العقود العامة عند اعتماد النمط الحالي، مع `currency` صريح. لا تعرض الواجهة TenantId أو SQL أو أسماء الجداول أو raw status codes. حالات `Queued`, `Running`, `Failed`, `Cancelled`, `PartialWithWarnings`, `NoData` و`NotReady` لها رسائل عربية وإنجليزية business-friendly.

## I. عقد القراءة المملوك لـInvoicing

### I.1 الواجهة المقترحة

تضاف في `Shared.Contracts.Invoicing`، وتنفذ داخل Invoicing، ولا تفتح DbContext أو repository لـAnalysis. التعريف الكامل الملزم موجود في القسم T؛ لا يستخدم التنفيذ واجهة الصفحة القديمة ذات cursor النصي الواحد:

```csharp
public interface IInvoicingSalesAnalysisReadCapability
{
    Task<IInvoicingSalesAnalysisReadSession> BeginSalesAnalysisReadSessionAsync(
        SalesAnalysisReadAuthorizationContext authorization,
        SalesAnalysisInvoiceQuery query,
        CancellationToken cancellationToken = default);
}

public interface IInvoicingSalesAnalysisReadSession : IAsyncDisposable
{
    SalesAnalysisReadSessionMetadata Metadata { get; }
    Task<SalesAnalysisInvoicePage> ReadInvoicePageAsync(SalesAnalysisCursor? cursor, CancellationToken cancellationToken = default);
    Task<SalesAnalysisLinePage> ReadLinePageAsync(SalesAnalysisLineCursor? cursor, CancellationToken cancellationToken = default);
}
```

### I.2 الحد الأدنى للـquery/page

يجب أن يشمل query typed: Tenant من السياق، LegalEntityId، authorized BranchIds، date basis، current/comparison boundaries، currency mode، page limit، cursor، وdefinition contract version. لا يقبل raw SQL أو sort/filter expressions.

تستخدم صفحات المستند والخط المستقلة والأنواع الدقيقة المعرفة في T. لا تكرر صفحة الخط إجماليات الرأس، ولا تختزل lineage متعدد المستويات في `CorrectionOriginalInvoiceId?` واحد.

ينفذ Invoicing القراءة set-based وبصفحات ثابتة الترتيب داخل الجلسة نفسها. `SourceSnapshotId` هو هوية جلسة، و`SourceWatermark` قيمة مصدر منفصلة وقد تكون غير متاحة في النسخة الحالية؛ لا يعلن Analysis `Complete` عند عدم إثبات اكتمال الحقول المطلوبة.

### I.3 الفهارس وخطة المصدر

الفهارس الحالية تدعم `tenant/entity/document_date`, party/date وlifecycle/date، لكنها لا تثبت قراءة bulk على `posting_date` ولا global line stream. قبل التنفيذ يجب:

- إثبات خطة `DocumentDate` باستخدام `ix_invoice_entity_date`، أو اعتماد migration/index لاحقة لـ`PostingDate` إذا اختيرت كـdate basis.
- ضمان plan set-based للـinvoice headers/lines/relationships، بلا N+1.
- فحص `EXPLAIN (ANALYZE, BUFFERS)` على أحجام ممثلة.
- إثبات أن RLS وlegal-entity scope لا يسببان تسريبًا عبر counts أو watermarks.

## J. امتداد محرك Analysis دون كسر Collections

### J.1 التصميم الأدنى

المحرك الحالي يملك lifecycle والـjob/lease/admission/idempotency/cancellation/publication/review/history. لا نكررها للمبيعات. التوسعة المقترحة هي registry typed صغير داخل Analysis:

```text
AnalysisDefinitionDescriptor
  code + version
  owner business area
  request validator
  required permissions
  source capability key
  output schema version
  handler

IAnalysisDefinitionHandler
  Validate(request, trustedScope)
  AnalyzeAsync(run, typedRequest, cancellationToken)
```

`AnalysisEngine` يختار handler من code/version ثم يشترك الجميع في نفس lifecycle. لا tenant-uploaded scripts، ولا reflection plugin framework، ولا worker process لكل module.

### J.2 حماية Collections

- يبقى `collections-hygiene` وdefinition version 3 و`AnalysisResultDto` الحالي كما هو عبر adapter legacy.
- الطلب الحالي الذي لا يحمل definition code يظل يفسر Collections فقط؛ لا يعاد تفسيره كمبيعات.
- result JSON يخزن payload versioned؛ existing collections payload لا يتغير.
- evidence/recommendation envelope يصبح definition-aware، مع stable subject/evidence identities، بينما existing fields تبقى additive/backward-compatible.
- `AnalysisRepository` لا يملك SQL لمصدر Sales؛ handler يستدعي capability مملوكة لـInvoicing.
- shared evidence limit 500 وmandatory reservation لكل recommendation يبقيان invariant على مستوى engine.

### J.3 definition-aware security/history

كل run يحفظ code/version/filter hash/scope hash/source contract versions. discovery يعرض definitions المصرح بها فقط. run/read/result/evidence/recommendation/review/cancel صلاحيات مستقلة. لا تمنح `analysis.sales-intelligence.run.create` صلاحية `sales.quotation.convert_invoice` أو `invoicing.customer_invoice.finalize`.

## K. خطة التوافق مع API

لا يضاف endpoint موازٍ باسم AI أو Intelligence. المقترح هو توسيع `/api/v1/analysis` الحالي بعقد definition-aware مع إبقاء Collections contract:

```http
GET  /api/v1/analysis/definitions
POST /api/v1/analysis/runs
GET  /api/v1/analysis/runs/{runId}
GET  /api/v1/analysis/runs/{runId}/result
GET  /api/v1/analysis/runs/{runId}/evidence
GET  /api/v1/analysis/runs/{runId}/recommendations
POST /api/v1/analysis/runs/{runId}/cancel
POST /api/v1/analysis/recommendations/{id}/review
```

طلب Sales المقترح:

```json
{
  "definitionCode": "sales-intelligence",
  "definitionVersion": 1,
  "legalEntityId": "trusted-scope-id",
  "filters": {
    "periodPreset": "lastCompletedMonthVsPreviousCompletedMonth",
    "dateBasis": "DocumentDate",
    "fromDate": "2026-11-01",
    "toDateExclusive": "2026-12-01",
    "comparisonFromDate": "2026-10-01",
    "comparisonToDateExclusive": "2026-11-01",
    "branchScope": { "kind": "EntityWide", "branchIds": [] },
    "currencyMode": "SeparateCurrencies"
  }
}
```

`tenantId` لا يقبل من payload. `202 Accepted` يعني queued فقط. GET لا ينشئ run. retry بنفس idempotency/payload يعيد run، وتغير payload يعيد 409. فشل المصدر يخرج code آمنًا مثل `analysis.source_incomplete`, `analysis.currency_conversion_unavailable` أو `analysis.definition_not_ready` بلا stack trace.

## L. الأمن والعزل والخصوصية

| الفعل | صلاحية مستقلة | التحقق الإضافي |
|---|---|---|
| اكتشاف التعريف | `analysis.catalog.read` أو Sales definition discovery | lifecycle/entitlement وlegal entity |
| إنشاء run | `analysis.sales-intelligence.run.create` | source-read capability وscope وpolicy |
| قراءة own run | `analysis.sales-intelligence.run.read_own` | actor/membership الحاليان |
| قراءة history | `analysis.sales-intelligence.history.read` | entity/branch scope |
| قراءة result | `analysis.sales-intelligence.result.read` | لا يكفي run permission |
| قراءة evidence | `analysis.sales-intelligence.evidence.read` | Invoicing source visibility أيضًا |
| قراءة recommendation | `analysis.sales-intelligence.recommendation.read` | نفس scope والـsensitivity |
| review | `analysis.sales-intelligence.recommendation.review` | optimistic version، لا تنفيذ |
| cancel | `analysis.sales-intelligence.run.cancel` | owner أو manager policy |

يُعاد فحص membership/identity/entitlement/lifecycle عند القراءة الحساسة. Tenant/legal entity/branch في run وقاعدة Analysis وsource capability كلها متطابقة. لا تحفظ Analysis بيانات هاتف أو ملفات العميل أو نصًا ضريبيًا غير مطلوب؛ evidence minimal opaque references plus frozen amounts. لا يدخل أي business data إلى AI context أو cache أو training set؛ لا AI/ML في V1.

## M. الأداء والتشغيل

### M.1 workloads المطلوبة قبل قبول التنفيذ

| workload | الحجم المقترح | ما يثبت |
|---|---:|---|
| SME baseline | 10k invoices / 40k lines / 1k customers | accuracy + normal response |
| high invoice count | 100k invoices / 500k lines | bounded extraction/publication |
| high line count | 10k invoices / 1m lines | set-based owner plan وmemory |
| high cardinality | 50k customers / 50k products | grouping/indexes |
| correction-heavy | 20% Credit/Debit Notes، cross-period links | no double counting |
| multi-currency | 5 currencies، missing FX subset | separate currency/no silent zero |
| concurrent ERP | Sales analysis + invoicing finalization + Collections | lock/latency/no starvation |
| multi-tenant | 4 tenants، 2 worker replicas | scope/fairness/isolation |

لا يرث Sales حد Collections المحلي `100,000` fact ولا يقدمه كحد مشترك للمنصة. يحدد عقد المصدر حدود `MaxDocuments` و`MaxLines` صراحة، وتبقى الصفحة بحد أقصى 500، مع cancellation بين الصفحات، ذاكرة لا تحمل dataset غير محدودة، وworker concurrency مشتركة مع Collections. المصفوفة التنفيذية الحالية تستخدم حد المحرك الموثق `100,000` fact كحد قبول محلي فقط؛ لا يوجد claim production capacity.

### M.2 ميزانيات القياس

تُستخدم ميزانيات P4 المحلية كـregression budget لا كـSLA: p95 ≤500ms للقراءات التشغيلية المقاسة، p99 ≤1000ms، صفر أخطاء HTTP، وصفر lock waits في العينة. يضاف قياس extraction/calculation/publication/queue age/source completeness ومعدل إلغاء. لا تُقبل نتيجة أداء بلا query plan، row counts، currencies، errors وresource context.

## N. مواصفة fixtures والقبول التنفيذي

كل fixture مستقل عن implementation ويحسب expected result من مدخلات decimal الخام. ولأغراض قابلية إعادة الإنتاج فقط، تستخدم fixtures سياسة اختبار مسماة `FixturePolicy-EGP-01` (`EGP` فقط، floor=100، relative=20%، contributionShare=5%، concentration=60%، correctionFloor=50). هذه ليست سياسة إنتاج ولا threshold عامًا للعملات الأخرى؛ غياب `SalesMaterialityPolicyV1` للعملة يمنع التوصية.

| fixture | المدخل | النتيجة المتوقعة |
|---|---|---|
| F01 normal | Invoice نهائية EGP، customer وproduct معروفان، current 1,000 | تدخل net sales وcustomer/product contribution |
| F02 direct | Invoice نهائية منشأة عبر مسار مباشر مع source null، ومعها provenance موثوق يثبت المسار | تدخل population وتُصنف `ConfirmedDirect`؛ لا فشل بسبب غياب Sales source |
| F03 draft | Draft وCancelledDraft بنفس المبلغ | لا تدخل أي metric أو recommendation |
| F04 discounts | line discount 100 وdocument discount موزع 50 | net يستخدم snapshot بعد الخصم؛ discount يطابق reconciliation |
| F05 charges | taxable charge 100 وغير taxable charge 50 | tax base يختلف، net يشمل المعالجة المملوكة، لا يعاد حساب tax |
| F06 inclusive | invoice tax-inclusive | يستخدم NetAmount snapshot؛ لا يحسب Analysis ضريبة جديدة |
| F07 corrections | Invoice 1,000، CreditNote 200، DebitNote 50 في نفس الفترة | net = 850؛ credit/debit metrics منفصلة |
| F08 cross-period | Invoice prior 2,000، CreditNote current 500 | prior يبقى 2,000؛ current يحمل -500 وwarning cross-period |
| F09 partial credit | CreditNote أقل من الأصل ومربوط line-level | يدخل بقدر snapshot؛ لا يكرر الأصل ولا يتجاوز relationship |
| F10 return | Sales return ينتج CreditNote | يحسب CreditNote مرة واحدة؛ لا تدخل حركة المخزون |
| F11 no product | line product null وdescription موجود | customer/total يدخلان؛ product bucket unattributed وwarning |
| F12 missing party | party snapshot ناقص/غير قابل للعرض | totals قد تبقى، customer rules suppressed وNotReady/Partial حسب policy |
| F13 multi-currency | EGP وUSD بلا تحويل | نتيجتان منفصلتان؛ لا إجمالي مختلط ولا صفر مخفي |
| F14 FX complete | USD مع frozen approved rate لكل fact | base aggregate فقط عند policy/approval؛ current FX لا يستخدم |
| F15 zero base | current 500، comparison 0 | absolute +500، percentage null وstate `NoPositiveBaseline` |
| F16 negative base | comparison net -100 بسبب corrections، current 200 | absolute 300؛ percentage null، لا false growth percentage |
| F17 equal | current/comparison نفس customer/product net | لا recommendation |
| F18 customer decline | customer A 1,000 مقابل 1,500 | decline -500 و-33.3333%، recommendation إذا policy floor/relative متحققان |
| F19 product growth | product P 1,500 مقابل 1,000 | growth +500 و+50%، recommendation عند contribution share |
| F20 concentration | top 5 = 7,000 من positive 10,000، مع 10 positive customers وcomplete identity | descriptive concentration 70%; recommendation only if approved minimum-population and policy gates pass |
| F21 overlap | customer decline وcorrection pattern لنفس subject | توصيات غير متناقضة، evidence deduplicated، لا جمع الأثر مرتين |
| F22 duplicate source | نفس source relationship/import key مرتين | one fact or fail-closed source; never double count |
| F23 branch/entity | same invoice IDs across entities/branches | authorized scope sees only own records; counts do not leak |
| F24 incomplete channel | POS source unavailable أو excluded | Partial/NotReady explicit، no company-wide coverage claim |
| F25 no action | valid complete periods below materiality | completed result with empty recommendations and reason |

### N.1 اختبارات المحرك المشترك

- Collections v3 fixture يعيد نفس six metrics والـ39/35 oracle عند استخدام نفس database/seed؛ لا تغير historical JSON.
- Sales and Collections queued concurrently use one job table, one admission policy، one retry/cancel/publication path.
- definition/version mismatch is rejected; old Collections history remains readable by its own version.
- recommendation evidence reservation is shared: every selected Sales recommendation has at least one persisted canonical evidence reference; unique evidence ≤500.
- retry after worker failure does not duplicate result/evidence/recommendation.

### N.2 اختبارات الأمن

- cross-tenant/entity/branch run creation and reads deny without disclosing existence.
- revoked membership/identity loses sensitive result/evidence/review access.
- Sales analysis permission never grants invoice finalization, quotation conversion, credit note creation, or Ledger access.
- source capability rechecks Invoicing visibility; Analysis cannot use raw invoice IDs as a bypass.
- review conflict returns 409 and preserves immutable review history.

## O. مصفوفة التتبع وDefinition of Done

| المتطلب | طبقة الحقيقة | اختبار القبول | الحالة الحالية |
|---|---|---|---|
| finalized receivable population | Invoicing contract | F01–F04 + source completeness | BLOCKED حتى عقد bulk |
| exact net semantics | Invoicing snapshots | F04–F08 reconciliation | VERIFIED source semantics / OWNER APPROVAL |
| direct invoice support | Invoicing source null plus trusted creation provenance | F02 contract fixture | CONTRACT REQUIRED; null source alone is `UnknownLegacyOrigin` |
| correction treatment | invoice_relationship + snapshots | F07–F10/F22 | CONTRACT REQUIRED |
| customer contribution | party snapshot + signed net | F18/F21 | SPECIFIED |
| product contribution | line product snapshot | F11/F19 | SPECIFIED with coverage warning |
| concentration | customer grouping | F20 | SPECIFIED |
| period comparison | date basis/timezone | F08/F15/F16 | DATE-BASIS APPROVAL REQUIRED |
| currency integrity | FinBase snapshot | F13/F14 | SPECIFIED; FX policy approval required |
| recommendations | versioned policy | F18–F21/F25 | POLICY APPROVAL REQUIRED |
| reusable engine | Analysis lifecycle/registry | mixed-definition suite | DESIGN ONLY |
| immutable result/history | Analysis persistence | retry/history/review tests | EXISTING ENGINE VERIFIED; Sales adapter not implemented |
| source isolation | owner capability/RLS | F23 + negative tests | CONTRACT REQUIRED |
| performance | owner plan + worker | workloads M.1 | NOT MEASURED; no production claim |
| frontend handoff | result contract | API/OpenAPI + UX review | CONTRACT ONLY; no frontend change |

Definition of Done for the later implementation mission is: approved source contract and metric policy; handler and registry implemented without Collections regression; migrations only if contract requires them; Development Seed fixtures; unit/property/architecture/PostgreSQL/security tests; real API + worker + PostgreSQL publication; exact reconciliation and isolation evidence; OpenAPI parity; frontend handoff; and documented remaining limitations. No `MODULE COMPLETE` claim is permitted from this specification.

## P. عناصر مؤجلة صراحة

- Forecasting, churn prediction, ML, LLM explanations and model training.
- Profitability, cost, margin and inventory availability recommendations.
- Automatic repricing, discount approval, customer contact, collection action or journal/credit-note execution.
- Historical knowledge-time reconstruction and bitemporal replay.
- Company-wide consolidated currency output without approved conversion basis.
- Full channel coverage until every selected source owner proves an export contract.

## Q. قرارات مطلوبة قبل التنفيذ

1. Finance Owner: اعتماد `document_date` كافتراضي تجاري، أو فرض `posting_date`، أو السماح بالاثنين كـdefinition versions مستقلة.
2. Invoicing Owner: اعتماد `IInvoicingSalesAnalysisReadCapability` وsource completeness/watermark semantics.
3. Product Owner: اعتماد materiality policy، عدد التوصيات، معنى concentration، وصياغة «growth/decline».
4. Security Owner: اعتماد definition-scoped permissions ومصدر-record access matrix.
5. Product/Frontend Agent لاحقًا: مراجعة contract/UX states فقط بعد اعتماد هذه المواصفة؛ لا تُنفذ واجهة ضمن هذه المهمة.

## R. مراجع التنفيذ الحالية

- `docs/modules/14_ERP_SAAS_SALES_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- `docs/modules/11_ERP_SAAS_INVOICING_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`
- `backend/Modules/Invoicing/Services/InvoicingService.cs`
- `backend/Modules/Invoicing/Repositories/InvoicingRepository.cs`
- `backend/Shared/Contracts/InvoicingContracts.cs`
- `backend/Shared/Contracts/FinanceBaseContracts.cs`
- `backend/Shared/Contracts/TaxContracts.cs`
- `backend/Shared/Contracts/PricingContracts.cs`
- `backend/DbMigrator/Database/bootstrap/invoicing-schema.sql`
- `backend/Modules/Analysis/AnalysisModule.cs`
- `backend/Modules/Analysis/CollectionsHygieneAnalyzer.cs`
- `backend/DbMigrator/Database/bootstrap/analysis-schema.sql`
- `docs/enterprise-analysis/docs/17_PER_ANALYSIS_SPECIFICATION_TEMPLATE.md`
- `docs/enterprise-analysis/CURRENT_STATUS.md`
- `docs/enterprise-analysis/AGENT_HANDOFF.md`

## S. P5-SALES-02 source-contract hardening (supersedes weaker wording above)

The independent source audit is recorded in `docs/enterprise-analysis/evidence/collections-acceptance/sales-source-contract-hardening.md`. Where earlier sections say “optional branch”, “gross before corrections”, a universal EGP floor, or a five-customer minimum, this section and the evidence note are authoritative.

### S.1 Typed scope and read session

The complete versioned C#-style contract is defined once in section T.1. This section records the boundary only: the capability is internal to Invoicing, receives trusted actor/membership/tenant/entity/branch/permission context, returns separate document/line pages, and is never a public HTTP export.

This is an internal Invoicing-owned application capability, not a public HTTP export. The implementation must apply trusted tenant/entity/branch RLS, open one read-only PostgreSQL `RepeatableRead` session, use stable `(date,id)` keyset pagination, validate cursor scope/hash/version/expiry, honor cancellation, and reject page sizes over 500. `MaxDocuments` and `MaxLines` are explicit bounds; the Collections analyzer's local 100,000 fact limit is not a shared Sales limit. The page is set-based across documents, lines, snapshots, and correction edges; N+1 is prohibited.

### S.2 Source truth and completeness

The P5-SALES-02R1 population is the finalized receivable invoice population, not all company sales. Direct invoices are valid, but a null persisted source tuple does not prove historical Direct origin: classify `ConfirmedDirect` only with creation provenance and otherwise use `UnknownLegacyOrigin`. Named-customer POS, Sales conversion, Projects, and Service documents are included only when their finalized Invoicing document and source coverage are proven. Anonymous POS cash sales are explicitly excluded from this invoice population because they have no finalized receivable invoice. Project and Service noncatalog lines remain in total and customer metrics. P5-SALES-03 adds a separate multi-channel `AnonymousPos` owner stream for completed POS cash so the Sales intelligence oracle can include it without treating it as an invoice or double-counting a POS-origin invoice.

Correction lineage is a typed graph, not a single nullable parent: it must support multi-level chains, reject missing/ambiguous/cyclic links, and keep document snapshot net separate from the persisted relationship gross amount. Header totals are used for total sales; line net is used for product attribution and line evidence, with an explicit reconciliation check. `Complete`, `PartialWithWarnings`, and `NotReady` are distinct persisted completeness states; missing mandatory snapshots, unsupported schema versions, invalid lineage, or unknown source population fail closed.

### S.3 Policy and evidence

`SalesMaterialityPolicyV1` is currency-aware and has no universal `100 EGP` floor. Missing currency policy suppresses affected recommendations. Top-five is descriptive using `min(5, positiveCustomerCount)`, but a one-to-four-customer population is suppressed from concentration recommendations until an approved minimum-population gate exists; HHI and the combined design are evaluated in T. Recommendation identities are stable and deterministic. The engine selects approved rule outputs, reserves mandatory canonical evidence for every selected recommendation, deduplicates it, fills the remaining budget with the existing sampler, and enforces the hard persisted evidence limit of 500. Publication rejects any recommendation without persisted evidence.

### S.4 Required owner decisions and fixtures

Invoicing must approve the capability and lineage/completeness contract; Finance must approve date basis and net correction semantics; Product must approve currency-aware materiality and concentration; Security must approve definition-scoped permission and branchless behavior; Service must resolve one-invoice-per-charge versus one-aggregate-work-order identity. The implementation mission retains F01–F25 and adds multi-level/missing/ambiguous correction chains, gross-vs-net, direct/unknown origin, multi-charge Service, explicit anonymous POS exclusion from the finalized-receivable denominator plus separate multi-channel inclusion, POS and Sales returns, project/service noncatalog lines, polymorphic line identities, branch scopes, header/line reconciliation, charge no-double-count, snapshot/version failure, RepeatableRead concurrency, page completeness, isolation, PII, FX/policy gaps, and deterministic evidence reservation fixtures.

This hardening is a design deliverable only. It does not implement the capability, change financial formulas, modify invoice snapshot v2, add migrations, or claim runtime/build/performance verification.

## T. P5-SALES-02R1 final contract closure — authoritative implementation specification

This section closes the remaining design ambiguities. It is still a proposal awaiting owner approval; it is not an API or production implementation.

### T.1 Exact contract types

```csharp
public enum SalesAnalysisBranchScopeKind { EntityWide, SelectedBranches, UnassignedBranchDocuments }
public enum SalesAnalysisDateBasis { DocumentDate, PostingDate }
public enum SalesAnalysisCurrencyMode { SeparateCurrencies, ApprovedHistoricalFx }
public enum SalesAnalysisCompleteness { Complete, PartialWithWarnings, NotReady }
public enum SalesAnalysisPaginationKind { Documents, Lines }
public enum SalesAnalysisOriginClassification { ConfirmedDirect, UnknownLegacyOrigin, NamedChannelOrigin, UnsupportedOrUnverifiable }
public enum SalesAnalysisSourcePopulationStatus { Included, Excluded, Unsupported, Unavailable, Unverified }
public enum SalesAnalysisLineageResolutionStatus { DocumentOnly, LineResolved, Missing, Ambiguous, Cyclic }

public sealed record SalesAnalysisBranchScope(
    SalesAnalysisBranchScopeKind Kind,
    IReadOnlyList<Guid> BranchIds);

public sealed record SalesAnalysisInvoiceQuery(
    Guid LegalEntityId,
    SalesAnalysisBranchScope BranchScope,
    SalesAnalysisDateBasis DateBasis,
    DateOnly CurrentFrom,
    DateOnly CurrentToExclusive,
    DateOnly ComparisonFrom,
    DateOnly ComparisonToExclusive,
    SalesAnalysisCurrencyMode CurrencyMode,
    int PageSize,
    long MaxDocuments,
    long MaxLines,
    int ContractVersion);

public sealed record SalesAnalysisInvoicePage(
    IReadOnlyList<SalesAnalysisDocumentFact> Documents,
    IReadOnlyList<SalesAnalysisCorrectionEdge> CorrectionEdges,
    SalesAnalysisCursor? NextCursor,
    SalesAnalysisReadSessionMetadata Session,
    IReadOnlyList<SalesAnalysisSourceCoverage> SourceCoverage,
    SalesAnalysisCompleteness Completeness,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisLinePage(
    IReadOnlyList<SalesAnalysisLineFact> Lines,
    SalesAnalysisLineCursor? NextCursor,
    SalesAnalysisReadSessionMetadata Session,
    IReadOnlyList<SalesAnalysisSourceCoverage> SourceCoverage,
    SalesAnalysisCompleteness Completeness,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisDocumentFact(
    Guid TenantId,
    Guid LegalEntityId,
    Guid InvoiceId,
    Guid? BranchId,
    Guid PartyId,
    string Direction,
    string DocumentType,
    string Lifecycle,
    DateOnly DocumentDate,
    DateOnly PostingDate,
    DateOnly TaxDate,
    DateOnly? SupplyDate,
    DateTimeOffset? FinalizedAt,
    string CurrencyCode,
    string PriceMode,
    decimal NetAmount,
    decimal TaxableAmount,
    decimal DiscountAmount,
    decimal ChargeAmount,
    decimal TaxAmount,
    decimal GrossAmount,
    decimal RoundingAdjustment,
    long SourceRowVersion,
    int SnapshotSchemaVersion,
    string SnapshotIdentity,
    string? SourceModule,
    Guid? SourceDocumentId,
    string? SourcePurpose,
    SalesAnalysisOriginClassification Origin,
    SalesAnalysisCustomerDisplaySnapshot? CustomerDisplay,
    decimal SignedNetAmount,
    SalesAnalysisCompleteness Completeness,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisLineFact(
    Guid TenantId,
    Guid LegalEntityId,
    Guid InvoiceId,
    Guid LineId,
    int Sequence,
    Guid? ProductVariantId,
    Guid? UnitOfMeasureId,
    string? UnitCode,
    string Description,
    decimal Quantity,
    decimal? FinalUnitPrice,
    decimal LineDiscountAmount,
    decimal NetAmount,
    decimal TaxAmount,
    decimal GrossAmount,
    decimal SignedNetAmount,
    int SnapshotSchemaVersion,
    string SnapshotIdentity,
    string? SourceLineReference,
    SalesAnalysisCompleteness Completeness,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisCorrectionEdge(
    Guid TenantId,
    Guid LegalEntityId,
    Guid CorrectionInvoiceId,
    Guid OriginalInvoiceId,
    Guid? CorrectionLineId,
    Guid? OriginalLineId,
    string RelationshipType,
    decimal? RelationshipAmount,
    string? Reason,
    DateTimeOffset CreatedAt,
    bool CrossPeriod,
    SalesAnalysisLineageResolutionStatus LineageStatus);

public sealed record SalesAnalysisCustomerDisplaySnapshot(
    Guid PartyId,
    string? HistoricalLabel,
    bool DisplayVisible,
    bool IsPrivacyMinimal,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisCurrencyCoverage(
    string CurrencyCode,
    long DocumentCount,
    long LineCount,
    decimal SignedNetAmount);

public sealed record SalesAnalysisSourceCoverage(
    string SourceKey,
    SalesAnalysisSourcePopulationStatus PopulationStatus,
    SalesAnalysisCompleteness Completeness,
    long DocumentsSeen,
    long LinesSeen,
    IReadOnlyList<SalesAnalysisCurrencyCoverage> CurrencyAmounts,
    bool PopulationBoundaryProven,
    bool WatermarkAvailable,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> UnsupportedCases,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisSourceCoverageSummary(
    IReadOnlyList<SalesAnalysisSourceCoverage> Channels,
    SalesAnalysisPopulationDenominator Denominator,
    SalesAnalysisCoverageReconciliation Reconciliation,
    SalesAnalysisCompleteness Completeness,
    bool PopulationBoundaryProven,
    bool WatermarkAvailable,
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> UnsupportedCases,
    IReadOnlyList<string> Warnings);

public sealed record SalesAnalysisPopulationDenominator(
    long FinalizedReceivableDocuments,
    long FinalizedReceivableLines,
    IReadOnlyList<SalesAnalysisCurrencyCoverage> CurrencyAmounts);

public sealed record SalesAnalysisCoverageReconciliation(
    bool DocumentsReconciled,
    bool LinesReconciled,
    bool CurrencyAmountsReconciled,
    IReadOnlyList<string> FailedChecks);

public sealed record SalesAnalysisReadSessionMetadata(
    Guid TenantId,
    Guid LegalEntityId,
    SalesAnalysisBranchScope BranchScope,
    SalesAnalysisDateBasis DateBasis,
    DateOnly CurrentFrom,
    DateOnly CurrentToExclusive,
    DateOnly ComparisonFrom,
    DateOnly ComparisonToExclusive,
    SalesAnalysisCurrencyMode CurrencyMode,
    int ContractVersion,
    string SourceSnapshotId,
    string? SourceWatermark,
    SalesAnalysisSourceCoverageSummary SourceCoverage,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset KnownAtUtc,
    DateTimeOffset ExpiresAtUtc,
    string IsolationLevel,
    bool ReadOnly,
    string SessionState);

public sealed record SalesAnalysisCursor(
    Guid TenantId,
    Guid LegalEntityId,
    SalesAnalysisBranchScope BranchScope,
    SalesAnalysisDateBasis DateBasis,
    DateOnly CurrentFrom,
    DateOnly CurrentToExclusive,
    DateOnly ComparisonFrom,
    DateOnly ComparisonToExclusive,
    SalesAnalysisCurrencyMode CurrencyMode,
    int ContractVersion,
    string SourceSnapshotId,
    string? SourceWatermark,
    SalesAnalysisPaginationKind PaginationKind,
    DateOnly LastDocumentDate,
    Guid LastInvoiceId,
    DateTimeOffset ExpiresAtUtc,
    string IntegrityTag);

public sealed record SalesAnalysisLineCursor(
    Guid TenantId,
    Guid LegalEntityId,
    SalesAnalysisBranchScope BranchScope,
    SalesAnalysisDateBasis DateBasis,
    DateOnly CurrentFrom,
    DateOnly CurrentToExclusive,
    DateOnly ComparisonFrom,
    DateOnly ComparisonToExclusive,
    SalesAnalysisCurrencyMode CurrencyMode,
    int ContractVersion,
    string SourceSnapshotId,
    string? SourceWatermark,
    SalesAnalysisPaginationKind PaginationKind,
    DateOnly LastDocumentDate,
    Guid LastInvoiceId,
    int LastLineSequence,
    Guid LastLineId,
    DateTimeOffset ExpiresAtUtc,
    string IntegrityTag);

public interface IInvoicingSalesAnalysisReadCapability
{
    Task<IInvoicingSalesAnalysisReadSession> BeginSalesAnalysisReadSessionAsync(
        SalesAnalysisReadAuthorizationContext authorization,
        SalesAnalysisInvoiceQuery query,
        CancellationToken cancellationToken = default);
}

public sealed record SalesAnalysisReadAuthorizationContext(
    TenantId TenantId,
    Guid ActorId,
    Guid MembershipId,
    Guid LegalEntityId,
    IReadOnlySet<Guid> AuthorizedBranchIds,
    bool CanReadBranchlessDocuments,
    IReadOnlySet<string> PermissionCodes,
    int AuthorizationVersion,
    string ScopeFingerprint);

public interface IInvoicingSalesAnalysisReadSession : IAsyncDisposable
{
    SalesAnalysisReadSessionMetadata Metadata { get; }
    Task<SalesAnalysisInvoicePage> ReadInvoicePageAsync(
        SalesAnalysisCursor? cursor,
        CancellationToken cancellationToken = default);
    Task<SalesAnalysisLinePage> ReadLinePageAsync(
        SalesAnalysisLineCursor? cursor,
        CancellationToken cancellationToken = default);
}
```

#### Contract rules and provenance

| Contract area | Rule |
|---|---|
| Identity | `TenantId + LegalEntityId + InvoiceId` is the document identity. `TenantId + LegalEntityId + InvoiceId + LineId` is the line identity because the existing line primary key is `(tenant_id, invoice_id, id)` and line IDs are not globally unique. |
| Authorization | `SalesAnalysisReadAuthorizationContext` is built from the authenticated `AuthorizationSubject`/`SessionContext` and authoritative membership assignments; `ActorId`, `MembershipId`, tenant, legal entity, authorized branches, `CanReadBranchlessDocuments`, permission codes, authorization version and scope fingerprint are trusted inputs. `CanReadBranchlessDocuments` is true only when the evaluated permission has a tenant/legal-entity assignment; a branch-only assignment never grants branchless access. Query scope is intersected with this context and can never widen it. A cursor is not an authorization grant. |
| Existing source fields | Header IDs, branch, party, direction, document type/lifecycle, dates, currency, price mode, totals, `row_version`, source tuple, and finalized state come from Invoicing. Line IDs/sequence/product/UOM/description/quantity/discount/source reference and frozen line amounts come from the immutable snapshot/line owner data. |
| Contract-only fields | `SignedNetAmount`, `Origin`, `Completeness`, warnings, `SnapshotIdentity`, source coverage, cursor integrity tag, and session metadata are derived or transport metadata; they are not new persisted database columns. |
| Financial precision | Source numeric amounts use the existing `numeric(20,6)` scale. C# `decimal` is required; no `double`, display rounding, or cross-currency addition is allowed. Signed values are derived after source positive amounts are read. |
| Header versus line | Document pages contain header totals only. Line pages contain line amounts only and never repeat header totals. Header reconciliation is `HeaderNetAmount - ΣLineNetAmount = RoundingAdjustment`; a mismatch is `NotReady`. |
| Snapshot | `SnapshotIdentity` is an opaque identity for the immutable invoice snapshot and schema version. It is not a reusable transaction snapshot or change watermark. Unsupported/missing snapshot facts suppress `Complete`. |
| Correction | `CorrectionInvoiceId` and `OriginalInvoiceId` are stable document identities; nullable line IDs are present only when the source can prove the line relation. `RelationshipAmount` is source relationship evidence and may be gross; it never replaces correction-document `NetAmount`. The full edge set is returned so multi-level chains, ambiguity, cycles, missing links and cross-period edges can be evaluated. The current `invoice_relationship` schema is document-level, so line lineage is `DocumentOnly`/`NotReady` unless Invoicing proves a line mapping from frozen source references. |
| Validation | `LegalEntityId` is non-empty; ranges are half-open and current/comparison periods have equal duration; `SelectedBranches` requires a non-empty distinct list; `EntityWide` means authorized branches plus branchless documents; `UnassignedBranchDocuments` requires no branch IDs; `PageSize` is 1–500; document/line limits are positive; currency codes are uppercase ISO-4217; contract version is supported. |
| Completeness | `Complete` requires proven finalized receivable population, every selected source channel classified, mandatory snapshots/lines/edges, source coverage and watermark semantics. The session denominator is the exact finalized-receivable document/line/currency population. Included channel counts and amounts must reconcile to that denominator; the reconciliation flags and failed checks are persisted in the session summary. Each channel is reported independently with documents, lines, per-currency signed amounts, exclusions, unsupported/unavailable/unverified cases and warnings. `Excluded` is explicit and never zero-filled; an in-scope `Unavailable`, `Unsupported` or `Unverified` channel prevents `Complete`. Missing optional product identity may be `PartialWithWarnings`; missing mandatory facts, unsupported schema, invalid/ambiguous/cyclic lineage or unknown population boundary is `NotReady`. |

### T.2 Independent document and line pagination

The document stream is keyset ordered by `(selected date basis DESC, invoice.id DESC)`. This is directly supported for `DocumentDate` by `ix_invoice_entity_date (tenant_id, legal_entity_id, document_date DESC, id DESC)` combined with lifecycle/type/direction predicates. `PostingDate` is a supported policy choice but the current bootstrap has no equivalent posting-date index; implementation must first obtain an owner-approved query plan or migration in a later mission. No OFFSET pagination is permitted.

The line stream is independently keyset ordered by `(selected document date DESC, invoice.id DESC, line.sequence ASC, line.id ASC)`. The existing line key is `(tenant_id, invoice_id, id)` with unique `(tenant_id, invoice_id, sequence)` and `ix_invoice_line_parent (tenant_id, legal_entity_id, invoice_id, sequence)`. The owner must prove a set-based plan for the cross-invoice date-ordered stream; this design does not add an index. The cursor predicate is lexicographic and includes both sequence and line ID, preventing duplicates and omissions when a page boundary contains multiple lines.

Document and line pages use the same live session metadata and `SourceSnapshotId`; they do not create a second transaction or silently switch to a new snapshot. `MaxDocuments` and `MaxLines` are separate hard bounds. Cancellation is checked before and after each database page; cancellation, expiry, or disposal rolls back and closes the read-only transaction. A finalization committed after `StartedAtUtc` is invisible to all pages of the session; it becomes visible only to a later session, so it cannot appear on page 1 and disappear/reorder page 2.

### T.3 Snapshot, watermark, and cursor integrity

At session start Invoicing opens one PostgreSQL transaction, sets the trusted tenant RLS context, sets `READ ONLY` and `REPEATABLE READ`, records `StartedAtUtc`/`KnownAtUtc`, and creates an opaque `SourceSnapshotId`. `txid_current_snapshot()` may be used as an internal session diagnostic, but it is not a durable watermark, cannot authorize a later session, and must never be reused after transaction end. `SourceWatermark` is a separate nullable owner-provided monotonic finalized-source change marker. The current repository does not expose a generic durable watermark, so `WatermarkAvailable=false` and `Complete` are not claimable until Invoicing supplies or explicitly approves the session contract.

Every cursor repeats tenant, legal entity, branch scope, both periods, date basis, currency mode, contract version, snapshot identity, pagination kind, last stable sort key and expiry. The serialized cursor is opaque and protected by an Invoicing-held HMAC/integrity tag. Validation rejects a malformed tag, changed query fingerprint, changed scope, wrong pagination kind, expired cursor, wrong snapshot, unsupported version, or a cursor from another tenant/entity/branch/session. A cursor is a continuation token, never an authorization grant.

### T.4 Source coverage, authorization and origin classification

Source coverage is a set, not one combined top-level flag. Invoicing reports at least `ConfirmedDirect`, `UnknownLegacyOrigin`, `Sales`, `NamedPos`, `AnonymousPos`, `Projects` and `Service` independently on both document and line pages, plus the session summary. Every item carries `PopulationStatus`, document/line counts, per-currency signed amounts, exclusions, unsupported cases, warnings, `PopulationBoundaryProven` and `WatermarkAvailable`. The session summary carries the exact finalized-receivable denominator and explicit document, line and currency-amount reconciliation results. Included channel counts/amounts must reconcile to that denominator; excluded, unavailable, unsupported and unverified populations are counted and reported separately and never treated as included. A channel cannot be silently omitted because it is empty or difficult to query: empty-but-proven is `Included` with zero counts; anonymous POS is `Excluded` with an explicit exclusion; unavailable, unsupported or unverified selected material channels are not `Complete`.

The capability must derive authorization from the trusted authenticated context, not from caller-supplied actor, membership, tenant or permission fields. The existing repository boundary is `AuthorizationSubject` loaded by `IAuthorizationSubjectStore`, evaluated by `IPermissionAuthorizer`, and backed by `SessionContext` claims for actor/membership/tenant. Invoicing must revalidate active identity/membership, tenant, legal-entity and branch assignments plus the definition permission at session start and before each sensitive continuation/expiry boundary. A requested legal entity or branch set may only narrow the trusted scope; it may never widen it. `EntityWide` requires legal-entity/tenant scope and may include branchless documents only when `CanReadBranchlessDocuments=true`; `SelectedBranches` is limited to the authorized non-null branch IDs and never includes branchless documents; `UnassignedBranchDocuments` requires `CanReadBranchlessDocuments=true`. Missing context, stale authorization version, invalid membership, denied permission, tenant/entity mismatch, or branch outside the assignment fails closed without disclosing record existence. `ScopeFingerprint` binds the cursor/session, but it is evidence of the authorization decision, never an authorization grant.

| Source | Population and inclusion | Exclusion/unsupported case | Completeness consequence |
|---|---|---|---|
| Confirmed Direct | A direct creation path or owner provenance explicitly proves no Sales/POS/Projects/Service source | `source_module=null` alone is insufficient for historical rows | Include financial fact; classify `ConfirmedDirect` only with proof |
| Unknown Legacy Origin | Finalized receivable invoice has null/unknown source and no creation provenance | Do not infer manual/direct origin | Include in totals; customer/product/channel attribution warns and may be `PartialWithWarnings` |
| Sales | Finalized receivable invoice created from an approved Sales source tuple | Quotation/order/return without finalized invoice | Include once; Sales tables are provenance only |
| Named POS | Finalized receivable invoice with named-party POS source | Anonymous POS cash without invoice | Include once; anonymous cash is an explicit excluded population, not zero-filled |
| Projects | Finalized receivable invoice whose lines map to approved project charge allocations | Eligible/requested charge without finalized Invoicing document | Include only finalized invoice; pending coverage is `PartialWithWarnings`/`NotReady` according to selected population policy |
| Service | Finalized receivable invoice with stable charge-to-line identity | Current WorkOrder-scoped source identity conflicts on second charge | Selected Service coverage is `NotReady` until the owner chooses a stable multi-charge contract |

The current source audit proves only the Invoicing document-level relationship table and frozen line/source references. It does not prove a persisted correction-line foreign key or a universal line-to-original mapping. Therefore line-level correction attribution is suppressed when the edge is `DocumentOnly`, and missing/ambiguous/cyclic mappings fail closed; document-level signed net remains usable only when the document edge and snapshots reconcile. Relationship gross values are never treated as line or document net.

### T.5 Concentration options and recommendation

The analysis always exposes, per currency and period, `positiveCustomerCount`, `knownPositiveCustomerCount`, `unknownCustomerContribution`, `topFivePositiveContribution`, `totalPositiveContribution`, `topFiveShare`, completeness, and the selected policy version. Values are descriptive; no production threshold is invented.

| Option | Formula | Advantages | Limitations / user impact | Approval |
|---|---|---|---|---|
| A — minimum population gate | `topFiveShare = top min(5,n) / totalPositive`; emit recommendation only when `n >= approvedMinimumEligibleCustomers` | Simple, understandable, prevents 1–4-customer 100% false alarm | Requires a Product/Finance threshold; does not describe inequality beyond top five | Product + Finance |
| B — HHI | `Σ(customerPositiveNet / totalPositive)^2` over known positive customers, with unknown share reported separately | Uses every customer and is statistically interpretable; useful as a diagnostic | More difficult to explain, threshold is policy-dependent, unknown identities bias it | Product + Finance + Security for unknown handling |
| C — combined gate (recommended) | Show Top-5 and HHI; emit concentration recommendation only when minimum population, Top-5 policy, completeness and optional HHI corroboration are all approved | Clear user-facing top-five explanation plus stronger small-population protection and an inequality diagnostic | More policy fields and owner decisions; HHI must not be silently turned into an action threshold | Product + Finance |

Recommendation: adopt Option C as the design, keep `minimum eligible customer count`, Top-5 threshold, and any HHI threshold unresolved until Product/Finance approve `SalesMaterialityPolicyV1`. For one through four positive customers, display descriptive concentration with a `population_too_small_for_recommendation` suppression; for five and six, evaluate only after the approved minimum and completeness rules. Zero/negative customers do not contribute to the positive denominator; unknown identity is not silently treated as a known customer.

### T.6 Service multi-charge closure

The actual current behavior is not silent reuse. `ServiceService.RequestInvoiceAsync` sends `service / WorkOrderId / ServiceWorkOrder`, key `service-charge-invoice:{ChargeId}`, and a single noncatalog line whose source-line reference is the ChargeId. Invoicing first locks the tuple `(tenant, legalEntity, sourceModule, sourceDocumentId, sourcePurpose)` with `pg_advisory_xact_lock`, then compares both the stored idempotency key and SHA-256 payload hash. A same-key/same-hash retry returns the existing invoice ID. A subsequent charge under the same WorkOrder has a different key and payload and receives `invoicing.source_idempotency_conflict`; Service marks that charge retryable. It does not silently reuse the invoice or append a line. `AllocateInvoiceAsync` can allocate a charge to an already valid invoice/line, but it does not make the request path aggregate a new line.

| Alternative | Source identity and idempotency | Line/correction/allocation behavior | Consequence | Decision |
|---|---|---|---|---|
| 1. WorkOrder aggregate | `SourceDocumentId=WorkOrderId`, `SourcePurpose=ServiceWorkOrder`; key/hash cover an immutable ordered eligible-charge set | One line per charge ID; later charges require a new billing request/version, never mutation of a finalized invoice; corrections map to frozen line IDs | Matches current identity but requires an explicit batch/charge-set lifecycle and prevents ad hoc later billing | viable only with a new approved billing workflow |
| 2. ServiceCharge invoice | `SourceDocumentId=ChargeId`, `SourcePurpose=ServiceCharge`; key `service-charge-invoice:{ChargeId}` and hash cover that charge | One invoice line with `SourceLineReference=ChargeId`; retry is exact; corrections and `service_invoice_allocation` remain charge-scoped; WorkOrder lineage is resolved by Service | Fits current one-charge request and `service_charge.invoice_id`, avoids tuple conflicts and double billing | **recommended** pending Service/Invoicing approval |
| 3. WorkOrder lineage + charge identity | `SourceDocumentId=WorkOrderId`, purpose includes stable ChargeId (for example `ServiceCharge:{ChargeId}`); key/hash remain charge-scoped | Requires Service invoice-reader contract to return/validate purpose and every line maps to ChargeId | Preserves WorkOrder source ID but expands the source-purpose contract and uniqueness surface | fallback if owner requires WorkOrder as document identity |

The recommended Option 2 is an architecture recommendation, not a production change. Service Owner and Invoicing Owner must approve the identity, correction, retry, and allocation contract before implementation.

### T.7 Customer display snapshot and privacy

The selected design is a minimal immutable source-owned display snapshot. Invoicing already persists the finalized party evidence in `InvoiceFinalizationData.PartyEvidenceJson` and exposes the frozen `InvoiceComplianceSnapshotContract`; Analysis may consume only the stable `PartyId` and a historical display label extracted from that snapshot. It must not call live Directory data to rewrite historical labels or use Directory visibility as a reason to drop financial facts. If the snapshot is missing or cannot be safely reduced to a label, totals remain included, the display is hidden, and customer-specific recommendations are suppressed with a completeness warning.

The customer display contract has a stable tenant/entity/party identity, an immutable historical label when available, an explicit `DisplayVisible` result, a privacy-minimal marker, and warnings. It excludes phone, email, address, tax identifiers, contacts and raw `PartyEvidenceJson`. Directory's existing `ReadVisiblePartyDisplayNamesAsync` and `ReadInvoiceSnapshotAsync` remain owner-governed capabilities for other workflows, but they are not a historical-sales substitute. Viewing a result still requires the trusted Analysis permission and entity scope; a hidden Directory party does not erase its financial contribution. Customer recommendations require both financial completeness and a usable privacy-safe display identity.

### T.8 Direct versus unknown origin

`CreateDraftAsync` with `source=null` proves the current direct creation method has no persisted source tuple. It does not prove that every historical row with `source_module=null` was created through that method. Therefore the default classification for a null-source historical invoice is `UnknownLegacyOrigin`; `ConfirmedDirect` requires owner-provided creation provenance or a future classification contract. Unknown-origin invoices remain eligible for total net sales and are not silently excluded; only source/channel-specific recommendations are suppressed or warned when provenance is required.

## U. P5-SALES-03 backend delivery — implementation status

The backend implementation is now present on `dev` as a bounded first delivery of the approved multi-channel scope. It adds the `sales-intelligence` definition/version and a shared normalized commercial-sales read contract. Invoicing and POS remain the owners of their facts; Analysis does not read their tables directly. Collections Hygiene v3 remains the default for legacy requests and its public result/publication path is preserved.

The implemented source rules are deliberately conservative: finalized receivable invoices are included by posting date; POS facts require completed checkout, completed commercial/accounting state, and completed returns only; POS-origin invoices are excluded from the invoice stream so the POS sale is not counted twice; refunds and payment movements are not revenue facts; branch scope narrows both owner queries; currencies remain separate. The engine records independent source watermarks and does not claim an atomic cross-source snapshot.

Evidence selection uses canonical `sourceType|sourceItemId` identities, reserves selected recommendation evidence first, deduplicates it, fills the remaining budget with deterministic sampling, and rejects publication above 500 evidence rows or with an unresolved recommendation reference. Sales recommendations are disabled by default until the approved materiality/policy decisions are enabled; a test-only configuration can exercise the evidence path.

The independent oracle is fixed at 1,000 EGP direct + 500 EGP anonymous POS + 800 EGP named POS − 100 EGP completed return = **2,200 EGP**, with the named POS invoice, its return credit note/refund, and a failed 400 EGP checkout excluded from duplicate/revenue totals. The deterministic evidence-boundary fixture is 700 sale facts plus a smaller selected return, with exactly 500 evidence rows and the mandatory return evidence retained.

P5-SALES-03R technical delivery status is `BACKEND ACCEPTED_FOR_EXECUTABLE_SCOPE`: real PostgreSQL publication, fresh Development Seed Collections v3 reconciliation, Release/architecture gates and runtime verification are complete. Owner decisions listed in T.6 and the acceptance evidence remain open; this section does not authorize P4, frontend implementation, or `MODULE COMPLETE`.

### U.1 P5-SALES-03R acceptance boundary

The independent fixture is authoritative for the bounded multi-channel implementation: 1,000 EGP finalized direct/correction net, 800 EGP named POS, 500 EGP anonymous POS, less 100 EGP completed POS return, with the named POS invoice excluded from the Invoicing stream. Real persisted publication reconciled to **2,200 EGP** with Invoicing coverage **3 documents/3 lines** and POS coverage **3 documents/3 lines**, both complete. Canonical evidence identities are `sourceType|sourceItemId`; mandatory recommendation evidence is reserved before deterministic sampling and publication remains hard-limited to 500 rows.

## V. P5-SALES-04 backend truth, runtime and readiness closure (superseded by P5-SALES-05)

P5-SALES-04 closed the implementation-contract gaps found during its review. P5-SALES-05 supersedes that record with definition version 3: `currencySummaries` are separate by currency, `dimensions` use stable non-PII identities, `completeness` is explicit, and current/comparison boundaries and the selected `dateBasis` are persisted. The request accepts `PostingDate` or `DocumentDate`; the current default is `DocumentDate`, while POS PostingDate fails closed until its owner proves that basis.

The real source sessions use opaque per-session identities for cursors and expose PostgreSQL transaction snapshot identity only as source provenance. No transaction snapshot is presented as a durable change watermark. A fresh immutable read session may be `Complete` when the mandatory source registry is present, the population boundary is proven, and document/line/currency reconciliations pass; that status does not claim durable change detection. `DurableChangeMarker=null` and `WatermarkAvailable=false` remain explicit and a freshness warning is retained. Missing recognized source capabilities or a source `NotReady` state remains `NotReady`. Projects and Service remain owner-contract boundaries until their source identity and completeness contracts are registered.

The engine reads the current and equal-length comparison periods independently, preserves source-and-period coverage without grouping different sources by display name, rejects unsupported `PartyIds` instead of ignoring them, includes explicit `direct` invoices, classifies unknown legacy origin conservatively, applies signed correction semantics, and fails closed on conflicting duplicate identities. Page completion is not treated as population completeness. The hard evidence limit remains 500 rows; canonical recommendation evidence is reserved and deduplicated before deterministic sampling, and publication rejects unresolved references.

### V.1 API-consumable result boundary

The backend request fields are `code`, `legalEntityId`, optional `branchId`, `fromDate`, `toDate`, optional `asOfDate`, bounded `pageSize`, and `dateBasis`. Date requests are inclusive at the API boundary; the persisted response records the normalized current and comparison half-open boundaries. Result payloads expose `currencySummaries`, `dimensions`, `coverage`, `completeness`, `dateBasis`, `currentFrom`, `currentToExclusive`, `comparisonFrom`, `comparisonToExclusive`, warnings, definition version, and independent `sourceMetadata` containing source/session/freshness/isolation/read-only details plus explicit durable-marker and watermark availability. The UI must render these as backend truth and must not derive totals or completeness.

Evidence and recommendation resources remain separately authorized. Evidence references use canonical `sourceType|sourceItemId` identities; every persisted recommendation evidence reference must resolve, and no publication may exceed 500 evidence rows. Disabled or suppressed recommendations are returned as an empty collection with the corresponding warning/state; they are not an invitation to infer recommendations in the client.

The final P5-SALES-05 rerun Sales run `01a23dd3-2f1d-70fc-9b43-44a09880be74` persisted **2,200 EGP** (AnonymousPos 500, NamedPos net 700 after the 100 return, UnknownLegacyOrigin 1,000) and six evidence rows after the bounded-fingerprint correction. Its comparison run `01a23dca-c620-747a-9b73-ad846c6bf8ac` emitted seven policy-enabled recommendations with period-qualified current/previous evidence and zero unresolved references. The clean Development Seed Collections run `01a23dcb-07b4-78d7-b39a-d5373ec00fe9` on `todir_sales05_final_collections_20261203` persisted **622,815 EGP** gross debit, **30,550 EGP** open credit, **592,265 EGP** signed net, 39 evidence rows, 35 recommendations, and zero unresolved evidence references by SQL.

### P5-SALES-05 resume correction note — 2026-12-03

Recommendation evidence admission is comparison-aware: selected observations reserve deterministic identities from both the current and previous populations before the 500-row bound is applied. Evidence references include the analysis period, duplicate identities are rejected before publication, and a recommendation is admitted only when its complete mandatory set fits the hard bound. Effective policy configuration supports currency/rule relative percentage, absolute materiality, minimum population and concentration gates; the run persists an immutable policy fingerprint. Customer/product recommendations are suppressed for unattributed identities while their amounts remain in financial totals. The required owner registry is `invoicing.finalized-receivable` plus `pos.completed-sales`; missing recognized sources or a source `NotReady` state cannot produce `Complete`.

The source metadata correction is explicit: Invoicing and POS expose a bounded population fingerprint derived from the bounded population summary, while `DurableChangeMarker` remains null because the current count/max timestamp/row-version combination is not owner-proven as a durable marker. This supports bounded provenance and change observation without claiming durable change detection or production completeness.

### P5-SALES-05 final execution acceptance — 2026-12-04

The final executable backend gate used the real API, AnalysisWorker and PostgreSQL owner capabilities. The canonical Sales fixture persisted **2,200 EGP**, six evidence rows and zero unresolved references; the clean Development Seed retained the Collections v3 oracle of **622,815 EGP** gross open/due/overdue debit, **30,550 EGP** open credit, **592,265 EGP** signed net open/due, 39 evidence rows, 35 recommendations and zero unresolved references. The Sales-specific matrix passed at 1k, 10k, 20k, 50k and the documented 100k bounded fact limit. Every matrix run persisted at most 500 evidence rows, seven recommendations and zero unresolved recommendation evidence references. A real 1k control also proved worker concurrency 2 with one completed run and one cooperatively cancelled run (`202`).

Policy is frozen per execution from a sorted configuration snapshot and fingerprint. Explicit currency/rule namespaces do not fall back to unrelated currencies; missing or invalid policy suppresses only the affected rule/currency. Recommendation admission order is explicitly High, Medium, Low. Mandatory canonical evidence is reserved for every admitted recommendation, deduplicated, then the existing deterministic sampler fills the remaining budget. Publication remains fail-closed and immutable.

The complete fixture record is [sales-f01-f50-execution.md](evidence/collections-acceptance/sales-f01-f50-execution.md), and the performance record is [sales-performance-matrix.md](evidence/collections-acceptance/sales-performance-matrix.md). These artifacts distinguish executable PASS results from owner-dependent deferrals; they do not authorize unsupported Service multi-charge attribution, FX policy, concentration thresholds, or `MODULE COMPLETE`.

### V.2 Owner decision matrix

| Decision owner | Recommended decision | Alternative / consequence | Current status and blocking effect |
|---|---|---|---|
| Finance | Approve `DocumentDate` as the default and signed correction semantics. | Add a proven PostingDate basis as a separate financial analysis choice. | Owner decision required; blocks a `Complete` financial claim, not safe partial publication. |
| Invoicing / POS | Provide a durable source-change marker and exact population boundary/denominator for each selected source. | Accept current bounded pages as partial only. | Owner decision required; blocks `Complete` source status and recommendation enablement. |
| Product / Finance | Approve a currency-aware materiality/concentration policy before enabling Sales recommendations. | Keep recommendations suppressed. | Owner decision required; no threshold was invented. |
| Security | Freeze definition-scoped source permissions and branchless rules. | Narrow access further; never widen from a caller filter. | Existing authorization is fail-closed; owner confirmation remains open for broader scope. |
| Service | Choose a stable charge-to-invoice identity (recommended: charge-set/charge identity). | Keep Service unavailable or aggregate only with an approved identity. | Owner decision required; Service is not claimed complete. |
| Architecture / source owners | Accept independent source sessions and metadata, without an atomic cross-source snapshot claim. | Add a coordinated snapshot/change-marker contract. | Current design is safe for partial publication; atomicity is not claimed. |
| Product / API | Keep unsupported `PartyIds` explicitly rejected. | Add a source-owned party filter contract before accepting the field. | Current behavior is fail-closed and documented. |

P5-SALES-04 status is historical and superseded. The current P5-SALES-05 status is `NOT_COMPLETE`; the remaining owner decisions and final engineering limitations must be resolved before production-grade `Complete` coverage, recommendation enablement or frontend implementation.

## W. Authoritative v3 frontend contract

The supported frontend contract is the existing `/api/v1/analysis` surface with `code=sales-intelligence`; no parallel Sales endpoint is introduced. The request is:

```json
{"code":"sales-intelligence","legalEntityId":"aad8a34b-344c-9e5b-8d58-57f182fc6528","fromDate":"2026-12-01","toDate":"2026-12-03","dateBasis":"DocumentDate","pageSize":500}
```

The sanitized response below is an actual persisted runtime shape; identifiers and source references are illustrative redactions, while metric names and nullable fields are authoritative:

```json
{
  "runId":"<uuid>","code":"sales-intelligence","definitionVersion":3,"cutoffDate":"2026-12-03",
  "metrics":[
    {"code":"sales_net_total","currency":"EGP","amount":2200.0,"count":3},
    {"code":"sales_previous_net_total","currency":"EGP","amount":0.0,"count":0},
    {"code":"sales_gross_total","currency":"EGP","amount":2200.0,"count":3},
    {"code":"sales_returns","currency":"EGP","amount":200.0,"count":1},
    {"code":"sales_discount_total","currency":"EGP","amount":0.0,"count":3}
  ],
  "warnings":["analysis.sales_source_watermark_unavailable"],
  "sales":{
    "currencySummaries":[
      {"currency":"EGP","currentNetSales":2200.0,"previousNetSales":0.0,"returns":200.0,"changeAmount":2200.0,"changePercent":null,"currentGrossSales":2200.0,"previousGrossSales":0.0,"currentDocumentCount":3,"previousDocumentCount":0,"currentDiscounts":0.0,"previousDiscounts":0.0,"currentReturnRate":33.3333333333,"previousReturnRate":null,"previousReturns":0.0,"dataQuality":"Complete"}
    ],
    "dimensions":[{"dimension":"channel","identity":"AnonymousPos","currency":"EGP","currentAmount":500.0,"previousAmount":0.0,"changeAmount":500.0,"currentCount":1,"previousCount":0,"dataQuality":"Complete"}],
    "coverage":[
      {"source":"invoicing.finalized-receivable","period":"Current","includedDocuments":3,"includedLines":3,"status":"Complete","warnings":[],"populationBoundaryProven":true,"watermarkAvailable":false},
      {"source":"pos.completed-sales","period":"Current","includedDocuments":3,"includedLines":3,"status":"Complete","warnings":[],"populationBoundaryProven":true,"watermarkAvailable":false}
    ],
    "suppressedMetrics":["sales.payment_mix_revenue","sales.causation","sales.unapproved_operational_policy"],
    "completeness":"Complete","dateBasis":"DocumentDate","currentFrom":"2026-12-01","currentToExclusive":"2026-12-04","comparisonFrom":"2026-11-28","comparisonToExclusive":"2026-12-01",
    "diagnostics":[],"performance":[],"recommendationPolicyVersion":"disabled","recommendationPolicyFingerprint":"<sha256>"
  },
  "sourceMetadata":[
    {"sourceId":"invoicing.finalized-receivable","sessionId":"<opaque>","startedAtUtc":"<timestamp>","knownAtUtc":"<timestamp>","expiresAtUtc":"<timestamp>","isolationLevel":"RepeatableRead","readOnly":true,"durableChangeMarker":null,"populationBoundaryProven":true,"watermarkAvailable":false,"populationDocumentCount":3,"populationLineCount":3,"populationNetAmounts":{"EGP":1000.0},"exclusions":["payable_invoices","draft_or_cancelled_invoices","pos_origin_invoices"]}
  ]
}
```

Nullable fields are intentional: `changePercent`, previous/current return rates, durable marker, optional source counts, `partyLabel`, `partyId`, and policy fingerprint may be null. Stable metric identifiers are the `metrics[].code` values; the frontend must not derive them from labels. `Complete`, `PartialWithWarnings` and `NotReady` are backend completeness states. Missing source, missing durable proof, unsupported date basis, missing currency/rule policy, and missing historical customer display authorization are rendered from warnings/suppression state; the client must not infer or replace them.

Historical versions remain readable through the run's persisted `code` and `definitionVersion`; clients must render the returned version and not reinterpret old payloads as the latest version. Each resource is independently authorized. The Sales permissions are `analysis.sales-intelligence.run.create`, `run.read_own`, `history.read`, `result.read`, `evidence.read`, `recommendation.read`, `recommendation.review`, and `run.cancel`. Permission revocation is effective on the next API request. Evidence/recommendation endpoints never inherit result access, and a suppressed customer recommendation never removes its financial amounts.

### W.1 Integrated frontend implementation closure — 2026-12-04

The supported Sales Intelligence client now consumes only the existing Analysis routes and sends `code=sales-intelligence` for history. New requests expose `DocumentDate` only; historical persisted results may still render a legacy `PostingDate` value without making that basis selectable for new runs. Review decisions are exactly `Accepted`, `Rejected`, and `Deferred`; the client does not invent `Reviewed` or `Dismissed` states.

The client uses the definition-scoped permissions above for route access, run/cancel, history, result, evidence, recommendation and review actions. Query requests retain legal-entity scope and clear selected result state on scope transitions. Historical customer/product/branch labels are rendered from immutable result evidence or privacy-safe generic labels; the client never calls live Directory data to relabel historical analysis. Missing customer display authorization suppresses identity-dependent presentation/recommendations while retaining financial amounts.

The client treats `Complete`, `PartialWithWarnings`, and `NotReady` as backend truth, preserves nullable metrics as nullable, keeps currencies separate, resolves evidence through canonical `evidenceReferences`, maps known backend failure codes to business copy, and displays source coverage using localized labels rather than technical source identifiers. This is a supported development contract, not production acceptance: the integrated real-stack browser gate remains open until Docker/PostgreSQL recovery and fresh API/worker/browser evidence are available.

### W.2 Permanent Sales Analysis UX amendment — 2026-12-05

This amendment governs the client presentation without changing the backend definition code or historical result schema. The page title and destination are `تحليل المبيعات` / `Sales Analysis`; the primary action is `عرض التحليل` / `View Analysis`; history is `التحليلات السابقة` / `Analysis History`; recommendation guidance is `توصيات لتحسين المبيعات` / `Recommendations for improving sales`; source details are `تفاصيل الأرقام ومصادرها` / `Source information and reconciliation`; completeness is `البيانات مكتملة` / `Data is complete`; comparison labels are `الفترة الحالية` / `Current period` and `الفترة السابقة` / `Previous period`.

Legal entity and active branch are inherited from trusted session/workspace scope. A single effective entity or branch is shown only as read-only context, while a selector exists only when multiple authorized values create a meaningful scope choice. New runs use `DocumentDate` and do not expose a date-basis selector. Internal definition versions, IDs, and implementation modes remain outside the business workflow. The client preserves explicit run and review actions and renders generated, reviewed, accepted, rejected, deferred, suppressed, disabled, no-material, no-data, incomplete, and unavailable states distinctly.

This presentation contract is accepted only with separate real-stack populated-recommendation and genuine empty/suppressed scenarios. The frontend consumes source-owned completeness, coverage, amounts, attribution, materiality, and suppression; it never repairs or derives them locally.
