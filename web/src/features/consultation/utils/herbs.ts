import type { Language } from '@/shared/types/common';
import type { HerbResponse } from '../api/herbApi';
import type { PrescriptionItemDto } from '../api/consultationApi';

/**
 * Language-aware catalog herb name.
 *
 * The old `herbLabel` always returned the Arabic name first, so the
 * English UI showed "زنجبيل" everywhere (picker, stored herbName,
 * summary, recommendation). Arabic UI → Arabic name first, English UI
 * → English name first; scientific name, then id, as the last resorts.
 */
export function herbLabel(herb: HerbResponse, language: Language): string {
  const preferred = language === 'ar' ? herb.arabicCommonName : herb.englishCommonName;
  const fallback = language === 'ar' ? herb.englishCommonName : herb.arabicCommonName;
  return preferred ?? fallback ?? herb.scientificName ?? herb.id;
}

/** Index a herbs page by id for O(1) display-name resolution. */
export function buildHerbLookup(
  herbs: HerbResponse[] | null | undefined,
): Map<string, HerbResponse> {
  const byId = new Map<string, HerbResponse>();
  for (const herb of herbs ?? []) byId.set(herb.id, herb);
  return byId;
}

/**
 * Display name for a stored prescription item in the CURRENT UI
 * language.
 *
 * Herb items whose herbId resolves in the catalog show the catalog name
 * in the current language — this fixes OLD prescriptions too, e.g.
 * RX-20261130-70263328 was stored as "زنجبيل" but shows "Ginger" in
 * the English UI because its herbId points at catalog ginger.
 * Medication items, custom/typed herbs (herbId null) and unknown ids
 * fall back to the stored name verbatim — free text cannot be
 * translated, and showing the typed text is the correct behavior in
 * both languages.
 */
export function resolveHerbName(
  item: PrescriptionItemDto,
  byId: Map<string, HerbResponse>,
  language: Language,
): string {
  const catalog = item.herbId ? byId.get(item.herbId) : undefined;
  if (catalog) return herbLabel(catalog, language);
  return item.name ?? '';
}
