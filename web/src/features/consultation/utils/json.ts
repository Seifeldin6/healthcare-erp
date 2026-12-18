import type { PrescriptionItemDto, PrescriptionItemType } from '../api/consultationApi';

/**
 * Tolerant JSON parsing for the backend's stringified-array fields
 * (`allergiesJson`, `activeHerbalPrescriptionsJson`, ...). The backend
 * stores these as JSON *strings* (contract §3.2), and a malformed value
 * must never crash the page — callers fall back to showing the raw
 * string.
 *
 * NOTE: `prescribedHerbsJson` is GONE in the new backend (679a664) —
 * prescriptions are a real `items[]` array on the DTO, so the old
 * `parsePrescribedHerbs` / `normalizePrescribedHerb` helpers were
 * removed with it. Only the clinical summary's
 * `activeHerbalPrescriptionsJson` still needs JSON parsing, and its
 * items are now the unified `PrescriptionItemDto` shape (see below).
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
 * Normalize one raw unified prescription item to a camelCase
 * `PrescriptionItemDto`.
 *
 * The backend serializes the summary's active prescriptions with
 * PascalCase keys (`ItemType`, `HerbId`, `Name`, `Dosage`,
 * `Frequency`, `Duration`, `Instructions`) — unlike the camelCase
 * outer DTOs — so both casings are accepted (camelCase wins when both
 * are present). `duration` is a free-text string; `itemType` must be
 * Herb or Medication (anything else → null, so the caller keeps its
 * raw-string fallback). Returns null when the item has no usable name.
 */
export function normalizePrescriptionItem(v: unknown): PrescriptionItemDto | null {
  if (typeof v !== 'object' || v === null) return null;
  const o = v as Record<string, unknown>;
  const name = readStringField(o, 'name', 'Name');
  if (name === null || name.trim() === '') return null;
  const rawType = readStringField(o, 'itemType', 'ItemType');
  const itemType: PrescriptionItemType | null =
    rawType === 'Herb' || rawType === 'Medication' ? rawType : null;
  if (itemType === null) return null;
  return {
    id: readStringField(o, 'id', 'Id'),
    itemType,
    herbId: readStringField(o, 'herbId', 'HerbId'),
    name,
    dosage: readStringField(o, 'dosage', 'Dosage') ?? '',
    frequency: readStringField(o, 'frequency', 'Frequency'),
    duration: readStringField(o, 'duration', 'Duration'),
    instructions: readStringField(o, 'instructions', 'Instructions'),
  };
}

/**
 * A unified prescription item is valid when it normalizes to an item
 * carrying a name and a Herb/Medication type (either casing). NOTE:
 * this guard checks validity only — it does NOT normalize, so
 * `parseJsonArray(value, isPrescriptionItem)` still returns the raw
 * (possibly PascalCase) objects. Use `normalizePrescriptionItem` to
 * get normalized items.
 */
export function isPrescriptionItem(v: unknown): v is PrescriptionItemDto {
  return normalizePrescriptionItem(v) !== null;
}

export interface ActiveHerbalPrescription {
  prescriptionNumber: string | null;
  prescriptionId: string | null;
  consultationId: string | null;
  issuedAtUtc: string | null;
  items: PrescriptionItemDto[];
}

/**
 * Parse the clinical summary's `activeHerbalPrescriptionsJson`: an array
 * of prescription OBJECTS (not the flat item array of a prescription
 * DTO). Each object carries its own `Items` array plus
 * `PrescriptionNumber` / `IssuedAtUtc` / `ConsultationId` /
 * `PrescriptionId` — the backend serializes these with PascalCase keys,
 * so both casings are accepted (camelCase wins). Tolerant like
 * `parseJsonArray`: malformed JSON, a non-array, a non-object item, a
 * non-array `Items`, or any item without a name/type returns null so
 * the caller shows the raw string instead. A missing `Items` means "no
 * items listed" for that prescription, not a failure.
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
      const itemsRaw = o.items ?? o.Items;
      const prescriptionItems: PrescriptionItemDto[] = [];
      if (itemsRaw !== undefined && itemsRaw !== null) {
        if (!Array.isArray(itemsRaw)) return null;
        for (const h of itemsRaw) {
          const item = normalizePrescriptionItem(h);
          if (item === null) return null;
          prescriptionItems.push(item);
        }
      }
      items.push({
        prescriptionNumber: readStringField(o, 'prescriptionNumber', 'PrescriptionNumber'),
        prescriptionId: readStringField(o, 'prescriptionId', 'PrescriptionId'),
        consultationId: readStringField(o, 'consultationId', 'ConsultationId'),
        issuedAtUtc: readStringField(o, 'issuedAtUtc', 'IssuedAtUtc'),
        items: prescriptionItems,
      });
    }
    return items;
  } catch {
    return null;
  }
}
