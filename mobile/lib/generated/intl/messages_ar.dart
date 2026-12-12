// DO NOT EDIT. This is code generated via package:intl/generate_localized.dart
// This is a library that provides messages for a ar locale. All the
// messages from the main program should be duplicated here with the same
// function name.

// Ignore issues from commonly used lints in this file.
// ignore_for_file:unnecessary_brace_in_string_interps, unnecessary_new
// ignore_for_file:prefer_single_quotes,comment_references, directives_ordering
// ignore_for_file:annotate_overrides,prefer_generic_function_type_aliases
// ignore_for_file:unused_import, file_names, avoid_escaping_inner_quotes
// ignore_for_file:unnecessary_string_interpolations, unnecessary_string_escapes

import 'package:intl/intl.dart';
import 'package:intl/message_lookup_by_library.dart';

final messages = new MessageLookup();

typedef String MessageIfAbsent(String messageStr, List<dynamic> args);

class MessageLookup extends MessageLookupByLibrary {
  String get localeName => 'ar';

  static String m0(count) =>
      "${Intl.plural(count, zero: '0 عناصر', one: 'عنصر واحد', two: 'عنصران', few: '${count} عناصر', other: '${count} عنصر')}";

  static String m1(date) => "آخر تحديث ${date}";

  static String m2(count) => "+${count} أخرى";

  static String m3(current, total) => "الخطوة ${current} من ${total}";

  static String m4(date) => "آخر تحديث ${date}";

  static String m5(age) => "${age} سنة";

  static String m6(count) => "قائمة الأدوية الحالية (${count})";

  static String m7(count) => "قائمة الحساسية (${count})";

  static String m8(count) => "قائمة الأمراض المزمنة (${count})";

  static String m9(count) => "قائمة العمليات الجراحية (${count})";

  static String m10(shown, total) => "عرض ${shown} من ${total} صيدلي";

  static String m11(date) => "تم اعتماد البيانات في ${date}";

