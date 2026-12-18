/**
 * Arabic text for the report catalog. The server sends report titles,
 * descriptions and column names in English only; the page swaps them
 * here (exact English text → Arabic). Unknown text stays as sent.
 */
export const REPORT_TEXT_AR: Record<string, string> = {
  'Charges rendered': 'الخدمات المقدَّمة',
  'Billable services rendered (accrual basis): count, quantity and gross amount of active items, and voided items, by service type, branch, department or ward, doctor, payer, price source or time.':
    'الخدمات القابلة للفوترة التي قُدِّمت (أساس الاستحقاق): العدد والكمية والمبلغ الإجمالي للبنود النشطة والملغاة، حسب نوع الخدمة أو الفرع أو القسم أو الجناح أو الطبيب أو الجهة الدافعة أو مصدر السعر أو الوقت.',
  'Time the service was rendered.': 'التواريخ حسب وقت تقديم الخدمة.',
  'Service type': 'نوع الخدمة',
  Branch: 'الفرع',
  'Department or ward': 'القسم أو الجناح',
  'Performed by': 'نفّذها',
  Payer: 'الجهة الدافعة',
  'Price source': 'مصدر السعر',
  Settlement: 'التسوية',
  'Encounter type': 'نوع الزيارة',
  Hour: 'الساعة',
  Day: 'اليوم',
  'Week (starting Monday)': 'الأسبوع (يبدأ الاثنين)',
  Month: 'الشهر',
  Charges: 'الرسوم',
  Quantity: 'الكمية',
  'Gross amount': 'المبلغ الإجمالي',
  'Line totals of active items (quantity times unit price).': 'مجموع البنود النشطة (الكمية × سعر الوحدة).',
  'Unpriced items': 'بنود بدون سعر',
  'Fee overrides': 'تعديلات يدوية على السعر',
  'Voided items': 'بنود ملغاة',
  'Voided amount': 'المبلغ الملغى',
  Bookings: 'الحجوزات',
  "Bookings by status, type, department, doctor or time (use relativePeriod Today for today's bookings), with the no-show rate.":
    'الحجوزات حسب الحالة أو النوع أو القسم أو الطبيب أو الوقت، مع نسبة عدم الحضور. لحجوزات اليوم اختر الفترة «اليوم».',
  'Scheduled start of the booking.': 'التواريخ حسب موعد بدء الحجز.',
  Department: 'القسم',
  Doctor: 'الطبيب',
  'Service (specialty)': 'الخدمة (التخصص)',
  'Booking status': 'حالة الحجز',
  'Booking type': 'نوع الحجز',
  'Payment method': 'طريقة الدفع',
  'Distinct patients': 'عدد المرضى',
  Completed: 'مكتملة',
  Cancelled: 'ملغاة',
  'No-shows': 'لم يحضر',
  'Walk-ins': 'حضور مباشر',
  'Online bookings': 'حجوزات أونلاين',
  'No-show rate %': 'نسبة عدم الحضور %',
  'No-shows divided by bookings whose patient was expected (checked in, completed or no-show).':
    'عدد من لم يحضروا مقسومًا على الحجوزات التي كان المريض متوقعًا فيها (سجّل حضوره أو اكتملت أو لم يحضر).',
  'Cash drawer closings': 'إقفالات الخزينة',
  'Closed reception cash drawer shifts: opening balance, cash and other collections, desk refunds, expected and counted cash, and the variance.':
    'ورديات خزينة الاستقبال المقفلة: الرصيد الافتتاحي، التحصيل النقدي وغيره، المرتجعات من الشباك، النقدية المتوقعة والمعدودة، والفرق.',
  'Closing time of the shift.': 'التواريخ حسب وقت إقفال الوردية.',
  Cashier: 'أمين الخزينة',
  Shifts: 'الورديات',
  'Opening balance': 'الرصيد الافتتاحي',
  'Cash collected': 'المحصَّل نقدًا',
  'Card and POS collected': 'المحصَّل بالبطاقة',
  'Cash refunded at the desk': 'المرتجع نقدًا من الشباك',
  'Expected cash': 'النقدية المتوقعة',
  'Counted cash': 'النقدية المعدودة',
  Variance: 'الفرق',
  'Counted minus expected cash; negative means cash is missing.': 'المعدود ناقص المتوقع؛ القيمة السالبة تعني عجزًا في النقدية.',
  'Shifts with a variance': 'ورديات بها فرق',
  'Patient feedback': 'آراء المرضى',
  'Post-visit ratings (1 to 5) by branch, department or doctor. Comments are read in the feedback list, never in reports; no patient identity.':
    'تقييمات ما بعد الزيارة (من 1 إلى 5) حسب الفرع أو القسم أو الطبيب. التعليقات تُقرأ في صفحة الآراء فقط، ولا تظهر هوية المريض.',
  'Time the feedback was submitted.': 'التواريخ حسب وقت إرسال التقييم.',
  Responses: 'عدد التقييمات',
  'Average rating': 'متوسط التقييم',
  'Ratings of 1 or 2': 'تقييمات 1 أو 2',
  'Bookings marked as no-show.': 'حجوزات سُجِّلت «لم يحضر».',
  Refunds: 'المرتجعات',
  'Refunds at the desk and online: completed refunds (count and amount) and refunds still waiting for approval or the gateway.':
    'المرتجعات من الشباك وأونلاين: المكتملة (العدد والمبلغ) والتي ما زالت تنتظر الموافقة أو بوابة الدفع.',
  'Cancellation time of the booking (a refund always follows the cancellation that triggered it).':
    'التواريخ حسب وقت إلغاء الحجز (الاسترداد يتبع دائمًا الإلغاء الذي سببه).',
  'Refund channel': 'قناة الاسترداد',
  'Refund state': 'حالة الاسترداد',
  'Completed refunds': 'مرتجعات مكتملة',
  'Refunded amount': 'المبلغ المسترد',
  'Pending refunds': 'مرتجعات معلقة',
  'Pending amount': 'المبلغ المعلق',
  'Research analytics': 'تحليلات بحثية',
  'De-identified booking counts by specialty, booking type, status or month. No revenue; groups under the minimum number of distinct patients are hidden with complementary suppression, a group with any small month is hidden, and the range is widened to whole months.':
    'أعداد الحجوزات بدون بيانات تعريف المرضى، حسب التخصص أو نوع الحجز أو الحالة أو الشهر. لا تشمل الإيرادات. تُخفى المجموعات الأقل من الحد الأدنى للمرضى حفاظًا على الخصوصية، وتُوسَّع الفترة لأشهر كاملة.',
  'Scheduled start of the booking; the range is widened to whole local months.': 'التواريخ حسب موعد بدء الحجز، وتُوسَّع الفترة لأشهر كاملة.',
  Revenue: 'الإيرادات',
  'Booking revenue (cash basis) by any dimension: gross fees received, discount, tax, refunds and net.':
    'إيرادات الحجوزات (أساس نقدي): الرسوم المحصلة، الخصم، الضريبة، المرتجعات، والصافي.',
  'Payment time for fees received; cancellation time for refunds.': 'التواريخ حسب وقت الدفع للرسوم، ووقت الإلغاء للمرتجعات.',
  Payments: 'المدفوعات',
  Gross: 'الإجمالي',
  'Booking fees received.': 'رسوم الحجز المحصلة.',
  Discount: 'الخصم',
  'Always zero until price lists exist.': 'صفر دائمًا حتى تُضاف قوائم الأسعار.',
  Tax: 'الضريبة',
  'Always zero until the Accounting module exists.': 'صفر دائمًا حتى يُفعَّل نظام المحاسبة.',
  'Completed refunds.': 'المرتجعات المكتملة.',
  Net: 'الصافي',
  'Gross minus discount minus refunds.': 'الإجمالي ناقص الخصم ناقص المرتجعات.',
  'Schedule utilization and slot fill rate': 'استغلال المواعيد ونسبة الإشغال',
  'Slots published, booked, held and still available, the fill rate, and slots whose booking was completed.':
    'المواعيد المنشورة والمحجوزة والمعلقة والمتاحة، ونسبة الإشغال، والمواعيد التي اكتمل حجزها.',
  'Slot start time; slot states are the current ones.': 'التواريخ حسب بداية الموعد؛ الحالات هي الحالية.',
  'Slots published': 'مواعيد منشورة',
  Booked: 'محجوزة',
  'Held (awaiting payment)': 'معلقة (في انتظار الدفع)',
  Available: 'متاحة',
  'Completed visits': 'زيارات مكتملة',
  'Fill rate %': 'نسبة الإشغال %',
  'Booked slots divided by published slots.': 'المواعيد المحجوزة مقسومة على المنشورة.',
  'Top diagnoses': 'أكثر التشخيصات',
  'Completed visits per ICD-10 code. Groups under the minimum number of distinct patients are hidden, a code is hidden for a period when any month in it is hidden, totals cover the shown groups only, no patient rows are returned, and every read is audited.':
    'الزيارات المكتملة لكل رمز ICD-10. تُخفى المجموعات الأقل من الحد الأدنى للمرضى، والإجماليات تشمل المعروض فقط، ولا تظهر بيانات أي مريض، وكل قراءة مسجلة.',
  'Completion time of the visit; the range is widened to whole calendar months.': 'التواريخ حسب وقت اكتمال الزيارة، وتُوسَّع الفترة لأشهر كاملة.',
  'ICD-10 code': 'رمز ICD-10',
  'Top services': 'أكثر الخدمات',
  'Completed visits and fees per service (specialty), department or doctor, largest first.':
    'الزيارات المكتملة والرسوم لكل خدمة (تخصص) أو قسم أو طبيب، من الأكبر للأصغر.',
  'Scheduled start of the completed booking.': 'التواريخ حسب موعد الحجز المكتمل.',
  'Fees collected': 'الرسوم المحصلة',
  'Average wait time': 'متوسط وقت الانتظار',
  "Minutes from the patient's arrival (check-in or walk-in registration) to the first call-in from the queue. Visits whose patient was never called in through the queue (and visits from before call-in existed) use the time the visit was recorded.":
    'الدقائق من وصول المريض (تسجيل الحضور أو التسجيل المباشر) حتى أول نداء من غرفة الانتظار. إن لم يُنادَ المريض من الطابور يُحسب حتى وقت تسجيل الزيارة.',
  'Time the visit was recorded.': 'التواريخ حسب وقت تسجيل الزيارة.',
  Visits: 'الزيارات',
  'Called in from the queue': 'نودي من غرفة الانتظار',
  'Visits whose wait ends at the recorded call-in; the others end at the visit record.': 'زيارات ينتهي انتظارها عند النداء؛ والباقي عند تسجيل الزيارة.',
  'Average wait (minutes)': 'متوسط الانتظار (دقيقة)',
  'Longest wait (minutes)': 'أطول انتظار (دقيقة)',
  'Walk-in bookings registered at the desk.': 'حجوزات الحضور المباشر المسجلة في الاستقبال.',
  'Branch activity': 'نشاط الفروع',
  'Staff sessions per branch: sessions, staff signed in, open sessions and signed-in hours (open sessions count up to now).':
    'جلسات الموظفين لكل فرع: عدد الجلسات، الموظفون المسجلون، الجلسات المفتوحة، وساعات الدخول.',
  'Sign-in time of the session.': 'التواريخ حسب وقت تسجيل الدخول.',
  'Staff member': 'الموظف',
  Role: 'الدور',
  'Branch source': 'مصدر الفرع',
  Sessions: 'الجلسات',
  'Staff signed in': 'موظفون سجلوا الدخول',
  'Open sessions': 'جلسات مفتوحة',
  'Signed-in hours': 'ساعات الدخول',
  'My patients': 'مرضاي',
  'The calling doctor\'s completed visits and distinct patients, by day or any other grain.': 'زياراتك المكتملة وعدد مرضاك، حسب اليوم أو أي فترة أخرى.',
  'Completion time of the visit.': 'التواريخ حسب وقت اكتمال الزيارة.',
  'Tenant churn': 'تسرب المؤسسات',
  'Logo and revenue churn per calendar month: tenants subscribed at the start of the month, tenants whose access ended in the month and was not renewed within Console:ChurnAfterDays, and their monthly income.':
    'التسرب الشهري في عدد المؤسسات والإيراد: المشتركون في بداية الشهر، ومن انتهى اشتراكهم ولم يجددوا، ودخلهم الشهري.',
  'Calendar months in Reporting:TimeZone.': 'أشهر تقويمية حسب المنطقة الزمنية للتقارير.',
  'Subscribed at start': 'مشتركون في البداية',
  Churned: 'تسربوا',
  'Logo churn %': 'نسبة تسرب المؤسسات %',
  'Churned divided by subscribed at start.': 'المتسربون مقسومون على المشتركين في البداية.',
  'Monthly income at start': 'الدخل الشهري في البداية',
  'Churned monthly income': 'الدخل الشهري المفقود',
  'Revenue churn %': 'نسبة تسرب الإيراد %',
  'Churned monthly income divided by monthly income at start.': 'الدخل المفقود مقسومًا على الدخل في البداية.',
  'Commission revenue': 'إيراد العمولات',
  'Consultation earnings, refunds and the platform commission from the consultant ledger, by month or consultant.':
    'أرباح الاستشارات والمرتجعات وعمولة المنصة من دفتر الاستشاريين، حسب الشهر أو الاستشاري.',
  'Time the ledger entry was written.': 'التواريخ حسب وقت تسجيل القيد.',
  Consultant: 'الاستشاري',
  'Consultations paid': 'استشارات مدفوعة',
  'Gross earnings': 'إجمالي الأرباح',
  'Commission (net of reversals)': 'العمولة (بعد العكوسات)',
  'Consultant payouts': 'مدفوعات الاستشاريين',
  'Weekly consultant payouts by status, method, consultant or time.': 'المدفوعات الأسبوعية للاستشاريين حسب الحالة أو الطريقة أو الاستشاري أو الوقت.',
  'Time the payout was claimed.': 'التواريخ حسب وقت طلب الصرف.',
  'Payout status': 'حالة الصرف',
  'Payout method': 'طريقة الصرف',
  Payouts: 'المدفوعات',
  Amount: 'المبلغ',
  'Subscription revenue': 'إيراد الاشتراكات',
  'Recorded subscription payments (cash basis) by month, tenant, module, billing period or payment method: list price (gross), discount, tax and the agreed amount received (net). Voided payments are excluded.':
    'مدفوعات الاشتراكات المسجلة (أساس نقدي) حسب الشهر أو المؤسسة أو الوحدة أو فترة الفوترة أو طريقة الدفع: سعر القائمة، الخصم، الضريبة، والمبلغ المحصل. المدفوعات الملغاة مستبعدة.',
  'Time the payment was received.': 'التواريخ حسب وقت استلام الدفعة.',
  Tenant: 'المؤسسة',
  Module: 'الوحدة',
  'Billing period': 'فترة الفوترة',
  'Tenant type': 'نوع المؤسسة',
  'Gross (list price)': 'الإجمالي (سعر القائمة)',
  'Net (agreed amount received)': 'الصافي (المبلغ المحصل)',
  'Usage per tenant': 'الاستخدام لكل مؤسسة',
  'Daily usage snapshot totals per tenant: sign-ins, bookings created, visits and consultations completed, peak active staff and storage. Counts only, with no patient, doctor or clinical dimension.':
    'إجماليات الاستخدام اليومي لكل مؤسسة: تسجيلات الدخول، الحجوزات، الزيارات والاستشارات المكتملة، أعلى عدد موظفين نشطين، والتخزين. أعداد فقط بدون بيانات مرضى.',
  'Snapshot day (the snapshot counts whole UTC days).': 'يوم اللقطة (أيام كاملة بتوقيت UTC).',
  'Sign-ins': 'تسجيلات الدخول',
  'Bookings created': 'حجوزات أُنشئت',
  'Visits completed': 'زيارات مكتملة',
  'Consultations completed': 'استشارات مكتملة',
  'Peak active staff': 'أعلى عدد موظفين نشطين',
  'Peak storage (bytes)': 'أعلى تخزين (بايت)',
};

