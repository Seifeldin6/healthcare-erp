/** Hospital visits: treating-doctor gating, visit / prescription printing (on-screen views + server PDFs), clinical-history access. */
export const visitsExtraLocale = {
  en: {
    visit: {
      treatingDoctorOnly: 'Only the treating doctor of this booking can record its visit, edit its prescription or print it.',
      printOnlyHint:
        'The visit for this booking is recorded. Its medicines can no longer be listed here because your access to this patient’s clinical history has ended, so you can only print the visit report and the prescription.',
      visitLookupFailed: 'The recorded visit for this booking could not be loaded.',
      visitNotListed: 'The recorded visit for this booking could not be found.',
    },
    print: {
      menu: 'Print options',
      visitSheet: 'Print visit report',
      visitPdf: 'Download visit report (PDF)',
      prescriptionSheet: 'Print prescription',
      prescriptionPdf: 'Download prescription (PDF)',
      downloading: 'Preparing the PDF…',
    },
    errors: {
      visitNotFound: 'This visit could not be found, or it was recorded by another doctor.',
      prescriptionNotFound: 'This visit has no prescription.',
      itemNotFound: 'The prescription or this medicine could not be found. Reload the page and try again.',
      forbidden: 'Only the treating doctor can change this prescription.',
    },
    patientVisits: {
      subtitle: 'Completed visits of a patient you are caring for.',
      careRelationshipRequired:
        'Clinical history is available only to the doctor or nurse handling an active booking for this patient (until 30 days after the visit).',
      patientsLoadFailed: 'Your patient list could not be loaded.',
    },
  },
  ar: {
    visit: {
      treatingDoctorOnly: 'لا يستطيع تسجيل زيارة هذا الحجز أو تعديل وصفتها الطبية أو طباعتها إلا الطبيب المعالج للحجز.',
      printOnlyHint:
        'تم تسجيل زيارة هذا الحجز. لم يعد بالإمكان عرض أدوية وصفتها هنا لانتهاء صلاحية اطلاعك على السجل السريري لهذا المريض، لذا يمكنك طباعة تقرير الزيارة والوصفة الطبية فقط.',
      visitLookupFailed: 'تعذّر تحميل الزيارة المسجلة لهذا الحجز.',
      visitNotListed: 'تعذّر العثور على الزيارة المسجلة لهذا الحجز.',
    },
    print: {
      menu: 'خيارات الطباعة',
      visitSheet: 'طباعة تقرير الزيارة',
      visitPdf: 'تنزيل تقرير الزيارة (PDF)',
      prescriptionSheet: 'طباعة الوصفة الطبية',
      prescriptionPdf: 'تنزيل الوصفة الطبية (PDF)',
      downloading: 'جارٍ تجهيز ملف PDF…',
    },
    errors: {
      visitNotFound: 'تعذّر العثور على هذه الزيارة، أو أنها مسجلة باسم طبيب آخر.',
      prescriptionNotFound: 'لا توجد وصفة طبية لهذه الزيارة.',
      itemNotFound: 'تعذّر العثور على الوصفة الطبية أو هذا الدواء. أعد تحميل الصفحة وحاول مرة أخرى.',
      forbidden: 'لا يستطيع تعديل هذه الوصفة الطبية إلا الطبيب المعالج.',
    },
    patientVisits: {
      subtitle: 'الزيارات المكتملة لمريض تتولى رعايته.',
      careRelationshipRequired:
        'السجل السريري متاح فقط للطبيب أو الممرض الذي يتولى حجزًا نشطًا لهذا المريض (حتى 30 يومًا بعد الزيارة).',
      patientsLoadFailed: 'تعذّر تحميل قائمة مرضاك.',
    },
  },
} as const;
