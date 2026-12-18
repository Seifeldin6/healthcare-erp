import { describe, expect, it } from 'vitest';
import en from './en';
import ar from './ar';

type Tree = { [k: string]: string | Tree };
const PLURAL = /_(zero|one|two|few|many|other)$/;

/** Flattens to dotted keys, collapsing plural suffixes (English and Arabic legitimately differ there). */
function keys(tree: Tree, prefix = ''): Set<string> {
  const out = new Set<string>();
  for (const [k, v] of Object.entries(tree)) {
    const path = `${prefix}${k.replace(PLURAL, '')}`;
    if (typeof v === 'string') out.add(path);
    else for (const child of keys(v, `${path}.`)) out.add(child);
  }
  return out;
}

describe('translations', () => {
  const enKeys = keys(en as Tree);
  const arKeys = keys(ar as Tree);

  it('Arabic has every English key', () => {
    expect([...enKeys].filter((k) => !arKeys.has(k))).toEqual([]);
  });

  it('English has every Arabic key (no orphans)', () => {
    expect([...arKeys].filter((k) => !enKeys.has(k))).toEqual([]);
  });

  it('plural keys provide the forms each language needs', () => {
    const flat = (tree: Tree, prefix = ''): string[] =>
      Object.entries(tree).flatMap(([k, v]) => (typeof v === 'string' ? [`${prefix}${k}`] : flat(v, `${prefix}${k}.`)));
    const arFlat = flat(ar as Tree);
    const enFlat = flat(en as Tree);
    for (const k of enFlat.filter((x) => x.endsWith('_one'))) {
      const base = k.replace(/_one$/, '');
      expect(enFlat, base).toContain(`${base}_other`);
      // Arabic either defines every CLDR form, or one count-neutral string under the base key
      // (i18next falls back to the base key for any count).
      if (arFlat.includes(base)) continue;
      for (const f of ['one', 'two', 'few', 'many', 'other']) expect(arFlat, `${base}_${f}`).toContain(`${base}_${f}`);
    }
  });

  it('no empty strings', () => {
    const empties = (tree: Tree, prefix = ''): string[] =>
      Object.entries(tree).flatMap(([k, v]) => (typeof v === 'string' ? (v.trim() === '' ? [`${prefix}${k}`] : []) : empties(v, `${prefix}${k}.`)));
    expect([...empties(en as Tree), ...empties(ar as Tree)]).toEqual([]);
  });
});

describe('walk-in display labels (حجز مباشر / Direct booking)', () => {
  const at = (tree: Tree, path: string): string => {
    let node: string | Tree | undefined = tree;
    for (const part of path.split('.')) {
      node = typeof node === 'object' && node !== undefined ? node[part] : undefined;
    }
    return node as string;
  };

  /** [dotted key, Arabic, English] — the walk-in label translates cleanly ar ↔ en. */
  const pairs: Array<[string, string, string]> = [
    ['hospitalBookings.analytics.bySpecialty.columns.walkIn', 'حجز مباشر', 'Direct booking'],
    ['hospitalBookings.analytics.dailyTrends.columns.walkIn', 'حجز مباشر', 'Direct booking'],
    ['hospitalBookings.analytics.stats.walkInBookings', 'حجوزات مباشرة', 'Direct bookings'],
    ['hospitalBookings.bookings.walkIn', 'حجز مباشر جديد', 'New direct booking'],
    ['hospitalBookings.dashboards.reception.walkInButton', 'حجز مباشر جديد', 'New direct booking'],
    ['hospitalBookings.dashboards.reception.walkInTitle', 'حجز مباشر جديد', 'New direct booking'],
    ['hospitalBookings.toast.walkInCreated', 'تم إنشاء حجز مباشر.', 'Direct booking created.'],
    ['hospitalBookings.type.WalkIn', 'حجز مباشر', 'Direct booking'],
    ['hospitalBookings.walkIn.referral.WalkIn', 'حجز مباشر', 'Direct booking'],
    ['hospitalBookings.walkIn.title', 'حجز مباشر جديد', 'New direct booking'],
  ];

  it.each(pairs)('%s: ar %s ↔ en %s', (path, arValue, enValue) => {
    expect(at(ar as Tree, path)).toBe(arValue);
    expect(at(en as Tree, path)).toBe(enValue);
  });

  it('no Arabic walk-in string contains Latin "walk-in"', () => {
    for (const [path] of pairs) {
      expect(at(ar as Tree, path)).not.toMatch(/walk-in/i);
    }
  });
});
