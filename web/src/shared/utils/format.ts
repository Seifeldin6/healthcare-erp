import type { Language } from '@/shared/types/common';

/**
 * Date / money / id formatting for server data.
 *
 * Numbers stay in Western digits in both languages (Arabic-Indic digits
 * would make amounts and short ids harder to copy and compare); only the
 * surrounding label is localized. Dates use the locale's medium date +
 * short time.
 */
export function formatDateTime(
  value: string | null | undefined,
  language: Language,
  timeZone?: string,
): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-GB', {
    dateStyle: 'medium',
    timeStyle: 'short',
    // No timeZone = the device zone (the historical default — every
    // existing caller keeps its behavior). Pass e.g. 'Africa/Cairo'
    // to pin the wall time to Egypt (AvailabilityPage).
    ...(timeZone ? { timeZone } : {}),
  }).format(date);
}

/** Agreed fee / consultation fee: amount + localized currency label. */
export function formatFee(amount: number, language: Language): string {
  return `${amount} ${language === 'ar' ? 'ج.م.' : 'EGP'}`;
}

/** Server amount + the server's currency code (EGP shown as the local label in Arabic). */
export function formatMoney(amount: number | null | undefined, currency: string | null | undefined, language: Language): string {
  if (amount === null || amount === undefined || Number.isNaN(amount)) return '—';
  const code = currency || 'EGP';
  const label = language === 'ar' && code === 'EGP' ? 'ج.م.' : code;
  const value = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 }).format(amount);
  return `${value} ${label}`;
}

/** Date only, no time — e.g. a date of birth. */
export function formatDate(value: string | null | undefined, language: Language): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return '—';
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-GB', {
    dateStyle: 'medium',
  }).format(date);
}

/**
 * Full years between a date of birth and `asOf` (today by default).
 * Null for an empty, invalid, or future date of birth.
 */
export function calculateAge(
  dateOfBirth: string | null | undefined,
  asOf: Date = new Date(),
): number | null {
  if (!dateOfBirth) return null;
  const dob = new Date(dateOfBirth);
  if (Number.isNaN(dob.getTime())) return null;
  let age = asOf.getFullYear() - dob.getFullYear();
  const monthDiff = asOf.getMonth() - dob.getMonth();
  if (monthDiff < 0 || (monthDiff === 0 && asOf.getDate() < dob.getDate())) age -= 1;
  return age < 0 ? null : age;
}

const GENDER_LABELS: Record<string, { ar: string; en: string }> = {
  Male: { ar: 'ذكر', en: 'Male' },
  Female: { ar: 'أنثى', en: 'Female' },
};

/** Backend `Gender` enum (Male/Female) as a localized label; unknown values pass through raw. */
export function formatGender(value: string | null | undefined, language: Language): string {
  if (!value) return '—';
  return GENDER_LABELS[value]?.[language] ?? value;
}

const BLOOD_TYPE_LABELS: Record<string, { ar: string; en: string }> = {
  APositive: { ar: 'A+', en: 'A+' },
  ANegative: { ar: 'A−', en: 'A−' },
  BPositive: { ar: 'B+', en: 'B+' },
  BNegative: { ar: 'B−', en: 'B−' },
  ABPositive: { ar: 'AB+', en: 'AB+' },
  ABNegative: { ar: 'AB−', en: 'AB−' },
  OPositive: { ar: 'O+', en: 'O+' },
  ONegative: { ar: 'O−', en: 'O−' },
  Unknown: { ar: 'غير معروف', en: 'Unknown' },
};

/** Backend `BloodType` enum as a localized label; unknown values pass through raw. */
export function formatBloodType(value: string | null | undefined, language: Language): string {
  if (!value) return '—';
  return BLOOD_TYPE_LABELS[value]?.[language] ?? value;
}

const VIDEO_SESSION_STATUS_LABELS: Record<string, { ar: string; en: string }> = {
  Ringing: { ar: 'قيد الاتصال', en: 'Ringing' },
  Active: { ar: 'جارية', en: 'Active' },
  Ended: { ar: 'انتهت', en: 'Ended' },
  Missed: { ar: 'فائتة', en: 'Missed' },
};

const SYMPTOM_SEVERITY_LABELS: Record<string, { ar: string; en: string }> = {
  Mild: { ar: 'خفيفة', en: 'Mild' },
  Moderate: { ar: 'متوسطة', en: 'Moderate' },
  Severe: { ar: 'شديدة', en: 'Severe' },
};

/** Backend `SymptomSeverity` enum (guide §3.6) as a localized label; unknown values pass through raw. */
export function formatSymptomSeverity(
  value: string | null | undefined,
  language: Language,
): string {
  if (!value) return '—';
  return SYMPTOM_SEVERITY_LABELS[value]?.[language] ?? value;
}

/**
 * The 12 red-flag rule codes (guide §3.6, `RedFlagRules.cs` in the
 * intake patch — codes + labels copied from there, not guessed).
 * Unknown codes pass through raw — the backend may add rules the
 * contract does not list yet.
 */
export const RED_FLAG_RULE_CODES: readonly string[] = [
  'chest-pain',
  'breathing-difficulty',
  'bleeding',
  'loss-of-consciousness',
  'stroke-signs',
  'severe-allergic-reaction',
  'stiff-neck',
  'suicidal-thoughts',
  'severe-abdominal-pain',
  'seizure',
  'worst-headache',
  'overdose',
];

const RED_FLAG_LABELS: Record<string, { ar: string; en: string }> = {
  'chest-pain': { ar: 'ألم في الصدر', en: 'Chest pain' },
  'breathing-difficulty': { ar: 'ضيق في النفس', en: 'Difficulty breathing' },
  bleeding: { ar: 'نزيف', en: 'Bleeding' },
  'loss-of-consciousness': { ar: 'فقدان الوعي', en: 'Loss of consciousness' },
  'stroke-signs': { ar: 'علامات جلطة/سكتة', en: 'Stroke signs' },
  'severe-allergic-reaction': { ar: 'تفاعل تحسسي شديد', en: 'Severe allergic reaction' },
  'stiff-neck': { ar: 'تيبس الرقبة', en: 'Stiff neck' },
  'suicidal-thoughts': { ar: 'أفكار انتحارية', en: 'Suicidal thoughts' },
  'severe-abdominal-pain': { ar: 'ألم بطن شديد', en: 'Severe abdominal pain' },
  seizure: { ar: 'تشنجات', en: 'Seizure' },
  'worst-headache': { ar: 'أسوأ صداع', en: 'Worst-ever headache' },
  overdose: { ar: 'جرعة زائدة', en: 'Overdose' },
};

/** A red-flag rule code as a localized label; unknown codes pass through raw. */
export function formatRedFlag(code: string, language: Language): string {
  return RED_FLAG_LABELS[code]?.[language] ?? code;
}

/**
 * Backend video `sessionStatus` (contract §3.5: "Ringing" | "Active" |
 * "Ended" | "Missed") as a localized label. Any other value passes
 * through raw — the backend may report states the contract does not list.
 */
export function formatVideoSessionStatus(
  value: string | null | undefined,
  language: Language,
): string {
  if (!value) return '—';
  return VIDEO_SESSION_STATUS_LABELS[value]?.[language] ?? value;
}

/** First 8 chars of a Guid — the honest short form used wherever a name is unavailable. */
export function shortId(id: string): string {
  return id.slice(0, 8);
}
