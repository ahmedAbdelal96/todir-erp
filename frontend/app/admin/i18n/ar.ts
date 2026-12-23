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
    customerProfile: "ملف العميل"
  },
  shell: {
    loadingSession: "جارٍ التحقق من صلاحيات مشغّل المنصة...",
    accessDeniedTitle: "غير مصرح بدخول بوابة المشغّلين",
    accessDeniedBody: "هذا الحساب لا يملك صلاحيات تشغيل DevSphereX. صلاحيات مسؤول الشركة داخل الـ ERP لا تمنح دخولاً إلى لوحة إدارة المنصة.",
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
      trialsAndSubscriptions: "التجارب والاشتراكات (للقراءة فقط)"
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
    readOnlySummaryNotice: "إدارة خطط التجارب والاشتراكات التفصيلية تتبع المرحلة التالية؛ تُعرض هنا الملخصات الحالية فقط.",
    tenantReferenceLabel: "مرجع الشركة (Tenant)",
    transitionSummary: "{{from}} ← {{to}}",
    periodLabel: "الفترة",
    agreedAmountLabel: "القيمة المتفق عليها",
    notFoundTitle: "لم يتم العثور على العميل",
    notFoundBody: "سجل العميل المطلوب غير موجود أو لم يعد متاحاً.",
    loadError: "تعذر تحميل ملف العميل."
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
      Scheduled: "مجدول"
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
    generic: "تعذر تنفيذ العملية. يرجى التحقق من البيانات والمحاولة مرة أخرى."
  }
} as const;
