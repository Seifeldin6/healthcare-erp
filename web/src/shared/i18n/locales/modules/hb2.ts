/** Hospital-bookings additions: analytics privacy, front desk, schedule rules, revenue. */
export const hb2Locale = {
  en: {
    analytics: {
      suppressed: 'Hidden',
      diagnosisCode: 'Diagnosis code (ICD-10)',
      privacy: 'De-identified statistics for your organization. Any count covering fewer than {{n}} patients is hidden.',
      suppressedGroups: '{{count}} small groups were omitted for privacy.',
      rangeOrder: 'Choose a start date before the end date.',
      rangeTooLong: 'The period cannot exceed 366 days.',
    },
  },
  ar: {
    analytics: {
      suppressed: 'مخفي',
      diagnosisCode: 'رمز التشخيص (ICD-10)',
      privacy: 'إحصاءات مجهولة الهوية لمؤسستك. يُخفى أي عدد يغطي أقل من {{n}} مرضى.',
      suppressedGroups: 'تم حذف {{count}} مجموعات صغيرة حفاظًا على الخصوصية.',
      rangeOrder: 'اختر تاريخ بداية قبل تاريخ النهاية.',
      rangeTooLong: 'لا يمكن أن تتجاوز الفترة 366 يومًا.',
    },
  },
};
