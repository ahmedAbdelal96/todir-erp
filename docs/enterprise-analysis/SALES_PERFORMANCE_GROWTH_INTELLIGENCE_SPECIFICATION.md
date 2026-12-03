# مواصفة ذكاء أداء المبيعات وأولويات النمو

## حالة الوثيقة

```yaml
spec_id: "AN-SALES-01"
status: "BusinessApproved"
version: 2
owner_module: "analysis"
business_area: "sales"
analysis_code: "sales-performance-growth"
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
  - "Invoicing finalized sales analysis read capability v1 — مطلوب"
  - "Directory party visibility contract — قائم"
  - "Catalog product/UOM identity contract — قائم عند توفر المنتج"
  - "FinBase financial context snapshot — قائم داخل InvoiceComplianceSnapshotContract"
  - "Pricing/Tax/Ledger snapshots — محفوظة في الفاتورة، وليست مصدرًا بديلًا للتحليل"
output_schema_version: 1
engine_version: "analysis-engine-v2-proposed"
implementation_readiness: "NOT_READY_FOR_PRODUCTION_IMPLEMENTATION"
```

هذه المواصفة تغلق مهمة P5-SALES-01 الخاصة بالتحقق والتصميم وقبول الجاهزية. لا تعني تنفيذ تحليل المبيعات، ولا اعتماد صيغ مالية نهائية من Finance Owner، ولا `MODULE COMPLETE`.

## 1. قرار الجاهزية المختصر

القرار الموصى به هو تنفيذ التحليل فوق **حقائق فواتير العملاء النهائية المملوكة لـInvoicing**، وليس فوق عروض الأسعار أو أوامر المبيعات أو جداول Sales مباشرة. هذا يشمل الفواتير المباشرة التي لا تملك Sales Order، وفواتير التحويل من Quotation/Sales Order، وCredit Notes وDebit Notes النهائية، بشرط أن يثبت عقد المصدر اكتمال القنوات المشمولة.

التحليل يملك النتائج المشتقة والتوصيات والمراجعات فقط. لا يملك invoice totals، ولا يعيد حساب الضريبة، ولا يملك الإيراد المحاسبي، ولا يقرر التحصيل أو التسعير أو الربحية.

الوثيقة قابلة للمراجعة التجارية والمعمارية، لكنها لا تصبح `ReadyForImplementation` قبل إغلاق حواجز المصدر التالية:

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

يدخل في `sales-performance-growth` كل مستند يحقق الشروط التالية:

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
| `eligible_credit_corrections` | التصحيحات الدائنة المؤهلة | Eligible credit corrections | مجموع `NetAmount` الموجب في CreditNote معروض كقيمة سالبة في net sales، وعلاقته الأصلية صالحة |
| `eligible_debit_corrections` | التصحيحات المدينة المؤهلة | Eligible debit corrections | مجموع `NetAmount` في DebitNote بإشارة موجبة، وعلاقته الأصلية صالحة |
| `net_invoiced_sales` | صافي المبيعات المفوترة | Net invoiced sales | `invoiced_net_before_corrections - credit_corrections + debit_corrections` |
| `comparison_net_invoiced_sales` | صافي مبيعات فترة المقارنة | Comparison net invoiced sales | نفس الصيغة ونفس العملة ونفس `date_basis` في فترة المقارنة |
| `absolute_change` | التغير المطلق | Absolute change | `current_net - comparison_net` |
| `percentage_change` | نسبة التغير | Percentage change | `absolute_change / abs(comparison_net) * 100` فقط إذا كان خط الأساس موجبًا؛ وإلا `null` مع reason |
| `customer_contribution` | مساهمة العميل | Customer contribution | `current_customer_net - comparison_customer_net`؛ مجموع كل العملاء، بما في ذلك `unattributed-customer`، يساوي `absolute_change` ضمن currency |
| `product_contribution` | مساهمة المنتج | Product contribution | `current_product_net - comparison_product_net`؛ المنتج غير المصنف bucket مستقل ولا يسقط من الإجمالي |
| `customer_concentration_top5` | تركّز أكبر خمسة عملاء | Top-five customer concentration | `sum(top 5 positive current customer net) / sum(all positive current customer net)`؛ null إذا كان المقام ≤0 |

