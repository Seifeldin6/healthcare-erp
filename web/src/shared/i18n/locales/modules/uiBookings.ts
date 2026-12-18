/** Hospital-bookings strings added with the "precision instrument" restyle (namespace `uiBookings`). */
export const uiBookingsLocale = {
  en: {
    list: {
      emptyFiltered: 'No booking matches these filters. Clear the filters or widen the dates.',
      emptyWalkIn: 'Register a walk-in to add the first booking.',
    },
    slotForm: {
      doctorTitle: 'Doctor and department',
      doctorHint: 'Where the slots are and who sees the patients.',
      dayTitle: 'Day and periods',
      dayHint: 'The day, and one or more working periods in it.',
      lengthTitle: 'Appointment length',
      lengthHint: 'How long each visit takes, the gap between visits, and how many weeks to repeat.',
      previewHint: 'The slots that will be created.',
    },
    walkIn: {
      sectionPatient: 'Patient',
      subtitle: 'Book a patient who is at the desk now.',
      hintPatient: 'Pick a known patient or search by name, phone, national ID or file number.',
      hintPayment: 'How the patient pays and how urgent the visit is.',
      hintAppointment: 'Book into an open slot, or a free time with a doctor.',
      hintReferral: 'Optional — where the patient came from.',
      requiredNote: 'Fields marked * are required.',
      sectionPayment: 'Payment and priority',
      sectionAppointment: 'Appointment',
      sectionReferral: 'Referral',
    },
    detail: {
      noShowConfirm: 'Mark this patient as a no-show? The appointment slot is released and can be booked by someone else. This cannot be undone.',
    },
  },
  ar: {
    list: {
      emptyFiltered: 'لا يوجد حجز يطابق هذه الفلاتر. امسح الفلاتر أو وسّع نطاق التواريخ.',
      emptyWalkIn: 'سجّل حجز حضور مباشر لإضافة أول حجز.',
    },
    slotForm: {
      doctorTitle: 'الطبيب والقسم',
      doctorHint: 'المواعيد في أنهي مستشفى وقسم، ومين الطبيب.',
      dayTitle: 'اليوم والفترات',
      dayHint: 'اليوم، وفترة شغل واحدة أو أكتر فيه.',
      lengthTitle: 'مدة الكشف',
      lengthHint: 'مدة كل كشف، والوقت بين كل كشف والتاني، وعدد الأسابيع اللي يتكرر فيها.',
      previewHint: 'المواعيد اللي هتتعمل.',
    },
    walkIn: {
      sectionPatient: 'المريض',
      subtitle: 'سجّل حجز لمريض موجود في الاستقبال دلوقتي.',
      hintPatient: 'اختار مريض معروف أو ابحث بالاسم أو التليفون أو الرقم القومي أو رقم الملف.',
      hintPayment: 'طريقة دفع المريض ومدى استعجال الزيارة.',
      hintAppointment: 'احجز في موعد متاح، أو وقت حر مع طبيب.',
      hintReferral: 'اختياري — المريض جاي منين.',
      requiredNote: 'الحقول اللي عليها * إجبارية.',
      sectionPayment: 'الدفع والأولوية',
      sectionAppointment: 'الموعد',
      sectionReferral: 'التحويل',
    },
    detail: {
      noShowConfirm: 'تسجيل المريض كغائب؟ سيُحرَّر الموعد ويمكن لمريض آخر حجزه. لا يمكن التراجع عن ذلك.',
    },
  },
} as const;
