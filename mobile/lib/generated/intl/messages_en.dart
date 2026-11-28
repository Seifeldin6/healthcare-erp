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

  static String m0(current, total) => "Step ${current} of ${total}";

  static String m1(age) => "${age} years";

  final messages = _notInlinedMessages(_notInlinedMessages);
  static Map<String, Function> _notInlinedMessages(_) => <String, Function>{
    "accountDetailsSubtitle": MessageLookupByLibrary.simpleMessage(
      "Account details",
    ),
    "accountSectionTitle": MessageLookupByLibrary.simpleMessage("1 · ACCOUNT"),
    "alreadyHaveAccount": MessageLookupByLibrary.simpleMessage(
      "Already have an account?",
    ),
    "appName": MessageLookupByLibrary.simpleMessage("Shifa"),
    "appNameSecondary": MessageLookupByLibrary.simpleMessage("شفاء"),
    "backButton": MessageLookupByLibrary.simpleMessage("Back"),
    "bloodLabel": MessageLookupByLibrary.simpleMessage("Blood"),
    "bloodTypeLabel": MessageLookupByLibrary.simpleMessage("Blood type"),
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
    "editButton": MessageLookupByLibrary.simpleMessage("Edit"),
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
    "kgUnit": MessageLookupByLibrary.simpleMessage("kg"),
    "languageArabicOption": MessageLookupByLibrary.simpleMessage("العربية"),
    "languageEnglishOption": MessageLookupByLibrary.simpleMessage("English"),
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
    "maleOption": MessageLookupByLibrary.simpleMessage("Male"),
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
    "newToShifa": MessageLookupByLibrary.simpleMessage("New to Shifa? "),
    "notProvided": MessageLookupByLibrary.simpleMessage("Not provided"),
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
    "sectionAccount": MessageLookupByLibrary.simpleMessage("1 · ACCOUNT"),
    "sectionClinical": MessageLookupByLibrary.simpleMessage("3 · CLINICAL"),
    "sectionPersonal": MessageLookupByLibrary.simpleMessage("2 · PERSONAL"),
    "splashFooterAr": MessageLookupByLibrary.simpleMessage("صيدلية عن بُعد"),
    "splashFooterEn": MessageLookupByLibrary.simpleMessage("TELE-PHARMACY"),
    "splashTagline": MessageLookupByLibrary.simpleMessage(
      "Trusted pharmacy care, wherever you are.",
    ),
    "stepOfTotal": m0,
    "tapEditToChangeStep": MessageLookupByLibrary.simpleMessage(
      "Tap Edit to change a step",
    ),
    "tryAgainButton": MessageLookupByLibrary.simpleMessage("Try again"),
    "weightHint": MessageLookupByLibrary.simpleMessage("0.0"),
    "weightLabel": MessageLookupByLibrary.simpleMessage("Weight"),
    "yearsOld": m1,
  };
}
