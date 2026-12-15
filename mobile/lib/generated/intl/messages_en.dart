// DO NOT EDIT. This is code generated via package:intl/generate_localized.dart
// This is a library that provides messages for a en locale. All the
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
  String get localeName => 'en';

  static String m0(name) =>
      "Pay the agreed fee to open your chat with ${name}.";

  static String m1(minutes) => "${minutes} min";

  static String m2(name) =>
      "${name} hasn\'t responded yet. You only pay after she accepts your request.";

  static String m3(time) => "Today, ${time}";

  static String m4(count) =>
      "${Intl.plural(count, zero: '0 items', one: '1 item', other: '${count} items')}";

  static String m5(date) => "Last updated ${date}";

  static String m6(count) => "+${count} more";

  static String m7(current, total) => "Step ${current} of ${total}";

  static String m8(date) => "Updated ${date}";

  static String m9(age) => "${age} years";

  static String m10(count) => "Your active medications (${count})";

  static String m11(count) => "Your allergies (${count})";

  static String m12(count) => "Your chronic conditions (${count})";

  static String m13(count) => "Your major surgeries (${count})";

  final messages = _notInlinedMessages(_notInlinedMessages);
  static Map<String, Function> _notInlinedMessages(_) => <String, Function>{
    "accountDetailsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Account details",
    ),
    "accountSectionTitle": MessageLookupByLibrary.simpleMessage("1 · ACCOUNT"),
    "activeHerbalPrescriptionsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Herbal remedies prescribed by your pharmacist",
    ),
    "activeHerbalPrescriptionsTitle": MessageLookupByLibrary.simpleMessage(
      "Active Herbal Prescriptions",
    ),
    "activeMedicationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Medicines you take regularly",
    ),
    "activeMedicationsTitle": MessageLookupByLibrary.simpleMessage(
      "Active Medications",
    ),
    "addAction": MessageLookupByLibrary.simpleMessage("Add"),
    "addActiveMedicationHint": MessageLookupByLibrary.simpleMessage(
      "e.g. Metformin 500mg",
    ),
    "addActiveMedicationLabel": MessageLookupByLibrary.simpleMessage(
      "Add an active medication",
    ),
    "addAllergyHint": MessageLookupByLibrary.simpleMessage(
      "e.g. Aspirin, shellfish",
    ),
    "addAllergyLabel": MessageLookupByLibrary.simpleMessage("Add an allergy"),
    "addChronicConditionHint": MessageLookupByLibrary.simpleMessage(
      "e.g. Type 2 diabetes, asthma",
    ),
    "addChronicConditionLabel": MessageLookupByLibrary.simpleMessage(
      "Add a chronic condition",
    ),
    "addMajorSurgeryHint": MessageLookupByLibrary.simpleMessage(
      "e.g. Appendectomy (2021)",
    ),
    "addMajorSurgeryLabel": MessageLookupByLibrary.simpleMessage(
      "Add a major surgery",
    ),
    "addedByPharmacistNote": MessageLookupByLibrary.simpleMessage(
      "Added by your pharmacist after a prescription",
    ),
    "allergiesSubtitle": MessageLookupByLibrary.simpleMessage(
      "Drug, food and herb allergies",
    ),
    "allergiesTitle": MessageLookupByLibrary.simpleMessage("Allergies"),
    "alreadyHaveAccount": MessageLookupByLibrary.simpleMessage(
      "Already have an account?",
    ),
    "appName": MessageLookupByLibrary.simpleMessage("Shifa"),
    "appNameSecondary": MessageLookupByLibrary.simpleMessage("شفاء"),
    "backButton": MessageLookupByLibrary.simpleMessage("Back"),
    "bloodLabel": MessageLookupByLibrary.simpleMessage("Blood"),
    "bloodTypeLabel": MessageLookupByLibrary.simpleMessage("Blood type"),
    "cancelAction": MessageLookupByLibrary.simpleMessage("Cancel"),
    "categoryDetailHelperNote": MessageLookupByLibrary.simpleMessage(
      "Keep this list up to date so your pharmacist can check every recommendation against it.",
    ),
    "changesSavedSuccess": MessageLookupByLibrary.simpleMessage(
      "Changes saved successfully",
    ),
    "chatMockupActiveStatus": MessageLookupByLibrary.simpleMessage(
      "Active chat",
    ),
    "chatMockupIncomingCallSubtitle": MessageLookupByLibrary.simpleMessage(
      "Dr. Mariam is calling...",
    ),
    "chatMockupIncomingCallTitle": MessageLookupByLibrary.simpleMessage(
      "Incoming video call",
    ),
    "chatMockupJoinAction": MessageLookupByLibrary.simpleMessage("Join"),
    "chatMockupPaidStatus": MessageLookupByLibrary.simpleMessage("Paid"),
    "chatMockupPatientMessage": MessageLookupByLibrary.simpleMessage(
      "I\'ve had trouble sleeping for about two weeks.",
    ),
    "chatMockupPaymentBanner": MessageLookupByLibrary.simpleMessage(
      "Payment completed · chat opened",
    ),
    "chatMockupPharmacistInitials": MessageLookupByLibrary.simpleMessage("MA"),
    "chatMockupPharmacistMessage": MessageLookupByLibrary.simpleMessage(
      "Thanks for sharing. Are you taking any medication at the moment?",
    ),
    "chatMockupPharmacistName": MessageLookupByLibrary.simpleMessage(
      "Dr. Mariam Adel",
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
      "Ongoing conditions like diabetes or hypertension",
    ),
    "chronicConditionsTitle": MessageLookupByLibrary.simpleMessage(
      "Chronic Conditions",
    ),
    "clinicalBasicsSection": MessageLookupByLibrary.simpleMessage(
      "CLINICAL BASICS",
    ),
    "clinicalBasicsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Helps your pharmacist advise safely",
    ),
    "clinicalBasicsTitle": MessageLookupByLibrary.simpleMessage(
      "Clinical basics",
    ),
    "clinicalInfoBanner": MessageLookupByLibrary.simpleMessage(
      "You can add allergies, conditions and medications later in your health summary.",
    ),
    "clinicalSectionTitle": MessageLookupByLibrary.simpleMessage(
      "3 · CLINICAL",
    ),
    "clinicalSummaryPrivacyNotice": MessageLookupByLibrary.simpleMessage(
      "A pharmacist sees this summary only when you agree to share it in a consultation request.",
    ),
    "clinicalSummaryTitle": MessageLookupByLibrary.simpleMessage(
      "Clinical summary",
    ),
    "cmUnit": MessageLookupByLibrary.simpleMessage("cm"),
    "confirmPasswordLabel": MessageLookupByLibrary.simpleMessage(
      "Confirm password",
    ),
    "confirmPasswordRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please confirm your password",
    ),
    "consultationAcceptedLabel": MessageLookupByLibrary.simpleMessage(
      "Accepted",
    ),
    "consultationAcceptedPaymentNote": MessageLookupByLibrary.simpleMessage(
      "Payment is needed to open the chat. It opens right after payment is confirmed.",
    ),
    "consultationAcceptedSubtitle": m0,
    "consultationAcceptedTitle": MessageLookupByLibrary.simpleMessage(
      "Your request was accepted",
    ),
    "consultationAgreedFee": MessageLookupByLibrary.simpleMessage("Agreed fee"),
    "consultationAutoUpdateFootnote": MessageLookupByLibrary.simpleMessage(
      "Updates automatically while this screen is open.",
    ),
    "consultationBackToHome": MessageLookupByLibrary.simpleMessage(
      "Back to home",
    ),
    "consultationClinicalSummary": MessageLookupByLibrary.simpleMessage(
      "Clinical summary",
    ),
    "consultationClinicalSummaryNotShared":
        MessageLookupByLibrary.simpleMessage("Not shared"),
    "consultationClinicalSummaryShared": MessageLookupByLibrary.simpleMessage(
      "Shared",
    ),
    "consultationContinueToPayment": MessageLookupByLibrary.simpleMessage(
      "Continue to payment",
    ),
    "consultationDefaultSpecialization": MessageLookupByLibrary.simpleMessage(
      "Clinical Pharmacy",
    ),
    "consultationDetailsTitle": MessageLookupByLibrary.simpleMessage(
      "Consultation",
    ),
    "consultationExpiresAround": MessageLookupByLibrary.simpleMessage(
      "Expires around",
    ),
    "consultationFindAnotherPharmacist": MessageLookupByLibrary.simpleMessage(
      "Find another pharmacist",
    ),
    "consultationMinutesRemaining": m1,
    "consultationPendingNote": MessageLookupByLibrary.simpleMessage(
      "Approximate. The status changes only when the pharmacist responds or the request times out.",
    ),
    "consultationPendingSubtitle": m2,
    "consultationPendingTitle": MessageLookupByLibrary.simpleMessage(
      "Waiting for the pharmacist",
    ),
    "consultationReasonFromPharmacist": MessageLookupByLibrary.simpleMessage(
      "Reason from the pharmacist",
    ),
    "consultationReference": MessageLookupByLibrary.simpleMessage("Reference"),
    "consultationRefreshButton": MessageLookupByLibrary.simpleMessage(
      "Refresh",
    ),
    "consultationRejectedReasonFootnote": MessageLookupByLibrary.simpleMessage(
      "Shown as written by the pharmacist.",
    ),
    "consultationRejectedSubtitle": MessageLookupByLibrary.simpleMessage(
      "This consultation is closed and you were not charged. You can send a new request to another pharmacist.",
    ),
    "consultationRejectedTitle": MessageLookupByLibrary.simpleMessage(
      "Your request was rejected",
    ),
    "consultationStatusAcceptedAwaitingPayment":
        MessageLookupByLibrary.simpleMessage("Accepted, awaiting payment"),
    "consultationStatusCancelled": MessageLookupByLibrary.simpleMessage(
      "Cancelled",
    ),
    "consultationStatusCompleted": MessageLookupByLibrary.simpleMessage(
      "Completed",
    ),
    "consultationStatusExpired": MessageLookupByLibrary.simpleMessage(
      "Expired",
    ),
    "consultationStatusPending": MessageLookupByLibrary.simpleMessage(
      "Pending",
    ),
    "consultationStatusRejected": MessageLookupByLibrary.simpleMessage(
      "Rejected",
    ),
    "consultationStepAccepted": MessageLookupByLibrary.simpleMessage(
      "Accepted",
    ),
    "consultationStepChat": MessageLookupByLibrary.simpleMessage("Chat"),
    "consultationStepCompleted": MessageLookupByLibrary.simpleMessage(
      "Completed",
    ),
    "consultationStepPaid": MessageLookupByLibrary.simpleMessage("Paid"),
    "consultationStepRequested": MessageLookupByLibrary.simpleMessage(
      "Requested",
    ),
    "consultationTimeLeftToRespond": MessageLookupByLibrary.simpleMessage(
      "Time left to respond",
    ),
    "consultationTimelineHeader": MessageLookupByLibrary.simpleMessage(
      "TIMELINE",
    ),
    "consultationTimelineRejectedFinal": MessageLookupByLibrary.simpleMessage(
      "Rejected · final",
    ),
    "consultationTodayAt": m3,
    "consultationUnknownPharmacist": MessageLookupByLibrary.simpleMessage(
      "Pharmacist",
    ),
    "consultationYourComplaint": MessageLookupByLibrary.simpleMessage(
      "Your complaint",
    ),
    "consultationsEmptyFiltered": MessageLookupByLibrary.simpleMessage(
      "No consultations in this filter",
    ),
    "consultationsEmptyTitle": MessageLookupByLibrary.simpleMessage(
      "No consultations yet",
    ),
    "consultationsFilterActive": MessageLookupByLibrary.simpleMessage("Active"),
    "consultationsFilterCompleted": MessageLookupByLibrary.simpleMessage(
      "Completed",
    ),
    "consultationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Newest first",
    ),
    "contactNameHint": MessageLookupByLibrary.simpleMessage(
      "e.g. Ahmed Mostafa",
    ),
    "contactNameLabel": MessageLookupByLibrary.simpleMessage("Contact name"),
    "contactPhoneLabel": MessageLookupByLibrary.simpleMessage("Contact phone"),
    "continueButton": MessageLookupByLibrary.simpleMessage("Continue"),
    "continueToReviewButton": MessageLookupByLibrary.simpleMessage(
      "Continue to review",
    ),
    "couldntCreateAccountSubtitle": MessageLookupByLibrary.simpleMessage(
      "Your other details are saved. Fix the highlighted field, then continue to review.",
    ),
    "couldntCreateAccountTitle": MessageLookupByLibrary.simpleMessage(
      "We couldn\'t create your account",
    ),
    "createAccount": MessageLookupByLibrary.simpleMessage("Create account"),
    "createAccountButton": MessageLookupByLibrary.simpleMessage(
      "Create account",
    ),
    "createAccountTitle": MessageLookupByLibrary.simpleMessage(
      "Create your account",
    ),
    "createPasswordHint": MessageLookupByLibrary.simpleMessage(
      "Create a password",
    ),
    "dateOfBirthHint": MessageLookupByLibrary.simpleMessage("DD / MM / YYYY"),
    "dateOfBirthLabel": MessageLookupByLibrary.simpleMessage("Date of birth"),
    "dateOfBirthRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please select your date of birth",
    ),
    "dontKnowBloodType": MessageLookupByLibrary.simpleMessage(
      "I don\'t know my blood type",
    ),
    "editAction": MessageLookupByLibrary.simpleMessage("Edit"),
    "editActiveMedications": MessageLookupByLibrary.simpleMessage(
      "Edit active medications",
    ),
    "editActiveMedicationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Medicines you take regularly, one per item",
    ),
    "editAllergies": MessageLookupByLibrary.simpleMessage("Edit allergies"),
    "editAllergiesSubtitle": MessageLookupByLibrary.simpleMessage(
      "Drug, food and herb allergies, one per item",
    ),
    "editButton": MessageLookupByLibrary.simpleMessage("Edit"),
    "editChronicConditions": MessageLookupByLibrary.simpleMessage(
      "Edit chronic conditions",
    ),
    "editChronicConditionsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Ongoing conditions like diabetes or hypertension, one per item",
    ),
    "editInputHelper": MessageLookupByLibrary.simpleMessage(
      "Write it as you would tell a pharmacist, in Arabic or English.",
    ),
    "editItemDialogTitle": MessageLookupByLibrary.simpleMessage("Edit item"),
    "editMajorSurgeries": MessageLookupByLibrary.simpleMessage(
      "Edit major surgeries",
    ),
    "editMajorSurgeriesSubtitle": MessageLookupByLibrary.simpleMessage(
      "Past surgical procedures and operations, one per item",
    ),
    "editPrivacyNotice": MessageLookupByLibrary.simpleMessage(
      "Only a pharmacist you agree to share with can read your clinical summary.",
    ),
    "emailHint": MessageLookupByLibrary.simpleMessage("name@example.com"),
    "emailLabel": MessageLookupByLibrary.simpleMessage("Email"),
    "emailOrPhoneHint": MessageLookupByLibrary.simpleMessage(
      "name@example.com or +20...",
    ),
    "emailOrPhoneLabel": MessageLookupByLibrary.simpleMessage(
      "Email or phone number",
    ),
    "emailOrPhoneLtrHelper": MessageLookupByLibrary.simpleMessage(""),
    "emailOrPhoneRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please enter your email or phone number",
    ),
    "emailRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please enter your email address",
    ),
    "emergencyContactNameHint": MessageLookupByLibrary.simpleMessage(
      "Ahmed Mostafa",
    ),
    "emergencyContactNameLabel": MessageLookupByLibrary.simpleMessage(
      "Contact name",
    ),
    "emergencyContactPhoneHint": MessageLookupByLibrary.simpleMessage(
      "+20 108 765 4321",
    ),
    "emergencyContactPhoneLabel": MessageLookupByLibrary.simpleMessage(
      "Contact phone",
    ),
    "emergencyContactSection": MessageLookupByLibrary.simpleMessage(
      "EMERGENCY CONTACT",
    ),
    "emergencyContactSubtitle": MessageLookupByLibrary.simpleMessage(
      "Then review and create your account",
    ),
    "emergencyContactTitle": MessageLookupByLibrary.simpleMessage(
      "Emergency contact",
    ),
    "femaleOption": MessageLookupByLibrary.simpleMessage("Female"),
    "fullNameHint": MessageLookupByLibrary.simpleMessage(
      "Your full name, Arabic or English",
    ),
    "fullNameLabel": MessageLookupByLibrary.simpleMessage("Full name"),
    "fullNameRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please enter your full name",
    ),
    "genderLabel": MessageLookupByLibrary.simpleMessage("Gender"),
    "genderRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please select your gender",
    ),
    "heightHint": MessageLookupByLibrary.simpleMessage("0"),
    "heightLabel": MessageLookupByLibrary.simpleMessage("Height"),
    "herbalDetailReadOnlyNote": MessageLookupByLibrary.simpleMessage(
      "This list is managed by your pharmacist after a consultation and cannot be edited directly.",
    ),
    "invalidEmailError": MessageLookupByLibrary.simpleMessage(
      "Please enter a valid email address",
    ),
    "invalidNationalIdError": MessageLookupByLibrary.simpleMessage(
      "Please enter a valid 14-digit national ID",
    ),
    "invalidNumberError": MessageLookupByLibrary.simpleMessage(
      "Invalid number",
    ),
    "invalidPhoneError": MessageLookupByLibrary.simpleMessage(
      "Please enter a valid phone number",
    ),
    "isThisYourAccount": MessageLookupByLibrary.simpleMessage(
      "Is this your account?",
    ),
    "itemsCount": m4,
    "kgUnit": MessageLookupByLibrary.simpleMessage("kg"),
    "languageArabicOption": MessageLookupByLibrary.simpleMessage("العربية"),
    "languageEnglishOption": MessageLookupByLibrary.simpleMessage("English"),
    "lastUpdatedAt": m5,
    "logInAction": MessageLookupByLibrary.simpleMessage("Log in"),
    "loginButton": MessageLookupByLibrary.simpleMessage("Log in"),
    "loginErrorDescription": MessageLookupByLibrary.simpleMessage(
      "The email, phone number or password is incorrect. Check them and try again.",
    ),
    "loginErrorTitle": MessageLookupByLibrary.simpleMessage(
      "We couldn\'t log you in",
    ),
    "loginWelcomeSubtitle": MessageLookupByLibrary.simpleMessage(
      "Log in to follow your consultations and manage your health summary.",
    ),
    "loginWelcomeTitle": MessageLookupByLibrary.simpleMessage("Welcome back"),
    "majorSurgeriesSubtitle": MessageLookupByLibrary.simpleMessage(
      "Past surgical procedures and operations",
    ),
    "majorSurgeriesTitle": MessageLookupByLibrary.simpleMessage(
      "Major Surgeries",
    ),
    "maleOption": MessageLookupByLibrary.simpleMessage("Male"),
    "moreItemsCount": m6,
    "nationalIdHint": MessageLookupByLibrary.simpleMessage(
      "e.g. 29801011234568",
    ),
    "nationalIdLabel": MessageLookupByLibrary.simpleMessage("National ID"),
    "nationalIdRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please enter your national ID",
    ),
    "navConsultations": MessageLookupByLibrary.simpleMessage("Consultations"),
    "navHome": MessageLookupByLibrary.simpleMessage("Home"),
    "navPharmacists": MessageLookupByLibrary.simpleMessage("Pharmacists"),
    "navProfile": MessageLookupByLibrary.simpleMessage("Profile"),
    "newBadge": MessageLookupByLibrary.simpleMessage("New"),
    "newToShifa": MessageLookupByLibrary.simpleMessage("New to Shifa? "),
    "noItemsInCategory": MessageLookupByLibrary.simpleMessage(
      "No items recorded in this category yet.",
    ),
    "notProvided": MessageLookupByLibrary.simpleMessage("Not provided"),
    "notUpdatedYet": MessageLookupByLibrary.simpleMessage("Not updated yet"),
    "nothingRecorded": MessageLookupByLibrary.simpleMessage("Nothing recorded"),
    "nothingRecordedYetSubtitle": MessageLookupByLibrary.simpleMessage(
      "Add your allergies, conditions, medicines and past surgeries so a pharmacist can advise you safely.",
    ),
    "nothingRecordedYetTitle": MessageLookupByLibrary.simpleMessage(
      "Nothing recorded yet",
    ),
    "onboardingAlreadyHaveAccount": MessageLookupByLibrary.simpleMessage(
      "Already have an account?",
    ),
    "onboardingCreateAccount": MessageLookupByLibrary.simpleMessage(
      "Create account",
    ),
    "onboardingNext": MessageLookupByLibrary.simpleMessage("Next"),
    "onboardingSignIn": MessageLookupByLibrary.simpleMessage("Sign in"),
    "onboardingSkip": MessageLookupByLibrary.simpleMessage("Skip"),
    "onboardingStep1Description": MessageLookupByLibrary.simpleMessage(
      "Browse clinical and herbal pharmacists, see who is available now and what a consultation costs.",
    ),
    "onboardingStep1Title": MessageLookupByLibrary.simpleMessage(
      "Find a verified\npharmacist",
    ),
    "onboardingStep2Description": MessageLookupByLibrary.simpleMessage(
      "Describe your symptoms and pay only after the pharmacist accepts. Then chat freely or join a video call when they start one.",
    ),
    "onboardingStep2Title": MessageLookupByLibrary.simpleMessage(
      "Consult by chat or video",
    ),
    "onboardingStep3Description": MessageLookupByLibrary.simpleMessage(
      "Keep allergies, conditions and medications up to date. You decide when a pharmacist can see them.",
    ),
    "onboardingStep3Title": MessageLookupByLibrary.simpleMessage(
      "Your prescription and\nhealth, in one place",
    ),
    "openClinicalSummarySubtitle": MessageLookupByLibrary.simpleMessage(
      "Allergies, conditions, medications and more",
    ),
    "openClinicalSummaryTitle": MessageLookupByLibrary.simpleMessage(
      "Open clinical summary",
    ),
    "passwordHint": MessageLookupByLibrary.simpleMessage("Enter your password"),
    "passwordLabel": MessageLookupByLibrary.simpleMessage("Password"),
    "passwordLengthError": MessageLookupByLibrary.simpleMessage(
      "Password must be at least 8 characters",
    ),
    "passwordRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please enter your password",
    ),
    "passwordsDoNotMatchError": MessageLookupByLibrary.simpleMessage(
      "Passwords do not match",
    ),
    "patientPortalNotice": MessageLookupByLibrary.simpleMessage(
      "This app is for patients. Pharmacists sign in through the web portal.",
    ),
    "personalDetailsSubtitle": MessageLookupByLibrary.simpleMessage(
      "As shown on your national ID",
    ),
    "personalDetailsTitle": MessageLookupByLibrary.simpleMessage(
      "Personal details",
    ),
    "personalInformationSection": MessageLookupByLibrary.simpleMessage(
      "PERSONAL INFORMATION",
    ),
    "personalSectionTitle": MessageLookupByLibrary.simpleMessage(
      "2 · PERSONAL",
    ),
    "pharmacistMockupAvailable": MessageLookupByLibrary.simpleMessage(
      "Available",
    ),
    "pharmacistMockupCurrency": MessageLookupByLibrary.simpleMessage("EGP"),
    "pharmacistMockupFilterAll": MessageLookupByLibrary.simpleMessage("All"),
    "pharmacistMockupFilterClinical": MessageLookupByLibrary.simpleMessage(
      "Clinical",
    ),
    "pharmacistMockupFilterHerbal": MessageLookupByLibrary.simpleMessage(
      "Herbal",
    ),
    "pharmacistMockupInitials1": MessageLookupByLibrary.simpleMessage("MA"),
    "pharmacistMockupInitials2": MessageLookupByLibrary.simpleMessage("YA"),
    "pharmacistMockupName1": MessageLookupByLibrary.simpleMessage(
      "Dr. Mariam Adel",
    ),
    "pharmacistMockupName2": MessageLookupByLibrary.simpleMessage(
      "Dr. Youssef Ali",
    ),
    "pharmacistMockupPrice1": MessageLookupByLibrary.simpleMessage("150"),
    "pharmacistMockupPrice2": MessageLookupByLibrary.simpleMessage("120"),
    "pharmacistMockupSearchHint": MessageLookupByLibrary.simpleMessage(
      "Search pharmacist",
    ),
    "pharmacistMockupSkeletonInitials": MessageLookupByLibrary.simpleMessage(
      "NS",
    ),
    "pharmacistMockupSpecialty1": MessageLookupByLibrary.simpleMessage(
      "Clinical Pharmacy",
    ),
    "pharmacistMockupSpecialty2": MessageLookupByLibrary.simpleMessage(
      "Herbal & Complementary",
    ),
    "phoneNumberHint": MessageLookupByLibrary.simpleMessage("+20 10 1234 5678"),
    "phoneNumberLabel": MessageLookupByLibrary.simpleMessage("Phone number"),
    "phoneRequiredError": MessageLookupByLibrary.simpleMessage(
      "Please enter your phone number",
    ),
    "prescriptionMockupAllergies": MessageLookupByLibrary.simpleMessage(
      "Allergies",
    ),
    "prescriptionMockupClinicalSummary": MessageLookupByLibrary.simpleMessage(
      "CLINICAL SUMMARY",
    ),
    "prescriptionMockupCode": MessageLookupByLibrary.simpleMessage(
      "RX-2026-00142",
    ),
    "prescriptionMockupConditions": MessageLookupByLibrary.simpleMessage(
      "Conditions",
    ),
    "prescriptionMockupDose1": MessageLookupByLibrary.simpleMessage(
      "1 cup · twice daily",
    ),
    "prescriptionMockupDose2": MessageLookupByLibrary.simpleMessage(
      "1 cup · at night",
    ),
    "prescriptionMockupHerb1": MessageLookupByLibrary.simpleMessage(
      "Chamomile",
    ),
    "prescriptionMockupHerb2": MessageLookupByLibrary.simpleMessage(
      "Lemon balm",
    ),
    "prescriptionMockupMedications": MessageLookupByLibrary.simpleMessage(
      "Medications",
    ),
    "prescriptionMockupPdf": MessageLookupByLibrary.simpleMessage("PDF"),
    "prescriptionMockupShareSummary": MessageLookupByLibrary.simpleMessage(
      "Share my summary with this pharmacist",
    ),
    "prescriptionMockupTitle": MessageLookupByLibrary.simpleMessage(
      "Herbal prescription",
    ),
    "profileEditUnavailableNotice": MessageLookupByLibrary.simpleMessage(
      "Changing your profile details isn\'t available in the app yet.",
    ),
    "profileTitle": MessageLookupByLibrary.simpleMessage("Profile"),
    "reEnterPasswordHint": MessageLookupByLibrary.simpleMessage(
      "Re-enter your password",
    ),
    "registerInfoBannerPrefix": MessageLookupByLibrary.simpleMessage(
      "Nothing is sent until you review your details and tap ",
    ),
    "registerInfoBannerSuffix": MessageLookupByLibrary.simpleMessage(
      " in step 4.",
    ),
    "reviewYourDetailsTitle": MessageLookupByLibrary.simpleMessage(
      "Review your details",
    ),
    "saveChangesAction": MessageLookupByLibrary.simpleMessage("Save changes"),
    "sectionAccount": MessageLookupByLibrary.simpleMessage("1 · ACCOUNT"),
    "sectionClinical": MessageLookupByLibrary.simpleMessage("3 · CLINICAL"),
    "sectionPersonal": MessageLookupByLibrary.simpleMessage("2 · PERSONAL"),
    "splashFooterAr": MessageLookupByLibrary.simpleMessage("صيدلية عن بُعد"),
    "splashFooterEn": MessageLookupByLibrary.simpleMessage("TELE-PHARMACY"),
    "splashTagline": MessageLookupByLibrary.simpleMessage(
      "Trusted pharmacy care, wherever you are.",
    ),
    "startWithAllergies": MessageLookupByLibrary.simpleMessage(
      "Start with allergies",
    ),
    "stepOfTotal": m7,
    "tapEditToChangeStep": MessageLookupByLibrary.simpleMessage(
      "Tap Edit to change a step",
    ),
    "tryAgainButton": MessageLookupByLibrary.simpleMessage("Try again"),
    "updateAction": MessageLookupByLibrary.simpleMessage("Update"),
    "updatedAtShort": m8,
    "viewOnlyAddedByPharmacist": MessageLookupByLibrary.simpleMessage(
      "View only · added by your pharmacist",
    ),
    "weightHint": MessageLookupByLibrary.simpleMessage("0.0"),
    "weightLabel": MessageLookupByLibrary.simpleMessage("Weight"),
    "yearsOld": m9,
    "yourActiveMedicationsCount": m10,
    "yourAllergiesCount": m11,
    "yourChronicConditionsCount": m12,
    "yourMajorSurgeriesCount": m13,
  };
}
