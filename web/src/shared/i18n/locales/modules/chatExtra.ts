/**
 * Consultation chat additions: receipts (sent / delivered / read ticks),
 * the typing indicator, the REST fallback while the live connection is
 * down, cursor "load older" errors and attachment processing states —
 * `ConsultationHub` + `/api/consultations/{id}/messages*`.
 */
export const chatExtraLocale = {
  en: {
    receipt: {
      sent: 'Sent',
      delivered: 'Delivered',
      read: 'Read',
    },
    typing: {
      patient: 'The patient is typing…',
      consultant: 'The consultant is typing…',
      other: 'Typing…',
    },
    restFallback:
      'The live connection is down. Messages are still sent and saved, and new replies are checked every 15 seconds.',
    olderFailed: 'Could not load older messages.',
    chatClosed: 'The chat is closed — you can read the messages only.',
    attachment: {
      processing: 'Checking the file…',
      rejected: 'The file was rejected by the safety check and cannot be opened.',
      unavailable: 'The file is no longer available.',
    },
    megabytes: '{{value}} MB',
    uploadRateLimited: 'Too many files were uploaded in a short time — wait a bit and try again.',
  },
  ar: {
    receipt: {
      sent: 'تم الإرسال',
      delivered: 'تم التوصيل',
      read: 'تمت القراءة',
    },
    typing: {
      patient: 'المريض بيكتب…',
      consultant: 'الاستشاري بيكتب…',
      other: 'جارٍ الكتابة…',
    },
    restFallback:
      'الاتصال المباشر مقطوع. الرسائل لسه بتتبعت وبتتحفظ، وبيتم التحقق من الردود الجديدة كل 15 ثانية.',
    olderFailed: 'تعذّر تحميل الرسائل الأقدم.',
    chatClosed: 'المحادثة مقفولة — ممكن تقرأ الرسائل بس.',
    attachment: {
      processing: 'جارٍ فحص الملف…',
      rejected: 'الملف اترفض في فحص الأمان ومش ممكن يتفتح.',
      unavailable: 'الملف مبقاش متاح.',
    },
    megabytes: '{{value}} ميجابايت',
    uploadRateLimited: 'اترفع ملفات كتير في وقت قصير — استنى شوية وحاول تاني.',
  },
} as const;