الاسم السابق `gross_invoiced_sales_before_corrections` ملغى لأنه يخلط «قبل التصحيح» مع `GrossAmount` الشامل للضريبة. كل DTO يستخدم `net`, `tax`, `gross` بأسماء واضحة، ويستخدم هذا التحليل `NetAmount` للقياس.

### F.1 المصالحة المستقلة

لكل currency وperiod يجب أن يتحقق:

```text
Σ signed document NetAmount = net_invoiced_sales
Σ customer contribution = absolute_change
Σ product contribution + unattributed product contribution = absolute_change
Σ line NetAmount + residual classification = document NetAmount
gross + debit corrections - credit corrections = net
```

أي residual غير صفري، أو فرق أكبر من سياسة decimal المعتمدة، يجعل النتيجة `NotReady` ولا يُخفى في warning عام.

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
| `customer-concentration` | هل يعتمد النشاط على عدد قليل من العملاء؟ | `sum(top min(5,n) positive current customer net) / sum(all positive current customer net) ≥ policy`, denominator >0، مع حفظ `n` | مراجعة تنويع القاعدة، لا اعتبار التركّز خطرًا تلقائيًا | currency mixed، denominator ≤0، أو missing currency policy |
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
  "definitionCode": "sales-performance-growth",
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

تضاف في `Shared.Contracts.Invoicing`، وتنفذ داخل Invoicing، ولا تفتح DbContext أو repository لـAnalysis:

```csharp
public interface IInvoicingSalesAnalysisReadCapability
{
    Task<IInvoicingSalesAnalysisReadSession> BeginSalesAnalysisReadSessionAsync(
        TenantId tenantId,
        SalesAnalysisInvoiceQuery query,
        CancellationToken cancellationToken = default);
}

public interface IInvoicingSalesAnalysisReadSession : IAsyncDisposable
{
    string SourceSnapshotId { get; }
    string SourceWatermark { get; }
    DateTimeOffset KnownAtUtc { get; }
    Task<SalesAnalysisInvoicePage> ReadPageAsync(string? cursor, CancellationToken cancellationToken = default);
}
```

### I.2 الحد الأدنى للـquery/page

يجب أن يشمل query typed: Tenant من السياق، LegalEntityId، authorized BranchIds، date basis، current/comparison boundaries، currency mode، page limit، cursor، وdefinition contract version. لا يقبل raw SQL أو sort/filter expressions.

كل `SalesAnalysisInvoiceFact` يعيد:

- `InvoiceId`, `InvoiceLineId`, `LegalEntityId`, `BranchId`.
- `DocumentType`, `Lifecycle`, `Direction`, `DocumentDate`, `PostingDate`, `TaxDate`, `FinalizedAt`.
- `PartyId` وparty display snapshot المسموح، لا كامل Directory object.
- `ProductVariantId?`, SKU/name/UOM snapshot، وصف free-text عند غياب المنتج.
- `CurrencyCode`, `BaseCurrencyCode`, `NetAmount`, `TaxAmount`, `GrossAmount`, `DiscountAmount`, `ChargeAmount`, `RoundingAdjustment`.
- `SourceModule?`, `SourceDocumentId?`, `SourcePurpose?`, `SourceVersion`, `SnapshotId`, `SnapshotSchemaVersion`.
- `CorrectionOriginalInvoiceId?`, `CorrectionRelationshipType?`, `Reason?`, و`SignedNetAmount` بعد تطبيق نوع المستند.
- `Completeness`, `Warnings`, وsource coverage summary.