  final messages = _notInlinedMessages(_notInlinedMessages);
  static Map<String, Function> _notInlinedMessages(_) => <String, Function>{
    "accountDetailsSubtitle": MessageLookupByLibrary.simpleMessage(
      "بيانات الحساب",
    ),
    "accountSectionTitle": MessageLookupByLibrary.simpleMessage("1 · الحساب"),
    "activeHerbalPrescriptionsSubtitle": MessageLookupByLibrary.simpleMessage(
      "الوصفات العشبية الموصوفة من الصيدلي",
    ),
    "activeHerbalPrescriptionsTitle": MessageLookupByLibrary.simpleMessage(
      "الوصفات العشبية الحالية",
    ),
    "activeMedicationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "الأدوية التي تتناولها بانتظام",
    ),
    "activeMedicationsTitle": MessageLookupByLibrary.simpleMessage(
      "الأدوية الحالية",
    ),
    "addAction": MessageLookupByLibrary.simpleMessage("إضافة"),
    "addActiveMedicationHint": MessageLookupByLibrary.simpleMessage(
      "مثلاً: ميتفورمين 500 مجم",
    ),
    "addActiveMedicationLabel": MessageLookupByLibrary.simpleMessage(
      "أضف دواءً حالياً",
    ),
    "addAllergyHint": MessageLookupByLibrary.simpleMessage(
      "مثلاً: الأسبرين، المأكولات البحرية",
    ),
    "addAllergyLabel": MessageLookupByLibrary.simpleMessage("أضف حساسية"),
    "addChronicConditionHint": MessageLookupByLibrary.simpleMessage(
      "مثلاً: السكري من النوع الثاني",
    ),
    "addChronicConditionLabel": MessageLookupByLibrary.simpleMessage(
      "أضف مرضاً مزمناً",
    ),
    "addMajorSurgeryHint": MessageLookupByLibrary.simpleMessage(
      "مثلاً: استئصال الزائدة الدودية",
    ),
    "addMajorSurgeryLabel": MessageLookupByLibrary.simpleMessage(
      "أضف عملية جراحية",
    ),
    "addedByPharmacistNote": MessageLookupByLibrary.simpleMessage(
      "يضيفها الصيدلي بعد إصدار وصفة",
    ),
    "allergiesSubtitle": MessageLookupByLibrary.simpleMessage(
      "حساسية الأدوية والأطعمة والأعشاب",
    ),
    "allergiesTitle": MessageLookupByLibrary.simpleMessage("الحساسية"),
    "alreadyHaveAccount": MessageLookupByLibrary.simpleMessage(
      "لديك حساب بالفعل؟",
    ),
    "appName": MessageLookupByLibrary.simpleMessage("شفاء"),
    "appNameSecondary": MessageLookupByLibrary.simpleMessage("Shifa"),
    "backButton": MessageLookupByLibrary.simpleMessage("رجوع"),
    "bloodLabel": MessageLookupByLibrary.simpleMessage("فصيلة الدم"),
    "bloodTypeLabel": MessageLookupByLibrary.simpleMessage("فصيلة الدم"),
    "cancelAction": MessageLookupByLibrary.simpleMessage("إلغاء"),
    "categoryDetailHelperNote": MessageLookupByLibrary.simpleMessage(
      "حدّث هذه القائمة باستمرار ليتمكّن الصيدلي من مراجعة كل توصية في ضوئها.",
    ),
    "changesSavedSuccess": MessageLookupByLibrary.simpleMessage(
      "تم حفظ التعديلات بنجاح",
    ),
    "chatMockupActiveStatus": MessageLookupByLibrary.simpleMessage(
      "محادثة نشطة",
    ),
    "chatMockupIncomingCallSubtitle": MessageLookupByLibrary.simpleMessage(
      "د. مريم تتصل بك...",
    ),
    "chatMockupIncomingCallTitle": MessageLookupByLibrary.simpleMessage(
      "مكالمة فيديو واردة",
    ),
    "chatMockupJoinAction": MessageLookupByLibrary.simpleMessage("انضمام"),
    "chatMockupPaidStatus": MessageLookupByLibrary.simpleMessage("تم الدفع"),
    "chatMockupPatientMessage": MessageLookupByLibrary.simpleMessage(
      "أعاني من صعوبة في النوم منذ أسبوعين تقريبًا.",
    ),
    "chatMockupPaymentBanner": MessageLookupByLibrary.simpleMessage(
      "تم الدفع · فُتحت المحادثة",
    ),
    "chatMockupPharmacistInitials": MessageLookupByLibrary.simpleMessage("م"),
    "chatMockupPharmacistMessage": MessageLookupByLibrary.simpleMessage(
      "شكرًا لمشاركتك. هل تتناول أي أدوية حاليًا؟",
    ),
    "chatMockupPharmacistName": MessageLookupByLibrary.simpleMessage(
      "د. مريم عادل",
    ),
    "chooseLanguageHintAr": MessageLookupByLibrary.simpleMessage(
      "يمكنك تغيير اللغة لاحقًا من الإعدادات",
    ),
    "chooseLanguageHintEn": MessageLookupByLibrary.simpleMessage(
      "You can change it later in Settings",
    ),
    "chooseLanguageTitleAr": MessageLookupByLibrary.simpleMessage("اختر لغتك"),
    "chooseLanguageTitleEn": MessageLookupByLibrary.simpleMessage(
      "Choose your language",
    ),
    "chronicConditionsSubtitle": MessageLookupByLibrary.simpleMessage(
      "الحالات المزمنة مثل السكري أو ارتفاع الضغط",
    ),
    "chronicConditionsTitle": MessageLookupByLibrary.simpleMessage(
      "الأمراض المزمنة",
    ),
    "clinicalBasicsSection": MessageLookupByLibrary.simpleMessage(
      "البيانات الصحية الأساسية",
    ),
    "clinicalBasicsSubtitle": MessageLookupByLibrary.simpleMessage(
      "تساعد الصيدلي على تقديم المشورة بأمان",
    ),
    "clinicalBasicsTitle": MessageLookupByLibrary.simpleMessage(
      "البيانات الطبية الأساسية",
    ),
    "clinicalInfoBanner": MessageLookupByLibrary.simpleMessage(
      "يمكنك إضافة الحساسية والأمراض المزمنة والأدوية لاحقاً في ملخصك الصحي.",
    ),
    "clinicalSectionTitle": MessageLookupByLibrary.simpleMessage(
      "3 · البيانات الصحية",
    ),
    "clinicalSummaryPrivacyNotice": MessageLookupByLibrary.simpleMessage(
      "لا يطّلع الصيدلي على هذا الملخص إلا إذا وافقت على مشاركته عند طلب استشارة.",
    ),
    "clinicalSummaryTitle": MessageLookupByLibrary.simpleMessage(
      "الملخص الصحي",
    ),
    "cmUnit": MessageLookupByLibrary.simpleMessage("سم"),
    "confirmPasswordLabel": MessageLookupByLibrary.simpleMessage(
      "تأكيد كلمة المرور",
    ),
    "confirmPasswordRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى تأكيد كلمة المرور",
    ),
    "contactNameHint": MessageLookupByLibrary.simpleMessage("مثال: أحمد مصطفى"),
    "contactNameLabel": MessageLookupByLibrary.simpleMessage("اسم جهة الاتصال"),
    "contactPhoneLabel": MessageLookupByLibrary.simpleMessage(
      "هاتف جهة الاتصال",
    ),
    "continueButton": MessageLookupByLibrary.simpleMessage("متابعة"),
    "continueToReviewButton": MessageLookupByLibrary.simpleMessage(
      "المتابعة للمراجعة",
    ),
    "couldntCreateAccountSubtitle": MessageLookupByLibrary.simpleMessage(
      "تم حفظ باقي بياناتك. صحح الحقل المحدد ثم تابع للمراجعة.",
    ),
    "couldntCreateAccountTitle": MessageLookupByLibrary.simpleMessage(
      "لم نتمكن من إنشاء حسابك",
    ),
    "createAccount": MessageLookupByLibrary.simpleMessage("إنشاء حساب"),
    "createAccountButton": MessageLookupByLibrary.simpleMessage("إنشاء حساب"),
    "createAccountTitle": MessageLookupByLibrary.simpleMessage("إنشاء حسابك"),
    "createPasswordHint": MessageLookupByLibrary.simpleMessage(
      "أنشئ كلمة مرور",
    ),
    "dateOfBirthHint": MessageLookupByLibrary.simpleMessage("يوم / شهر / سنة"),
    "dateOfBirthLabel": MessageLookupByLibrary.simpleMessage("تاريخ الميلاد"),
    "dateOfBirthRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى اختيار تاريخ الميلاد",
    ),
    "dontKnowBloodType": MessageLookupByLibrary.simpleMessage(
      "لا أعرف فصيلة دمي",
    ),
    "editAction": MessageLookupByLibrary.simpleMessage("تعديل"),
    "editActiveMedications": MessageLookupByLibrary.simpleMessage(
      "تعديل الأدوية الحالية",
    ),
    "editActiveMedicationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "الأدوية التي تتناولها بانتظام، كل دواء على حدة",
    ),
    "editAllergies": MessageLookupByLibrary.simpleMessage("تعديل الحساسية"),
    "editAllergiesSubtitle": MessageLookupByLibrary.simpleMessage(
      "حساسية الأدوية والأطعمة والأعشاب، كل واحدة على حدة",
    ),
    "editButton": MessageLookupByLibrary.simpleMessage("تعديل"),
    "editChronicConditions": MessageLookupByLibrary.simpleMessage(
      "تعديل الأمراض المزمنة",
    ),
    "editChronicConditionsSubtitle": MessageLookupByLibrary.simpleMessage(
      "الحالات المزمنة مثل السكري أو الضغط، كل واحدة على حدة",
    ),
    "editInputHelper": MessageLookupByLibrary.simpleMessage(
      "اكتبها كما تقولها للصيدلي، بالعربية أو الإنجليزية.",
    ),
    "editItemDialogTitle": MessageLookupByLibrary.simpleMessage("تعديل العنصر"),
    "editMajorSurgeries": MessageLookupByLibrary.simpleMessage(
      "تعديل العمليات الجراحية",
    ),
    "editMajorSurgeriesSubtitle": MessageLookupByLibrary.simpleMessage(
      "العمليات الجراحية السابقة، كل عملية على حدة",
    ),
    "editPrivacyNotice": MessageLookupByLibrary.simpleMessage(
      "لا يطّلع على ملخصك الصحي إلا الصيدلي الذي توافق على مشاركته معه.",
    ),
    "emailHint": MessageLookupByLibrary.simpleMessage("name@example.com"),
    "emailLabel": MessageLookupByLibrary.simpleMessage("البريد الإلكتروني"),
    "emailOrPhoneHint": MessageLookupByLibrary.simpleMessage(
      "name@example.com",
    ),
    "emailOrPhoneLabel": MessageLookupByLibrary.simpleMessage(
      "البريد الإلكتروني أو رقم الهاتف",
    ),
    "emailOrPhoneLtrHelper": MessageLookupByLibrary.simpleMessage(
      "يُكتب البريد ورقم الهاتف من اليسار إلى اليمين.",
    ),
    "emailOrPhoneRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال البريد الإلكتروني أو رقم الهاتف",
    ),
    "emailRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال البريد الإلكتروني",
    ),
    "emergencyContactNameHint": MessageLookupByLibrary.simpleMessage(
      "أحمد مصطفى",
    ),
    "emergencyContactNameLabel": MessageLookupByLibrary.simpleMessage(
      "اسم جهة الاتصال",
    ),
    "emergencyContactPhoneHint": MessageLookupByLibrary.simpleMessage(
      "+20 108 765 4321",
    ),
    "emergencyContactPhoneLabel": MessageLookupByLibrary.simpleMessage(
      "هاتف جهة الاتصال",
    ),
    "emergencyContactSection": MessageLookupByLibrary.simpleMessage(
      "جهة اتصال للطوارئ",
    ),
    "emergencyContactSubtitle": MessageLookupByLibrary.simpleMessage(
      "ثم راجع بياناتك وأنشئ حسابك",
    ),
    "emergencyContactTitle": MessageLookupByLibrary.simpleMessage(
      "جهة اتصال الطوارئ",
    ),
    "femaleOption": MessageLookupByLibrary.simpleMessage("أنثى"),
    "fullNameHint": MessageLookupByLibrary.simpleMessage(
      "اسمك الكامل بالعربية أو الإنجليزية",
    ),
    "fullNameLabel": MessageLookupByLibrary.simpleMessage("الاسم الكامل"),
    "fullNameRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال الاسم الكامل",
    ),
    "genderLabel": MessageLookupByLibrary.simpleMessage("النوع"),
    "genderRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى اختيار النوع",
    ),
    "heightHint": MessageLookupByLibrary.simpleMessage("0"),
    "heightLabel": MessageLookupByLibrary.simpleMessage("الطول"),
    "herbalDetailReadOnlyNote": MessageLookupByLibrary.simpleMessage(
      "تُدار هذه القائمة بواسطة الصيدلي بعد الاستشارة ولا يمكن تعديلها مباشرة.",
    ),
    "invalidEmailError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال بريد إلكتروني صحيح",
    ),
    "invalidNationalIdError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال رقم قومي صحيح مكون من 14 رقماً",
    ),
    "invalidNumberError": MessageLookupByLibrary.simpleMessage("رقم غير صحيح"),
    "invalidPhoneError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال رقم هاتف صحيح",
    ),
    "isThisYourAccount": MessageLookupByLibrary.simpleMessage("هل هذا حسابك؟"),
    "itemsCount": m0,
    "kgUnit": MessageLookupByLibrary.simpleMessage("كجم"),
    "languageArabicOption": MessageLookupByLibrary.simpleMessage("العربية"),
    "languageEnglishOption": MessageLookupByLibrary.simpleMessage("English"),
    "lastUpdatedAt": m1,
    "logInAction": MessageLookupByLibrary.simpleMessage("تسجيل الدخول"),
    "loginButton": MessageLookupByLibrary.simpleMessage("تسجيل الدخول"),
    "loginErrorDescription": MessageLookupByLibrary.simpleMessage(
      "البريد الإلكتروني أو رقم الهاتف أو كلمة المرور غير صحيحة. تحقّق منها وحاول مرة أخرى.",
    ),
    "loginErrorTitle": MessageLookupByLibrary.simpleMessage(
      "تعذّر تسجيل الدخول",
    ),
    "loginWelcomeSubtitle": MessageLookupByLibrary.simpleMessage(
      "سجّل الدخول لمتابعة استشاراتك وإدارة ملخصك الصحي.",
    ),
    "loginWelcomeTitle": MessageLookupByLibrary.simpleMessage("مرحبًا بعودتك"),
    "majorSurgeriesSubtitle": MessageLookupByLibrary.simpleMessage(
      "العمليات الجراحية السابقة",
    ),
    "majorSurgeriesTitle": MessageLookupByLibrary.simpleMessage(
      "العمليات الجراحية الكبرى",
    ),
    "maleOption": MessageLookupByLibrary.simpleMessage("ذكر"),
    "moreItemsCount": m2,
    "nationalIdHint": MessageLookupByLibrary.simpleMessage(
      "مثال: 29801011234568",
    ),
    "nationalIdLabel": MessageLookupByLibrary.simpleMessage("الرقم القومي"),
    "nationalIdRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال الرقم القومي",
    ),
    "navConsultations": MessageLookupByLibrary.simpleMessage("الاستشارات"),
    "navHome": MessageLookupByLibrary.simpleMessage("الرئيسية"),
    "navPharmacists": MessageLookupByLibrary.simpleMessage("الصيادلة"),
    "navProfile": MessageLookupByLibrary.simpleMessage("حسابي"),
    "newBadge": MessageLookupByLibrary.simpleMessage("جديد"),
    "newToShifa": MessageLookupByLibrary.simpleMessage("جديد على شفاء؟ "),
    "noItemsInCategory": MessageLookupByLibrary.simpleMessage(
      "لا توجد عناصر مسجلة في هذا القسم حتى الآن.",
    ),
    "notProvided": MessageLookupByLibrary.simpleMessage("غير محدد"),
    "notUpdatedYet": MessageLookupByLibrary.simpleMessage("لم يُحدَّث بعد"),
    "nothingRecorded": MessageLookupByLibrary.simpleMessage("لا شيء مسجّل"),
    "nothingRecordedYetSubtitle": MessageLookupByLibrary.simpleMessage(
      "أضف الحساسية والأمراض والأدوية والعمليات السابقة ليقدّم لك الصيدلي نصيحة آمنة.",
    ),
    "nothingRecordedYetTitle": MessageLookupByLibrary.simpleMessage(
      "لم تُسجَّل أي معلومات بعد",
    ),
    "onboardingAlreadyHaveAccount": MessageLookupByLibrary.simpleMessage(
      "لديّ حساب بالفعل",
    ),
    "onboardingCreateAccount": MessageLookupByLibrary.simpleMessage(
      "إنشاء حساب",
    ),
    "onboardingNext": MessageLookupByLibrary.simpleMessage("التالي"),
    "onboardingSignIn": MessageLookupByLibrary.simpleMessage("تسجيل الدخول"),
    "onboardingSkip": MessageLookupByLibrary.simpleMessage("تخطي"),
    "onboardingStep1Description": MessageLookupByLibrary.simpleMessage(
      "تصفّح صيادلة الصيدلة الإكلينيكية والطب العشبي، واعرف المتاح منهم الآن وتكلفة الاستشارة.",
    ),
    "onboardingStep1Title": MessageLookupByLibrary.simpleMessage(
      "اعثر على صيدلي موثّق",
    ),
    "onboardingStep2Description": MessageLookupByLibrary.simpleMessage(
      "صِف أعراضك وادفع فقط بعد قبول الصيدلي لطلبك. ثم تحدّث معه مباشرة، وانضم لمكالمة الفيديو عندما يبدأها.",
    ),
    "onboardingStep2Title": MessageLookupByLibrary.simpleMessage(
      "استشارة بالمحادثة أو الفيديو",
    ),
    "onboardingStep3Description": MessageLookupByLibrary.simpleMessage(
      "حدّث الحساسية والأمراض والأدوية أولًا بأول، وأنت من يقرر متى يطّلع عليها الصيدلي.",
    ),
    "onboardingStep3Title": MessageLookupByLibrary.simpleMessage(
      "وصفتك وصحتك في مكان\nواحد",
    ),
    "openClinicalSummarySubtitle": MessageLookupByLibrary.simpleMessage(
      "الحساسية والأمراض والأدوية وغيرها",
    ),
    "openClinicalSummaryTitle": MessageLookupByLibrary.simpleMessage(
      "فتح الملخص الصحي",
    ),
    "passwordHint": MessageLookupByLibrary.simpleMessage("••••••••"),
    "passwordLabel": MessageLookupByLibrary.simpleMessage("كلمة المرور"),
    "passwordLengthError": MessageLookupByLibrary.simpleMessage(
      "يجب أن تكون كلمة المرور 8 أحرف على الأقل",
    ),
    "passwordRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال كلمة المرور",
    ),
    "passwordsDoNotMatchError": MessageLookupByLibrary.simpleMessage(
      "كلمتا المرور غير متطابقتين",
    ),
    "patientPortalNotice": MessageLookupByLibrary.simpleMessage(
      "هذا التطبيق مخصص للمرضى. يسجّل الصيادلة الدخول عبر بوابة الويب.",
    ),
    "personalDetailsSubtitle": MessageLookupByLibrary.simpleMessage(
      "كما هي مدونة في بطاقة الرقم القومي",
    ),
    "personalDetailsTitle": MessageLookupByLibrary.simpleMessage(
      "البيانات الشخصية",
    ),
    "personalInformationSection": MessageLookupByLibrary.simpleMessage(
      "البيانات الشخصية",
    ),
    "personalSectionTitle": MessageLookupByLibrary.simpleMessage(
      "2 · البيانات الشخصية",
    ),
    "pharmacistMockupAvailable": MessageLookupByLibrary.simpleMessage("متاح"),
    "pharmacistMockupCurrency": MessageLookupByLibrary.simpleMessage("ج.م"),
    "pharmacistMockupFilterAll": MessageLookupByLibrary.simpleMessage("الكل"),
    "pharmacistMockupFilterClinical": MessageLookupByLibrary.simpleMessage(
      "إكلينيكية",
    ),
    "pharmacistMockupFilterHerbal": MessageLookupByLibrary.simpleMessage(
      "عشبية",
    ),
    "pharmacistMockupInitials1": MessageLookupByLibrary.simpleMessage("م"),
    "pharmacistMockupInitials2": MessageLookupByLibrary.simpleMessage("ي"),
    "pharmacistMockupName1": MessageLookupByLibrary.simpleMessage(
      "د. مريم عادل",
    ),
    "pharmacistMockupName2": MessageLookupByLibrary.simpleMessage(
      "د. يوسف علي",
    ),
    "pharmacistMockupPrice1": MessageLookupByLibrary.simpleMessage("150"),
    "pharmacistMockupPrice2": MessageLookupByLibrary.simpleMessage("120"),
    "pharmacistMockupSearchHint": MessageLookupByLibrary.simpleMessage(
      "ابحث عن صيدلي",
    ),
    "pharmacistMockupSkeletonInitials": MessageLookupByLibrary.simpleMessage(
      "ن",
    ),
    "pharmacistMockupSpecialty1": MessageLookupByLibrary.simpleMessage(
      "الصيدلة الإكلينيكية",
    ),
    "pharmacistMockupSpecialty2": MessageLookupByLibrary.simpleMessage(
      "الطب العشبي والتكميلي",
    ),
    "phoneNumberHint": MessageLookupByLibrary.simpleMessage(
      "⁦+20 10 1234 5678⁩",
    ),
    "phoneNumberLabel": MessageLookupByLibrary.simpleMessage("رقم الهاتف"),
    "phoneRequiredError": MessageLookupByLibrary.simpleMessage(
      "يرجى إدخال رقم الهاتف",
    ),
    "prescriptionMockupAllergies": MessageLookupByLibrary.simpleMessage(
      "الحساسية",
    ),
    "prescriptionMockupClinicalSummary": MessageLookupByLibrary.simpleMessage(
      "الملخص الصحي",
    ),
    "prescriptionMockupCode": MessageLookupByLibrary.simpleMessage(
      "RX-2026-00142",
    ),
    "prescriptionMockupConditions": MessageLookupByLibrary.simpleMessage(
      "الأمراض المزمنة",
    ),
    "prescriptionMockupDose1": MessageLookupByLibrary.simpleMessage(
      "كوب واحد · مرتين يوميًا",
    ),
    "prescriptionMockupDose2": MessageLookupByLibrary.simpleMessage(
      "كوب واحد · قبل النوم",
    ),
    "prescriptionMockupHerb1": MessageLookupByLibrary.simpleMessage("بابونج"),
    "prescriptionMockupHerb2": MessageLookupByLibrary.simpleMessage(
      "بلسم الليمون",
    ),
    "prescriptionMockupMedications": MessageLookupByLibrary.simpleMessage(
      "الأدوية الحالية",
    ),
    "prescriptionMockupPdf": MessageLookupByLibrary.simpleMessage("PDF"),
    "prescriptionMockupShareSummary": MessageLookupByLibrary.simpleMessage(
      "مشاركة ملخصي مع الصيدلي",
    ),
    "prescriptionMockupTitle": MessageLookupByLibrary.simpleMessage(
      "وصفة عشبية",
    ),
    "profileEditUnavailableNotice": MessageLookupByLibrary.simpleMessage(
      "تعديل بيانات الحساب غير متاح في التطبيق حاليًا.",
    ),
    "profileTitle": MessageLookupByLibrary.simpleMessage("حسابي"),
    "reEnterPasswordHint": MessageLookupByLibrary.simpleMessage(
      "أعد كتابة كلمة المرور",
    ),
    "registerInfoBannerPrefix": MessageLookupByLibrary.simpleMessage(
      "لن يُرسل أي شيء حتى تراجع بياناتك وتضغط ",
    ),
    "registerInfoBannerSuffix": MessageLookupByLibrary.simpleMessage(
      " في الخطوة 4.",
    ),
    "reviewYourDetailsTitle": MessageLookupByLibrary.simpleMessage(
      "راجع بياناتك",
    ),
    "saveChangesAction": MessageLookupByLibrary.simpleMessage("حفظ التغييرات"),
    "sectionAccount": MessageLookupByLibrary.simpleMessage("١ · الحساب"),
    "sectionClinical": MessageLookupByLibrary.simpleMessage(
      "٣ · البيانات الطبية",
    ),
    "sectionPersonal": MessageLookupByLibrary.simpleMessage(
      "٢ · البيانات الشخصية",
    ),
    "splashFooterAr": MessageLookupByLibrary.simpleMessage("صيدلية عن بُعد"),
    "splashFooterEn": MessageLookupByLibrary.simpleMessage("TELE-PHARMACY"),
    "splashTagline": MessageLookupByLibrary.simpleMessage(
      "رعاية صيدلانية موثوقة، أينما كنت.",
    ),
    "startWithAllergies": MessageLookupByLibrary.simpleMessage(
      "ابدأ بالحساسية",
    ),
    "stepOfTotal": m3,
    "tapEditToChangeStep": MessageLookupByLibrary.simpleMessage(
      "اضغط على تعديل لتغيير أي خطوة",
    ),
    "tryAgainButton": MessageLookupByLibrary.simpleMessage("حاول مرة أخرى"),
    "updateAction": MessageLookupByLibrary.simpleMessage("تحديث"),
    "updatedAtShort": m4,
    "viewOnlyAddedByPharmacist": MessageLookupByLibrary.simpleMessage(
      "للعرض فقط · يضيفها الصيدلي",
    ),
    "weightHint": MessageLookupByLibrary.simpleMessage("0.0"),
    "weightLabel": MessageLookupByLibrary.simpleMessage("الوزن"),
    "yearsOld": m5,
    "yourActiveMedicationsCount": m6,
    "yourAllergiesCount": m7,
    "yourChronicConditionsCount": m8,
    "yourMajorSurgeriesCount": m9,
    "pharmacistsTitle": MessageLookupByLibrary.simpleMessage(
      "الصيادلة",
    ),
    "pharmacistsSubtitle": MessageLookupByLibrary.simpleMessage(
      "صيادلة موثّقون يمكنك استشارتهم عبر الإنترنت",
    ),
    "pharmacistsFilterAll": MessageLookupByLibrary.simpleMessage(
      "الكل",
    ),
    "pharmacistsFilterClinical": MessageLookupByLibrary.simpleMessage(
      "إكلينيكي",
    ),
    "pharmacistsFilterHerbal": MessageLookupByLibrary.simpleMessage(
      "أعشاب",
    ),
    "specializationClinical": MessageLookupByLibrary.simpleMessage(
      "الصيدلة الإكلينيكية",
    ),
    "specializationHerbal": MessageLookupByLibrary.simpleMessage(
      "الطب العشبي والتكميلي",
    ),
    "pharmacistsEmpty": MessageLookupByLibrary.simpleMessage(
      "لا يوجد صيادلة متاحون الآن",
    ),
    "pharmacistsLoadError": MessageLookupByLibrary.simpleMessage(
      "تعذّر تحميل الصيادلة",
    ),
    "licenseLabel": MessageLookupByLibrary.simpleMessage(
      "الترخيص",
    ),
    "pharmacistAvailableNow": MessageLookupByLibrary.simpleMessage(
      "متاح الآن",
    ),
    "currencyEgp": MessageLookupByLibrary.simpleMessage(
      "جنيه",
    ),
    "pharmacistsShowing": m10,
    "pharmacistsLoadMore": MessageLookupByLibrary.simpleMessage(
      "عرض المزيد",
    ),
    "pharmacistAvailable": MessageLookupByLibrary.simpleMessage(
      "متاح",
    ),
    "pharmacistBusy": MessageLookupByLibrary.simpleMessage(
      "مشغول",
    ),
    "pharmacistNotTakingRequests": MessageLookupByLibrary.simpleMessage(
      "لا يستقبل طلبات جديدة حاليًا. عاود المحاولة لاحقًا.",
    ),
    "pharmacistProfileTitle": MessageLookupByLibrary.simpleMessage(
      "ملف الصيدلي",
    ),
    "consultationFeeLabel": MessageLookupByLibrary.simpleMessage(
      "رسوم الاستشارة",
    ),
    "requestsLabel": MessageLookupByLibrary.simpleMessage(
      "الطلبات",
    ),
    "acceptingNow": MessageLookupByLibrary.simpleMessage(
      "يستقبل الآن",
    ),
    "notAcceptingNow": MessageLookupByLibrary.simpleMessage(
      "لا يستقبل حاليًا",
    ),
    "verifiedPharmacistTitle": MessageLookupByLibrary.simpleMessage(
      "صيدلي موثّق",
    ),
    "credentialsApprovedOn": m11,
    "aboutLabel": MessageLookupByLibrary.simpleMessage(
      "نبذة",
    ),
    "requestConsultationButton": MessageLookupByLibrary.simpleMessage(
      "طلب استشارة",
    ),
    "noPaymentUntilAccepted": MessageLookupByLibrary.simpleMessage(
      "لا دفع حتى يقبل الصيدلي طلبك",
    ),
    "describeSymptomsTitle": MessageLookupByLibrary.simpleMessage(
      "اوصف أعراضك",
    ),
    "describeSymptomsSubtitle": MessageLookupByLibrary.simpleMessage(
      "اكتب للصيدلي ما تشعر به ليتمكن من قبول طلبك.",
    ),
    "symptomsFieldLabel": MessageLookupByLibrary.simpleMessage(
      "الشكوى الرئيسية والأعراض",
    ),
    "symptomsHint": MessageLookupByLibrary.simpleMessage(
      "مثال: صداع منذ 3 أيام يزداد في المساء",
    ),
    "symptomsTooShort": MessageLookupByLibrary.simpleMessage(
      "من فضلك اوصف أعراضك في 10 أحرف على الأقل.",
    ),
    "reviewRequestTitle": MessageLookupByLibrary.simpleMessage(
      "راجع طلبك",
    ),
    "yourSymptomsLabel": MessageLookupByLibrary.simpleMessage(
      "أعراضك",
    ),
    "shareSummaryTitle": MessageLookupByLibrary.simpleMessage(
      "مشاركة ملخصي الصحي",
    ),
    "shareSummarySubtitle": MessageLookupByLibrary.simpleMessage(
      "يتيح للصيدلي الاطلاع على الحساسية والأمراض والأدوية الخاصة بك.",
    ),
    "requestExpiryNote": MessageLookupByLibrary.simpleMessage(
      "ينتهي الطلب خلال 24 ساعة إذا لم يرد الصيدلي.",
    ),
    "sendRequestButton": MessageLookupByLibrary.simpleMessage(
      "إرسال الطلب",
    ),
    "requestSentMessage": MessageLookupByLibrary.simpleMessage(
      "تم إرسال طلبك إلى الصيدلي.",
    ),
    "consultationStatusTitle": MessageLookupByLibrary.simpleMessage(
      "حالة الطلب",
    ),
    "statusPendingTitle": MessageLookupByLibrary.simpleMessage(
      "في انتظار رد الصيدلي",
    ),
    "statusPendingBody": MessageLookupByLibrary.simpleMessage(
      "تم إرسال طلبك. تتحدث هذه الصفحة تلقائيًا عند رد الصيدلي.",
    ),
    "statusAcceptedTitle": MessageLookupByLibrary.simpleMessage(
      "تم قبول طلبك",
    ),
    "statusAcceptedBody": MessageLookupByLibrary.simpleMessage(
      "ادفع رسوم الاستشارة لبدء استشارتك.",
    ),
    "statusRejectedTitle": MessageLookupByLibrary.simpleMessage(
      "تم رفض الطلب",
    ),
    "rejectionReasonLabel": MessageLookupByLibrary.simpleMessage(
      "السبب",
    ),
    "statusExpiredTitle": MessageLookupByLibrary.simpleMessage(
      "انتهت صلاحية الطلب",
    ),
    "statusExpiredBody": MessageLookupByLibrary.simpleMessage(
      "لم يرد الصيدلي في الوقت المحدد. يمكنك إرسال طلب جديد.",
    ),
    "statusPaidTitle": MessageLookupByLibrary.simpleMessage(
      "تم الدفع",
    ),
    "statusPaidBody": MessageLookupByLibrary.simpleMessage(
      "تم استلام الدفع وأصبحت الاستشارة نشطة.",
    ),
    "statusCompletedTitle": MessageLookupByLibrary.simpleMessage(
      "اكتملت الاستشارة",
    ),
    "payNowButton": MessageLookupByLibrary.simpleMessage(
      "ادفع الآن",
    ),
    "backToPharmacistsButton": MessageLookupByLibrary.simpleMessage(
      "العودة إلى الصيادلة",
    ),
    "consultationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "طلباتك واستشاراتك السابقة",
    ),
    "consultationsEmpty": MessageLookupByLibrary.simpleMessage(
      "لا توجد استشارات بعد. اختر صيدليًا للبدء.",
    ),
    "consultationsLoadError": MessageLookupByLibrary.simpleMessage(
      "تعذّر تحميل استشاراتك",
    ),
    "statusLabelPending": MessageLookupByLibrary.simpleMessage(
      "في الانتظار",
    ),
    "statusLabelAccepted": MessageLookupByLibrary.simpleMessage(
      "بانتظار الدفع",
    ),
    "statusLabelActive": MessageLookupByLibrary.simpleMessage(
      "نشطة",
    ),
    "statusLabelCompleted": MessageLookupByLibrary.simpleMessage(
      "مكتملة",
    ),
    "statusLabelRejected": MessageLookupByLibrary.simpleMessage(
      "مرفوضة",
    ),
    "statusLabelExpired": MessageLookupByLibrary.simpleMessage(
      "منتهية",
    ),
    "chatTitle": MessageLookupByLibrary.simpleMessage(
      "محادثة الصيدلي",
    ),
    "chatEmpty": MessageLookupByLibrary.simpleMessage(
      "لا توجد رسائل بعد. ابدأ المحادثة مع الصيدلي.",
    ),
    "chatMessageHint": MessageLookupByLibrary.simpleMessage(
      "اكتب رسالة",
    ),
    "chatConnecting": MessageLookupByLibrary.simpleMessage(
      "جارٍ الاتصال…",
    ),
    "chatReconnecting": MessageLookupByLibrary.simpleMessage(
      "انقطع الاتصال. جارٍ إعادة المحاولة…",
    ),
    "chatReadOnlyNotice": MessageLookupByLibrary.simpleMessage(
      "اكتملت الاستشارة. المحادثة للقراءة فقط.",
    ),
    "chatSendFailed": MessageLookupByLibrary.simpleMessage(
      "تعذّر إرسال الرسالة. حاول مرة أخرى.",
    ),
    "chatLoadError": MessageLookupByLibrary.simpleMessage(
      "تعذّر تحميل المحادثة",
    ),
    "chatAttachTooltip": MessageLookupByLibrary.simpleMessage(
      "إرسال صورة",
    ),
    "chatImageTooLarge": MessageLookupByLibrary.simpleMessage(
      "حجم الصورة أكبر من 5 ميجابايت.",
    ),
    "chatImageUploadFailed": MessageLookupByLibrary.simpleMessage(
      "تعذّر إرسال الصورة. حاول مرة أخرى.",
    ),
    "chatImageLoadFailed": MessageLookupByLibrary.simpleMessage(
      "تعذّر تحميل الصورة",
    ),
    "symptomsHelper": MessageLookupByLibrary.simpleMessage(
      "اكتب بالعربية أو الإنجليزية. يرى الصيدلي النص كما كتبته تمامًا.",
    ),
    "durationLabel": MessageLookupByLibrary.simpleMessage(
      "المدة",
    ),
    "duration24Hours": MessageLookupByLibrary.simpleMessage(
      "24 ساعة",
    ),
    "whatHappensNextTitle": MessageLookupByLibrary.simpleMessage(
      "ماذا يحدث بعد ذلك؟",
    ),
    "whatHappensStep1": MessageLookupByLibrary.simpleMessage(
      "يراجع الصيدلي طلبك ثم يقبله أو يرفضه.",
    ),
    "whatHappensStep2": MessageLookupByLibrary.simpleMessage(
      "تدفع الرسوم التي يؤكدها الصيدلي عند القبول.",
    ),
    "whatHappensStep3": MessageLookupByLibrary.simpleMessage(
      "تبدأ محادثتك مع الصيدلي.",
    ),
    "yourRequestTitle": MessageLookupByLibrary.simpleMessage(
      "طلبك",
    ),
    "symptomsSectionLabel": MessageLookupByLibrary.simpleMessage(
      "الأعراض",
    ),
    "consentCheckboxTitle": MessageLookupByLibrary.simpleMessage(
      "أوافق على مشاركة ملخصي الصحي",
    ),
    "consentCheckboxBody": MessageLookupByLibrary.simpleMessage(
      "يطّلع الصيدلي على الملخص قبل قبول طلبك، ويُسجَّل كل اطلاع عليه في سجل التدقيق.",
    ),
    "consentRequiredNote": MessageLookupByLibrary.simpleMessage(
      "الموافقة مطلوبة لإرسال الطلب. يمكنك إلغاء تحديدها قبل الإرسال.",
    ),
    "viewHealthSummaryLink": MessageLookupByLibrary.simpleMessage(
      "عرض ملخصك الصحي",
    ),
    "noPaymentNowTitle": MessageLookupByLibrary.simpleMessage(
      "لا دفع الآن",
    ),
    "noPaymentNowBody": MessageLookupByLibrary.simpleMessage(
      "تدفع فقط بعد أن يقبل الصيدلي طلبك، ويتم تأكيد الرسوم النهائية عندئذ.",
    ),
    "timeLeftLabel": MessageLookupByLibrary.simpleMessage(
      "الوقت المتبقي للرد",
    ),
    "expiresAroundLabel": MessageLookupByLibrary.simpleMessage(
      "ينتهي الطلب نحو",
    ),
    "minutesUnit": MessageLookupByLibrary.simpleMessage(
      "دقيقة",
    ),
    "hoursUnit": MessageLookupByLibrary.simpleMessage(
      "ساعة",
    ),
    "timeApproxNote": MessageLookupByLibrary.simpleMessage(
      "وقت تقريبي. لا تتغير الحالة إلا عند رد الصيدلي أو انتهاء مهلة الطلب.",
    ),
    "stepRequested": MessageLookupByLibrary.simpleMessage(
      "تم الطلب",
    ),
    "stepAccepted": MessageLookupByLibrary.simpleMessage(
      "القبول",
    ),
    "stepPaid": MessageLookupByLibrary.simpleMessage(
      "الدفع",
    ),
    "stepChat": MessageLookupByLibrary.simpleMessage(
      "المحادثة",
    ),
    "stepCompleted": MessageLookupByLibrary.simpleMessage(
      "الإكمال",
    ),
    "yourComplaintLabel": MessageLookupByLibrary.simpleMessage(
      "شكواك",
    ),
    "requestedLabel": MessageLookupByLibrary.simpleMessage(
      "وقت الطلب",
    ),
    "acceptedAtLabel": MessageLookupByLibrary.simpleMessage(
      "وقت القبول",
    ),
    "referenceLabel": MessageLookupByLibrary.simpleMessage(
      "المرجع",
    ),
    "pharmacistLabel": MessageLookupByLibrary.simpleMessage(
      "الصيدلي",
    ),
    "refreshAction": MessageLookupByLibrary.simpleMessage(
      "تحديث",
    ),
    "autoUpdateNote": MessageLookupByLibrary.simpleMessage(
      "تتحدّث الحالة تلقائيًا أثناء فتح هذه الشاشة.",
    ),
    "paymentNeededNote": MessageLookupByLibrary.simpleMessage(
      "الدفع مطلوب لفتح المحادثة، وتُفتح فور تأكيد الدفع.",
    ),
    "agreedFeeLabel": MessageLookupByLibrary.simpleMessage(
      "الرسوم المتفق عليها",
    ),
    "timelineTitle": MessageLookupByLibrary.simpleMessage(
      "المراحل",
    ),
    "rejectedFinalLabel": MessageLookupByLibrary.simpleMessage(
      "مرفوض · حالة نهائية",
    ),
    "expiredFinalLabel": MessageLookupByLibrary.simpleMessage(
      "منتهي · حالة نهائية",
    ),
    "reasonFromPharmacist": MessageLookupByLibrary.simpleMessage(
      "سبب الرفض من الصيدلي",
    ),
    "shownAsWrittenNote": MessageLookupByLibrary.simpleMessage(
      "يظهر كما كتبه الصيدلي دون ترجمة.",
    ),
    "findAnotherPharmacistButton": MessageLookupByLibrary.simpleMessage(
      "ابحث عن صيدلي آخر",
    ),
    "backToHomeButton": MessageLookupByLibrary.simpleMessage(
      "العودة إلى الرئيسية",
    ),
    "statusPendingBodyShort": MessageLookupByLibrary.simpleMessage(
      "لم يردّ الصيدلي على طلبك بعد. لن تدفع إلا بعد قبوله الطلب.",
    ),
    "statusRejectedBodyShort": MessageLookupByLibrary.simpleMessage(
      "أُغلقت هذه الاستشارة ولم يُخصم منك أي مبلغ. يمكنك إرسال طلب جديد إلى صيدلي آخر.",
    ),
    "paymentTitle": MessageLookupByLibrary.simpleMessage(
      "الدفع",
    ),
    "reviewAndPayTitle": MessageLookupByLibrary.simpleMessage(
      "المراجعة والدفع",
    ),
    "reviewAndPaySubtitle": MessageLookupByLibrary.simpleMessage(
      "راجع التفاصيل ثم أكّد الدفع لفتح المحادثة.",
    ),
    "consultationLabel": MessageLookupByLibrary.simpleMessage(
      "الاستشارة",
    ),
    "feeSectionLabel": MessageLookupByLibrary.simpleMessage(
      "الرسوم",
    ),
    "totalToPayLabel": MessageLookupByLibrary.simpleMessage(
      "الإجمالي المستحق",
    ),
    "agreedFeeNote": MessageLookupByLibrary.simpleMessage(
      "الرسوم المتفق عليها عند قبول الصيدلي، ولا يمكن تعديلها هنا.",
    ),
    "securePaymentTitle": MessageLookupByLibrary.simpleMessage(
      "دفع آمن",
    ),
    "securePaymentBody": MessageLookupByLibrary.simpleMessage(
      "تتم معالجة الدفع عبر بوابة الدفع عند التأكيد.",
    ),
    "confirmAndPayButton": MessageLookupByLibrary.simpleMessage(
      "تأكيد والدفع",
    ),
    "backToConsultationButton": MessageLookupByLibrary.simpleMessage(
      "العودة إلى الاستشارة",
    ),
    "paymentPaidPill": MessageLookupByLibrary.simpleMessage(
      "تم الدفع",
    ),
    "paymentSuccessTitle": MessageLookupByLibrary.simpleMessage(
      "تم الدفع بنجاح",
    ),
    "paymentSuccessBody": MessageLookupByLibrary.simpleMessage(
      "المحادثة مفتوحة الآن. يمكنك البدء بوصف ما تشعر به.",
    ),
    "amountPaidLabel": MessageLookupByLibrary.simpleMessage(
      "المبلغ المدفوع",
    ),
    "paymentIdLabel": MessageLookupByLibrary.simpleMessage(
      "رقم الدفع",
    ),
    "transactionIdLabel": MessageLookupByLibrary.simpleMessage(
      "رقم المعاملة",
    ),
    "dateLabel": MessageLookupByLibrary.simpleMessage(
      "التاريخ",
    ),
    "goToHomeButton": MessageLookupByLibrary.simpleMessage(
      "الذهاب إلى الرئيسية",
    ),
    "paymentFailedPill": MessageLookupByLibrary.simpleMessage(
      "فشل الدفع",
    ),
    "paymentFailedTitle": MessageLookupByLibrary.simpleMessage(
      "لم يكتمل الدفع",
    ),
    "paymentFailedBody": MessageLookupByLibrary.simpleMessage(
      "لم تتم عملية الدفع. ما زالت استشارتك مقبولة، ويمكنك المحاولة مرة أخرى.",
    ),
    "amountLabel": MessageLookupByLibrary.simpleMessage(
      "المبلغ",
    ),
    "attemptedLabel": MessageLookupByLibrary.simpleMessage(
      "وقت المحاولة",
    ),
    "paymentFailedNote": MessageLookupByLibrary.simpleMessage(
      "تحقّق من اتصالك ثم حاول مرة أخرى. إذا لم تكن متأكدًا من خصم المبلغ، فارجع إلى الاستشارة أولًا لمعرفة حالتها الحالية.",
    ),
    "continueToPaymentButton": MessageLookupByLibrary.simpleMessage(
      "المتابعة إلى الدفع",
    ),
    "consultationsFilterAll": MessageLookupByLibrary.simpleMessage(
      "الكل",
    ),
    "consultationsFilterActive": MessageLookupByLibrary.simpleMessage(
      "النشطة",
    ),
    "consultationsFilterPending": MessageLookupByLibrary.simpleMessage(
      "قيد الانتظار",
    ),
    "consultationsFilterCompleted": MessageLookupByLibrary.simpleMessage(
      "المكتملة",
    ),
    "openChatButton": MessageLookupByLibrary.simpleMessage(
      "فتح المحادثة",
    ),
    "joinVideoButton": MessageLookupByLibrary.simpleMessage(
      "انضم إلى مكالمة الفيديو",
    ),
    "videoOpenFailed": MessageLookupByLibrary.simpleMessage(
      "تعذّر فتح رابط مكالمة الفيديو.",
    ),
    "viewPrescriptionButton": MessageLookupByLibrary.simpleMessage(
      "عرض الروشتة",
    ),
    "prescriptionTitle": MessageLookupByLibrary.simpleMessage(
      "الروشتة العشبية",
    ),
    "prescriptionNumberLabel": MessageLookupByLibrary.simpleMessage(
      "رقم الروشتة",
    ),
    "prescriptionIssuedLabel": MessageLookupByLibrary.simpleMessage(
      "تاريخ الإصدار",
    ),
    "prescriptionDurationLabel": MessageLookupByLibrary.simpleMessage(
      "المدة",
    ),
    "daysUnit": MessageLookupByLibrary.simpleMessage(
      "يوم",
    ),
    "diagnosisLabel": MessageLookupByLibrary.simpleMessage(
      "التشخيص",
    ),
    "herbsLabel": MessageLookupByLibrary.simpleMessage(
      "الأعشاب الموصوفة",
    ),
    "dosageLabel": MessageLookupByLibrary.simpleMessage(
      "الجرعة",
    ),
    "frequencyLabel": MessageLookupByLibrary.simpleMessage(
      "عدد المرات",
    ),
    "preparationLabel": MessageLookupByLibrary.simpleMessage(
      "طريقة التحضير",
    ),
    "interactionWarningsLabel": MessageLookupByLibrary.simpleMessage(
      "تحذيرات التداخل",
    ),
    "lifestyleLabel": MessageLookupByLibrary.simpleMessage(
      "الغذاء ونمط الحياة",
    ),
    "noHerbsListed": MessageLookupByLibrary.simpleMessage(
      "لا توجد أعشاب مذكورة.",
    ),
  };
}