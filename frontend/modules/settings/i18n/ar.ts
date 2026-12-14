export const ar = {
  title: "إعدادات الشركة",
  subtitle: "إدارة إعدادات الوحدات من مكان واحد مع الحفاظ على نطاق المنشأة القانونية.",
  scope: {
    title: "نطاق الإعدادات",
    description: "تُطبَّق الإعدادات على المنشأة القانونية المحددة من الشريط العلوي، ولا تؤثر على منشآت أخرى.",
    currentEntity: "المنشأة القانونية الحالية",
    selected: "المنشأة القانونية المحددة",
    unavailable: "لم يتم تحديد منشأة قانونية. اختر منشأة من الشريط العلوي لعرض إعداداتها.",
    unknown: "غير محددة"
  },
  workspaces: {
    ariaLabel: "مساحات إعدادات الشركة",
    company: {
      title: "بيانات الشركة",
      description: "هوية الشركة والبيانات التشغيلية الأساسية"
    },
    finance: {
      title: "المالية والضرائب",
      description: "العملة والسياسات المالية والضريبية"
    },
    commercial: {
      title: "المبيعات والمشتريات",
      description: "السياسات التجارية وشروط التعامل"
    },
    operations: {
      title: "المخزون والعمليات",
      description: "سياسات المخزون والجرد والتتبع"
    }
  },
  tabs: {
    ariaLabel: "أقسام إعدادات الشركة",
    scrollPrev: "الأقسام السابقة",
    scrollNext: "الأقسام التالية",
    companyProfile: "بيانات الشركة",
    industryProfiles: "الأنشطة التجارية",
    financialFoundation: "الأساس المالي",
    tax: "الضرائب",
    sales: "المبيعات",
    purchasing: "المشتريات",
    inventoryPolicy: "سياسات المخزون",
    warehouses: "المستودعات والمواقع",
    counting: "الجرد والتسويات",
    traceability: "التتبع والتقييم"
  },
  sectionUnavailable: {
    title: "هذا القسم غير متاح بعد",
    description: "سيتم إضافة إعدادات هذا القسم هنا عند اكتمال وظائفه، مع الحفاظ على نفس نطاق المنشأة القانونية."
  },
  industry: {
    title: "الأنشطة التجارية",
    subtitle: "راجع أنشطة هذه المنشأة القانونية ومتطلباتها قبل إجراء أي تغيير.",
    noAccess: "لا تملك صلاحية عرض إعدادات الأنشطة التجارية.",
    loadError: "تعذر تحميل بيانات الأنشطة التجارية. حاول مرة أخرى.",
    previewError: "تعذر تحميل معاينة النشاط. حاول مرة أخرى.",
    existingSelection: "الأنشطة المحددة",
    generalBaseline: "تشغيل تخطيط موارد المؤسسة هو الوضع الأساسي الحالي، ولا يوجد نشاط محدد.",
    preview: "مراجعة المتطلبات",
    previewAllowed: "المتطلبات متاحة حاليًا",
    previewBlocked: "لا يمكن تأكيد هذا النشاط حاليًا",
    previewNoChanges: "هذه المراجعة لا تغيّر الإعدادات، ولا تفعّل وحدات، ولا تمنح صلاحيات.",
    activeCapabilities: "القدرات المتاحة",
    restrictedCapabilities: "قدرات تحتاج إلى معالجة",
    missingEntitlements: "يلزم توفر صلاحية تجارية",
    none: "لا يوجد",
    otherCapability: "قدرة أخرى متاحة",
    activities: {
      construction: "المقاولات",
      "real-estate-development": "التطوير العقاري",
      mixed: "المقاولات والتطوير العقاري"
    },
    blockers: {
      "industry.general_is_baseline": "تشغيل تخطيط موارد المؤسسة هو الوضع القياسي بالفعل.",
      "industry.sector_module_unregistered": "لم تُسجّل القدرة التجارية المطلوبة في المنصة بعد.",
      "industry.entitlement_unavailable": "لا يتوفر سجل صلاحية تجارية ساري.",
      "industry.entitlement_missing": "تنقص صلاحية تجارية لواحدة أو أكثر من القدرات المطلوبة.",
      "industry.module_not_active": "لم تصل قدرة مطلوبة إلى حالة التشغيل بعد.",
      unknown: "أحد المتطلبات اللازمة غير متاح حاليًا."
    },
    lifecycle: {
      Requested: "مطلوب تفعيلها",
      Validating: "جارٍ التحقق منها",
      Provisioning: "جارٍ تجهيزها",
      AwaitingGoLive: "بانتظار بدء التشغيل",
      WindDown: "جارٍ إيقافها بأمان",
      ReadOnly: "للقراءة فقط",
      Disabled: "متوقفة",
      Failed: "تعذر تجهيزها",
      unknown: "غير متاحة"
    },
    capabilities: {
      "platform-kernel": "إعدادات المنصة",
      accounting: "المحاسبة",
      analysis: "تحليل الأعمال",
      banking: "الخدمات المصرفية",
      catalog: "دليل المنتجات",
      crm: "إدارة علاقات العملاء",
      directory: "دليل جهات التعامل",
      expenses: "المصروفات",
      finbase: "الإعداد المالي",
      "fixed-assets": "الأصول الثابتة",
      hr: "الموارد البشرية",
      inventory: "المخزون",
      invoicing: "الفوترة",
      ledger: "دفتر الأستاذ العام",
      manufacturing: "التصنيع",
      payments: "المدفوعات",
      payroll: "مسير الرواتب",
      planning: "التخطيط",
      pos: "نقطة البيع",
      pricing: "التسعير",
      projects: "المشروعات",
      purchasing: "المشتريات",
      quality: "الجودة",
      sales: "المبيعات",
      construction: "المقاولات",
      "real-estate-development": "التطوير العقاري",
      service: "إدارة الخدمات",
      subledger: "دفتر الأستاذ المساعد",
      support: "دعم العملاء",
      tax: "الضرائب"
    },
    general: { name: "تخطيط موارد المؤسسة العام", description: "وضع تشغيل تخطيط موارد المؤسسة القياسي الحالي." },
    construction: { name: "المقاولات", description: "ملف نشاط المقاولات. تظل القدرات التشغيلية غير متاحة حتى تسجيل وحداتها المالكة." },
    realEstate: { name: "التطوير العقاري", description: "ملف نشاط التطوير العقاري. تظل القدرات التشغيلية غير متاحة حتى تسجيل وحداتها المالكة." },
    mixed: { name: "أنشطة متعددة", description: "معاينة تجمع الأنشطة داخل المنشأة القانونية نفسها." }
  },
  inventory: {
    title: "سياسات المخزون",
    subtitle: "حدد طريقة اعتماد التسويات المخزنية والضوابط التشغيلية للمنشأة الحالية.",
    loading: "جارٍ تحميل إعدادات المخزون...",
    unavailable: "لا تملك صلاحية عرض إعدادات المخزون.",
    loadError: "تعذر تحميل إعدادات المخزون. حاول مرة أخرى.",
    saveError: "تعذر حفظ إعدادات المخزون. راجع البيانات وحاول مرة أخرى.",
    saved: "تم حفظ إعدادات المخزون بنجاح.",
    retry: "إعادة المحاولة",
    edit: "تعديل إعدادات المخزون",
    editTitle: "تعديل إعدادات المخزون",
    editDescription: "عدّل سياسة التسويات المخزنية ثم احفظ التغييرات.",
    cancel: "إلغاء",
    approvalMode: "اعتماد التسويات المخزنية",
    approvalModeDescription: "حدد ما إذا كانت التسوية تُرحّل مباشرة أم تمر على دورة اعتماد.",
    directConfirm: "ترحيل مباشر",
    directConfirmDescription: "تُعتمد التسوية عند تأكيدها وفق الصلاحيات.",
    approvalRequired: "تحتاج إلى اعتماد",
    approvalRequiredDescription: "تُحفظ التسوية للاعتماد قبل ترحيل أثرها على المخزون.",
    separationOfDuties: "تفعيل فصل المهام",
    separationOfDutiesDescription: "يمنع منفذ التسوية من اعتمادها أو ترحيلها بنفسه عند تفعيل دورة الاعتماد.",
    cutoffDate: "تاريخ إغلاق العمليات",
    cutoffDateDescription: "اختياري: يمنع تسجيل عمليات مخزنية قبل هذا التاريخ بعد اعتماده.",
    noCutoffDate: "بدون تاريخ إغلاق",
    enabled: "مفعّل",
    disabled: "غير مفعّل",
    save: "حفظ إعدادات المخزون",
    savedVersion: "آخر إصدار محفوظ: {{version}}",
    readOnly: "يمكنك عرض الإعدادات فقط. تحتاج إلى صلاحية إدارة سياسة المخزون لتعديلها.",
    currentScope: "تطبق على: {{entity}}"
  }
} as const;
