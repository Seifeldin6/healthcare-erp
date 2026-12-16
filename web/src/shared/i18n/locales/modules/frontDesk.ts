/** Front-desk operations: cash drawer, waiting room, waitlist, feedback, schedule rules. */
export const frontDeskLocale = {
  en: {
    common: { branch: 'Branch', doctor: 'Doctor', allDoctors: 'All doctors', status: 'Status', all: 'All', date: 'Date', from: 'From', to: 'To', refresh: 'Refresh', downloadPdf: 'PDF', save: 'Save', cancel: 'Cancel', delete: 'Delete', reason: 'Reason', noBranch: 'Choose a branch for this session first (top bar).', readOnly: 'The subscription is read-only — changes are disabled.' },
    method: { OnlineGateway: 'Online', Cash: 'Cash', Card: 'Card', POS: 'POS', FreeFollowUp: 'Free follow-up' },
    cash: {
      title: 'Cash drawer', subtitle: 'Open a shift, collect at the desk, count and close.',
      current: 'Your shift at this branch', none: 'You have no open shift at this branch.', open: 'Open shift', openingBalance: 'Opening balance', opened: 'Shift opened.',
      close: 'Close shift', counted: 'Counted cash', notes: 'Notes', notesRequired: 'A note explaining the difference is required.', closed: 'Shift closed.',
      expected: 'Expected cash', collected: 'Cash collected', refunded: 'Cash refunded', nonCash: 'Non-cash collected', variance: 'Variance',
      collections: 'Collections', refunds: 'Refunds', deposits: 'Admission deposits', depositRefunds: 'Deposit refunds', count: 'Count', amount: 'Amount',
      history: 'Shifts', openedAt: 'Opened', closedAt: 'Closed', cashier: 'Cashier', Open: 'Open', Closed: 'Closed', empty: 'No shifts yet.', ownOnly: 'Reception sees its own shifts only.',
    },
    queue: {
      title: 'Waiting room', subtitle: 'Arrived patients, call-in and the live queue board.', nowServing: 'Now serving', waiting: 'Waiting', waitingCount: '{{count}} waiting',
      room: 'Room {{room}}', board: 'Queue board', noDepartments: 'No arrived patients today.', arrived: 'Arrived patients', callIn: 'Call in', recall: 'Call again', calledIn: 'Patient {{n}} called in.',
      ticket: 'Ticket', receipt: 'Receipt', qr: 'QR check-in', qrHint: 'Scan the patient’s check-in QR code (or paste the code) and press Enter.', qrDone: '{{name}} checked in (queue #{{n}}).',
      noArrived: 'No arrived patients right now.', calledAt: 'Called', autoRefresh: 'Updates every 10 seconds.',
      nurses: 'Care team', assignNurse: 'Assign nurse', nurse: 'Nurse', nurseAssigned: 'Nurse assigned.', nurseRemoved: 'Nurse removed.', noNurseDirectory: 'Only an organization admin can list nurses.',
    },
    waitlist: {
      title: 'Waitlist', subtitle: 'Patients waiting for a slot to free up. Offers are sent automatically when a slot opens.', preferred: 'Preferred date', patient: 'Patient', offerExpires: 'Offer expires', joined: 'Joined', empty: 'No waitlist entries.',
      defaultFilter: 'Waiting + offered', Waiting: 'Waiting', Offered: 'Offered', Booked: 'Booked', Expired: 'Expired', Cancelled: 'Cancelled', doctorOwn: 'Doctors see their own waitlist.',
    },
    feedback: { title: 'Patient feedback', subtitle: 'Anonymous ratings submitted after completed visits.', rating: 'Rating', comment: 'Comment', submitted: 'Submitted', department: 'Department', empty: 'No feedback yet.', average: 'Average on this page' },
    rules: {
      title: 'Working hours & blocks', subtitle: 'Weekly working hours, free follow-up windows, vacations and holidays.', pickDoctor: 'Choose a doctor',
      hours: 'Weekly working hours', hoursHint: 'New slots must fall inside these hours. An empty week removes the restriction; existing slots and bookings are not changed.',
      timeZone: 'Times are in {{tz}}.', addInterval: 'Add interval', start: 'Start', end: 'End', day: 'Day', noHours: 'No restriction — slots may be published at any time.', hoursSaved: 'Working hours saved.',
      invalidInterval: 'Each interval must end after it starts and must not overlap another interval on the same day.',
      followUp: 'Free follow-up window', followUpDays: 'Days (0 = off)', followUpHint: 'A completed visit gives the patient one free follow-up with the same doctor within this many days.', followUpSaved: 'Follow-up window saved.', adminOnly: 'Only an organization admin can change this.',
      blocks: 'Vacations & holidays', addBlock: 'Add block', kind: 'Type', Vacation: 'Vacation', Holiday: 'Holiday', scope: 'Scope', allBranches: 'All branches', thisBranch: 'This branch only', wholeTenant: 'All doctors',
      blockCreated: 'Block added — {{withdrawn}} free slots withdrawn.', affected: '{{count}} existing bookings overlap this block. They were NOT cancelled — contact the patients to reschedule.', blockDeleted: 'Block removed. Withdrawn slots are not republished.',
      noBlocks: 'No upcoming blocks.', doctorVacationOnly: 'Doctors can add a vacation for themselves only.', deleteTitle: 'Remove block', deleteConfirm: 'Remove this block? Slots it withdrew will not come back automatically.',
    },
    days: { Saturday: 'Saturday', Sunday: 'Sunday', Monday: 'Monday', Tuesday: 'Tuesday', Wednesday: 'Wednesday', Thursday: 'Thursday', Friday: 'Friday' },
    errors: {
      CASH_DRAWER_SHIFT_ALREADY_OPEN: 'You already have an open shift at this branch.', CASH_DRAWER_SHIFT_NOT_FOUND: 'Shift not found.', CASH_DRAWER_SHIFT_CLOSED: 'This shift is already closed.',
      INVALID_AMOUNT: 'Enter a valid amount.', HOSPITAL_NOT_FOUND: 'Branch not found.', BOOKING_NOT_FOUND: 'Booking not found.', INVALID_STATUS_TRANSITION: 'The booking is not in a state that allows this.',
      ACTION_TOKEN_INVALID: 'The code is invalid or expired.', RECEIPT_NOT_AVAILABLE: 'No receipt yet — the booking is not paid.', NURSE_NOT_ELIGIBLE: 'This user is not an active nurse of your organization.',
      CARE_ASSIGNMENT_NOT_FOUND: 'Assignment not found.', DOCTOR_NOT_FOUND: 'Doctor not found.', SCHEDULE_BLOCK_NOT_FOUND: 'Block not found.', CONCURRENCY_CONFLICT: 'Someone else changed this — reload and try again.',
      FORBIDDEN: 'Your role does not allow this action.',
    },
  },
  ar: {
    common: { branch: 'الفرع', doctor: 'الطبيب', allDoctors: 'كل الأطباء', status: 'الحالة', all: 'الكل', date: 'التاريخ', from: 'من', to: 'إلى', refresh: 'تحديث', downloadPdf: 'PDF', save: 'حفظ', cancel: 'إلغاء', delete: 'حذف', reason: 'السبب', noBranch: 'اختر فرع الجلسة أولًا (الشريط العلوي).', readOnly: 'الاشتراك للقراءة فقط — التعديلات معطلة.' },
    method: { OnlineGateway: 'إلكتروني', Cash: 'نقدي', Card: 'بطاقة', POS: 'نقاط بيع', FreeFollowUp: 'متابعة مجانية' },
    cash: {
      title: 'الخزينة', subtitle: 'افتح وردية، حصّل في الاستقبال، ثم عُدّ النقدية وأغلق.',
      current: 'ورديتك في هذا الفرع', none: 'لا توجد وردية مفتوحة لك في هذا الفرع.', open: 'فتح وردية', openingBalance: 'الرصيد الافتتاحي', opened: 'تم فتح الوردية.',
      close: 'إغلاق الوردية', counted: 'النقدية المعدودة', notes: 'ملاحظات', notesRequired: 'يجب كتابة ملاحظة تشرح الفرق.', closed: 'تم إغلاق الوردية.',
      expected: 'النقدية المتوقعة', collected: 'نقدية محصلة', refunded: 'نقدية مستردة', nonCash: 'تحصيل غير نقدي', variance: 'الفرق',
      collections: 'التحصيلات', refunds: 'المرتجعات', deposits: 'تأمينات الدخول', depositRefunds: 'رد التأمينات', count: 'العدد', amount: 'المبلغ',
      history: 'الورديات', openedAt: 'فُتحت', closedAt: 'أُغلقت', cashier: 'الكاشير', Open: 'مفتوحة', Closed: 'مغلقة', empty: 'لا توجد ورديات.', ownOnly: 'يرى موظف الاستقبال وردياته فقط.',
    },
    queue: {
      title: 'غرفة الانتظار', subtitle: 'المرضى الحاضرون والنداء ولوحة الدور المباشرة.', nowServing: 'يُخدم الآن', waiting: 'في الانتظار', waitingCount: '{{count}} في الانتظار',
      room: 'غرفة {{room}}', board: 'لوحة الدور', noDepartments: 'لا يوجد مرضى حاضرون اليوم.', arrived: 'المرضى الحاضرون', callIn: 'نداء', recall: 'نداء مرة أخرى', calledIn: 'تم نداء المريض رقم {{n}}.',
      ticket: 'تذكرة', receipt: 'إيصال', qr: 'تسجيل الحضور بالرمز', qrHint: 'امسح رمز QR الخاص بالمريض (أو الصق الرمز) واضغط Enter.', qrDone: 'تم تسجيل حضور {{name}} (دور رقم {{n}}).',
      noArrived: 'لا يوجد مرضى حاضرون الآن.', calledAt: 'وقت النداء', autoRefresh: 'يتم التحديث كل 10 ثوانٍ.',
      nurses: 'فريق الرعاية', assignNurse: 'تعيين ممرض', nurse: 'الممرض', nurseAssigned: 'تم تعيين الممرض.', nurseRemoved: 'تم إلغاء تعيين الممرض.', noNurseDirectory: 'مدير المؤسسة فقط يمكنه عرض قائمة الممرضين.',
    },
    waitlist: {
      title: 'قائمة انتظار المواعيد', subtitle: 'مرضى ينتظرون خلو موعد. تُرسل العروض تلقائيًا عند توفر موعد.', preferred: 'التاريخ المفضل', patient: 'المريض', offerExpires: 'انتهاء العرض', joined: 'تاريخ الانضمام', empty: 'لا توجد طلبات انتظار.',
      defaultFilter: 'منتظر + معروض', Waiting: 'منتظر', Offered: 'عُرض عليه موعد', Booked: 'تم الحجز', Expired: 'منتهي', Cancelled: 'ملغي', doctorOwn: 'يرى الطبيب قائمة انتظاره فقط.',
    },
    feedback: { title: 'تقييمات المرضى', subtitle: 'تقييمات مجهولة الهوية بعد الزيارات المكتملة.', rating: 'التقييم', comment: 'التعليق', submitted: 'تاريخ الإرسال', department: 'القسم', empty: 'لا توجد تقييمات.', average: 'المتوسط في هذه الصفحة' },
    rules: {
      title: 'ساعات العمل والإجازات', subtitle: 'ساعات العمل الأسبوعية، فترات المتابعة المجانية، الإجازات والعطلات.', pickDoctor: 'اختر طبيبًا',
      hours: 'ساعات العمل الأسبوعية', hoursHint: 'يجب أن تقع المواعيد الجديدة داخل هذه الساعات. الأسبوع الفارغ يلغي القيد؛ المواعيد والحجوزات الحالية لا تتغير.',
      timeZone: 'الأوقات بتوقيت {{tz}}.', addInterval: 'إضافة فترة', start: 'البداية', end: 'النهاية', day: 'اليوم', noHours: 'بلا قيد — يمكن نشر المواعيد في أي وقت.', hoursSaved: 'تم حفظ ساعات العمل.',
      invalidInterval: 'يجب أن تنتهي كل فترة بعد بدايتها وألا تتداخل مع فترة أخرى في نفس اليوم.',
      followUp: 'فترة المتابعة المجانية', followUpDays: 'الأيام (0 = إيقاف)', followUpHint: 'الزيارة المكتملة تمنح المريض متابعة مجانية واحدة مع نفس الطبيب خلال هذه المدة.', followUpSaved: 'تم حفظ فترة المتابعة.', adminOnly: 'مدير المؤسسة فقط يمكنه تغيير ذلك.',
      blocks: 'الإجازات والعطلات', addBlock: 'إضافة', kind: 'النوع', Vacation: 'إجازة طبيب', Holiday: 'عطلة رسمية', scope: 'النطاق', allBranches: 'كل الفروع', thisBranch: 'هذا الفرع فقط', wholeTenant: 'كل الأطباء',
      blockCreated: 'تمت الإضافة — تم سحب {{withdrawn}} موعد متاح.', affected: 'يوجد {{count}} حجز قائم يتداخل مع هذه الفترة. لم يتم إلغاؤها — تواصل مع المرضى لإعادة الجدولة.', blockDeleted: 'تم الحذف. المواعيد المسحوبة لا يُعاد نشرها.',
      noBlocks: 'لا توجد إجازات قادمة.', doctorVacationOnly: 'يمكن للطبيب إضافة إجازة لنفسه فقط.', deleteTitle: 'حذف الفترة', deleteConfirm: 'حذف هذه الفترة؟ المواعيد التي سُحبت لن تعود تلقائيًا.',
    },
    days: { Saturday: 'السبت', Sunday: 'الأحد', Monday: 'الإثنين', Tuesday: 'الثلاثاء', Wednesday: 'الأربعاء', Thursday: 'الخميس', Friday: 'الجمعة' },
    errors: {
      CASH_DRAWER_SHIFT_ALREADY_OPEN: 'لديك وردية مفتوحة بالفعل في هذا الفرع.', CASH_DRAWER_SHIFT_NOT_FOUND: 'الوردية غير موجودة.', CASH_DRAWER_SHIFT_CLOSED: 'هذه الوردية مغلقة بالفعل.',
      INVALID_AMOUNT: 'أدخل مبلغًا صحيحًا.', HOSPITAL_NOT_FOUND: 'الفرع غير موجود.', BOOKING_NOT_FOUND: 'الحجز غير موجود.', INVALID_STATUS_TRANSITION: 'حالة الحجز لا تسمح بهذا الإجراء.',
      ACTION_TOKEN_INVALID: 'الرمز غير صالح أو منتهي.', RECEIPT_NOT_AVAILABLE: 'لا يوجد إيصال — الحجز غير مدفوع.', NURSE_NOT_ELIGIBLE: 'هذا المستخدم ليس ممرضًا نشطًا في مؤسستك.',
      CARE_ASSIGNMENT_NOT_FOUND: 'التعيين غير موجود.', DOCTOR_NOT_FOUND: 'الطبيب غير موجود.', SCHEDULE_BLOCK_NOT_FOUND: 'الفترة غير موجودة.', CONCURRENCY_CONFLICT: 'قام شخص آخر بتعديل هذا — أعد التحميل وحاول مرة أخرى.',
      FORBIDDEN: 'دورك لا يسمح بهذا الإجراء.',
    },
  },
} as const;

export const FRONT_DESK_ERRORS: Record<string, string> = Object.fromEntries(
  Object.keys(frontDeskLocale.en.errors).map((c) => [c, `frontDesk.errors.${c}`]),
);
