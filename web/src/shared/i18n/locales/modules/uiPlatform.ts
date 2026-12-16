/**
 * New strings of the restyled platform console (SuperAdmin pages under
 * src/features/admin, plus the top-bar bell). Keys are read as `uiPlatform.<key>`.
 */
export const uiPlatformLocale = {
  en: {
    common: {
      reasonAudited: 'Required. Saved in the audit log with your name.',
      reasonOptionalAudited: 'Optional. If you add one, it is saved in the audit log.',
    },
    forms: {
      passwordHelp: 'At least {{min}} characters. Give it to the person privately; they can change it after signing in.',
      phoneHelp: 'A mobile number we can reach the person on, with the country code.',
    },
    bell: {
      unread: 'Notifications, {{count}} unread',
    },
    payments: {
      statusFilter: 'Payment status',
      defaultQueue: 'Needs attention (refund pending, manual review)',
      allStatuses: 'All statuses',
      selectedCount: '{{count}} statuses',
    },
    payouts: {
      consultant: 'Consultant',
      consultantAll: 'All consultants',
      consultantPlaceholder: 'Type a consultant name…',
      consultantNoOptions: 'No consultant matches this name.',
      consultantLoading: 'Loading consultants…',
      amountHelp: 'Up to two decimals, at most 1,000,000.',
    },
    outbox: {
      totals: 'Outbox totals across all modules',
      modulesHint: 'Messages waiting, in flight and dead-lettered in each module right now.',
      messagesTitle: 'Messages',
      messagesHint: 'The newest messages with the chosen status. A dead-lettered message stopped retrying: fix the cause, then requeue it.',
      emptyDead: 'Nothing is dead-lettered. Every integration event was delivered or is still being retried.',
      emptyOther: 'Choose another status to see other messages.',
    },
    notifications: {
      rangeInvalid: 'This period can’t be shown: the end date must be after the start date, and the period can be at most 366 days. Change one of the dates.',
      rangeInvalidTitle: 'Choose a valid period',
      healthEmpty: 'No messages were sent in this period.',
      templatesHint: 'One active template per type, channel and language. Saving a change publishes a new version and retires the old one.',
      templatesEmptyBody: 'Add a template so this message can be sent by email, SMS or WhatsApp.',
      templatesEmptyRead: 'No templates have been added yet.',
    },
    legal: {
      summary: 'Legal documents at a glance',
      documents: 'Documents',
      withoutInForce: 'Without a version in force',
      upcoming: 'Taking effect soon',
      drafts: 'Drafts',
      documentsTitle: 'Documents',
      documentsHint: 'Choose a document to see its versions, edit a draft or publish it.',
      emptyBody: 'No legal documents exist yet for any audience.',
      versionsTitle: 'Versions',
      pickDocument: 'Choose a document above to see its versions.',
      versionsHint: 'Drafts can be edited. Publishing is final and retires the version in force when the new one takes effect.',
      versionsEmptyBody: 'Add a new version to write this document’s first draft.',
    },
    catalog: {
      historyHint: 'Every price a module has had, newest first. A new price never changes what a tenant already agreed to pay.',
      plansHint: 'Plans set the limits a tenant gets: storage, upload rate, branches, staff and beds. A blank limit uses the platform default.',
    },
    reports: {
      revenueEmptyBody: 'No subscription payments were received in this period. Try a longer period.',
    },
    subscribers: {
      activeOf: '{{count}} active',
      revenueThisMonth: 'Revenue this month',
      listHint: 'Open a subscriber to see its contacts, usage, payments and internal notes.',
    },
    subscriber: {
      overview: 'Overview',
      noContactsBody: 'Add the person to call about billing or renewals.',
      noNotesBody: 'No notes yet. Notes are internal: the subscriber never sees them.',
      noUsage: 'No usage has been recorded yet.',
      phoneHelp: 'Digits only, 7 to 15, with an optional + and country code.',
    },
    tenantSub: {
      modulesHint: 'What the tenant pays for, and until when. Removing a module ends access to it.',
      noModulesBody: 'Record a payment to add the tenant’s first module.',
      noPaymentsBody: 'Payments you record for this tenant appear here.',
      removeLine: 'Remove line {{module}}',
    },
  },
  ar: {
    common: {
      reasonAudited: 'مطلوب. يُحفظ في سجل التدقيق باسمك.',
      reasonOptionalAudited: 'اختياري. إن كتبته يُحفظ في سجل التدقيق.',
    },
    forms: {
      passwordHelp: '{{min}} أحرف على الأقل. سلّمها للشخص بشكل خاص، ويمكنه تغييرها بعد تسجيل الدخول.',
      phoneHelp: 'رقم جوال يمكن التواصل مع الشخص عليه، مع رمز الدولة.',
    },
    bell: {
      unread: 'الإشعارات، {{count}} غير مقروءة',
    },
    payments: {
      statusFilter: 'حالة الدفع',
      defaultQueue: 'تحتاج متابعة (بانتظار الاسترداد، مراجعة يدوية)',
      allStatuses: 'كل الحالات',
      selectedCount: '{{count}} حالات',
    },
    payouts: {
      consultant: 'الاستشاري',
      consultantAll: 'كل الاستشاريين',
      consultantPlaceholder: 'اكتب اسم الاستشاري…',
      consultantNoOptions: 'لا يوجد استشاري بهذا الاسم.',
      consultantLoading: 'جارٍ تحميل الاستشاريين…',
      amountHelp: 'حتى منزلتين عشريتين، وبحد أقصى 1,000,000.',
    },
    outbox: {
      totals: 'إجمالي صندوق الرسائل في كل الوحدات',
      modulesHint: 'الرسائل المنتظرة وقيد الإرسال والمتوقفة في كل وحدة الآن.',
      messagesTitle: 'الرسائل',
      messagesHint: 'أحدث الرسائل بالحالة المختارة. الرسالة المتوقفة لم تعد تُعاد محاولتها: عالج السبب أولًا ثم أعد إدراجها.',
      emptyDead: 'لا توجد رسائل متوقفة. كل أحداث التكامل سُلّمت أو ما زالت قيد المحاولة.',
      emptyOther: 'اختر حالة أخرى لعرض رسائل أخرى.',
    },
    notifications: {
      rangeInvalid: 'لا يمكن عرض هذه الفترة: يجب أن يكون تاريخ النهاية بعد تاريخ البداية، وألا تتجاوز الفترة 366 يومًا. غيّر أحد التاريخين.',
      rangeInvalidTitle: 'اختر فترة صحيحة',
      healthEmpty: 'لم تُرسل أي رسائل في هذه الفترة.',
      templatesHint: 'قالب نشط واحد لكل نوع وقناة ولغة. حفظ أي تعديل ينشر إصدارًا جديدًا ويوقف القديم.',
      templatesEmptyBody: 'أضف قالبًا حتى يمكن إرسال هذه الرسالة بالبريد أو الرسائل القصيرة أو واتساب.',
      templatesEmptyRead: 'لم تُضف أي قوالب بعد.',
    },
    legal: {
      summary: 'نظرة سريعة على المستندات القانونية',
      documents: 'المستندات',
      withoutInForce: 'بلا إصدار سارٍ',
      upcoming: 'تسري قريبًا',
      drafts: 'المسودات',
      documentsTitle: 'المستندات',
      documentsHint: 'اختر مستندًا لعرض إصداراته أو تعديل مسودة أو نشرها.',
      emptyBody: 'لا توجد مستندات قانونية بعد لأي فئة.',
      versionsTitle: 'الإصدارات',
      pickDocument: 'اختر مستندًا من الأعلى لعرض إصداراته.',
      versionsHint: 'المسودات قابلة للتعديل. النشر نهائي، ويوقف الإصدار الساري عند بدء سريان الجديد.',
      versionsEmptyBody: 'أضف إصدارًا جديدًا لكتابة أول مسودة لهذا المستند.',
    },
    catalog: {
      historyHint: 'كل الأسعار التي مرّت بها الوحدة، الأحدث أولًا. السعر الجديد لا يغيّر ما اتفق المشترك على دفعه.',
      plansHint: 'تحدد الخطط حدود المشترك: التخزين ومعدل الرفع والفروع والطاقم والأسرّة. الحد الفارغ يأخذ القيمة الافتراضية للمنصة.',
    },
    reports: {
      revenueEmptyBody: 'لم تُستلم أي مدفوعات اشتراك في هذه الفترة. جرّب فترة أطول.',
    },
    subscribers: {
      activeOf: '{{count}} نشط',
      revenueThisMonth: 'إيراد هذا الشهر',
      listHint: 'افتح أي مشترك لعرض جهات الاتصال والاستخدام والمدفوعات والملاحظات الداخلية.',
    },
    subscriber: {
      overview: 'نظرة عامة',
      noContactsBody: 'أضف الشخص الذي يُتواصل معه بشأن الفواتير أو التجديد.',
      noNotesBody: 'لا توجد ملاحظات بعد. الملاحظات داخلية ولا يراها المشترك.',
      noUsage: 'لم يُسجَّل أي استخدام بعد.',
      phoneHelp: 'أرقام فقط، من 7 إلى 15 رقمًا، مع + ورمز الدولة اختياريًا.',
    },
    tenantSub: {
      modulesHint: 'ما يدفع المشترك مقابله وحتى متى. إزالة الوحدة تنهي الوصول إليها.',
      noModulesBody: 'سجّل دفعة لإضافة أول وحدة لهذا المشترك.',
      noPaymentsBody: 'المدفوعات التي تسجّلها لهذا المشترك تظهر هنا.',
      removeLine: 'إزالة سطر {{module}}',
    },
  },
} as const;
