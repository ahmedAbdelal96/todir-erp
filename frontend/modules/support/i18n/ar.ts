export const ar = {
  moduleName: "خدمة العملاء والدعم الفني",
  notifications: { caseAssigned: "تحديث حول إسناد قضية دعم", caseAssignedSummary: "افتح القضية للتحقق من حالتها وإسنادها الحاليين." },
  tabs: {
    overview: "مركز الدعم الفني",
    inbox: "صندوق الحالات والعمل اليومي",
    queues: "صفوف الانتظار والتوجيه",
    sla: "اتفاقيات مستوى الخدمة والتصعيد",
    knowledge: "قاعدة المعرفة والمشكلات المعروفة",
    reports: "التقارير وتحليل الأداء",
    admin: "إدارة الدعم والخصوصية والاستيراد"
  },
  statuses: {
    New: "جديدة",
    Open: "مفتوحة",
    Resolved: "تم الحل",
    Closed: "مغلقة",
    Cancelled: "ملغاة",
    Merged: "مدمجة"
  },
  locales: { ar: "العربية", en: "الإنجليزية" },
  queues: { default: "جديدة / غير معينة" },
  waitingOn: {
    None: "بدون انتظار",
    Customer: "بانتظار العميل",
    InternalTeam: "بانتظار الفريق الداخلي",
    ThirdParty: "بانتظار طرف خارجي"
  },
  priorities: {
    Low: "منخفضة",
    Normal: "عادية",
    High: "عالية",
    Urgent: "عاجلة"
  },
  severities: {
    Minor: "طفيفة",
    Normal: "متوسطة",
    Major: "مؤثرة",
    Critical: "حرجة"
  },
  channels: {
    Manual: "تسجيل يدوي",
    Email: "البريد الإلكتروني",
    WhatsApp: "واتساب",
    Phone: "هاتف",
    Portal: "بوابة العملاء",
    Chat: "محادثة فورية"
  },
  presence: {
    Available: "متاح",
    Busy: "مشغول",
    Away: "بعيد",
    Offline: "غير متصل"
  },
  handoffStates: {
    Requested: "تم طلب الإحالة",
    Accepted: "مقبولة لدى الجهة",
    InProgress: "قيد التنفيذ لدى المالك",
    Completed: "تم إنشاء السجل المالك",
    Rejected: "مرفوضة",
    Cancelled: "ملغاة"
  },
  handoffCapabilities: {
    service: "الخدمة والصيانة الميدانية",
    quality: "إدارة الجودة والشكاوى",
    returns: "مرتجعات المبيعات",
    refunds: "مراجعة استرداد المدفوعات",
    crm: "إحالة تجارية (CRM)"
  },
  fulfillmentStates: {
    NotRequired: "غير مطلوب",
    Pending: "قيد التجهيز",
    PartiallyFulfilled: "منفذ جزئياً",
    Fulfilled: "منفذ بالكامل",
    Backordered: "مؤجل للتوريد",
    unknown: "غير محدد"
  },
  knowledgeStatuses: {
    Draft: "مسودة",
    InReview: "قيد المراجعة",
    Published: "منشورة",
    Retired: "متوقفة"
  },
  knownIssueStatuses: {
    Open: "مفتوحة",
    Mitigated: "مخففة الأثر (يوجد حل مؤقت)",
    Resolved: "تم حلها",
    Retired: "مؤرشفة"
  },
  actions: {
    newCase: "إنشاء حالة جديدة",
    claim: "استلام الحالة",
    assign: "تعيين لمسؤول",
    assignNext: "استلام الحالة التالية من الصف",
    replyCustomer: "إرسال رد للعميل",
    addInternalNote: "إضافة ملاحظة داخلية",
    saveTriage: "حفظ التصنيف والأولوية",
    resolveCase: "تحديد كمحلولة",
    closeCase: "إغلاق الحالة",
    reopenCase: "إعادة فتح الحالة",
    cancelCase: "إلغاء الحالة",
    setWaiting: "تحديث سبب الانتظار",
    mergeCase: "دمج في حالة أخرى",
    splitCase: "فصل إلى حالة مستقلة",
    logPhone: "تسجيل مكالمة هاتفية",
    addReference: "ربط مستند تجاري",
    createHandoff: "إنشاء إحالة تشغيلية",
    executeHandoff: "تنفيذ الإحالة لدى المالك",
    escalate: "تصعيد الحالة",
    ensureSla: "تطبيق سياسة SLA",
    overrideSla: "تعديل استثنائي لـ SLA",
    monitorSla: "تشغيل فحص تجاوزات SLA",
    previewRouting: "معاينة التوجيه",
    commitRouting: "اعتماد التوجيه",
    useTemplate: "استخدام قالب رد",
    insertKnowledge: "إدراج من قاعدة المعرفة",
    aiSummarize: "تلخيص الحالة",
    aiClassify: "اقتراح التصنيف",
    aiDraftReply: "صياغة مسودة رد",
    aiTranslate: "ترجمة مقترحة",
    aiDuplicates: "فحص التكرار",
    aiKnownIssues: "مطابقة المشكلات المعروفة",
    aiHandoffSummary: "ملخص الإحالة",
    backToInbox: "العودة لصندوق الحالات",
    retry: "إعادة المحاولة",
    cancel: "إلغاء",
    save: "حفظ",
    createArticle: "إنشاء مقال معرفة",
    openArticle: "فتح المقال",
    portalReply: "إرسال رد إلى فريق الدعم",
    submit: "تنفيذ الإجراء",
    refresh: "تحديث البيانات",
    openCase: "فتح الحالة",
    exportPrivacy: "تصدير ملف الخصوصية",
    toggleLegalHold: "إدارة الحجز القانوني",
    redactCase: "تنقيح البيانات الحساسة",
    redactConfirmTitle: "تأكيد تنقيح البيانات الحساسة",
    redactConfirmDescription: "سيؤدي هذا الإجراء إلى تنقيح البيانات الحساسة في الحالة المحددة وتسجيل العملية في سجل التدقيق. لا يمكن التراجع عن التنقيح.",
    grantPortalScope: "منح صلاحية بوابة العميل",
    resolveIdentity: "تسجيل أو مطابقة هوية خارجية",
    linkIdentity: "ربط الهوية بسجل العميل"
  },
  perspectives: {
    all: "جميع الحالات",
    mine: "حالاتي",
    unassigned: "غير معينة",
    open: "المفتوحة",
    resolved: "المحلولة",
    closed: "المغلقة",
    critical: "حرجة وعاجلة",
    waitingCustomer: "بانتظار العميل",
    waitingInternal: "بانتظار الفريق"
  },
  labels: {
    ready: "تم التحميل",
    caseNumber: "رقم الحالة",
    subject: "موضوع المشكلة",
    description: "تفاصيل المشكلة",
    customer: "حساب العميل",
    requesterContact: "مقدم الطلب / جهة الاتصال",
    channel: "قناة التواصل",
    status: "الحالة",
    priority: "الأولوية (ترتيب العمل)",
    severity: "الخطورة (أثر المشكلة)",
    waitingOn: "سبب الانتظار",
    assignedAgent: "المسؤول المعين",
    queue: "صف الانتظار",
    category: "التصنيف",
    createdAt: "تاريخ الإنشاء",
    updatedAt: "آخر تحديث",
    timeline: "سجل المحادثة والتاريخ",
    caseContext: "سياق الحالة والإجراء التالي",
    customerVisibleBadge: "مرئي للعميل",
    internalOnlyBadge: "ملاحظة داخلية للفريق فقط",
    replyPlaceholder: "اكتب ردك الواضح للعميل هنا...",
    internalNotePlaceholder: "سجّل ملاحظة داخلية للفريق (لن تظهر للعميل أبداً)...",
    resolutionCode: "رمز الحل",
    resolutionNotes: "ملاحظات الحل الداخلية",
    publicResolution: "ملخص الحل للعميل",
    reason: "السبب",
    slaFirstResponse: "موعد الاستجابة الأولى",
    slaResolution: "موعد الحل النهائي",
    slaBreached: "متجاوز",
    slaOnTrack: "ضمن الوقت",
    slaPausedSeconds: "ثواني التوقف المسموح",
    noData: "لا توجد بيانات مطابقة حالياً",
    noPermission: "لا تملك الصلاحية اللازمة لعرض هذا القسم.",
    loading: "جارٍ تحميل البيانات...",
    errorGeneric: "تعذر تحميل البيانات. يرجى المحاولة مرة أخرى.",
    unknownCustomer: "مقدم طلب غير مربوط بحساب عميل",
    aiDisclaimer: "مقترح مساعد ذكي — يتطلب مراجعة الموظف واعتماده قبل الإرسال أو التنفيذ.",
    handoffDisclaimer: "اكتمال الإحالة يعني إنشاء الطلب المالك فقط، ولا يعني إتمام الاسترداد المالي أو استلام المرتجع أو إنهاء الزيارة الميدانية.",
    legalHoldActive: "الحجز القانوني مفعل — يمنع التنقيح والحذف",
    phoneDirection: "اتجاه المكالمة",
    phoneNumber: "رقم الهاتف",
    phoneDuration: "المدة (ثانية)",
    phoneOutcome: "نتيجة المكالمة",
    sourceModule: "النظام المصدر",
    sourceType: "نوع المستند",
    sourceId: "معرف المستند",
    referenceLabel: "وصف المرجع",
    targetCapability: "الجهة المستهدفة",
    requestType: "نوع الطلب",
    salesOrderId: "معرف أمر البيع",
    salesLineId: "معرف بند أمر البيع",
    returnQuantity: "الكمية المطلوب إرجاعها",
    refundAmount: "مبلغ الاسترداد المقترح",
    currencyCode: "العملة",
    paymentId: "معرف الدفعة الأصلية",
    portalTitle: "بوابة دعم العملاء",
    portalSubtitle: "أرسل استفسارك وتابع حالة طلباتك وابحث في قاعدة المعرفة",
    csatScore: "تقييم الخدمة (من 1 إلى 5)",
    csatComment: "ملاحظاتك حول الحل",
    csatSubmit: "إرسال التقييم",
    knowledgeSearchPlaceholder: "ابحث في مقالات الدعم والإرشادات...",
    slug: "المعرف المختصر (Slug)",
    title: "العنوان",
    locale: "اللغة",
    body: "المحتوى",
    code: "الرمز",
    workaround: "الحل المؤقت المعتمد",
    targetCaseId: "الحالة الهدف للدمج",
    escalationType: "نوع التصعيد",
    trigger: "محفز التصعيد",
    dateFrom: "من تاريخ",
    dateTo: "إلى تاريخ",
    batchReference: "مرجع الدفعة",
    sourceSystem: "النظام السابق",
    legacyPayload: "ملف الحالات السابق",
    uploadImportFile: "رفع ملف الاستيراد",
    advancedImport: "خيارات استيراد متقدمة",
    validateImport: "مراجعة الأخطاء والتكرار",
    commitImport: "تأكيد الاستيراد",
    reconcileImport: "عرض المطابقة النهائية",
    legalHoldRelease: "رفع الحجز القانوني",
    legalHoldActiveOption: "الحجز القانوني مفعل",
    importStepSource: "1. مصدر البيانات",
    importStepReview: "2. مراجعة التحقق",
    importStepConfirm: "3. تأكيد الاستيراد",
    rowReference: "مرجع الصف",
    externalCaseId: "معرف الحالة السابق",
    validationIssues: "ملاحظات التحقق",
    noValidationIssues: "جاهز للاستيراد",
    importValidationIssue: "تحتاج هذه البيانات إلى تصحيح",
    importIssues: {
      unknownRequester: "مقدم الطلب غير معروف؛ سيُستورد السجل دون ربطه بعميل",
      historicalSlaUnknown: "بيانات SLA التاريخية غير متاحة في المصدر السابق",
      agentUnmapped: "الموظف السابق غير مربوط بموظف في النظام",
      rowReferenceInvalid: "مرجع الصف مكرر أو غير صالح",
      externalCaseIdInvalid: "معرف الحالة السابق مكرر أو غير صالح",
      subjectInvalid: "موضوع الحالة غير صالح",
      stateInvalid: "حالة الحالة غير مدعومة",
      priorityInvalid: "الأولوية غير مدعومة",
      severityInvalid: "درجة الأثر غير مدعومة",
      channelInvalid: "قناة التواصل غير مدعومة",
      createdAtInvalid: "تاريخ الإنشاء غير صالح",
      waitingOnRequiresOpen: "سبب الانتظار يتطلب حالة مفتوحة",
      messageCountInvalid: "عدد الرسائل غير صالح",
      messageReferenceInvalid: "مرجع الرسالة مكرر أو غير صالح",
      messageTextInvalid: "نص الرسالة غير صالح",
      messageVisibilityInvalid: "نوع ظهور الرسالة غير مدعوم",
      messageCreatedAtInvalid: "تاريخ إنشاء الرسالة غير صالح"
    },
    customerMessage: "رسالة منك",
    supportMessage: "رد من فريق الدعم",
    metricUnavailable: "لا توجد قياسات مؤهلة في الفترة المحددة"
  },
  overview: {
    kpiOpenBacklog: "الحالات المفتوحة حالياً",
    kpiAtRisk: "حالات قريبة من تجاوز SLA",
    kpiCsat: "متوسط رضا العملاء (CSAT)",
    quickActions: "إجراءات سريعة",
    overloadedQueues: "صفوف الانتظار النشطة",
    atRiskCases: "حالات تتطلب تدخل SLA",
    recurringIssues: "المشكلات المعروفة المتكررة",
    openCasesCount: "حالة مفتوحة"
  },
  reports: {
    scope: "الفترة ونطاق التقرير",
    freshness: "آخر تحديث من البيانات المعتمدة",
    metricDefinition: "طريقة القياس",
    units: { hours: "ساعة", minutes: "دقيقة", seconds: "ثانية" },
    metrics: {
      casesCreated: "الحالات المنشأة",
      casesResolved: "الحالات المحلولة",
      openBacklog: "الرصيد المفتوح من الحالات",
      firstResponseAverageSeconds: "متوسط زمن أول استجابة",
      resolutionAverageSeconds: "متوسط زمن الحل",
      firstResponseSlaMetPercent: "نسبة الالتزام بأول استجابة",
      resolutionSlaMetPercent: "نسبة الالتزام بزمن الحل",
      firstResponseBreaches: "تجاوزات أول استجابة",
      resolutionBreaches: "تجاوزات زمن الحل",
      reopenRatePercent: "نسبة إعادة الفتح",
      csatAverage: "متوسط رضا العملاء"
    },
    definitions: {
      casesCreated: "الحالات التي أُنشئت خلال الفترة المحددة بتوقيت UTC.", casesResolved: "الحالات التي حُلّت أو أُغلقت خلال الفترة المحددة.", openBacklog: "الحالات الجديدة والمفتوحة ضمن نطاق الإنشاء المحدد.", firstResponseAverageSeconds: "متوسط الزمن حتى أول رد ظاهر للعميل؛ لا تشمل الحالات التي بلا رد.", resolutionAverageSeconds: "متوسط الزمن حتى الحل أو الإغلاق؛ لا تشمل الحالات غير المحلولة.", firstResponseSlaMetPercent: "نسبة الحالات المؤهلة التي التزمت بالموعد المحفوظ لأول استجابة.", resolutionSlaMetPercent: "نسبة الحالات المؤهلة التي التزمت بالموعد المحفوظ للحل.", firstResponseBreaches: "الحالات التي تجاوزت SLA لأول استجابة.", resolutionBreaches: "الحالات التي تجاوزت SLA للحل.", historicalSlaUnknown: "حالات لا تملك دليلاً محفوظاً على SLA؛ لا يتم استنتاج النتيجة.", csatAverage: "متوسط تقييمات العملاء المسجلة.", reopenRatePercent: "الحالات المعاد فتحها مقسومة على الحالات المنشأة ضمن النطاق.", escalationRatePercent: "الحالات التي أُنشئت لها إحالة مقسومة على الحالات المنشأة ضمن النطاق.", firstContactResolutionPercent: "الحالات المحلولة دون إحالة أو إعادة فتح خلال سبعة أيام مقسومة على الحالات المحلولة."
    }
  },
  messages: {
    caseCreated: "تم إنشاء حالة الدعم بنجاح.",
    replySent: "تم إرسال الرد للعميل بنجاح.",
    noteAdded: "تم حفظ الملاحظة الداخلية للفريق.",
    statusUpdated: "تم تحديث حالة الدعم بنجاح.",
    triageSaved: "تم حفظ التصنيف والأولوية والخطورة.",
    claimed: "تم استلام الحالة وتعيينها لك.",
    assigned: "تم تعيين الحالة بنجاح.",
    handoffCreated: "تم تسجيل الإحالة التشغيلية بنجاح.",
    handoffExecuted: "تم تنفيذ الإحالة لدى النظام المالك بنجاح.",
    slaEnsured: "تم تطبيق سياسة مستوى الخدمة على الحالة.",
    slaOverridden: "تم تسجيل التعديل الاستثنائي لـ SLA وتوثيقه.",
    csatSubmitted: "شكراً لك! تم تسجيل تقييمك بنجاح.",
    identityLinked: "تم ربط الهوية الخارجية بسجل العميل بنجاح.",
    legalHoldUpdated: "تم تحديث حالة الحجز القانوني.",
    redacted: "تم تنقيح البيانات الحساسة للحالة."
  },
  errors: {
    "support.idempotency_required": "مفتاح منع التكرار مطلوب لهذه العملية.",
    "support.invalid_case_transition": "لا يمكن الانتقال إلى هذه الحالة من الوضع الحالي.",
    "support.waiting_on_required": "يرجى تحديد سبب الانتظار بوضوح.",
    "support.case_not_found": "تعذر العثور على حالة الدعم المطلوبة.",
    "support.case_claim_conflict": "تم استلام هذه الحالة بالفعل من قِبل موظف آخر.",
    "support.portal_scope_denied": "لا تملك صلاحية الوصول إلى هذه الحالة في البوابة.",
    "support.privacy_legal_hold_active": "الحالة خاضعة لحجز قانوني يمنع التنقيح حالياً.",
    "support.queue_empty": "لا توجد حالات غير معينة في هذا الصف حالياً.",
    "support.sla_policy_not_found": "لا توجد سياسة مستوى خدمة مطابقة لهذه الحالة.",
    "support.handoff_context_scope_invalid": "نطاق الشركة أو العميل في الإحالة لا يطابق بيانات الحالة.",
    "support.import_file_empty": "ملف الاستيراد فارغ.",
    "support.import_payload_invalid": "هيكل ملف الاستيراد غير صالح. راجع حقول JSON أو NDJSON أو CSV.",
    "support.import_created_at_invalid": "يجب أن يحتوي كل صف على تاريخ إنشاء صالح؛ وتُترك التواريخ الاختيارية فارغة أو تُكتب بصيغة صحيحة.",
    "support.import_message_count_invalid": "يجب أن يحتوي كل صف على مصفوفة رسائل.",
    "support.import_message_created_at_invalid": "يجب أن تحتوي كل رسالة على تاريخ إنشاء صالح."
  },
  customer360: {
    title: "سجل العميل المتكامل (Customer 360)",
    unknownCustomerHint: "هذه الحالة غير مرتبطة بملف عميل محدد بعد. يمكنك ربط الهوية أو مراجعة البيانات المتاحة.",
    permissionHidden: "لا تملك صلاحية عرض هذا القسم من بيانات العميل.",
    equipment: "المعدة / الأصل المسجل",
    tabs: {
      cases: "الحالات السابقة",
      orders: "طلبات المبيعات",
      invoices: "الفواتير",
      payments: "المدفوعات",
      service: "الصيانة والمعدات",
      quality: "الجودة"
    }
  },
  handoff: {
    titles: {
      service: "طلب خدمة وصيانة ميدانية",
      quality: "طلب مراجعة شكوى جودة",
      returns: "طلب مرتجع مبيعات",
      refunds: "طلب مراجعة استرداد مدفوعات",
      crm: "إحالة فرصة تجارية"
    },
    submitActions: {
      service: "إرسال طلب الخدمة",
      quality: "إرسال شكوى الجودة للمراجعة",
      returns: "إرسال طلب المرتجع للمبيعات",
      refunds: "إرسال طلب مراجعة الاسترداد",
      crm: "إرسال الإحالة التجارية"
    },
    selectOrder: "اختر طلب المبيعات المسلّم",
    deliveredQty: "المسلّم",
    requestedQty: "الكمية المطلوب إرجاعها",
    returnReason: "يرجى إدخال سبب الإرجاع.",
    lineRequired: "اختر بنداً واحداً على الأقل من طلب المبيعات.",
    invalidQty: "الكمية أو المبلغ المطلوب غير صالح أو يتجاوز الحد المتاح.",
    selectPayment: "اختر عملية الدفع الأصلية",
    refundReviewNotice: "هذا الإجراء يرسل طلب مراجعة استرداد مالي إلى قسم المدفوعات ولا يصرف المبلغ تلقائياً.",
    crmContactReuse: "يتم استخدام بيانات العميل المسجلة تلقائياً دون تكرار إنشاء سجل عميل جديد.",
    qualityNotNcrNotice: "شكوى العميل تفتح بلاغ جودة أولي للمراجعة ولا تُنشئ تلقائياً تقرير عدم مطابقة (NCR).",
    createAndExecute: "إرسال وتنفيذ الإحالة",
    alreadyReturnedQty: "مرتجع سابق",
    remainingReturnableQty: "المتاح للإرجاع",
    refundableAmount: "المتاح للاسترداد",
    alreadyRefundedQty: "مطلوب استرداده سابقاً",
    paymentNotEligible: "عملية الدفع غير مكتملة أو غير مؤهلة للاسترداد.",
    referralDelivery: "حالة تسليم الإحالة",
    ownerProgress: "تقدم الجهة المالكة",
    resumePending: "استئناف الإحالة المعلقة",
    pendingLockedNotice: "يوجد طلب إحالة غير مكتمل بنفس المعرف المنطقي. يمكنك استئناف التنفيذ الأصلي دون تعديل أو تجاهل المسودة لبدء طلب جديد.",
    discardAndNew: "تجاهل المسودة وبدء طلب جديد",
    ownerStatuses: {
      New: "جديد",
      Triaged: "تم الفرز",
      InProgress: "قيد التنفيذ",
      Open: "مفتوح",
      NcrOpened: "تم فتح تقرير عدم مطابقة",
      Requested: "مطلوب",
      UnderReview: "قيد المراجعة",
      Approved: "معتمد",
      Rejected: "مرفوض",
      Cancelled: "ملغي",
      Converted: "تم التحويل لصرف",
      Received: "مستلم",
      Resolved: "محلول",
      Closed: "مغلق",
      Working: "قيد المتابعة",
      Qualified: "مؤهل",
      Disqualified: "غير مؤهل"
    },
    ownerTypes: {
      SalesReturn: "طلب مرتجع مبيعات",
      RefundReview: "طلب مراجعة استرداد مالي",
      ServiceRequest: "طلب خدمة ميدانية",
      QualityIssue: "بلاغ جودة",
      Lead: "عميل محتمل (CRM)"
    }
  },
  phoneDirections: {
    Inbound: "مكالمة واردة",
    Outbound: "مكالمة صادرة"
  },
  portal: {
    unauthenticated: "يرجى تسجيل الدخول بحساب بوابة العملاء لاستعراض طلباتك أو إرسال طلب جديد.",
    signIn: "تسجيل الدخول للبوابة",
    accountScope: "الحساب / العميل",
    siteScope: "الموقع",
    noScope: "حسابك غير مرتبط بصلاحية بوابة فعالة حالياً.",
    attachments: "المرفقات",
    uploadAttachment: "رفع مرفق",
    noFileSelected: "لم يتم اختيار ملف",
    downloadAttachment: "تنزيل",
    attachmentUploaded: "تم رفع المرفق وإرفاقه بالحالة بنجاح."
  },
  extraLabels: {
    selectOrder: "طلب مبيعات",
    selectInvoice: "فاتورة عميل",
    selectProduct: "منتج",
    selectServiceRequest: "طلب صيانة",
    searchRecord: "اختر السجل",
    selectRecordRequired: "يرجى اختيار سجل قبل الحفظ.",
    selectTargetCase: "اختر الحالة المدمج إليها",
    insertDraft: "إدراج في مسودة الرد",
    appendDraft: "إضافة إلى المسودة",
    knowledgeQuickInsert: "إدراج من قاعدة المعرفة",
    escalationType: "نوع التصعيد",
    createEscalation: "تصعيد الحالة",
    grantScopeTitle: "منح صلاحية بوابة عملاء",
    portalRole: "دور البوابة",
    externalIdentity: "هوية البوابة",
    loadSampleImport: "تعبئة نموذج استيراد جاهز",
    createTemplate: "إنشاء قالب رد",
    templateCode: "رمز القالب",
    templateName: "اسم القالب",
    templateBody: "نص القالب"
  },
  help: {
    overview: {
      summary: "مركز قيادة خدمة العملاء والدعم الفني لمتابعة الحالات المفتوحة، التزامات مستوى الخدمة (SLA)، والمشكلات المتكررة.",
      workflowSteps: [
        "راجع مؤشرات الحالات المفتوحة والحالات القريبة من تجاوز SLA.",
        "اضغط على أي حالة أو صف انتظار للانتقال مباشرة إلى المعالجة.",
        "استخدم زر (إنشاء حالة جديدة) لتسجيل تواصل عميل فوري."
      ],
      keyConcepts: [
        { term: "حالة الدعم", definition: "ملف واحد موحد لمشكلة العميل يجمع كل القنوات والمحادثات والإحالات." },
        { term: "بانتظار العميل", definition: "سبب توقف تشغيلي على حالة مفتوحة ولا يغير حالتها القانونية." }
      ],
      proTips: ["استخدم صندوق الحالات للعمل المستمر طوال اليوم دون مغادرة السياق."],
      faqs: [{ question: "هل يجب ضبط قواعد التوجيه قبل البدء؟", answer: "لا، يمكن إنشاء الحالات والرد عليها وإغلاقها مباشرة بالإعدادات الافتراضية." }]
    },
    inbox: {
      summary: "صندوق العمل اليومي لموظفي الدعم لاستعراض الحالات وتصفيتها واستلامها وحلها.",
      workflowSteps: [
        "اختر منظور العمل المناسب (حالاتي، غير معينة، حرجة، مفتوحة).",
        "اضغط (استلام الحالة) أو افتح الحالة للاطلاع على السجل الكامل.",
        "أنشئ حالة جديدة فوراً أثناء المكالمة الهاتفية عبر الزر الرئيسي."
      ],
      keyConcepts: [
        { term: "الأولوية مقابل الخطورة", definition: "الأولوية تحدد ترتيب التنفيذ، بينما الخطورة تقيس أثر العطل على نشاط العميل." }
      ],
      proTips: ["اضغط على أي صف لفتح مساحة العمل الكاملة للحالة."],
      faqs: [{ question: "ما الفرق بين الرد للعميل والملاحظة الداخلية؟", answer: "الرد يراه العميل ويصل لقناته، أما الملاحظة الداخلية فتبقى للفريق فقط ولا تغادر النظام." }]
    },
    queues: {
      summary: "إدارة صفوف الانتظار، تواجد الموظفين، والتوجيه التلقائي للحالات.",
      workflowSteps: [
        "حدد حالة تواجدك (متاح / مشغول / بعيد) لضبط استقبال الحالات.",
        "اختر صف الانتظار لمشاهدة الحالات المعلقة.",
        "استخدم (استلام الحالة التالية) لسحب الحالة الأعلى أولوية بأمان."
      ],
      keyConcepts: [
        { term: "التواجد التشغيلي", definition: "مؤشر لتوزيع العمل في الدعم فقط ولا يرتبط بسجلات الحضور والرواتب." }
      ],
      proTips: ["استخدم معاينة التوجيه للتأكد من القاعدة المطبقة قبل الاعتماد."],
      faqs: [{ question: "ماذا يحدث إذا ضغط موظفان على استلام نفس الحالة؟", answer: "النظام يمنع التعارض ذرياً ويمنح الحالة لأول موظف فقط." }]
    },
    sla: {
      summary: "مراقبة اتفاقيات مستوى الخدمة، التجاوزات، والتصعيدات التشغيلية.",
      workflowSteps: [
        "راقب الحالات القريبة من التجاوز أو المتجاوزة لهدف الاستجابة أو الحل.",
        "شغّل فحص التجاوزات لتحديث سجل التنبيهات.",
        "نفّذ تعديلاً استثنائياً موثقاً بالسبب عند وجود ظرف مبرر."
      ],
      keyConcepts: [
        { term: "حفظ التاريخ", definition: "تعديل السياسة أو الموعد لا يمحو سجل التجاوزات التاريخية." }
      ],
      proTips: ["التوقف التلقائي يتم فقط عند الانتظار من العميل وفق السياسة المعتمدة."],
      faqs: [{ question: "هل يوقف الانتظار الداخلي ساعة العميل؟", answer: "لا، ساعة SLA تخص التزام الشركة أمام العميل." }]
    },
    knowledge: {
      summary: "إدارة مقالات قاعدة المعرفة بالعربية والإنجليزية، قوالب الردود، والمشكلات المعروفة.",
      workflowSteps: [
        "ابحث في المقالات المنشورة لاستخدامها في الردود.",
        "أنشئ مسودة مقال ثم انقلها للمراجعة فالنشر.",
        "سجّل المشكلات المعروفة مع الحل المؤقت لتوحيد إجابات الفريق."
      ],
      keyConcepts: [
        { term: "الظهور للعميل", definition: "المقالات العامة المنشورة فقط تظهر في بوابة العملاء." }
      ],
      proTips: ["استخدم المتغيرات الآمنة في قوالب الرد لتسريع الإجابة."],
      faqs: [{ question: "هل تُنشر التذاكر تلقائياً كمعرفة؟", answer: "لا، المعرفة تمر بدورة مراجعة ونشر صريحة." }]
    },
    reports: {
      summary: "تحليلات الأداء الرسمية مع تعريف كل مؤشر وإمكانية التفصيل حتى الحالات الفردية.",
      workflowSteps: [
        "اختر النطاق الزمني ومصفاة الطابور أو الحالة.",
        "راجع المؤشرات المعتمدة وتعريف كل مؤشر.",
        "اضغط على أي مؤشر لعرض الحالات المكونة له."
      ],
      keyConcepts: [
        { term: "التاريخ المستورد", definition: "الحالات المستوردة بدون سجل SLA تاريخي تظهر بوضوح كـ غير معروف." }
      ],
      proTips: ["كل رقم في التقرير مرتبط مباشرة بقائمة الحالات الفعلية دون الحاجة لتصدير Excel."],
      faqs: [{ question: "هل يقاس أداء الموظف بوقت التواجد؟", answer: "لا، التقارير تقيس نتائج الحل وزمن الاستجابة ورضا العملاء فقط." }]
    },
    admin: {
      summary: "إدارة الهويات الخارجية، صلاحيات بوابة العملاء، ضوابط الخصوصية والحجز القانوني، والاستيراد التراكمي.",
      workflowSteps: [
        "طابق الهويات الخارجية واربطها بسجلات العملاء وجهات الاتصال.",
        "امنح صلاحيات البوابة (مقدم طلب أو مدير حساب لموقع محدد).",
        "أدر الحجز القانوني والتنقيح واستيراد البيانات التاريخية بأمان."
      ],
      keyConcepts: [
        { term: "الحجز القانوني", definition: "يمنع تنقيح أو حذف بيانات الحالة أثناء المراجعة القانونية." }
      ],
      proTips: ["إعدادات حسابات الواتساب والبريد تدار مركزياً من إعدادات المنصة."],
      faqs: [{ question: "هل ربط رقم هاتف يمنح صلاحية لكل تذاكر الشركة؟", answer: "لا، الوصول في البوابة يتطلب نطاق صلاحية صريح." }]
    }
  }
} as const;
