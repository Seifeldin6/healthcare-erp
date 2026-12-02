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
      for (const f of ['one', 'two', 'few', 'many', 'other']) expect(arFlat, `${base}_${f}`).toContain(`${base}_${f}`);
    }
  });

  it('no empty strings', () => {
    const empties = (tree: Tree, prefix = ''): string[] =>
      Object.entries(tree).flatMap(([k, v]) => (typeof v === 'string' ? (v.trim() === '' ? [`${prefix}${k}`] : []) : empties(v, `${prefix}${k}.`)));
    expect([...empties(en as Tree), ...empties(ar as Tree)]).toEqual([]);
  });
});