ينفذ Invoicing القراءة set-based وبصفحات ثابتة الترتيب، ويضمن أن current/comparison يقرآن من snapshot/watermark معروف أو يصرحان صراحة بأن الاتساق عبر النطاقين غير ذري. لا يعلن Analysis `Complete` عند عدم إثبات اكتمال الحقول المطلوبة.

### I.3 الفهارس وخطة المصدر

الفهارس الحالية تدعم `tenant/entity/document_date`, party/date وlifecycle/date، لكنها لا تثبت قراءة bulk على `posting_date` ولا group-by product/correction. قبل التنفيذ يجب:

- إضافة/إثبات index مناسب لأساس التاريخ المعتمد مع `tenant_id, legal_entity_id, lifecycle_state, document_type, id`.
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

كل run يحفظ code/version/filter hash/scope hash/source contract versions. discovery يعرض definitions المصرح بها فقط. run/read/result/evidence/recommendation/review/cancel صلاحيات مستقلة. لا تمنح `analysis.sales-performance-growth.run` صلاحية `sales.quotation.convert_invoice` أو `invoicing.customer_invoice.finalize`.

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
  "definitionCode": "sales-performance-growth",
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
| إنشاء run | `analysis.sales-performance-growth.run` | source-read capability وscope وpolicy |
| قراءة own run | `analysis.sales-performance-growth.run.read_own` | actor/membership الحاليان |
| قراءة history | `analysis.sales-performance-growth.history.read` | entity/branch scope |
| قراءة result | `analysis.sales-performance-growth.result.read` | لا يكفي run permission |
| قراءة evidence | `analysis.sales-performance-growth.evidence.read` | Invoicing source visibility أيضًا |
| قراءة recommendation | `analysis.sales-performance-growth.recommendation.read` | نفس scope والـsensitivity |
| review | `analysis.sales-performance-growth.recommendation.review` | optimistic version، لا تنفيذ |
| cancel | `analysis.sales-performance-growth.run.cancel` | owner أو manager policy |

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

لا يرث Sales حد Collections المحلي `100,000` fact ولا يقدمه كحد مشترك للمنصة. يحدد عقد المصدر حدود `MaxDocuments` و`MaxLines` صراحة، وتبقى الصفحة بحد أقصى 500، مع cancellation بين الصفحات، ذاكرة لا تحمل dataset غير محدودة، وworker concurrency مشتركة مع Collections. لا claim production capacity.

### M.2 ميزانيات القياس

تُستخدم ميزانيات P4 المحلية كـregression budget لا كـSLA: p95 ≤500ms للقراءات التشغيلية المقاسة، p99 ≤1000ms، صفر أخطاء HTTP، وصفر lock waits في العينة. يضاف قياس extraction/calculation/publication/queue age/source completeness ومعدل إلغاء. لا تُقبل نتيجة أداء بلا query plan، row counts، currencies، errors وresource context.

## N. مواصفة fixtures والقبول التنفيذي

كل fixture مستقل عن implementation ويحسب expected result من مدخلات decimal الخام. السياسة الاختبارية: `floor=100`, `relative=20%`, `contributionShare=5%`, `concentration=60%`, `correctionFloor=50`.

| fixture | المدخل | النتيجة المتوقعة |
|---|---|---|
| F01 normal | Invoice نهائية EGP، customer وproduct معروفان، current 1,000 | تدخل net sales وcustomer/product contribution |
| F02 direct | Invoice نهائية بدون Sales Order/Quotation، source null | تدخل population؛ لا فشل بسبب غياب Sales source |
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
| F20 concentration | top 5 = 7,000 من positive 10,000 | concentration 70%، recommendation عند threshold 60% |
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
| direct invoice support | Invoicing source null | F02 runtime fixture | CONTRACT REQUIRED |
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

