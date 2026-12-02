import { describe, expect, it } from 'vitest';
import {
  calculateAge,
  formatBloodType,
  formatDate,
  formatDateTime,
  formatFee,
  formatGender,
  formatRedFlag,
  formatSymptomSeverity,
  formatVideoSessionStatus,
  shortId,
} from './format';

describe('formatDateTime', () => {
  it('formats an ISO date in English', () => {
    const out = formatDateTime('2026-10-20T10:10:00Z', 'en');
    expect(out).toContain('2026');
    expect(out).toContain('Oct');
  });

  it('formats an ISO date in Arabic (Arabic-Indic year)', () => {
    const out = formatDateTime('2026-10-20T10:10:00Z', 'ar');
    expect(out).toContain('٢٠٢٦');
  });

  it('returns — for null / undefined / invalid', () => {
    expect(formatDateTime(null, 'en')).toBe('—');
    expect(formatDateTime(undefined, 'ar')).toBe('—');
    expect(formatDateTime('not-a-date', 'en')).toBe('—');
  });

  it('formats in an explicit time zone instead of the device zone', () => {
    // January: Egypt is on standard time (EET, UTC+2), so 10:10 UTC is
    // 12:10 in Cairo. A summer instant would be ambiguous (Egypt DST).
    const cairo = formatDateTime('2026-01-20T10:10:00Z', 'en', 'Africa/Cairo');
    const utc = formatDateTime('2026-01-20T10:10:00Z', 'en', 'UTC');
    expect(utc).toContain('10:10');
    expect(cairo).toContain('12:10');
    expect(cairo).not.toBe(utc);
  });
});

describe('formatFee', () => {
  it('uses ج.م. in Arabic and EGP in English, Western digits in both', () => {
    expect(formatFee(150, 'ar')).toBe('150 ج.م.');
    expect(formatFee(150, 'en')).toBe('150 EGP');
    expect(formatFee(150.5, 'en')).toBe('150.5 EGP');
  });
});

describe('shortId', () => {
  it('takes the first 8 chars of a Guid', () => {
    expect(shortId('44444444-4444-4444-4444-444444444444')).toBe('44444444');
  });
});

describe('formatDate', () => {
  it('formats a date without time', () => {
    const out = formatDate('1990-01-01', 'en');
    expect(out).toContain('1990');
    expect(out).toContain('Jan');
  });

  it('returns — for null / undefined / invalid', () => {
    expect(formatDate(null, 'en')).toBe('—');
    expect(formatDate(undefined, 'ar')).toBe('—');
    expect(formatDate('not-a-date', 'en')).toBe('—');
  });
});

describe('calculateAge', () => {
  const asOf = new Date('2026-11-30T12:00:00');

  it('counts full years from the date of birth', () => {
    expect(calculateAge('1990-01-01', asOf)).toBe(36);
  });

  it('does not count a birthday that has not happened yet this year', () => {
    expect(calculateAge('1990-12-15', asOf)).toBe(35);
  });

  it('counts a birthday that is today', () => {
    expect(calculateAge('2000-11-30', asOf)).toBe(26);
  });

  it('returns null for empty, invalid, or future dates of birth', () => {
    expect(calculateAge(null, asOf)).toBeNull();
    expect(calculateAge('', asOf)).toBeNull();
    expect(calculateAge('not-a-date', asOf)).toBeNull();
    expect(calculateAge('2027-01-01', asOf)).toBeNull();
  });
});

describe('formatGender', () => {
  it('localizes the backend Gender enum', () => {
    expect(formatGender('Male', 'ar')).toBe('ذكر');
    expect(formatGender('Male', 'en')).toBe('Male');
    expect(formatGender('Female', 'ar')).toBe('أنثى');
    expect(formatGender('Female', 'en')).toBe('Female');
  });

  it('passes unknown values through raw and — for empty', () => {
    expect(formatGender('Other', 'ar')).toBe('Other');
    expect(formatGender(null, 'ar')).toBe('—');
  });
});

