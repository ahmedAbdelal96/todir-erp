export const ar = {
  title: "المقاولات والتشييد",
  description: "إدارة المواقع والعقود وتنفيذ الأعمال والمستخلصات",
  tasks: {
    portfolio: "محفظة المقاولات", sites: "المشروعات والمواقع", estimates: "المقايسات", contracts: "العقود والتغييرات",
    "work-packages": "حزم العمل", activities: "تنفيذ الأعمال", certificates: "المطالبات والمستخلصات",
    funding: "تمويل المواقع والعهد", "opening-batches": "الأرصدة الافتتاحية", statements: "كشوف الحساب والمتابعة"
  },
  singular: {
    sites: "موقع", estimates: "مقايسة", contracts: "عقد", "work-packages": "حزمة عمل",
    activities: "نشاط موقع", certificates: "مستخلص", funding: "سجل تمويل", "opening-batches": "دفعة أرصدة افتتاحية"
  },
  fields: {
    name: "الاسم", number: "الرقم", state: "الحالة", project: "المشروع", site: "الموقع", contract: "العقد",
    siteCode: "كود الموقع", currency: "العملة", direction: "طرف العقد", party: "الطرف المتعاقد",
    contractValue: "قيمة العقد", certifiedGross: "إجمالي المستخلصات المعتمدة", certifiedNet: "صافي المستخلصات المعتمدة",
    financialSummary: "قيمة العقود والأعمال المعتمدة", financialNoRecords: "لا توجد عقود أو مستخلصات مسجلة للعرض",
    reference: "المرجع", signedOn: "تاريخ التوقيع", effectiveOn: "تاريخ السريان", sourceEstimate: "المقايسة المرتبطة",
    section: "القسم", description: "البيان", basis: "أساس التسعير", unit: "الوحدة", quantity: "الكمية",
    materialRate: "تكلفة الخامات", laborRate: "تكلفة العمالة", equipmentRate: "تكلفة المعدات", subcontractRate: "تكلفة المقاول",
    overheadRate: "المصاريف غير المباشرة", sellingRate: "سعر البيع", fixedAmount: "القيمة المقطوعة", marginPercent: "هامش الربح ٪", markupPercent: "نسبة الإضافة ٪",
    rate: "السعر", feePercent: "نسبة الأتعاب ٪", responsibility: "مسؤولية الخامات", contractLine: "بند العقد",
    assignment: "جهة التنفيذ", subcontract: "عقد المقاول من الباطن", subcontractLine: "بند عقد المقاول من الباطن", workPackage: "حزمة العمل", kind: "النوع",
    occurredOn: "التاريخ", sourceReference: "مرجع المصدر", notes: "ملاحظات", evidence: "مرجع المستند",
    periodStart: "بداية الفترة", periodEnd: "نهاية الفترة", externalReference: "رقم المستخلص الخارجي",
    mode: "طريقة الإدخال", requestedQuantity: "الكمية المطالب بها", acceptedQuantity: "الكمية المقبولة",
    requestedAmount: "القيمة المطالب بها", acceptedAmount: "القيمة المقبولة", previousQuantity: "السابق اعتماده",
    currentQuantity: "كمية الفترة", grossAmount: "إجمالي الأعمال", adjustmentTotal: "التسويات التجارية", netAmount: "صافي المستخلص",
    amount: "المبلغ", payment: "الدفعة", reason: "السبب", sourceName: "اسم الملف أو دفتر العمل",
    rowKey: "مرجع الصف الأصلي", lines: "البنود", adjustments: "التسويات التجارية", rows: "بنود الأرصدة الافتتاحية",
    estimatedCost: "التكلفة المقدرة", sellingAmount: "قيمة البيع", ownerInvoice: "الفاتورة المرتبطة", coverage: "مدى اكتمال المصادر",
    readAt: "آخر تحديث", category: "التصنيف", sourceCount: "عدد السجلات المصدرية", sourceUpdatedAt: "تحديث المصدر",
    supplierInvoiceNumber: "رقم فاتورة المورد الفعلي", supplierInvoiceDate: "تاريخ فاتورة المورد",
    paymentId: "الدفعة المنفذة", purchaseOrderId: "أمر الشراء", purchaseOrderLineId: "بند أمر الشراء",
    currencyCode: "العملة", evidenceReference: "مرجع المستند", sourceEstimateId: "المقايسة المرتبطة",
    allocations: "توزيع المشروعات", handoffAmount: "القيمة المراد فوترتها", importFile: "ملف CSV أو نص مفصول بعلامات الجدولة", unitCode: "كود الوحدة",
    handoverDate: "تاريخ التسليم الفعلي", handedOverScope: "نطاق الأعمال المسلّمة", recipient: "المستلم", unresolvedItems: "الملاحظات غير المعالجة",
    outstandingObligations: "الالتزامات التعاقدية المتبقية", handoverDocuments: "مستندات التسليم", handoverDocument: "مستند التسليم", correctionReason: "سبب التصحيح",
    sites: "المواقع", activePackages: "حزم العمل النشطة", recordedActivities: "الأنشطة المسجلة", certifiedDocuments: "المستخلصات المعتمدة", projectName: "اسم المشروع الجديد", awardedOn: "تاريخ الإسناد", quoteDate: "تاريخ عرض الأسعار", validUntil: "صالح حتى", ownerBatch: "دفعة دفتر الأستاذ المساعد المعتمدة", siteExpenses: "المصروفات المسجلة لهذا الموقع", merchant: "التاجر أو مقدم الخدمة"
  },
  choices: {
    Customer: "عميل", Subcontract: "مقاول من الباطن", UnitRate: "سعر الوحدة", Fixed: "قيمة مقطوعة",
    Milestone: "مرحلة", TimeRate: "سعر الوقت", EligibleCostPlus: "التكلفة المؤهلة مع الأتعاب", FeeOnly: "أتعاب فقط",
    Company: "الشركة", Counterparty: "الطرف الآخر", Shared: "مشتركة", NotApplicable: "لا ينطبق",
    Self: "تنفيذ ذاتي", Measurement: "حصر أعمال", Labor: "عمالة", Equipment: "تشغيل معدات",
    Material: "رصد خامات", Note: "ملاحظة موقع", Current: "الفترة الحالية", Cumulative: "تراكمي",
    Retention: "احتجاز", RetentionRelease: "رد المحتجزات", AdvanceRecovery: "استرداد دفعة مقدمة", Deduction: "خصم", Addition: "إضافة",
    Receipt: "تخصيص مقبوضات", Advance: "مرجع عهدة موظف", ManagedSpend: "مصروفات لحساب المالك", Observation: "رصد سداد خارجي",
    ContractLine: "بند عقد", CertifiedQuantity: "كمية سبق اعتمادها", CertifiedValue: "قيمة سبق اعتمادها",
    Receivable: "مستحق لدى العميل", Payable: "مستحق للمورد"
  },
  states: {
    Draft: "مسودة", Issued: "صادرة", Awarded: "تم الإسناد", Active: "نشط", Recorded: "مسجل",
    Certified: "معتمد", Disputed: "محل نزاع", Corrected: "تم تصحيحه", Completed: "مكتمل", Closed: "مغلق",
    Cancelled: "ملغى", Terminated: "منتهٍ بالفسخ", Validated: "تم التحقق", Applied: "تم التطبيق", Pending: "قيد الانتظار", Linked: "مرتبط", NeedsResolution: "يحتاج إلى معالجة"
  },
  coverage: { Complete: "مكتملة", Partial: "جزئية", Unavailable: "غير متاحة" },
  statementKinds: {
    ActivityCount: "عدد أنشطة الموقع", ContractValue: "قيمة العقد", ClaimedGross: "إجمالي الأعمال المطالب بها", RemainingQuantity: "الكمية المتبقية", CertifiedGross: "إجمالي الأعمال المعتمدة",
    CertifiedNet: "صافي المستخلصات", Retention: "الاحتجاز", RetentionRelease: "رد المحتجزات", AdvanceRecovery: "استرداد الدفعات المقدمة",
    Deduction: "الخصومات", Addition: "الإضافات", ManagedSpend: "مصروفات لحساب المالك", AllocatedFunding: "التمويل الموزع",
    ActualCost: "التكلفة الفعلية", OpenCommitment: "الالتزامات المتبقية", Forecast: "التوقعات", OpenReceivable: "المستحقات لدى العملاء",
    OpenPayable: "المستحقات للموردين", Invoice: "الفواتير", Settlement: "التسويات", Other: "مصدر آخر"
  },
  statementCategories: {
    Measurement: "حصر أعمال", Labor: "عمالة", Equipment: "تشغيل معدات", Material: "رصد خامات",
    Note: "ملاحظة موقع", Customer: "عميل", Subcontract: "مقاول من الباطن", Receipt: "مقبوضات",
    Advance: "عهدة موظف", ManagedSpend: "مصروفات لحساب المالك", Observation: "رصد سداد خارجي", Other: "أخرى"
  },
  issues: {
    FinancialFiguresRestricted: "صلاحياتك لا تسمح بعرض القيم المالية.",
    ProjectCostsRestricted: "صلاحياتك لا تسمح بعرض تكاليف المشروع.",
    ForecastUnavailable: "توقعات المشروع غير متاحة.",
    BillingRestricted: "صلاحياتك لا تسمح بعرض بيانات الفوترة.",
    SettlementRestricted: "صلاحياتك لا تسمح بعرض بيانات التسويات.",
    InvoiceLinkLimit: "تعذر تضمين بعض روابط الفواتير. راجع السجلات المصدرية.",
    ReceivableSourceIncomplete: "بعض بيانات المستحقات لدى العملاء غير مكتملة.",
    PolicyEffectsNotIncluded: "لا يتضمن الكشف الآثار المالية التي لم تُعتمد سياستها.",
    InvoiceCorrectionsNotIncluded: "لا يتضمن الكشف تصحيحات الفواتير. راجع الفواتير المصدرية.",
    ExpenseSourceIncomplete: "تعذر مطابقة بعض مصروفات المواقع المرتبطة مع سجلاتها الحالية لدى المالك.",
    Other: "تعذر تضمين بعض بيانات المصادر."
  },
  sources: { construction: "المقاولات", projects: "المشاريع", subledger: "دفتر الأستاذ المساعد", Other: "مصدر آخر" },
  actions: {
    create: "إضافة", save: "حفظ", cancel: "إلغاء", back: "العودة للقائمة", refresh: "تحديث", retry: "إعادة المحاولة",
    details: "عرض التفاصيل", edit: "تعديل المسودة", revise: "إصدار تعديل", correct: "تسجيل تصحيح", issue: "إصدار",
    award: "تسجيل الإسناد", agree: "تسجيل الاتفاق", record: "تسجيل", certify: "اعتماد المستخلص", dispute: "تسجيل نزاع",
    complete: "تسجيل التسليم", correctHandover: "تصحيح بيانات التسليم", terminate: "فسخ العقد", close: "إغلاق", cancelRecord: "إلغاء السجل", validate: "التحقق", apply: "تطبيق",
    handoff: "إرسال إلى الفواتير", addLine: "إضافة بند", remove: "حذف", paste: "لصق المقايسة", import: "استيراد الصفوف",
    addAdjustment: "إضافة تسوية", addRow: "إضافة صف", search: "بحث", clear: "مسح التصفية", select: "اختيار",
    print: "طباعة المستخلص", load: "عرض الكشف", allocate: "توزيع على المشروعات", pasteOpening: "لصق الأرصدة الافتتاحية",
    selectProject: "اختيار مشروع قائم", createProject: "إنشاء مشروع", linkProject: "ربط المشروع",
    openPayments: "فتح المدفوعات", openExpenses: "فتح المصروفات", recordSiteExpense: "تسجيل مصروف للموقع", reconcileOwner: "مطابقة دفتر الأستاذ المساعد", quote: "إنشاء عرض أسعار",
    releaseOnly: "رد المحتجزات فقط", includeWorkLines: "إضافة بنود أعمال"
  },
  messages: {
    empty: "لا توجد سجلات بعد.", emptyHint: "أضف أول سجل للبدء.", noResults: "لا توجد نتائج مطابقة لبحثك.",
    loadError: "تعذر تحميل البيانات. يرجى إعادة المحاولة.", saveError: "تعذر تأكيد العملية. أعد المحاولة للتحقق من النتيجة.",
    conflict: "تم تحديث هذا السجل بواسطة مستخدم آخر. يرجى تحديث البيانات قبل المتابعة.",
    forbidden: "لا تملك صلاحية تنفيذ هذا الإجراء.", required: "أكمل الحقول المطلوبة.",
    invalidDecimal: "أدخل قيمة عشرية صحيحة غير سالبة.", invalidPaste: "راجع الصفوف. يلزم بيان وكمية صحيحة لكل صف.",
    noSelection: "اختر مشروعًا لعرض كشف الحساب.", unavailable: "بيانات المصدر غير متاحة أو غير مكتملة.",
    oneItemPerLine: "أدخل كل بند في سطر مستقل.", handoverEvidenceOptional: "أرفق المستندات الداعمة عند توفرها. لا يُسجل الملف إلا بعد اجتياز فحوصات الأمان.",
    noneRecorded: "لا توجد بنود مسجلة", noHandoverDocuments: "لا توجد مستندات مرفقة", handoverEvidenceUnverified: "أحد المستندات المختارة لم يتم التحقق منه أو لم يصبح جاهزًا.", handoverUploadFailed: "تعذر رفع المستند.", handoverUploadUnavailable: "خدمة تخزين المستندات غير متاحة. حاول مرة أخرى لاحقًا.",
    commercialOnly: "هذه حسابات تجارية. يتطلب الترحيل المالي السياسة المعتمدة ذات الصلة.",
    correction: "يبقى السجل الأصلي محفوظًا. أدخل سبب التصحيح.",
    pasteHint: "الصق الصفوف المفصولة بعلامة الجدولة بالترتيب التالي. القسم، البيان، الكمية، تكلفة الخامات، العمالة، المعدات، المقاول، المصاريف غير المباشرة، سعر البيع.",
    handoff: "ينشئ هذا الإجراء مسودة فاتورة مرتبطة بالمصدر أو يستعيدها. لا يرحّل قيدًا ماليًا.",
    external: "أدخل المرجع الخارجي الفعلي دون اختلاق رقم.", noSiteExpenses: "لا توجد مصروفات مرتبطة بهذا الموقع حتى الآن.",
    openingPasteHint: "الصق الصفوف المفصولة بعلامة الجدولة بالترتيب التالي. مرجع الصف، النوع، الكمية، المبلغ، العملة، المرجع. الأنواع هي بند عقد أو كمية سبق اعتمادها أو قيمة سبق اعتمادها أو مصروفات لحساب المالك. اربط بنود العقد بعد الاستيراد.",
    loading: "جارٍ التحميل", noValue: "غير متاح", source: "المصدر", updated: "آخر تحديث",
    statementEmpty: "لا تتوفر قيم مصدرية لهذا المشروع.", confirm: "أكد تنفيذ هذا الإجراء.",
    importFileError: "اختر ملف CSV أو TSV أو نصًا بحجم أقل من ١ ميجابايت.",
    importHint: "الصق الصفوف مع عناوين الأعمدة أو اختر ملف CSV أو ملفًا مفصولًا بعلامات الجدولة. اربط كل حقل بعموده قبل التحقق.",
    importRowError: "راجع هذا الصف والقيم المرتبطة به.", importRowValid: "صالح", noColumn: "دون عمود",
    stale: "قد تكون بيانات الكشف قديمة. حدّث الكشف للتحقق من أحدث بيانات المصادر.",
    reconcileOwner: "طابق كل مستحق لدى العميل أو للمورد مع صفه في دفتر الأستاذ المساعد. يجب أن يتطابق المرجع والعملة والمبلغ والطرف. الربط دائم."
  }
} as const;