/** Arabic for a catalog text when the UI is Arabic; the text unchanged otherwise. */
export function reportText(text: string, language: string): string;
export function reportText(text: string | null | undefined, language: string): string | null | undefined;
export function reportText(text: string | null | undefined, language: string) {
  if (!text || !language.startsWith('ar')) return text;
  return REPORT_TEXT_AR[text] ?? text;
}

type Labelled = { label: string; definition?: string | null };
const col = <T extends Labelled>(c: T, lang: string): T => ({ ...c, label: reportText(c.label, lang), definition: reportText(c.definition, lang) ?? null });

/** The catalog with its titles, descriptions and column names in the UI language. */
export function localizeCatalog<C extends { reports: R[] }, R extends { title: string; description: string; dateBasis: string; dimensions: Labelled[]; measures: Labelled[]; filters: Labelled[] }>(catalog: C, lang: string): C {
  if (!lang.startsWith('ar')) return catalog;
  return {
    ...catalog,
    reports: catalog.reports.map((r) => ({
      ...r,
      title: reportText(r.title, lang),
      description: reportText(r.description, lang),
      dateBasis: reportText(r.dateBasis, lang).replace(/^التواريخ حسب /, ''),
      dimensions: r.dimensions.map((d) => col(d, lang)),
      measures: r.measures.map((m) => col(m, lang)),
      filters: r.filters.map((f) => col(f, lang)),
    })),
  };
}

/** A run result with its title and column names in the UI language. */
export function localizeRun<X extends { title: string; dimensions: Labelled[]; measures: Labelled[] }>(run: X, lang: string): X {
  if (!lang.startsWith('ar')) return run;
  return { ...run, title: reportText(run.title, lang), dimensions: run.dimensions.map((d) => col(d, lang)), measures: run.measures.map((m) => col(m, lang)) };
}
