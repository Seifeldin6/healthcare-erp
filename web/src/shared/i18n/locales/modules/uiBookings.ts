/** Hospital-bookings strings added with the "precision instrument" restyle (namespace `uiBookings`). */
export const uiBookingsLocale = {
  en: {
    list: {
      emptyFiltered: 'No booking matches these filters. Clear the filters or widen the dates.',
      emptyWalkIn: 'Register a walk-in to add the first booking.',
    },
    walkIn: {
      sectionPatient: 'Patient',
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
    walkIn: {
      sectionPatient: 'المريض',
      sectionPayment: 'الدفع والأولوية',
      sectionAppointment: 'الموعد',
      sectionReferral: 'التحويل',
    },
    detail: {
      noShowConfirm: 'تسجيل المريض كغائب؟ سيُحرَّر الموعد ويمكن لمريض آخر حجزه. لا يمكن التراجع عن ذلك.',
    },
  },
} as const;
