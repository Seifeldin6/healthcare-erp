/**
 * New strings of the restyled consultation pages (detail, herbs catalog,
 * own payments, earnings) and their dialogs.
 * Keys are read as `uiConsult.<key>`.
 */
export const uiConsultLocale = {
  en: {
    actions: 'Actions',
    cancel: {
      keep: 'Keep consultation',
    },
    prescription: {
      itemN: 'Medicine {{n}}',
    },
    herbs: {
      matching: 'Matching herbs',
      emptyAdmin: 'The catalog has no herbs yet. Add the first one so pharmacists can prescribe it.',
      emptyView: 'The catalog has no herbs yet. A platform administrator adds them.',
    },
    payments: {
      needAction: 'Waiting for your decision',
      listed: 'Payments listed',
      loadFailed: 'Could not load your payments. Check your connection, then try again.',
    },
    earnings: {
      loadFailed: 'Could not load your earnings. Check your connection, then try again.',
    },
    detail: {
      loadFailed: 'Could not load this consultation. Check your connection, then try again.',
      notFoundHint: 'It may have been removed, or the link is wrong. Go back to the list and open it from there.',
      noPrescriptionCanIssue: 'Issue the prescription when the consultation is done. Issuing it closes the chat.',
      noPrescriptionHint: 'The pharmacist has not issued a prescription for this consultation.',
    },
  },
  ar: {
    actions: 'الإجراءات',
    cancel: {
      keep: 'الإبقاء على الاستشارة',
    },
    prescription: {
      itemN: 'الدواء {{n}}',
    },
    herbs: {
      matching: 'الأعشاب المطابقة',
      emptyAdmin: 'لا توجد أعشاب في الدليل بعد. أضف أول عشبة ليتمكن الصيادلة من وصفها.',
      emptyView: 'لا توجد أعشاب في الدليل بعد. يضيفها مدير المنصة.',
    },
    payments: {
      needAction: 'بانتظار قرارك',
      listed: 'المدفوعات المعروضة',
      loadFailed: 'تعذّر تحميل مدفوعاتك. تحقّق من الاتصال ثم حاول مرة أخرى.',
    },
    earnings: {
      loadFailed: 'تعذّر تحميل أرباحك. تحقّق من الاتصال ثم حاول مرة أخرى.',
    },
    detail: {
      loadFailed: 'تعذّر تحميل هذه الاستشارة. تحقّق من الاتصال ثم حاول مرة أخرى.',
      notFoundHint: 'ربما حُذفت أو أن الرابط غير صحيح. ارجع إلى القائمة وافتحها من هناك.',
      noPrescriptionCanIssue: 'أصدر الوصفة عند انتهاء الاستشارة. إصدارها يغلق المحادثة.',
      noPrescriptionHint: 'لم يُصدر الصيدلي وصفة لهذه الاستشارة.',
    },
  },
} as const;
