/**
 * Consultation additions: the herbs catalog view (read for everyone,
 * add for the platform admin only) and the consultation "Files" tab
 * (GET /api/consultations/{id}/attachments).
 * Registered by the coordinator under the `consultExtra` namespace.
 */
export const consultExtraLocale = {
  en: {
    status: {
      AwaitingFeeApproval: 'Awaiting fee approval',
    },
    ui: {
      list: {
        emptyHint: 'New consultation requests from patients appear here as soon as they are sent.',
        emptyStatusHint: 'Choose another status, or show all consultations.',
      },
      inbox: {
        conversation: 'Conversation',
      },
      dashboard: {
        noRecentAvailable: 'You are taking requests. New consultations will be listed here as patients send them.',
        noRecentOffline: 'You are offline, so patients cannot send you requests. Go online to start receiving consultations.',
        goOnline: 'Set availability',
      },
      slots: {
        confirmDelete: 'Delete the slot {{when}}? Patients will no longer be able to book it. You can publish it again from the weekly schedule.',
      },
      // @@EN@@
    },
    herbs: {
      subtitleView: 'Herb catalog — search and view. Only the platform admin adds herbs.',
      subtitleAdmin: 'Platform herb catalog — search, view and add. There is no edit or delete.',
      detailLoadFailed: 'Could not load the herb details.',
      loadingDetail: 'Loading herb details…',
    },
    files: {
      tab: 'Files',
      title: 'Consultation files',
      subtitle: 'Images and documents shared in this consultation. Download links are created on demand and expire after a few minutes.',
      columns: {
        name: 'File name',
        kind: 'Type',
        size: 'Size',
        uploadedAt: 'Uploaded',
        status: 'Status',
        actions: 'Actions',
      },
      kind: {
        Image: 'Image',
        Video: 'Video',
        Pdf: 'PDF document',
        VoiceNote: 'Voice note',
      },
      status: {
        PendingUpload: 'Upload pending',
        Queued: 'Queued',
        Processing: 'Processing',
        Ready: 'Ready',
        Rejected: 'Rejected',
        Failed: 'Processing failed',
        Expired: 'Expired',
        Purged: 'Purged',
      },
      units: { B: 'B', KB: 'KB', MB: 'MB' },
      download: 'Download',
      downloadAria: 'Download {{name}}',
      downloading: 'Downloading…',
      empty: 'No files in this consultation yet',
      emptyHint: 'Files the patient or the consultant share in the chat appear here.',
      errors: {
        notReady: 'This file is not ready to download yet. Try again shortly.',
        notFound: 'The file was not found.',
        consultationNotFound: 'The consultation was not found.',
        storageUnavailable: 'File storage is unavailable right now. Try again shortly.',
      },
    },
  },
  ar: {
    status: {
      AwaitingFeeApproval: 'بانتظار موافقة المريض على الرسوم',
    },
    ui: {
      list: {
        emptyHint: 'تظهر هنا طلبات الاستشارة الجديدة من المرضى فور إرسالها.',
        emptyStatusHint: 'اختر حالة أخرى، أو اعرض كل الاستشارات.',
      },
      inbox: {
        conversation: 'المحادثة',
      },
      dashboard: {
        noRecentAvailable: 'أنت متاح لاستقبال الطلبات. ستظهر الاستشارات الجديدة هنا فور إرسالها من المرضى.',
        noRecentOffline: 'أنت غير متصل، لذلك لا يستطيع المرضى إرسال طلبات إليك. فعّل التوفر لتبدأ في استقبال الاستشارات.',
        goOnline: 'ضبط التوفر',
      },
      slots: {
        confirmDelete: 'حذف الموعد {{when}}؟ لن يتمكن المرضى من حجزه بعد الآن. يمكنك نشره مرة أخرى من الجدول الأسبوعي.',
      },
      // @@AR@@
    },
    herbs: {
      subtitleView: 'كتالوج الأعشاب — بحث وعرض. إضافة الأعشاب لمدير المنصة فقط.',
      subtitleAdmin: 'كتالوج أعشاب المنصة — بحث وعرض وإضافة. لا يوجد تعديل أو حذف.',
      detailLoadFailed: 'تعذّر تحميل تفاصيل العشبة.',
      loadingDetail: 'جارٍ تحميل تفاصيل العشبة…',
    },
    files: {
      tab: 'الملفات',
      title: 'ملفات الاستشارة',
      subtitle: 'الصور والمستندات المتبادلة في هذه الاستشارة. تُنشأ روابط التنزيل عند الطلب وتنتهي صلاحيتها خلال دقائق.',
      columns: {
        name: 'اسم الملف',
        kind: 'النوع',
        size: 'الحجم',
        uploadedAt: 'تاريخ الرفع',
        status: 'الحالة',
        actions: 'إجراءات',
      },
      kind: {
        Image: 'صورة',
        Video: 'فيديو',
        Pdf: 'مستند PDF',
        VoiceNote: 'رسالة صوتية',
      },
      status: {
        PendingUpload: 'بانتظار الرفع',
        Queued: 'في قائمة الانتظار',
        Processing: 'قيد المعالجة',
        Ready: 'جاهز',
        Rejected: 'مرفوض',
        Failed: 'فشلت المعالجة',
        Expired: 'منتهي الصلاحية',
        Purged: 'محذوف نهائيًا',
      },
      units: { B: 'بايت', KB: 'كيلوبايت', MB: 'ميجابايت' },
      download: 'تنزيل',
      downloadAria: 'تنزيل {{name}}',
      downloading: 'جارٍ التنزيل…',
      empty: 'لا توجد ملفات في هذه الاستشارة بعد',
      emptyHint: 'تظهر هنا الملفات التي يشاركها المريض أو الاستشاري في المحادثة.',
      errors: {
        notReady: 'هذا الملف غير جاهز للتنزيل بعد. حاول مرة أخرى بعد قليل.',
        notFound: 'لم يتم العثور على الملف.',
        consultationNotFound: 'لم يتم العثور على الاستشارة.',
        storageUnavailable: 'خدمة تخزين الملفات غير متاحة حاليًا. حاول مرة أخرى بعد قليل.',
      },
    },
  },
} as const;
