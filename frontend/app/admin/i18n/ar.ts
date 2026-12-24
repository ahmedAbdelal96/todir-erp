export const controlPlaneAr = {
  brand: {
    workspaceName: "إدارة منصة TODIR",
    operatorLabel: "مشغّل المنصة",
    sellerPlaneBadge: "بوابة المبيعات والتشغيل"
  },
  nav: {
    dashboard: "لوحة المتابعة",
    inquiries: "طلبات التسويق",
    customers: "المبيعات والعملاء",
    customerProfile: "ملف العميل",
    plans: "الخطط والباقات",
    trials: "التجارب",
    subscriptions: "الاشتراكات",
    collections: "التحصيل التجاري",
    operators: "المشغّلون والصلاحيات",
    operations: "العمليات والوظائف",
    alerts: "التنبيهات"
  },
  shell: {
    loadingSession: "جارٍ التحقق من صلاحيات مشغّل المنصة...",
    accessDeniedTitle: "غير مصرح بدخول بوابة المشغّلين",
    accessDeniedBody: "هذا الحساب لا يملك صلاحيات تشغيل منصة TODIR. صلاحيات مسؤول الشركة لا تمنح دخولاً إلى لوحة إدارة المنصة.",
    backToErp: "العودة إلى مساحة عمل الشركة",
    sessionErrorTitle: "تعذر تحميل جلسة المشغّل",
    sessionErrorBody: "حدث خطأ أثناء التحقق من صلاحيات التشغيل. يرجى المحاولة مرة أخرى.",
    mfaRequiredTitle: "يتطلب تحققاً متعدد العوامل حديثاً",
    mfaRequiredBody: "يتطلب هذا الإجراء تحققاً متعدد العوامل حديثاً. سجّل الخروج وأعد الدخول برمز التحقق ثم أعد المحاولة.",
    noPermittedWorkspaceTitle: "لا توجد مساحات عمل مفعّلة لهذا الحساب",
    noPermittedWorkspaceBody: "حسابك نشط كمشغّل، لكن لم تُمنح صلاحية عرض أي من أقسام لوحة المتابعة أو التسويق أو العملاء.",
    alertsTitle: "تنبيهات المشغّل",
    alertsEmpty: "لا توجد تنبيهات جديدة حالياً.",
    markAlertRead: "تحديد كمقروء",
    unreadCount: "{{count}} غير مقروء",
    openRelated: "فتح"
  },
  dashboard: {
    title: "لوحة متابعة العمليات التجارية",
    subtitle: "ملخص فوري لحالة العملاء المحتملين والطلبات والتجارب والاشتراكات والتنبيهات.",
    asOfLabel: "آخر تحديث",
    kpis: {
      openProspects: "عملاء محتملون مفتوحون",
      newInquiries30Days: "طلبات جديدة (آخر 30 يوماً)",
      activeTrials: "تجارب نشطة",
      activeSubscriptions: "اشتراكات سارية",
      blockedTenants: "شركات موقوفة إدارياً",
      provisioningNeedsAttention: "عمليات تهيئة تحتاج متابعة"
    },
    overdueTitle: "المبالغ المتأخرة حسب العملة",
    overdueSubtitle: "تُعرض كل عملة بشكل مستقل دون تجميع عبر العملات.",
    noOverdue: "لا توجد أقساط متأخرة السداد حالياً.",
    currencyColumn: "العملة",
    overdueAmountColumn: "المبلغ المتأخر",
    alertsSectionTitle: "التنبيهات والمتابعات الحديثة",
    alertsSectionSubtitle: "إشعارات الطلبات الجديدة والاستحقاقات المرتبطة بحسابك.",
    quickLinksTitle: "الوصول السريع",
    goToInquiries: "مراجعة طلبات التسويق",
    goToCustomers: "إدارة المبيعات والعملاء",
    loadError: "تعذر تحميل بيانات لوحة المتابعة."
  },
  inquiries: {
    title: "صندوق طلبات التسويق",
    subtitle: "طلبات التواصل والعروض التوضيحية والتجارب الواردة من الموقع العام.",
    searchPlaceholder: "بحث بالاسم، الشركة، البريد أو الهاتف...",
    requestTypeFilter: "نوع الطلب",
    stageFilter: "المرحلة التجارية",
    ownerFilter: "المسؤول",
    allRequestTypes: "جميع الأنواع",
    allStages: "جميع المراحل",
    allOwners: "جميع المشغّلين",
    unassignedOnly: "غير معيّن",
    columns: {
      contact: "جهة الاتصال",
      company: "الشركة",
      requestType: "نوع الطلب",
      stage: "المرحلة",
      assignedOperator: "المسؤول",
      duplicates: "تطابقات محتملة",
      createdAt: "تاريخ الطلب",
      actions: "إجراءات"
    },
    duplicateCountBadge: "{{count}} تطابق محتمل",
    noDuplicates: "لا يوجد",
    openCustomerAction: "ملف العميل",
    quickPeekAction: "معاينة",
    emptyTitle: "لا توجد طلبات مطابقة",
    emptyDescription: "لم تصل طلبات تسويق مطابقة لمعايير البحث والتصفية الحالية.",
    loadError: "تعذر تحميل قائمة طلبات التسويق.",
    drawerTitle: "تفاصيل طلب التسويق",
    noteLabel: "ملاحظة الطلب",
    noNote: "لا توجد ملاحظة مرفقة.",
    contactInfoLabel: "بيانات التواصل"
  },
  customers: {
    title: "المبيعات وإدارة العملاء",
    subtitle: "متابعة العملاء المحتملين وتحويلهم إلى عملاء فعليين وإدارة الأنشطة والملكية.",
    createAction: "إضافة عميل مباشر",
    searchPlaceholder: "بحث بالاسم، الشركة، البريد أو الهاتف...",
    stageFilter: "المرحلة التجارية",
    statusFilter: "حالة العلاقة",
    ownerFilter: "المشغّل المسؤول",
    allStages: "جميع المراحل",
    allStatuses: "جميع الحالات",
    allOwners: "جميع المشغّلين",
    columns: {
      contact: "جهة الاتصال",
      company: "الشركة",
      source: "مصدر الاستقطاب",
      stage: "المرحلة",
      status: "الحالة",
      assignedOperator: "المسؤول",
      updatedAt: "آخر تحديث",
      actions: "إجراءات"
    },
    openProfileAction: "فتح الملف 360",
    emptyTitle: "لا يوجد عملاء مطابقون",
    emptyDescription: "جرّب تعديل معايير البحث أو أضف عميلاً مباشراً جديداً.",
    loadError: "تعذر تحميل قائمة العملاء.",
    createDialog: {
      title: "إضافة عميل مباشر",
      subtitle: "إنشاء سجل عميل مباشرة دون المرور الإجباري بمراحل التسويق.",
      contactName: "اسم جهة الاتصال",
      companyName: "اسم الشركة (اختياري)",
      email: "البريد الإلكتروني",
      phone: "رقم الهاتف",
      contactHint: "يلزم إدخال البريد الإلكتروني أو رقم الهاتف على الأقل.",
      acquisitionSource: "مصدر الاستقطاب",
      note: "ملاحظة أولية (اختياري)",
      submit: "إنشاء العميل",
      validationRequired: "اسم جهة الاتصال ومصدر الاستقطاب ووسيلة تواصل واحدة على الأقل مطلوبة."
    }
  },
  customerProfile: {
    titleFallback: "ملف العميل",
    backToList: "العودة إلى قائمة العملاء",
    inquiriesSummary: "الطلبات المرتبطة",
    trialsSummary: "التجارب",
    subscriptionsSummary: "الاشتراكات",
    versionLabel: "الإصدار",
    actions: {
      addActivity: "تسجيل نشاط / متابعة",
      changeStage: "تحديث المرحلة",
      assignOperator: "إسناد المسؤول",
      convertProspect: "تحويل إلى عميل فعلي",
      reactivateCustomer: "إعادة تفعيل العميل"
    },
    confirmConvert: {
      title: "تأكيد تحويل العميل المحتمل",
      description: "سيتم تحويل السجل إلى عميل فعلي وتحديث مرحلته إلى «تم الاتفاق» مع الحفاظ على نفس الهوية والسجل التاريخي.",
      confirmLabel: "تأكيد التحويل"
    },
    confirmReactivate: {
      title: "تأكيد إعادة تفعيل العميل السابق",
      description: "سيتم إعادة تفعيل العلاقة التجارية للعميل السابق دون إنشاء سجل مكرر.",
      confirmLabel: "إعادة التفعيل"
    },
    sections: {
      identity: "الهوية وبيانات التواصل",
      commercialState: "الحالة التجارية والمسؤولية",
      activities: "سجل الأنشطة والمتابعات",
      trialsAndSubscriptions: "التجارب والاشتراكات"
    },
    fields: {
      contactName: "جهة الاتصال",
      companyName: "الشركة",
      email: "البريد الإلكتروني",
      phone: "رقم الهاتف",
      acquisitionSource: "مصدر الاستقطاب",
      stage: "المرحلة التجارية",
      status: "حالة العلاقة",
      assignedOperator: "المشغّل المسؤول",
      unassigned: "غير معيّن",
      updatedAt: "آخر تحديث"
    },
    activityDialog: {
      title: "تسجيل نشاط أو متابعة",
      typeLabel: "نوع النشاط",
      followUpAtLabel: "موعد المتابعة",
      noteLabel: "التفاصيل والملاحظات",
      submit: "حفظ النشاط",
      followUpRequired: "يجب تحديد موعد المتابعة عند اختيار «جدولة متابعة»."
    },
    stageDialog: {
      title: "تحديث المرحلة التجارية",
      stageLabel: "المرحلة الجديدة",
      noteLabel: "سبب أو ملاحظة التغيير (اختياري)",
      submit: "حفظ المرحلة"
    },
    assignDialog: {
      title: "إسناد العميل إلى مشغّل",
      operatorLabel: "المشغّل المسؤول",
      assignToMeOption: "إسناد إلى حسابي الحالي",
      unassignOption: "إلغاء الإسناد (غير معيّن)",
      noteLabel: "ملاحظة الإسناد (اختياري)",
      submit: "حفظ الإسناد"
    },
    activitiesEmpty: "لا توجد أنشطة مسجلة لهذا العميل بعد.",
    trialsEmpty: "لا توجد تجارب مسجلة لهذا العميل.",
    subscriptionsEmpty: "لا توجد اشتراكات مسجلة لهذا العميل.",
    commercialSummaryNotice: "راجع تجارب العميل واشتراكاته باسم الباقة المعتمد وقت الاتفاق، ثم اختر الإجراء التجاري التالي.",
    tenantReferenceLabel: "مرجع الشركة (Tenant)",
    transitionSummary: "{{from}} ← {{to}}",
    periodLabel: "الفترة",
    agreedAmountLabel: "القيمة المتفق عليها",
    notFoundTitle: "لم يتم العثور على العميل",
    notFoundBody: "سجل العميل المطلوب غير موجود أو لم يعد متاحاً.",
    loadError: "تعذر تحميل ملف العميل.",
    commercialActions: {
      provisionCompany: "تهيئة شركة العميل",
      issueTrial: "بدء تجربة",
      issueSubscription: "إصدار اشتراك مباشر",
      manageCollections: "إدارة التحصيل",
      companyProvisionedNotice: "تمت تهيئة الشركة بنجاح (معرّف جاهز لإصدار التجربة أو الاشتراك)."
    }
  },
  mfaDialog: {
    title: "التحقق متعدد العوامل للإجراء الحساس",
    description: "يتطلب هذا الإجراء رمز تحقق حديثاً من تطبيق المصادقة قبل التنفيذ.",
    codeLabel: "رمز التحقق (6 أرقام)",
    codeInvalid: "يرجى إدخال رمز مكون من 6 أرقام.",
    codeRejected: "رمز التحقق غير صحيح أو منتهي الصلاحية.",
    submit: "تأكيد ومتابعة"
  },
  plans: {
    searchPlaceholder: "ابحث برمز الباقة أو الاسم...",
    inactiveBadge: "غير مفعّلة",
    filters: {
      all: "الكل",
      availability: "الإتاحة التجارية",
      activeOnly: "المفعّلة فقط",
      inactiveOnly: "غير المفعّلة فقط",
      publishedOnly: "المنشورة فقط"
    },
    title: "الخطط والباقات التجارية",
    subtitle: "إدارة الباقات العامة والخاصة، التسعير، الوحدات المسموحة، والإصدارات المنشورة.",
    newPlan: "إنشاء باقة جديدة",
    editPlan: "تعديل الباقة",
    publishPlan: "نشر إصدار",
    viewVersion: "عرض الإصدار المنشور",
    publishedNotice: "تم نشر الإصدار بنجاح وأصبح غير قابل للتعديل.",
    versionBadge: "إصدار {{version}}",
    draftBadge: "مسودة",
    planWithVersion: "{{name}} (إصدار {{version}})",
    savedDraftNotice: "تم حفظ مسودة الباقة. انشر الباقة لتصبح متاحة للتجارب والاشتراكات.",
    unpublishedDraftNotice: "مسودة محلية قيد الإعداد — انشرها لاعتماد الإصدار الأول.",
    emptyTitle: "لا توجد باقات منشورة بعد",
    emptyDescription: "أنشئ باقة جديدة وحدد الوحدات والمزايا والحدود ثم انشرها.",
    loadError: "تعذر تحميل قائمة الباقات.",
    columns: {
      code: "الرمز",
      name: "اسم الباقة",
      visibility: "الظهور",
      price: "السعر",
      period: "دورة الفوترة",
      publishedVersion: "الإصدار المنشور",
      displayOrder: "الترتيب",
      actions: "إجراءات"
    },
    visibility: {
      Public: "عامة (الموقع)",
      Private: "خاصة (للمشغّلين)"
    },
    periodUnit: {
      Day: "يوم",
      Month: "شهر",
      Year: "سنة"
    },
    form: {
      code: "رمز الباقة",
      nameEn: "الاسم بالإنجليزية",
      nameAr: "الاسم بالعربية",
      descriptionEn: "الوصف بالإنجليزية",
      descriptionAr: "الوصف بالعربية",
      visibility: "نطاق الظهور",
      displayOrder: "ترتيب العرض",
      active: "متاحة تجارياً",
      price: "السعر",
      currencyCode: "العملة (ISO)",
      periodUnit: "وحدة الفترة",
      periodCount: "عدد الوحدات",
      modulesLabel: "الوحدات المشمولة",
      modulesHint: "تُضاف التبعيات الإلزامية تلقائياً عند اختيار وحدة معتمدة عليها.",
      featuresLabel: "مفاتيح المزايا الإضافية (مفصولة بفاصلة، اختياري)",
      usersLimitLabel: "حد المستخدمين (اختياري، حد الدعم الحالي: users)",
      submitCreate: "حفظ كمسودة",
      submitSave: "حفظ التعديلات",
      requiredModuleError: "يجب اختيار وحدة واحدة على الأقل أو ميزة/حد للباقة."
    },
    versionModal: {
      title: "تفاصيل الإصدار المنشور #{{version}}",
      grantsTitle: "الصلاحيات والحدود الممنوحة",
      grantType: {
        Module: "وحدة",
        Feature: "ميزة",
        Limit: "حد استخدام"
      },
      createdAt: "تاريخ النشر",
      immutableNote: "هذا الإصدار منشور وثابت ولا يتغير عند تعديل مسودة الباقة مستقبلاً."
    },
    publishConfirm: {
      title: "تأكيد نشر الباقة",
      body: "سيؤدي النشر إلى إنشاء إصدار ثابت جديد يمكن استخدامه في التجارب والاشتراكات.",
      confirm: "نشر الآن"
    }
  },
  provisioning: {
    title: "تهيئة شركة العميل",
    subtitle: "إنشاء الشركة والكيان القانوني والفرع وحساب المسؤول الأول بخطوة موحدة.",
    trialWorkspaceRequired: "يجب تجهيز بيئة الشركة للعميل أولاً قبل بدء فترة تجربة.",
    subscriptionWorkspaceRequired: "يجب تجهيز بيئة الشركة للعميل أولاً قبل إصدار اشتراك مدفوع.",
    fields: {
      tenantSlug: "المعرّف النصي للشركة (Slug)",
      tenantName: "اسم الشركة",
      loginDomain: "نطاق الدخول",
      legalName: "الاسم القانوني",
      countryCode: "رمز الدولة (2 حرف)",
      currencyCode: "العملة الأساسية (3 أحرف)",
      timeZone: "المنطقة الزمنية",
      locale: "اللغة الافتراضية",
      branchCode: "رمز الفرع",
      branchName: "اسم الفرع",
      administratorName: "اسم المسؤول الأول",
      administratorEmailPrefix: "بادئة بريد المسؤول (قبل @)"
    },
    submit: "بدء التهيئة",
    retry: "إعادة المحاولة",
    resetCredential: "إعادة تعيين كلمة مرور المسؤول",
    statusLabel: "حالة التهيئة",
    stepsLabel: "خطوات التنفيذ",
    oneTimePasswordTitle: "كلمة المرور المؤقتة (تُعرض مرة واحدة فقط)",
    oneTimePasswordWarning: "انسخ كلمة المرور الآن وسلّمها للعميل عبر قناة آمنة. لن تظهر مجدداً عند تحديث الصفحة.",
    hidePassword: "إخفاء كلمة المرور",
    readyBanner: "الشركة جاهزة الآن لاستقبال التجارب والاشتراكات.",
    stepNames: {
      TenantOrganization: "إنشاء الشركة والفرع",
      InitialAdministrator: "إعداد المسؤول الأول"
    },
    statusNames: {
      Requested: "مطلوب",
      Provisioning: "قيد التهيئة",
      Ready: "جاهز",
      FailedRecoverable: "فشل قابل للاستعادة"
    }
  },
  trials: {
    title: "إدارة التجارب",
    subtitle: "تشغيل التجارب المخصصة، ضبط المدة الافتراضية، التمديد، الإنهاء، والتحويل لاشتراك مدفوع.",
    settingsTitle: "إعدادات المدة الافتراضية للتجارب",
    defaultDaysLabel: "المدة الافتراضية (بالأيام)",
    defaultDaysNotSet: "لم تُضبط مدة افتراضية بعد؛ يرجى تعيينها من الإعدادات.",
    saveSettings: "حفظ الإعدادات",
    issueTrial: "بدء تجربة جديدة",
    allStatuses: "جميع الحالات",
    emptyTitle: "لا توجد تجارب مطابقة",
    emptyDescription: "ابدأ تجربة لعميل مهيّأ من ملف العميل أو من زر بدء تجربة.",
    loadError: "تعذر تحميل قائمة التجارب.",
    columns: {
      customer: "العميل",
      plan: "الباقة / الإصدار",
      period: "الفترة",
      status: "الحالة",
      actions: "إجراءات"
    },
    actions: {
      extend: "تمديد",
      end: "إنهاء",
      convert: "تحويل لاشتراك مدفوع"
    },
    form: {
      customer: "العميل",
      tenantId: "معرّف الشركة (Tenant)",
      plan: "الباقة المنشورة",
      startsAt: "تاريخ البدء",
      expiresAt: "تاريخ الانتهاء",
      overrideUsersLimit: "تعديل حد المستخدمين (اختياري)",
      submitIssue: "تفعيل التجربة"
    },
    extendModal: {
      title: "تمديد فترة التجربة",
      newExpiresAt: "تاريخ الانتهاء الجديد",
      reason: "سبب التمديد",
      submit: "حفظ التمديد"
    },
    endModal: {
      title: "إنهاء التجربة",
      reason: "سبب الإنهاء",
      submit: "تأكيد الإنهاء"
    },
    convertModal: {
      title: "تحويل التجربة إلى اشتراك مدفوع",
      agreedAmount: "القيمة المتفق عليها",
      currencyCode: "العملة",
      periodUnit: "وحدة الفترة",
      periodCount: "عدد الوحدات",
      startsAt: "بداية الاشتراك",
      validUntil: "نهاية الاشتراك",
      submit: "تأكيد التحويل"
    }
  },
  subscriptions: {
    title: "إدارة الاشتراكات",
    subtitle: "إصدار الاشتراكات المباشرة، التجديد المجدول، التعديل، التعليق، وإعادة التفعيل.",
    issueSubscription: "إصدار اشتراك مباشر",
    allStatuses: "جميع الحالات",
    emptyTitle: "لا توجد اشتراكات مطابقة",
    emptyDescription: "أصدر اشتراكاً مباشراً أو حوّل تجربة نشطة إلى اشتراك مدفوع.",
    loadError: "تعذر تحميل قائمة الاشتراكات.",
    columns: {
      customer: "العميل",
      plan: "الباقة / الإصدار",
      period: "الفترة الحالية",
      amount: "القيمة المتفق عليها",
      nextRenewal: "التجديد المجدول",
      status: "الحالة",
      actions: "إجراءات"
    },
    actions: {
      renew: "تجديد",
      amend: "تعديل الاتفاق",
      suspend: "تعليق",
      reinstate: "إعادة تفعيل",
      end: "إنهاء",
      collections: "التحصيل"
    },
    form: {
      customer: "العميل",
      tenantId: "معرّف الشركة (Tenant)",
      plan: "الباقة المنشورة",
      startsAt: "تاريخ البداية",
      validUntil: "تاريخ الانتهاء",
      agreedAmount: "القيمة المتفق عليها",
      currencyCode: "العملة",
      periodUnit: "وحدة الفترة",
      periodCount: "عدد الوحدات",
      submitIssue: "إصدار الاشتراك"
    },
    renewModal: {
      title: "تجديد الاشتراك",
      hint: "للتجديد المبكر لاشتراك نشط، يبدأ التجديد من نهاية الفترة الحالية أو بعدها دون المساس بالفترة السارية.",
      startsAt: "بداية التجديد",
      validUntil: "نهاية التجديد",
      agreedAmount: "قيمة التجديد المتفق عليها",
      reason: "سبب التجديد",
      submit: "حفظ التجديد"
    },
    amendModal: {
      title: "تعديل اتفاق الاشتراك",
      plan: "الباقة المنشورة الجديدة",
      agreedAmount: "القيمة الجديدة المتفق عليها",
      reason: "سبب التعديل",
      submit: "حفظ التعديل"
    },
    transitionModal: {
      suspendTitle: "تعليق الاشتراك",
      reinstateTitle: "إعادة تفعيل الاشتراك",
      endTitle: "إنهاء الاشتراك",
      reason: "السبب",
      submit: "تأكيد الإجراء"
    }
  },
  collections: {
    title: "التحصيل التجاري والتذكيرات",
    subtitle: "متابعة المستحقات حسب العملة، جداول الأقساط، سندات التحصيل، العكس الموثق، وسياسة التذكير.",
    allStatuses: "جميع الحالات",
    dueBeforeLabel: "مستحق قبل",
    currencyFilterLabel: "تصفية بالعملة",
    reminderPolicyBtn: "سياسة التذكير",
    emptyTitle: "لا توجد مستحقات مطابقة",
    emptyDescription: "ستظهر هنا الاشتراكات النشطة والمجدولة والمنتهية بأرصدتها المستحقة.",
    loadError: "تعذر تحميل بيانات التحصيل.",
    columns: {
      customer: "العميل",
      plan: "الباقة",
      agreed: "المتفق عليه",
      collected: "المحصّل",
      outstanding: "المتبقي",
      dueAt: "تاريخ الاستحقاق",
      status: "حالة التحصيل",
      actions: "إجراءات"
    },
    status: {
      Due: "مستحق",
      PartiallyPaid: "مدفوع جزئياً",
      Paid: "مدفوع بالكامل",
      Overdue: "متأخر"
    },
    paymentMethod: {
      Cash: "نقدي",
      BankTransfer: "تحويل بنكي",
      Card: "بطاقة",
      Other: "أخرى"
    },
    receiptStatus: {
      Received: "مُستلم",
      Reversed: "معكوس"
    },
    detail: {
      title: "تفاصيل تحصيل الاشتراك",
      installmentsTitle: "جدول الأقساط",
      receiptsTitle: "سجل السندات",
      noInstallments: "لم يُنشأ جدول أقساط لهذا الاشتراك بعد.",
      noReceipts: "لا توجد سندات تحصيل مسجلة بعد.",
      createScheduleBtn: "إنشاء جدول أقساط",
      amendScheduleBtn: "تعديل الأقساط غير المدفوعة",
      recordReceiptBtn: "تسجيل سند تحصيل",
      reverseReceiptBtn: "عكس السند",
      sequenceCol: "القسط",
      dueAtCol: "الاستحقاق",
      amountCol: "المبلغ",
      paidCol: "المدفوع",
      methodCol: "الطريقة",
      referenceCol: "المرجع",
      receivedAtCol: "تاريخ الاستلام",
      scheduleForm: {
        title: "إنشاء جدول الأقساط",
        countLabel: "عدد الأقساط",
        addRow: "إضافة قسط",
        submit: "حفظ الجدول",
        sumHint: "يجب أن يطابق مجموع الأقساط قيمة الاتفاق ({{agreed}} {{currency}})."
      },
      amendForm: {
        title: "تعديل الأقساط المتبقية",
        hint: "الأقساط المسددة بالكامل ثابتة ولا تتغير؛ يجب أن يطابق مجموع الأقساط المعدّلة الرصيد المتبقي ({{remaining}} {{currency}}).",
        reason: "سبب التعديل",
        submit: "حفظ التعديل"
      },
      receiptForm: {
        title: "تسجيل سند تحصيل",
        amount: "المبلغ المحصّل",
        receivedAt: "تاريخ الاستلام",
        method: "طريقة السداد",
        reference: "رقم المرجع (اختياري)",
        note: "ملاحظة (اختياري)",
        allocationsTitle: "توزيع السند على الأقساط (اختياري)",
        submit: "تسجيل السند"
      },
      reverseForm: {
        title: "عكس سند تحصيل",
        warning: "سيظل السند الأصلي ظاهراً في السجل بحالة «معكوس» مع تعديل أرصدة الأقساط تلقائياً.",
        reason: "سبب العكس",
        submit: "تأكيد العكس"
      }
    },
    reminderPolicy: {
      title: "سياسة تذكير التحصيل",
      description: "تُرسل تنبيهات داخلية للمشغّلين المخوّلين قبل موعد الاستحقاق بالأيام المحددة.",
      daysLabel: "أيام التذكير قبل الاستحقاق (مفصولة بفاصلة، مثال: 7, 3, 0)",
      recipientsLabel: "المشغّلون المستلمون للتنبيهات",
      reasonLabel: "سبب التحديث",
      submit: "حفظ السياسة"
    }
  },
  enums: {
    requestType: {
      Contact: "طلب تواصل",
      Demo: "عرض توضيحي",
      Trial: "طلب تجربة"
    },
    stage: {
      New: "جديد",
      FollowingUp: "قيد المتابعة",
      Interested: "مهتم",
      Negotiating: "قيد التفاوض",
      Agreed: "تم الاتفاق",
      FollowUpLater: "متابعة لاحقاً",
      ClosedLost: "مغلق / لم يتم الاتفاق"
    },
    status: {
      Prospect: "عميل محتمل",
      Customer: "عميل فعلي",
      FormerCustomer: "عميل سابق"
    },
    activityType: {
      Note: "ملاحظة",
      Call: "مكالمة هاتفية",
      DemoScheduled: "جدولة عرض توضيحي",
      FollowUpScheduled: "جدولة متابعة",
      StageChanged: "تغيير المرحلة",
      AssignmentChanged: "تغيير المسؤول",
      Converted: "تحويل إلى عميل فعلي",
      Reactivated: "إعادة تفعيل"
    },
    source: {
      Website: "الموقع العام",
      Direct: "تواصل مباشر",
      Referral: "توصية / إحالة",
      Partner: "شريك أعمال",
      Outbound: "تواصل مبيعات"
    },
    termStatus: {
      Active: "نشط",
      Expired: "منتهي",
      Ended: "مُنهى",
      Suspended: "معلّق",
      Scheduled: "مجدول",
      Converted: "محوّل لاشتراك"
    },
    alertMessage: {
      "control_plane.alert.new_inquiry": "طلب تسويق جديد من الموقع العام",
      "control_plane.alert.collection_reminder": "تذكير تحصيل مستحق",
      "control_plane.alert.trial_expiring": "تجربة توشك على الانتهاء",
      "control_plane.alert.subscription_expiring": "اشتراك يوشك على الانتهاء",
      "control_plane.alert.trial_expired": "انتهت مدة التجربة",
      "control_plane.alert.subscription_expired": "انتهت مدة الاشتراك",
      "control_plane.alert.customer_follow_up_due": "موعد متابعة عميل مستحق",
      "control_plane.alert.action_required": "تنبيه يتطلب مراجعة"
    }
  },
  errors: {
    versionConflict: "تم تعديل هذا السجل من قِبل مستخدم آخر. تم تحديث البيانات بأحدث نسخة؛ يرجى مراجعتها وإعادة المحاولة.",
    contactRequired: "يرجى إدخال البريد الإلكتروني أو رقم الهاتف على الأقل.",
    contactConflict: "توجد بيانات تواصل مطابقة مسجلة مسبقاً لعميل آخر.",
    emailInvalid: "صيغة البريد الإلكتروني غير صحيحة.",
    phoneInvalid: "صيغة رقم الهاتف غير صحيحة.",
    operatorNotFound: "المشغّل المحدد غير نشط أو غير موجود.",
    notProspect: "لا يمكن تحويل هذا السجل لأن حالته الحالية ليست «عميل محتمل».",
    notFormerCustomer: "لا يمكن إعادة التفعيل لأن الحالة الحالية ليست «عميل سابق».",
    activityInvalid: "بيانات النشاط غير مكتملة أو غير صالحة.",
    forbidden: "ليست لديك الصلاحية اللازمة لتنفيذ هذا الإجراء.",
    mfaStepUpRequired: "يتطلب هذا الإجراء تحققاً متعدد العوامل حديثاً.",
    planCodeExists: "رمز الباقة مستخدم بالفعل لباقة أخرى.",
    planRequestInvalid: "يرجى التحقق من بيانات الباقة واختيار وحدة أو ميزة واحدة على الأقل.",
    planDependencyMissing: "توجد وحدة مختارة تتطلب إضافة تبعياتها الإلزامية أولاً.",
    limitNotSupported: "الحد المدعوم حالياً في الباقات هو عدد المستخدمين (users) فقط.",
    planModuleInvalid: "إحدى الوحدات المختارة غير صالحة أو غير متاحة للبيع.",
    contractRequestInvalid: "بيانات العقد أو التواريخ أو معرف الطلب غير صالحة.",
    subscriptionRequestInvalid: "بيانات الاشتراك أو الحالة الانتقالية غير صالحة.",
    subscriptionAlreadyCurrent: "يوجد اشتراك سارٍ أو مجدول بالفعل لهذه الشركة.",
    subscriptionRenewalConflict: "لا يمكن تداخل فترة التجديد مع الفترة الحالية أو تعديل سجل تغيرت نسخته.",
    installmentScheduleExists: "يوجد جدول أقساط مسجل بالفعل لهذا الاشتراك.",
    installmentSumMismatch: "مجموع مبالغ الأقساط لا يطابق القيمة المطلوبة.",
    installmentScheduleInvalid: "تواريخ أو قيم جدول الأقساط غير صالحة (يجب أن تكون التواريخ تصاعدية).",
    installmentAllocationConflict: "المبلغ الموزع يتجاوز الرصيد المتبقي للقسط.",
    receiptInvalid: "بيانات السند أو العملة أو حالة الاشتراك لا تسمح بتسجيل التحصيل.",
    reminderPolicyInvalid: "أيام التذكير أو المستلمون أو السبب غير صالحة.",
    provisioningRequestInvalid: "يرجى التحقق من صحة بيانات الشركة والمنطقة الزمنية واللغة وبريد المسؤول.",
    provisioningBusinessConflict: "نطاق الدخول أو المعرّف النصي للشركة مستخدم مسبقاً.",
    provisioningRecoveryUnavailable: "عملية التهيئة غير متاحة لإعادة المحاولة أو إعادة تعيين كلمة المرور حالياً.",
    customerProvisioningExists: "توجد عملية تهيئة مسجلة مسبقاً لهذا العميل.",
    supportApprovalConflict: "تعذر اعتماد الطلب لأنه تغيّر أو انتهت صلاحيته أو يتطلب مشغّلاً آخر غير مقدم الطلب.",
    operatorRequestInvalid: "بيانات تحديث صلاحيات المشغّل أو السبب غير صالحة.",
    lastOperatorAdminProtected: "لا يمكن تعطيل أو سحب صلاحية الإدارة من آخر مشغّل نشط يملك صلاحية إدارة المشغّلين.",
    exportStorageUnavailable: "خدمة تخزين الملفات الخاصة غير متاحة حالياً لإصدار أرشيف التصدير.",
    exportRequestInvalid: "طلب التصدير غير صالح أو تعارض مع مفتاح طلب سابق.",
    idempotencyConflict: "تم استخدام مفتاح العملية مسبقاً ببيانات مختلفة.",
    generic: "تعذر تنفيذ العملية. يرجى التحقق من البيانات والمحاولة مرة أخرى."
  },
  mfa: {
    verifyAction: "تأكيد رمز التحقق"
  },
  companyAdmin: {
    title: "إدارة الشركة والوصول",
    subtitle: "حالة تهيئة الشركة، استعادة بيانات الدخول، الإيقاف الإداري، وإنهاء العلاقة التجارية.",
    companyLabel: "الشركة المهيأة",
    commercialAccessLabel: "الحالة التجارية والوصول",
    agreementActive: "اشتراك أو تجربة سارية",
    agreementNone: "لا يوجد اتفاق تجاري سارٍ",
    accessAllowed: "الوصول مسموح",
    accessBlocked: "موقوف إدارياً",
    restrictionLoadError: "تعذر تحميل حالة الإيقاف الإداري.",
    notProvisionedTitle: "لم تتم تهيئة الشركة بعد",
    notProvisionedBody: "قم بتهيئة الشركة للعميل أولاً لإدارة الجاهزية والدعم الفني والقيود الإدارية.",
    retrySuccess: "تمت إعادة محاولة التهيئة بنجاح.",
    blockAccessAction: "إيقاف الوصول إدارياً",
    restoreAccessAction: "إعادة تفعيل الوصول",
    blockDialogTitle: "تأكيد الإيقاف الإداري للشركة",
    blockDialogBody: "سيؤدي الإيقاف الإداري إلى إنهاء جميع جلسات الويب والجوال وإلغاء تصاريح الدعم الفني النشطة فوراً.",
    restoreDialogTitle: "تأكيد إعادة تفعيل الوصول",
    restoreDialogBody: "يزيل هذا الإجراء الحظر الإداري فقط ولا يعيد تفعيل الاشتراكات المنتهية أو تصاريح الدعم الملغاة تلقائياً.",
    reasonLabel: "السبب (إلزامي)",
    reasonRequired: "يرجى إدخال سبب واضح للإجراء.",
    blockSuccess: "تم إيقاف وصول الشركة إدارياً (إنهاء {{webCount}} جلسة ويب، {{mobileCount}} جلسة جوال، وإلغاء {{supportCount}} تصريح دعم).",
    restoreSuccess: "تمت إزالة الإيقاف الإداري بنجاح.",
    offboardAction: "إنهاء العلاقة التجارية",
    offboardDialogTitle: "إنهاء العلاقة التجارية مع الاحتفاظ بالبيانات",
    offboardWarningTitle: "إجراء غير مدمّر للبيانات",
    offboardWarningBody: "سيتم تحويل العميل إلى «عميل سابق» وإيقاف الوصول وإلغاء الجلسات وتصاريح الدعم مع الاحتفاظ ببيانات الشركة التشغيلية.",
    offboardSuccess: "تم إنهاء العلاقة التجارية وإيقاف الوصول بأمان.",
    reactivationNoticeTitle: "العميل السابق ما زال موقوفاً إدارياً",
    reactivationNoticeBody: "إعادة التفعيل التجاري لا ترفع الحظر الإداري تلقائياً؛ يجب استخدام «إعادة تفعيل الوصول» بشكل صريح."
  },
  setupReadiness: {
    title: "جاهزية التهيئة والتسليم للوحدات المالكة",
    subtitle: "قراءة حقيقية لحالة التهيئة عبر المنصة والهوية والوحدات المحاسبية والتشغيلية.",
    loadError: "تعذر تحميل تقرير جاهزية التهيئة.",
    emptyTitle: "لا تتوفر بيانات جاهزية",
    emptyDescription: "ستظهر تفاصيل الجاهزية بمجرد اكتمال تهيئة الكيان القانوني.",
    ownerBoundaryTitle: "حدود التسليم للمالكين",
    ownerBoundaryBody: "تُنفذ عمليات الإعداد واستيراد الأرصدة والبيانات داخل مساحة عمل الشركة من خلال المسؤول المفوّض، وليس من لوحة المبيعات.",
    entityHeading: "الكيان القانوني #{{index}} — {{company}}",
    entitlementsHeading: "الاستحقاق التجاري والوحدات المفعّلة",
    entitlementValid: "الاستحقاق موثّق وسارٍ",
    entitlementInvalid: "الاستحقاق غير صالح أو منتهي",
    snapshotVersion: "نسخة الاستحقاق #{{version}}",
    validUntil: "صالح حتى",
    grantedModules: "الوحدات الممنوحة",
    noEntitlement: "لا يوجد استحقاق تجاري موثّق حالياً.",
    platformFacts: {
      company: "هيكل الشركة والكيان والفرع",
      identityMembership: "العضويات النشطة",
      identity: "اعتماد مسؤول الشركة الأول",
      numbering: "ترقيم المستندات",
      platformSettings: "إعدادات المنصة"
    },
    owners: {
      ledger: "دفتر الأستاذ العام",
      finbase: "العملات والأساس المالي",
      directory: "دليل العملاء والموردين",
      catalog: "دليل الأصناف والوحدات",
      inventory: "المخزون والمستودعات",
      banking: "البنوك والخزينة"
    },
    handoffs: { ledger: "المحاسبة — إعداد دفتر الأستاذ", finbase: "الأساس المالي — العملات", directory: "الدليل — استيراد بيانات الأطراف", catalog: "دليل الأصناف — الاستيراد", inventory: "المخزون — المستودعات وأرصدة أول المدة", banking: "البنوك — الحسابات والصناديق" },
    applicability: {
      Required: "إلزامي",
      Optional: "اختياري",
      NotApplicable: "غير منطبق"
    },
    status: {
      RequiredComplete: "مكتمل",
      RequiredIncomplete: "غير مكتمل",
      Optional: "اختياري",
      NotApplicable: "غير منطبق",
      Unavailable: "غير متاح",
      Active: "نشط",
      AwaitingGoLive: "بانتظار الإطلاق",
      Provisioning: "قيد التهيئة",
      Failed: "فشل",
      Disabled: "معطّل"
    },
    missingCodes: {
      administrator_credential_setup: "إعداد كلمة مرور المسؤول الأول لم يكتمل بعد",
      administrator_initial_password_pending: "كلمة المرور الأولية للمسؤول لم تُحدّث بعد"
    },
    columns: {
      owner: "الوحدة المالكة",
      applicability: "الانطباق",
      status: "الحالة",
      configuredCount: "السجلات المهيأة",
      missing: "المتطلبات الناقصة",
      handoff: "مساحة عمل العميل"
    },
    moduleColumns: {
      module: "الوحدة",
      scope: "النطاق",
      status: "الحالة"
    }
  },
  supportAccess: {
    title: "إدارة تصاريح الدعم الفني",
    subtitle: "طلبات الوصول المؤقت المقيّد (4 ساعات كحد أقصى) لقراءة تذاكر العميل ورسائله الظاهرة فقط.",
    requestAction: "طلب تصريح دعم مؤقت",
    requestDialogTitle: "طلب تصريح وصول للدعم الفني",
    requestDialogBody: "يمنح التصريح قراءة التذاكر والرسائل الظاهرة للعميل فقط بعد موافقة مشغّل آخر وتحقق MFA حديث.",
    durationLabel: "المدة المطلوبة",
    hoursOption: "{{count}} ساعة",
    requestSuccess: "تم إرسال طلب تصريح الدعم بانتظار موافقة مشغّل آخر.",
    approveAction: "اعتماد",
    approveSuccess: "تم اعتماد تصريح الدعم الفني.",
    revokeAction: "إلغاء فوري",
    revokeSuccess: "تم إلغاء تصريح الدعم الفني فوراً.",
    viewCasesAction: "عرض التذاكر",
    otherOperator: "مشغّل آخر",
    loadError: "تعذر تحميل تصاريح الدعم الفني.",
    emptyTitle: "لا توجد تصاريح دعم مسجلة",
    emptyDescription: "اطلب تصريح وصول مؤقت عند الحاجة لمراجعة تذاكر العميل.",
    casesTitle: "تذاكر الدعم الفني المصرّح بها",
    mfaRequiredForCases: "يتطلب عرض تذاكر الدعم تحققاً حديثاً متعدد العوامل.",
    casesEmptyTitle: "لا توجد تذاكر دعم مسجلة",
    casesEmptyDescription: "لا توجد تذاكر مفتوحة أو سابقة لهذه الشركة.",
    caseDetailTitle: "تفاصيل تذكرة الدعم",
    customerVisibleOnlyTitle: "نطاق القراءة المصرّح به",
    customerVisibleOnlyBody: "تُعرض الرسائل الظاهرة للعميل فقط؛ الملاحظات الداخلية للشركة محجوبة دائماً.",
    viewCaseDetails: "عرض الرسائل",
    messagesEmptyTitle: "لا توجد رسائل ظاهرة للعميل",
    messagesEmptyDescription: "لم تُسجّل رسائل خارجية على هذه التذكرة بعد.",
    columns: {
      requester: "مقدم الطلب",
      reason: "السبب",
      status: "الحالة",
      expiresAt: "ينتهي في",
      actions: "الإجراءات"
    },
    caseColumns: {
      number: "رقم التذكرة",
      subject: "الموضوع",
      status: "الحالة",
      priority: "الأولوية",
      updatedAt: "آخر تحديث"
    },
    status: {
      Requested: "بانتظار الاعتماد",
      Approved: "معتمد",
      Active: "نشط",
      Expired: "منتهي",
      Revoked: "ملغى"
    }
  },
  operators: {
    title: "دليل مشغّلي المنصة وصلاحياتهم",
    subtitle: "إدارة مشغّلي منصة TODIR، حالاتهم، وصلاحياتهم.",
    searchPlaceholder: "ابحث بالاسم أو البريد الإلكتروني...",
    allStatuses: "جميع الحالات",
    loadError: "تعذر تحميل قائمة المشغّلين.",
    emptyTitle: "لا يوجد مشغّلون مطابقون",
    emptyDescription: "جرّب تعديل معايير البحث أو التصفية.",
    manageAction: "تعديل الصلاحيات",
    editDialogTitle: "إدارة صلاحيات وحالة المشغّل",
    permissionsLabel: "صلاحيات المشغّل",
    permissionsCountBadge: "{{count}} صلاحية",
    updatedNotice: "تم تحديث صلاحيات وحالة المشغّل وتوثيق السجل.",
    createAction: "إضافة مشغّل",
    createDialogTitle: "إضافة موظف لمنصة TODIR",
    createRequired: "أدخل الاسم والبريد واختر صلاحية واحدة على الأقل.",
    newNameLabel: "اسم الموظف",
    emailPrefixLabel: "اسم المستخدم قبل @",
    createAuditReason: "إضافة موظف لمنصة TODIR",
    createdTitle: "بيانات دخول المشغّل الجديد",
    createdNotice: "أُنشئ الحساب ومُنحت الصلاحيات. سلّم كلمة المرور المؤقتة للموظف بطريقة آمنة؛ ستظهر هنا مرة واحدة.",
    pendingAssignment: "أُنشئ الحساب، لكن منح الصلاحيات لم يكتمل. أعد المحاولة قبل تسليم بيانات الدخول.",
    temporaryPasswordLabel: "كلمة المرور المؤقتة",
    showPassword: "إظهار كلمة المرور",
    hidePassword: "إخفاء كلمة المرور",
    linkAction: "ربط موظف موجود",
    linkTitle: "ربط حساب موظف موجود بالمنصة",
    linkDescription: "اختر حساب موظف لم تُمنح له صلاحيات إدارة المنصة. تظهر حسابات الشركة المالكة للمنصة فقط.",
    linkChooseAnother: "اختيار موظف آخر",
    linkLoadError: "تعذر تحميل حسابات الموظفين.",
    linkEmpty: "لا توجد حسابات موظفين غير مرتبطة.",
    retryAssignment: "إعادة منح الصلاحيات",
    history: {
      action: "السجل الإداري", title: "سجل إدارة الموظفين", loadError: "تعذر تحميل السجل الإداري.", empty: "لا توجد تغييرات إدارية مسجلة بعد.",
      event: "الإجراء", actor: "المدير", target: "الموظف", time: "التاريخ والوقت", change: "التغيير", reason: "السبب", permissions: "صلاحيات",
      permissionAdded: "تمت الإضافة", permissionRemoved: "تمت الإزالة",
      actions: { Granted: "منح الصلاحية", PermissionsChanged: "تغيير الصلاحيات", Revoked: "إلغاء الصلاحية", Reactivated: "إعادة التفعيل" }
    },
    columns: {
      name: "الاسم",
      email: "البريد الإلكتروني",
      operatorStatus: "حالة المشغّل",
      permissionsCount: "الصلاحيات",
      actions: "الإجراءات"
    },
    status: {
      Active: "نشط",
      Suspended: "معلّق",
      Revoked: "ملغى"
    },
    permissionLabels: {
      "control_plane.dashboard.read": "عرض لوحة المتابعة",
      "control_plane.inquiry.read": "عرض طلبات التسويق",
      "control_plane.customer.read": "عرض العملاء",
      "control_plane.customer.create": "إنشاء عملاء",
      "control_plane.customer.manage": "إدارة مراحل وأنشطة العملاء",
      "control_plane.customer.assign": "تعيين مسؤول العميل",
      "control_plane.plan.read": "عرض الباقات",
      "control_plane.plan.manage": "إنشاء وتعديل الباقات",
      "control_plane.plan.publish": "نشر الباقات",
      "control_plane.trial.manage": "إدارة التجارب",
      "control_plane.subscription.read": "عرض الاشتراكات",
      "control_plane.subscription.manage": "إدارة الاشتراكات",
      "control_plane.collection.read": "عرض التحصيل التجاري",
      "control_plane.collection.manage": "إدارة الأقساط والسندات",
      "control_plane.collection.correct": "عكس سندات التحصيل",
      "control_plane.provisioning.read": "عرض التهيئة والجاهزية",
      "control_plane.provisioning.create": "تهيئة شركات جديدة",
      "control_plane.provisioning.retry": "إعادة التهيئة واستعادة كلمة المرور",
      "control_plane.support.read": "الوصول المقيّد لدعم العملاء",
      "control_plane.access.restrict": "إيقاف الوصول والإنهاء التجاري",
      "control_plane.access.restore": "إعادة تفعيل الوصول",
      "control_plane.operations.read": "مراقبة العمليات والوظائف",
      "control_plane.operator.manage": "إدارة المشغّلين واعتماد الدعم"
    }
  },
  alertsPage: {
    title: "إشعارات وتنبيهات المشغّل",
    subtitle: "إجمالي الإشعارات غير المقروءة: {{count}}",
    loadError: "تعذر تحميل التنبيهات.",
    emptyTitle: "لا توجد تنبيهات",
    emptyDescription: "ستظهر هنا إشعارات الطلبات الجديدة، التذكير بالتحصيل، وانتهاء الفترات.",
    statusRead: "مقروء",
    statusUnread: "غير مقروء",
    openRecord: "فتح السجل المرتبط",
    markRead: "تحديد كمقروء",
    columns: {
      message: "التنبيه",
      status: "الحالة",
      createdAt: "التاريخ",
      actions: "الإجراءات"
    }
  },
  operationsPage: {
    title: "العمليات الدورية وحالة الوظائف",
    subtitle: "متابعة وظيفة انتهاء التجارب والاشتراكات وإشعارات التشغيل.",
    expiryJobTitle: "وظيفة متابعة انتهاء الصلاحية",
    loadError: "تعذر تحميل حالة الوظيفة.",
    emptyTitle: "لا توجد تشغيلات مسجلة بعد",
    emptyDescription: "لم يوثّق العامل الدوري أي تشغيل لوظيفة انتهاء الصلاحية حتى الآن.",
    openAlertsLink: "عرض جميع تنبيهات المشغّل",
    openCollectionsPolicyLink: "إدارة سياسة تذكيرات التحصيل",
    fields: {
      status: "الحالة الحالية",
      lastStartedAt: "آخر بدء تشغيل",
      lastSucceededAt: "آخر نجاح",
      consecutiveFailures: "الإخفاقات المتتالية",
      lastFailure: "آخر رمز خطأ"
    },
    status: {
      Succeeded: "ناجح",
      Completed: "مكتمل",
      Idle: "خامل",
      Running: "قيد التشغيل",
      Failed: "فشل"
    }
  },
  expiredTenant: {
    title: "بوابة مسؤول الشركة — انتهاء الاشتراك",
    subtitle: "وصول مقيّد لمسؤول الشركة المفوّض للاطلاع على الحالة التجارية والتصدير الجزئي المصرّح به.",
    restrictedNoticeTitle: "النسخة التشغيلية للشركة متوقفة بانتظار التجديد",
    restrictedNoticeBody: "تتيح هذه البوابة المقيّدة عرض حالة الاشتراك وبيانات التواصل وطلب تصدير جزئي للبيانات المدعومة فقط.",
    subscriptionTitle: "حالة الاشتراك / التجربة",
    planLabel: "الباقة",
    statusLabel: "الحالة",
    validUntilLabel: "انتهت الصلاحية في",
    agreedAmountLabel: "قيمة الاتفاق",
    contactTitle: "بيانات تواصل الشركة",
    companyNameLabel: "اسم الشركة",
    contactNameLabel: "مسؤول التواصل",
    emailLabel: "البريد الإلكتروني",
    phoneLabel: "رقم الهاتف",
    editContactAction: "تحديث بيانات التواصل",
    exportTitle: "تصدير البيانات المحدود (أرشيف جزئي)",
    requestExportAction: "طلب تصدير جزئي",
    retryExportAction: "إعادة محاولة التصدير",
    newExportAction: "طلب تصدير جديد",
    exportPending: "تم حفظ طلبك. يمكنك مغادرة الصفحة والعودة إليها بعد تجهيز الأرشيف.",
    exportFailedMessage: "تعذر تجهيز التصدير. أعد المحاولة أو تواصل مع الدعم.",
    downloadExportAction: "تنزيل ملف ZIP",
    requestedAt: "تاريخ الطلب",
    partialExportWarningTitle: "أرشيف جزئي وليس تصديراً كاملاً للشركة",
    partialExportWarningBody: "يشمل الأرشيف مجموعات البيانات الموضحة أدناه. لا يحتوي الأرشيف الجزئي على جميع سجلات الشركة ومرفقاتها؛ راجع التغطية قبل الاعتماد عليه.",
    exportStatus: {
      Queued: "في قائمة الانتظار",
      Requested: "في قائمة الانتظار",
      Revoked: "ملغى",
      Running: "جارٍ التجهيز",
      Partial: "أرشيف جزئي جاهز",
      Completed: "الأرشيف جاهز",
      Failed: "فشل التصدير"
    },
    coverageStatus: {
      Included: "مشمول",
      Unavailable: "غير مشمول / غير متاح",
      Failed: "فشل"
    },
    coverageColumns: {
      dataset: "مجموعة البيانات",
      module: "الوحدة المالكة",
      status: "التغطية",
      records: "عدد السجلات"
    }
  }
} as const;
