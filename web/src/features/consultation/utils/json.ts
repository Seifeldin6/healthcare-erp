import type { PrescribedHerbItem } from '../api/consultationApi';

/**
 * Tolerant JSON parsing for the backend's stringified-array fields
 * (`allergiesJson`, `prescribedHerbsJson`, ...). The backend stores these
 * as JSON *strings* (contract §3.2), and a malformed value must never
 * crash the page — callers fall back to showing the raw string.
 */
export function parseJsonArray<T>(
  value: string | null | undefined,
  isItem: (v: unknown) => v is T,
): T[] | null {
  if (typeof value !== 'string' || value.trim() === '') return null;
  try {
    const parsed: unknown = JSON.parse(value);
    if (!Array.isArray(parsed) || !parsed.every(isItem)) return null;
    return parsed;
  } catch {
    return null;
  }
}

export const isString = (v: unknown): v is string => typeof v === 'string';

/** Read a string field from a raw object, accepting either casing; anything else becomes null. */
function readStringField(o: Record<string, unknown>, camel: string, pascal: string): string | null {
  const v = o[camel] ?? o[pascal];
  return typeof v === 'string' ? v : null;
}

/**
 * Normalize one raw prescribed-herb item to a camelCase `PrescribedHerbItem`.
 *
 * The backend stores `prescribedHerbsJson` with PascalCase keys (`HerbId`,
 * `HerbName`, `Dosage`, `PreparationInstructions`, `Frequency`,
 * `DurationDays`) — unlike the camelCase outer DTOs — so both casings are
 * accepted (camelCase wins when both are present). Returns null when the
 * item has no usable herb name, so the caller keeps its raw-string fallback.
 */
export function normalizePrescribedHerb(v: unknown): PrescribedHerbItem | null {
  if (typeof v !== 'object' || v === null) return null;
  const o = v as Record<string, unknown>;
  const herbName = readStringField(o, 'herbName', 'HerbName');
  if (herbName === null || herbName.trim() === '') return null;
  const durationRaw = o.durationDays ?? o.DurationDays;
  return {
    herbId: readStringField(o, 'herbId', 'HerbId'),
    herbName,
    dosage: readStringField(o, 'dosage', 'Dosage'),
    preparationInstructions: readStringField(o, 'preparationInstructions', 'PreparationInstructions'),
    frequency: readStringField(o, 'frequency', 'Frequency'),
    durationDays:
      typeof durationRaw === 'number' && Number.isFinite(durationRaw) ? durationRaw : null,
  };
}

/**
 * A prescribed-herb item is valid when it normalizes to an item carrying a
 * herb name (either casing). NOTE: this guard checks validity only — it does
 * NOT normalize, so `parseJsonArray(value, isPrescribedHerb)` still returns
 * the raw (possibly PascalCase) objects. Use `parsePrescribedHerbs` to get
 * normalized items.
 */
export function isPrescribedHerb(v: unknown): v is PrescribedHerbItem {
  return normalizePrescribedHerb(v) !== null;
}

/**
 * Parse `prescribedHerbsJson` into normalized camelCase items. Tolerant like
 * `parseJsonArray`: malformed JSON, a non-array, or any item without a herb
 * name returns null so the caller shows the raw string instead.
 */
export function parsePrescribedHerbs(
  value: string | null | undefined,
): PrescribedHerbItem[] | null {
  if (typeof value !== 'string' || value.trim() === '') return null;
  try {
    const parsed: unknown = JSON.parse(value);
    if (!Array.isArray(parsed)) return null;
    const items: PrescribedHerbItem[] = [];
    for (const raw of parsed) {
      const item = normalizePrescribedHerb(raw);
      if (item === null) return null;
      items.push(item);
    }
    return items;
  } catch {
    return null;
  }
}

export interface ActiveHerbalPrescription {
  prescriptionNumber: string | null;
  prescriptionId: string | null;
  consultationId: string | null;
  issuedAtUtc: string | null;
  herbs: PrescribedHerbItem[];
}

/**
 * Parse the clinical summary's `activeHerbalPrescriptionsJson`: an array
 * of prescription OBJECTS (not the flat herb array of
 * `prescribedHerbsJson`). Each object carries its own `Herbs` array plus
 * `PrescriptionNumber` / `IssuedAtUtc` / `ConsultationId` /
 * `PrescriptionId` — the backend serializes these with PascalCase keys,
 * so both casings are accepted (camelCase wins). Tolerant like
 * `parsePrescribedHerbs`: malformed JSON, a non-array, a non-object
 * item, a non-array `Herbs`, or any herb without a name returns null so
 * the caller shows the raw string instead. A missing `Herbs` means "no
 * herbs listed" for that prescription, not a failure.
 */
export function parseActiveHerbalPrescriptions(
  value: string | null | undefined,
): ActiveHerbalPrescription[] | null {
  if (typeof value !== 'string' || value.trim() === '') return null;
  try {
    const parsed: unknown = JSON.parse(value);
    if (!Array.isArray(parsed)) return null;
    const items: ActiveHerbalPrescription[] = [];
    for (const raw of parsed) {
      if (typeof raw !== 'object' || raw === null) return null;
      const o = raw as Record<string, unknown>;
      const herbsRaw = o.herbs ?? o.Herbs;
      const herbs: PrescribedHerbItem[] = [];
      if (herbsRaw !== undefined && herbsRaw !== null) {
        if (!Array.isArray(herbsRaw)) return null;
        for (const h of herbsRaw) {
          const herb = normalizePrescribedHerb(h);
          if (herb === null) return null;
          herbs.push(herb);
        }
      }
      items.push({
        prescriptionNumber: readStringField(o, 'prescriptionNumber', 'PrescriptionNumber'),
        prescriptionId: readStringField(o, 'prescriptionId', 'PrescriptionId'),
        consultationId: readStringField(o, 'consultationId', 'ConsultationId'),
        issuedAtUtc: readStringField(o, 'issuedAtUtc', 'IssuedAtUtc'),
        herbs,
      });
    }
    return items;
  } catch {
    return null;
  }
}
