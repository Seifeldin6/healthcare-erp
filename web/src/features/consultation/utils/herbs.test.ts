import { describe, expect, it } from 'vitest';
import type { HerbResponse } from '../api/herbApi';
import type { PrescriptionItemDto } from '../api/consultationApi';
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
    const stored: PrescriptionItemDto = {
      itemType: 'Herb',
      herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
      name: 'زنجبيل',
      dosage: '4',
      instructions: 'nj',
      frequency: null,
      duration: null,
    };
    expect(resolveHerbName(stored, byId, 'en')).toBe('Ginger');
    expect(resolveHerbName(stored, byId, 'ar')).toBe('زنجبيل');
  });

  it('a custom herb (null id) shows its typed text in both languages', () => {
    const custom: PrescriptionItemDto = {
      itemType: 'Herb',
      herbId: null,
      name: 'بابونج',
      dosage: '1 tsp',
      instructions: 'Boil',
      frequency: null,
      duration: null,
    };
    expect(resolveHerbName(custom, byId, 'en')).toBe('بابونج');
    expect(resolveHerbName(custom, byId, 'ar')).toBe('بابونج');
  });

  it('a Medication item always shows its stored name (no catalog lookup)', () => {
    const med: PrescriptionItemDto = {
      itemType: 'Medication',
      herbId: null,
      name: 'Paracetamol 500mg',
      dosage: '1 tablet',
      instructions: null,
      frequency: null,
      duration: null,
    };
    expect(resolveHerbName(med, byId, 'en')).toBe('Paracetamol 500mg');
    expect(resolveHerbName(med, byId, 'ar')).toBe('Paracetamol 500mg');
  });

  it('an unknown herbId falls back to the stored name', () => {
    const unknown: PrescriptionItemDto = {
      itemType: 'Herb',
      herbId: 'no-such-herb',
      name: 'زنجبيل',
      dosage: '4',
      instructions: null,
      frequency: null,
      duration: null,
    };
    expect(resolveHerbName(unknown, byId, 'en')).toBe('زنجبيل');
  });
});
