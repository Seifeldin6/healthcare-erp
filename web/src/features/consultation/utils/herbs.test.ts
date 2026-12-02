import { describe, expect, it } from 'vitest';
import type { HerbResponse } from '../api/herbApi';
import type { PrescribedHerbItem } from '../api/consultationApi';
import { buildHerbLookup, herbLabel, resolveHerbName } from './herbs';

const GINGER: HerbResponse = {
  id: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
  scientificName: 'Zingiber officinale',
  arabicCommonName: 'زنجبيل',
  englishCommonName: 'Ginger',
  activeIngredients: 'Gingerol',
  contraindicationsJson: '[]',
  standardPreparationForms: 'Tea',
  isApprovedForPrescription: true,
};

const MINT: HerbResponse = {
  id: 'h2',
  scientificName: 'Mentha piperita',
  arabicCommonName: 'نعناع',
  englishCommonName: null,
  activeIngredients: 'Menthol',
  contraindicationsJson: '[]',
  standardPreparationForms: 'Tea',
  isApprovedForPrescription: true,
};

describe('herbLabel', () => {
  it('Arabic UI prefers the Arabic name', () => {
    expect(herbLabel(GINGER, 'ar')).toBe('زنجبيل');
  });

  it('English UI prefers the English name', () => {
    expect(herbLabel(GINGER, 'en')).toBe('Ginger');
  });

  it('falls back to the other language when the preferred name is missing', () => {
    expect(herbLabel(MINT, 'en')).toBe('نعناع');
    expect(herbLabel({ ...MINT, arabicCommonName: null }, 'ar')).toBe('Mentha piperita');
  });

  it('falls back to the scientific name, then the id', () => {
    expect(herbLabel({ ...MINT, arabicCommonName: null, englishCommonName: null }, 'en')).toBe(
      'Mentha piperita',
    );
    expect(
      herbLabel({ ...MINT, arabicCommonName: null, englishCommonName: null, scientificName: null }, 'en'),
    ).toBe('h2');
  });
});

describe('resolveHerbName', () => {
  const byId = buildHerbLookup([GINGER, MINT]);

  it('resolves a catalog herbId to the current UI language (fixes old prescriptions)', () => {
    const stored: PrescribedHerbItem = {
      herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
      herbName: 'زنجبيل',
      dosage: '4',
      preparationInstructions: 'nj',
      frequency: null,
      durationDays: null,
    };
    expect(resolveHerbName(stored, byId, 'en')).toBe('Ginger');
    expect(resolveHerbName(stored, byId, 'ar')).toBe('زنجبيل');
  });

  it('a custom herb (null id) shows its typed text in both languages', () => {
    const custom: PrescribedHerbItem = {
      herbId: null,
      herbName: 'بابونج',
      dosage: '1 tsp',
      preparationInstructions: 'Boil',
      frequency: null,
      durationDays: null,
    };
    expect(resolveHerbName(custom, byId, 'en')).toBe('بابونج');
    expect(resolveHerbName(custom, byId, 'ar')).toBe('بابونج');
  });

  it('an unknown herbId falls back to the stored name', () => {
    const unknown: PrescribedHerbItem = {
      herbId: 'no-such-herb',
      herbName: 'زنجبيل',
      dosage: '4',
      preparationInstructions: null,
      frequency: null,
      durationDays: null,
    };
    expect(resolveHerbName(unknown, byId, 'en')).toBe('زنجبيل');
  });
});
