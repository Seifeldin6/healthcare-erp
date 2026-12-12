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

  static String m0(count) =>
      "${Intl.plural(count, zero: '0 items', one: '1 item', other: '${count} items')}";

  static String m1(date) => "Last updated ${date}";

  static String m2(count) => "+${count} more";

  static String m3(current, total) => "Step ${current} of ${total}";

  static String m4(date) => "Updated ${date}";

  static String m5(age) => "${age} years";

  static String m6(count) => "Your active medications (${count})";

  static String m7(count) => "Your allergies (${count})";

  static String m8(count) => "Your chronic conditions (${count})";

  static String m9(count) => "Your major surgeries (${count})";

  static String m10(shown, total) => "Showing ${shown} of ${total} pharmacists";

  static String m11(date) => "Credentials approved on ${date}";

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
    "itemsCount": m0,
    "kgUnit": MessageLookupByLibrary.simpleMessage("kg"),
    "languageArabicOption": MessageLookupByLibrary.simpleMessage("العربية"),
    "languageEnglishOption": MessageLookupByLibrary.simpleMessage("English"),
    "lastUpdatedAt": m1,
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
    "moreItemsCount": m2,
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
    "stepOfTotal": m3,
    "tapEditToChangeStep": MessageLookupByLibrary.simpleMessage(
      "Tap Edit to change a step",
    ),
    "tryAgainButton": MessageLookupByLibrary.simpleMessage("Try again"),
    "updateAction": MessageLookupByLibrary.simpleMessage("Update"),
    "updatedAtShort": m4,
    "viewOnlyAddedByPharmacist": MessageLookupByLibrary.simpleMessage(
      "View only · added by your pharmacist",
    ),
    "weightHint": MessageLookupByLibrary.simpleMessage("0.0"),
    "weightLabel": MessageLookupByLibrary.simpleMessage("Weight"),
    "yearsOld": m5,
    "yourActiveMedicationsCount": m6,
    "yourAllergiesCount": m7,
    "yourChronicConditionsCount": m8,
    "yourMajorSurgeriesCount": m9,
    "pharmacistsTitle": MessageLookupByLibrary.simpleMessage(
      "Pharmacists",
    ),
    "pharmacistsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Verified pharmacists you can consult online",
    ),
    "pharmacistsFilterAll": MessageLookupByLibrary.simpleMessage(
      "All",
    ),
    "pharmacistsFilterClinical": MessageLookupByLibrary.simpleMessage(
      "Clinical",
    ),
    "pharmacistsFilterHerbal": MessageLookupByLibrary.simpleMessage(
      "Herbal",
    ),
    "specializationClinical": MessageLookupByLibrary.simpleMessage(
      "Clinical Pharmacy",
    ),
    "specializationHerbal": MessageLookupByLibrary.simpleMessage(
      "Herbal & Complementary Medicine",
    ),
    "pharmacistsEmpty": MessageLookupByLibrary.simpleMessage(
      "No pharmacists are available right now",
    ),
    "pharmacistsLoadError": MessageLookupByLibrary.simpleMessage(
      "We couldn't load pharmacists",
    ),
    "licenseLabel": MessageLookupByLibrary.simpleMessage(
      "License",
    ),
    "pharmacistAvailableNow": MessageLookupByLibrary.simpleMessage(
      "Available now",
    ),
    "currencyEgp": MessageLookupByLibrary.simpleMessage(
      "EGP",
    ),
    "pharmacistsShowing": m10,
    "pharmacistsLoadMore": MessageLookupByLibrary.simpleMessage(
      "Load more",
    ),
    "pharmacistAvailable": MessageLookupByLibrary.simpleMessage(
      "Available",
    ),
    "pharmacistBusy": MessageLookupByLibrary.simpleMessage(
      "Busy",
    ),
    "pharmacistNotTakingRequests": MessageLookupByLibrary.simpleMessage(
      "Not taking new requests right now. Check back later.",
    ),
    "pharmacistProfileTitle": MessageLookupByLibrary.simpleMessage(
      "Pharmacist profile",
    ),
    "consultationFeeLabel": MessageLookupByLibrary.simpleMessage(
      "Consultation fee",
    ),
    "requestsLabel": MessageLookupByLibrary.simpleMessage(
      "Requests",
    ),
    "acceptingNow": MessageLookupByLibrary.simpleMessage(
      "Accepting now",
    ),
    "notAcceptingNow": MessageLookupByLibrary.simpleMessage(
      "Not accepting",
    ),
    "verifiedPharmacistTitle": MessageLookupByLibrary.simpleMessage(
      "Verified pharmacist",
    ),
    "credentialsApprovedOn": m11,
    "aboutLabel": MessageLookupByLibrary.simpleMessage(
      "About",
    ),
    "requestConsultationButton": MessageLookupByLibrary.simpleMessage(
      "Request consultation",
    ),
    "noPaymentUntilAccepted": MessageLookupByLibrary.simpleMessage(
      "No payment until the pharmacist accepts your request",
    ),
    "describeSymptomsTitle": MessageLookupByLibrary.simpleMessage(
      "Describe your symptoms",
    ),
    "describeSymptomsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Tell the pharmacist what you're feeling so they can decide whether to accept.",
    ),
    "symptomsFieldLabel": MessageLookupByLibrary.simpleMessage(
      "Main complaint and symptoms",
    ),
    "symptomsHint": MessageLookupByLibrary.simpleMessage(
      "e.g. Headache for 3 days, worse in the evening",
    ),
    "symptomsTooShort": MessageLookupByLibrary.simpleMessage(
      "Please describe your symptoms in at least 10 characters.",
    ),
    "reviewRequestTitle": MessageLookupByLibrary.simpleMessage(
      "Review your request",
    ),
    "yourSymptomsLabel": MessageLookupByLibrary.simpleMessage(
      "YOUR SYMPTOMS",
    ),
    "shareSummaryTitle": MessageLookupByLibrary.simpleMessage(
      "Share my clinical summary",
    ),
    "shareSummarySubtitle": MessageLookupByLibrary.simpleMessage(
      "Lets the pharmacist see your allergies, conditions and medications.",
    ),
    "requestExpiryNote": MessageLookupByLibrary.simpleMessage(
      "The request expires in 24 hours if the pharmacist does not respond.",
    ),
    "sendRequestButton": MessageLookupByLibrary.simpleMessage(
      "Send request",
    ),
    "requestSentMessage": MessageLookupByLibrary.simpleMessage(
      "Your request was sent to the pharmacist.",
    ),
    "consultationStatusTitle": MessageLookupByLibrary.simpleMessage(
      "Request status",
    ),
    "statusPendingTitle": MessageLookupByLibrary.simpleMessage(
      "Waiting for the pharmacist",
    ),
    "statusPendingBody": MessageLookupByLibrary.simpleMessage(
      "Your request was sent. This page updates automatically when the pharmacist responds.",
    ),
    "statusAcceptedTitle": MessageLookupByLibrary.simpleMessage(
      "Request accepted",
    ),
    "statusAcceptedBody": MessageLookupByLibrary.simpleMessage(
      "Pay the consultation fee to start your consultation.",
    ),
    "statusRejectedTitle": MessageLookupByLibrary.simpleMessage(
      "Request declined",
    ),
    "rejectionReasonLabel": MessageLookupByLibrary.simpleMessage(
      "Reason",
    ),
    "statusExpiredTitle": MessageLookupByLibrary.simpleMessage(
      "Request expired",
    ),
    "statusExpiredBody": MessageLookupByLibrary.simpleMessage(
      "The pharmacist did not respond in time. You can send a new request.",
    ),
    "statusPaidTitle": MessageLookupByLibrary.simpleMessage(
      "Payment completed",
    ),
    "statusPaidBody": MessageLookupByLibrary.simpleMessage(
      "Your payment was received and the consultation is active.",
    ),
    "statusCompletedTitle": MessageLookupByLibrary.simpleMessage(
      "Consultation completed",
    ),
    "payNowButton": MessageLookupByLibrary.simpleMessage(
      "Pay now",
    ),
    "backToPharmacistsButton": MessageLookupByLibrary.simpleMessage(
      "Back to pharmacists",
    ),
    "consultationsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Your requests and past consultations",
    ),
    "consultationsEmpty": MessageLookupByLibrary.simpleMessage(
      "No consultations yet. Choose a pharmacist to start.",
    ),
    "consultationsLoadError": MessageLookupByLibrary.simpleMessage(
      "Couldn't load your consultations",
    ),
    "statusLabelPending": MessageLookupByLibrary.simpleMessage(
      "Waiting",
    ),
    "statusLabelAccepted": MessageLookupByLibrary.simpleMessage(
      "Awaiting payment",
    ),
    "statusLabelActive": MessageLookupByLibrary.simpleMessage(
      "Active",
    ),
    "statusLabelCompleted": MessageLookupByLibrary.simpleMessage(
      "Completed",
    ),
    "statusLabelRejected": MessageLookupByLibrary.simpleMessage(
      "Declined",
    ),
    "statusLabelExpired": MessageLookupByLibrary.simpleMessage(
      "Expired",
    ),
    "chatTitle": MessageLookupByLibrary.simpleMessage(
      "Pharmacist chat",
    ),
    "chatEmpty": MessageLookupByLibrary.simpleMessage(
      "No messages yet. Say hello to your pharmacist.",
    ),
    "chatMessageHint": MessageLookupByLibrary.simpleMessage(
      "Type a message",
    ),
    "chatConnecting": MessageLookupByLibrary.simpleMessage(
      "Connecting…",
    ),
    "chatReconnecting": MessageLookupByLibrary.simpleMessage(
      "Connection lost. Reconnecting…",
    ),
    "chatReadOnlyNotice": MessageLookupByLibrary.simpleMessage(
      "This consultation is completed. The chat is read-only.",
    ),
    "chatSendFailed": MessageLookupByLibrary.simpleMessage(
      "Message could not be sent. Please try again.",
    ),
    "chatLoadError": MessageLookupByLibrary.simpleMessage(
      "Couldn't load the chat",
    ),
    "chatAttachTooltip": MessageLookupByLibrary.simpleMessage(
      "Send a photo",
    ),
    "chatImageTooLarge": MessageLookupByLibrary.simpleMessage(
      "The image is larger than 5 MB.",
    ),
    "chatImageUploadFailed": MessageLookupByLibrary.simpleMessage(
      "The image could not be sent. Please try again.",
    ),
    "chatImageLoadFailed": MessageLookupByLibrary.simpleMessage(
      "Couldn't load the image",
    ),
    "symptomsHelper": MessageLookupByLibrary.simpleMessage(
      "Write in Arabic or English. The pharmacist sees it exactly as you type it.",
    ),
    "durationLabel": MessageLookupByLibrary.simpleMessage(
      "Duration",
    ),
    "duration24Hours": MessageLookupByLibrary.simpleMessage(
      "24 hours",
    ),
    "whatHappensNextTitle": MessageLookupByLibrary.simpleMessage(
      "What happens next",
    ),
    "whatHappensStep1": MessageLookupByLibrary.simpleMessage(
      "The pharmacist reviews your request and accepts or declines it.",
    ),
    "whatHappensStep2": MessageLookupByLibrary.simpleMessage(
      "You pay the fee, which is confirmed when the pharmacist accepts.",
    ),
    "whatHappensStep3": MessageLookupByLibrary.simpleMessage(
      "Your chat with the pharmacist opens.",
    ),
    "yourRequestTitle": MessageLookupByLibrary.simpleMessage(
      "Your request",
    ),
    "symptomsSectionLabel": MessageLookupByLibrary.simpleMessage(
      "Symptoms",
    ),
    "consentCheckboxTitle": MessageLookupByLibrary.simpleMessage(
      "I consent to share my clinical summary",
    ),
    "consentCheckboxBody": MessageLookupByLibrary.simpleMessage(
      "The pharmacist reads it before accepting your request. Every time it is read, this is recorded in an audit log.",
    ),
    "consentRequiredNote": MessageLookupByLibrary.simpleMessage(
      "Consent is needed to send the request. You can untick it before sending.",
    ),
    "viewHealthSummaryLink": MessageLookupByLibrary.simpleMessage(
      "View your health summary",
    ),
    "noPaymentNowTitle": MessageLookupByLibrary.simpleMessage(
      "No payment now",
    ),
    "noPaymentNowBody": MessageLookupByLibrary.simpleMessage(
      "You pay only after the pharmacist accepts. The final fee is confirmed at that point.",
    ),
    "timeLeftLabel": MessageLookupByLibrary.simpleMessage(
      "Time left to respond",
    ),
    "expiresAroundLabel": MessageLookupByLibrary.simpleMessage(
      "Expires around",
    ),
    "minutesUnit": MessageLookupByLibrary.simpleMessage(
      "min",
    ),
    "hoursUnit": MessageLookupByLibrary.simpleMessage(
      "h",
    ),
    "timeApproxNote": MessageLookupByLibrary.simpleMessage(
      "Approximate. The status changes only when the pharmacist responds or the request times out.",
    ),
    "stepRequested": MessageLookupByLibrary.simpleMessage(
      "Requested",
    ),
    "stepAccepted": MessageLookupByLibrary.simpleMessage(
      "Accepted",
    ),
    "stepPaid": MessageLookupByLibrary.simpleMessage(
      "Paid",
    ),
    "stepChat": MessageLookupByLibrary.simpleMessage(
      "Chat",
    ),
    "stepCompleted": MessageLookupByLibrary.simpleMessage(
      "Completed",
    ),
    "yourComplaintLabel": MessageLookupByLibrary.simpleMessage(
      "Your complaint",
    ),
    "requestedLabel": MessageLookupByLibrary.simpleMessage(
      "Requested",
    ),
    "acceptedAtLabel": MessageLookupByLibrary.simpleMessage(
      "Accepted",
    ),
    "referenceLabel": MessageLookupByLibrary.simpleMessage(
      "Reference",
    ),
    "pharmacistLabel": MessageLookupByLibrary.simpleMessage(
      "Pharmacist",
    ),
    "refreshAction": MessageLookupByLibrary.simpleMessage(
      "Refresh",
    ),
    "autoUpdateNote": MessageLookupByLibrary.simpleMessage(
      "Updates automatically while this screen is open.",
    ),
    "paymentNeededNote": MessageLookupByLibrary.simpleMessage(
      "Payment is needed to open the chat. It opens right after payment is confirmed.",
    ),
    "agreedFeeLabel": MessageLookupByLibrary.simpleMessage(
      "Agreed fee",
    ),
    "timelineTitle": MessageLookupByLibrary.simpleMessage(
      "Timeline",
    ),
    "rejectedFinalLabel": MessageLookupByLibrary.simpleMessage(
      "Rejected · final",
    ),
    "expiredFinalLabel": MessageLookupByLibrary.simpleMessage(
      "Expired · final",
    ),
    "reasonFromPharmacist": MessageLookupByLibrary.simpleMessage(
      "Reason from the pharmacist",
    ),
    "shownAsWrittenNote": MessageLookupByLibrary.simpleMessage(
      "Shown as written by the pharmacist.",
    ),
    "findAnotherPharmacistButton": MessageLookupByLibrary.simpleMessage(
      "Find another pharmacist",
    ),
    "backToHomeButton": MessageLookupByLibrary.simpleMessage(
      "Back to home",
    ),
    "statusPendingBodyShort": MessageLookupByLibrary.simpleMessage(
      "The pharmacist hasn't responded yet. You only pay after your request is accepted.",
    ),
    "statusRejectedBodyShort": MessageLookupByLibrary.simpleMessage(
      "This consultation is closed and you were not charged. You can send a new request to another pharmacist.",
    ),
    "paymentTitle": MessageLookupByLibrary.simpleMessage(
      "Payment",
    ),
    "reviewAndPayTitle": MessageLookupByLibrary.simpleMessage(
      "Review and pay",
    ),
    "reviewAndPaySubtitle": MessageLookupByLibrary.simpleMessage(
      "Check the details, then confirm to open your chat.",
    ),
    "consultationLabel": MessageLookupByLibrary.simpleMessage(
      "Consultation",
    ),
    "feeSectionLabel": MessageLookupByLibrary.simpleMessage(
      "Fee",
    ),
    "totalToPayLabel": MessageLookupByLibrary.simpleMessage(
      "Total to pay",
    ),
    "agreedFeeNote": MessageLookupByLibrary.simpleMessage(
      "Agreed fee set when the pharmacist accepted. It can't be changed here.",
    ),
    "securePaymentTitle": MessageLookupByLibrary.simpleMessage(
      "Secure payment",
    ),
    "securePaymentBody": MessageLookupByLibrary.simpleMessage(
      "Processed by our payment gateway when you confirm.",
    ),
    "confirmAndPayButton": MessageLookupByLibrary.simpleMessage(
      "Confirm and pay",
    ),
    "backToConsultationButton": MessageLookupByLibrary.simpleMessage(
      "Back to consultation",
    ),
    "paymentPaidPill": MessageLookupByLibrary.simpleMessage(
      "Paid",
    ),
    "paymentSuccessTitle": MessageLookupByLibrary.simpleMessage(
      "Payment successful",
    ),
    "paymentSuccessBody": MessageLookupByLibrary.simpleMessage(
      "Your chat is now open. You can start describing how you feel.",
    ),
    "amountPaidLabel": MessageLookupByLibrary.simpleMessage(
      "Amount paid",
    ),
    "paymentIdLabel": MessageLookupByLibrary.simpleMessage(
      "Payment ID",
    ),
    "transactionIdLabel": MessageLookupByLibrary.simpleMessage(
      "Transaction ID",
    ),
    "dateLabel": MessageLookupByLibrary.simpleMessage(
      "Date",
    ),
    "goToHomeButton": MessageLookupByLibrary.simpleMessage(
      "Go to home",
    ),
    "paymentFailedPill": MessageLookupByLibrary.simpleMessage(
      "Failed",
    ),
    "paymentFailedTitle": MessageLookupByLibrary.simpleMessage(
      "Payment failed",
    ),
    "paymentFailedBody": MessageLookupByLibrary.simpleMessage(
      "The payment didn't go through. Your consultation is still accepted, so you can try again.",
    ),
    "amountLabel": MessageLookupByLibrary.simpleMessage(
      "Amount",
    ),
    "attemptedLabel": MessageLookupByLibrary.simpleMessage(
      "Attempted",
    ),
    "paymentFailedNote": MessageLookupByLibrary.simpleMessage(
      "Check your connection, then try again. If you're not sure whether you were charged, go back to the consultation first to see its current status.",
    ),
    "continueToPaymentButton": MessageLookupByLibrary.simpleMessage(
      "Continue to payment",
    ),
    "consultationsFilterAll": MessageLookupByLibrary.simpleMessage(
      "All",
    ),
    "consultationsFilterActive": MessageLookupByLibrary.simpleMessage(
      "Active",
    ),
    "consultationsFilterPending": MessageLookupByLibrary.simpleMessage(
      "Pending",
    ),
    "consultationsFilterCompleted": MessageLookupByLibrary.simpleMessage(
      "Completed",
    ),
    "openChatButton": MessageLookupByLibrary.simpleMessage(
      "Open chat",
    ),
    "joinVideoButton": MessageLookupByLibrary.simpleMessage(
      "Join video call",
    ),
    "videoOpenFailed": MessageLookupByLibrary.simpleMessage(
      "Couldn't open the video call link.",
    ),
    "viewPrescriptionButton": MessageLookupByLibrary.simpleMessage(
      "View prescription",
    ),
    "prescriptionTitle": MessageLookupByLibrary.simpleMessage(
      "Herbal prescription",
    ),
    "prescriptionNumberLabel": MessageLookupByLibrary.simpleMessage(
      "Prescription no.",
    ),
    "prescriptionIssuedLabel": MessageLookupByLibrary.simpleMessage(
      "Issued on",
    ),
    "prescriptionDurationLabel": MessageLookupByLibrary.simpleMessage(
      "Duration",
    ),
    "daysUnit": MessageLookupByLibrary.simpleMessage(
      "days",
    ),
    "diagnosisLabel": MessageLookupByLibrary.simpleMessage(
      "Diagnosis",
    ),
    "herbsLabel": MessageLookupByLibrary.simpleMessage(
      "Prescribed herbs",
    ),
    "dosageLabel": MessageLookupByLibrary.simpleMessage(
      "Dosage",
    ),
    "frequencyLabel": MessageLookupByLibrary.simpleMessage(
      "Frequency",
    ),
    "preparationLabel": MessageLookupByLibrary.simpleMessage(
      "Preparation",
    ),
    "interactionWarningsLabel": MessageLookupByLibrary.simpleMessage(
      "Interaction warnings",
    ),
    "lifestyleLabel": MessageLookupByLibrary.simpleMessage(
      "Diet and lifestyle",
    ),
    "noHerbsListed": MessageLookupByLibrary.simpleMessage(
      "No herbs listed.",
    ),
  };
}