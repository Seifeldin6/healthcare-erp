import { describe, expect, it } from 'vitest';
import {
  isPrescribedHerb,
  isString,
  parseActiveHerbalPrescriptions,
  parseJsonArray,
  parsePrescribedHerbs,
} from './json';

describe('parseJsonArray', () => {
  it('parses a valid JSON string array', () => {
    expect(parseJsonArray('["Penicillin", "Sulfa Drugs"]', isString)).toEqual([
      'Penicillin',
      'Sulfa Drugs',
    ]);
  });

  it('parses "[]" to an empty array', () => {
    expect(parseJsonArray('[]', isString)).toEqual([]);
  });

  it('returns null for malformed JSON, non-arrays, wrong item types, and empty input', () => {
    expect(parseJsonArray('[not json', isString)).toBeNull();
    expect(parseJsonArray('{"a":1}', isString)).toBeNull();
    expect(parseJsonArray('["a", 1]', isString)).toBeNull();
    expect(parseJsonArray(null, isString)).toBeNull();
    expect(parseJsonArray('', isString)).toBeNull();
  });

  it('parses prescribed-herb items only when they carry a herb name', () => {
    const good = '[{"herbId":"51703e83-3e19-48c6-bf10-863a34a17721","herbName":"Matricaria chamomilla","dosage":"2g","frequency":"Once daily","durationDays":14}]';
    expect(parseJsonArray(good, isPrescribedHerb)).toHaveLength(1);
    expect(parseJsonArray('[{"herbId":"x","herbName":null}]', isPrescribedHerb)).toBeNull();
  });
});

describe('parsePrescribedHerbs', () => {
  it('parses the exact live PascalCase value from the backend', () => {
    // Live value seen on the detail page 2026-11-30 (RX-20261130-70263328):
    // the backend serializes the herb objects with PascalCase keys, while
    // the outer DTOs are camelCase — the old guard rejected this outright.
    const live =
      '[{"Dosage": "4", "HerbId": "7d40887b-010a-4736-9b43-f8e721cf9fd1", "HerbName": "زنجبيل", "Frequency": null, "DurationDays": null, "PreparationInstructions": "nj"}]';
    expect(parsePrescribedHerbs(live)).toEqual([
      {
        herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
        herbName: 'زنجبيل',
        dosage: '4',
        preparationInstructions: 'nj',
        frequency: null,
        durationDays: null,
      },
    ]);
  });

  it('parses the camelCase equivalent to the same normalized shape', () => {
    const camel =
      '[{"herbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","herbName":"زنجبيل","dosage":"4","preparationInstructions":"nj","frequency":null,"durationDays":null}]';
    expect(parsePrescribedHerbs(camel)).toEqual([
      {
        herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
        herbName: 'زنجبيل',
        dosage: '4',
        preparationInstructions: 'nj',
        frequency: null,
        durationDays: null,
      },
    ]);
  });

  it('returns null for malformed JSON, non-arrays, items without a herb name, and empty input', () => {
    expect(parsePrescribedHerbs('[not json')).toBeNull();
    expect(parsePrescribedHerbs('{"HerbName":"زنجبيل"}')).toBeNull();
    expect(parsePrescribedHerbs('[{"HerbId":"x","HerbName":null}]')).toBeNull();
    expect(parsePrescribedHerbs('[{"HerbId":"x"}]')).toBeNull();
    expect(parsePrescribedHerbs('[{"herbName":""}]')).toBeNull();
    expect(parsePrescribedHerbs(null)).toBeNull();
    expect(parsePrescribedHerbs('')).toBeNull();
  });

  it('parses "[]" to an empty array', () => {
    expect(parsePrescribedHerbs('[]')).toEqual([]);
  });
});

describe('parseActiveHerbalPrescriptions', () => {
  // The EXACT string rendered raw on the detail page 2026-11-30
  // (clinical summary → "الوصفات النشطة", RX-20261130-70263328):
  // an array of prescription objects, NOT the flat herb array of
  // prescribedHerbsJson — the old code fed it to the string-list parser,
  // which rejected it and fell back to the raw JSON.
  const screenshotJson =
    '[{"Herbs":[{"Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","HerbName":"زنجبيل","Frequency":null,"DurationDays":null,"PreparationInstructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","PharmacistProfileId":"55555555-5555-5555-5555-555555555555"}]';

  it('parses the exact PascalCase value from the screenshot', () => {
    expect(parseActiveHerbalPrescriptions(screenshotJson)).toEqual([
      {
        prescriptionNumber: 'RX-20261130-70263328',
        prescriptionId: 'fb27733f-e375-476d-b224-b7f3a0fba168',
        consultationId: 'c2f7c5c9-52a8-4a83-9872-c681c67046c7',
        issuedAtUtc: '2026-11-30T02:32:30.9877642+00:00',
        herbs: [
          {
            herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
            herbName: 'زنجبيل',
            dosage: '4',
            preparationInstructions: 'nj',
            frequency: null,
            durationDays: null,
          },
        ],
      },
    ]);
  });

  it('parses the camelCase equivalent to the same normalized shape', () => {
    const camel =
      '[{"herbs":[{"herbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","herbName":"زنجبيل","dosage":"4","preparationInstructions":"nj","frequency":null,"durationDays":null}],"issuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","consultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","prescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","prescriptionNumber":"RX-20261130-70263328"}]';
    expect(parseActiveHerbalPrescriptions(camel)).toEqual(
      parseActiveHerbalPrescriptions(screenshotJson),
    );
  });

  it('a prescription without Herbs parses with an empty herbs list', () => {
    expect(
      parseActiveHerbalPrescriptions('[{"PrescriptionNumber":"RX-1","IssuedAtUtc":null}]'),
    ).toEqual([
      {
        prescriptionNumber: 'RX-1',
        prescriptionId: null,
        consultationId: null,
        issuedAtUtc: null,
        herbs: [],
      },
    ]);
  });

  it('parses "[]" to an empty array', () => {
    expect(parseActiveHerbalPrescriptions('[]')).toEqual([]);
  });

  it('returns null for malformed JSON, non-arrays, non-object items, a non-array Herbs, and herbs without a name', () => {
    expect(parseActiveHerbalPrescriptions('[not json')).toBeNull();
    expect(parseActiveHerbalPrescriptions('{"PrescriptionNumber":"RX-1"}')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[null]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Herbs":"nope"}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Herbs":[{"HerbName":null}]}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Herbs":[{"HerbId":"x"}]}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions(null)).toBeNull();
    expect(parseActiveHerbalPrescriptions('')).toBeNull();
  });
});