describe('formatBloodType', () => {
  it('localizes the backend BloodType enum', () => {
    expect(formatBloodType('APositive', 'ar')).toBe('A+');
    expect(formatBloodType('ABNegative', 'en')).toBe('AB−');
    expect(formatBloodType('OPositive', 'ar')).toBe('O+');
    expect(formatBloodType('Unknown', 'ar')).toBe('غير معروف');
    expect(formatBloodType('Unknown', 'en')).toBe('Unknown');
  });

  it('passes unknown values through raw and — for empty', () => {
    expect(formatBloodType('X', 'ar')).toBe('X');
    expect(formatBloodType(null, 'en')).toBe('—');
  });
});

describe('formatVideoSessionStatus', () => {
  it('localizes the contract session states (Ringing / Active / Ended / Missed)', () => {
    expect(formatVideoSessionStatus('Ringing', 'ar')).toBe('قيد الاتصال');
    expect(formatVideoSessionStatus('Active', 'ar')).toBe('جارية');
    expect(formatVideoSessionStatus('Ended', 'ar')).toBe('انتهت');
    expect(formatVideoSessionStatus('Ended', 'en')).toBe('Ended');
    expect(formatVideoSessionStatus('Missed', 'ar')).toBe('فائتة');
  });

  it('passes unlisted states through raw and — for empty', () => {
    expect(formatVideoSessionStatus('Completed', 'ar')).toBe('Completed');
    expect(formatVideoSessionStatus(null, 'ar')).toBe('—');
  });
});

describe('formatSymptomSeverity', () => {
  it('localizes the backend SymptomSeverity enum (Mild / Moderate / Severe)', () => {
    expect(formatSymptomSeverity('Mild', 'ar')).toBe('خفيفة');
    expect(formatSymptomSeverity('Moderate', 'ar')).toBe('متوسطة');
    expect(formatSymptomSeverity('Severe', 'ar')).toBe('شديدة');
    expect(formatSymptomSeverity('Severe', 'en')).toBe('Severe');
  });

  it('passes unknown values through raw and — for empty', () => {
    expect(formatSymptomSeverity('Extreme', 'ar')).toBe('Extreme');
    expect(formatSymptomSeverity(null, 'en')).toBe('—');
    expect(formatSymptomSeverity(undefined, 'ar')).toBe('—');
  });
});

describe('formatRedFlag', () => {
  it('localizes all 12 backend rule codes (RedFlagRules.cs)', () => {
    expect(formatRedFlag('chest-pain', 'ar')).toBe('ألم في الصدر');
    expect(formatRedFlag('chest-pain', 'en')).toBe('Chest pain');
    expect(formatRedFlag('breathing-difficulty', 'ar')).toBe('ضيق في النفس');
    expect(formatRedFlag('bleeding', 'ar')).toBe('نزيف');
    expect(formatRedFlag('loss-of-consciousness', 'ar')).toBe('فقدان الوعي');
    expect(formatRedFlag('stroke-signs', 'ar')).toBe('علامات جلطة/سكتة');
    expect(formatRedFlag('severe-allergic-reaction', 'ar')).toBe('تفاعل تحسسي شديد');
    expect(formatRedFlag('stiff-neck', 'ar')).toBe('تيبس الرقبة');
    expect(formatRedFlag('suicidal-thoughts', 'ar')).toBe('أفكار انتحارية');
    expect(formatRedFlag('severe-abdominal-pain', 'ar')).toBe('ألم بطن شديد');
    expect(formatRedFlag('seizure', 'ar')).toBe('تشنجات');
    expect(formatRedFlag('worst-headache', 'ar')).toBe('أسوأ صداع');
    expect(formatRedFlag('overdose', 'ar')).toBe('جرعة زائدة');
  });

  it('passes unknown rule codes through raw — the backend may add rules', () => {
    expect(formatRedFlag('new-rule', 'ar')).toBe('new-rule');
  });
});