```csharp
public enum SalesAnalysisBranchScopeKind { EntityWide, SelectedBranches, UnassignedBranchDocuments }
public enum SalesAnalysisDateBasis { DocumentDate, PostingDate }
public enum SalesAnalysisCompleteness { Complete, PartialWithWarnings, NotReady }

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
    string CurrencyMode,
    int PageSize,
    int MaxDocuments,
    int MaxLines,
    int ContractVersion);

public interface IInvoicingSalesAnalysisReadCapability
{
    Task<IInvoicingSalesAnalysisReadSession> BeginSalesAnalysisReadSessionAsync(
        TenantId tenantId,
        SalesAnalysisInvoiceQuery query,
        CancellationToken cancellationToken = default);
}

public interface IInvoicingSalesAnalysisReadSession : IAsyncDisposable
{
    string SourceSnapshotId { get; }
    string SourceWatermark { get; }
    DateTimeOffset KnownAtUtc { get; }
    DateTimeOffset ExpiresAtUtc { get; }
    Task<SalesAnalysisInvoicePage> ReadPageAsync(
        SalesAnalysisCursor? cursor,
        CancellationToken cancellationToken = default);
}
```

This is an internal Invoicing-owned application capability, not a public HTTP export. The implementation must apply trusted tenant/entity/branch RLS, open one read-only PostgreSQL `RepeatableRead` session, use stable `(date,id)` keyset pagination, validate cursor scope/hash/version/expiry, honor cancellation, and reject page sizes over 500. `MaxDocuments` and `MaxLines` are explicit bounds; the Collections analyzer's local 100,000 fact limit is not a shared Sales limit. The page is set-based across documents, lines, snapshots, and correction edges; N+1 is prohibited.

### S.2 Source truth and completeness

The population is the finalized receivable invoice population, not all company sales. Direct invoices with a null source are valid and are classified `Direct/UnknownOrigin`. Named-customer POS, Sales conversion, Projects, and Service documents are included only when their finalized Invoicing document and source coverage are proven. Anonymous POS cash sales are explicitly excluded because they have no finalized receivable invoice. Project and Service noncatalog lines remain in total and customer metrics.

Correction lineage is a typed graph, not a single nullable parent: it must support multi-level chains, reject missing/ambiguous/cyclic links, and keep document snapshot net separate from the persisted relationship gross amount. Header totals are used for total sales; line net is used for product attribution and line evidence, with an explicit reconciliation check. `Complete`, `PartialWithWarnings`, and `NotReady` are distinct persisted completeness states; missing mandatory snapshots, unsupported schema versions, invalid lineage, or unknown source population fail closed.

### S.3 Policy and evidence

`SalesMaterialityPolicyV1` is currency-aware and has no universal `100 EGP` floor. Missing currency policy suppresses affected recommendations. Top-five concentration uses `min(5, positiveCustomerCount)` and records the denominator/count, so a one-to-four-customer population cannot false-trigger. Recommendation identities are stable and deterministic. The engine selects approved rule outputs, reserves mandatory canonical evidence for every selected recommendation, deduplicates it, fills the remaining budget with the existing sampler, and enforces the hard persisted evidence limit of 500. Publication rejects any recommendation without persisted evidence.

### S.4 Required owner decisions and fixtures

Invoicing must approve the capability and lineage/completeness contract; Finance must approve date basis and net correction semantics; Product must approve currency-aware materiality and concentration; Security must approve definition-scoped permission and branchless behavior; Service must resolve one-invoice-per-charge versus one-aggregate-work-order identity. The implementation mission retains F01–F25 and adds multi-level/missing/ambiguous correction chains, gross-vs-net, direct/unknown origin, multi-charge Service, anonymous POS exclusion, POS and Sales returns, project/service noncatalog lines, polymorphic line identities, branch scopes, header/line reconciliation, charge no-double-count, snapshot/version failure, RepeatableRead concurrency, page completeness, isolation, PII, FX/policy gaps, and deterministic evidence reservation fixtures.

This hardening is a design deliverable only. It does not implement the capability, change financial formulas, modify invoice snapshot v2, add migrations, or claim runtime/build/performance verification.
