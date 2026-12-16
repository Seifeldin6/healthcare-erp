import { describe, expect, it } from 'vitest';
import {
  isPrescriptionItem,
  isString,
  normalizePrescriptionItem,
  parseActiveHerbalPrescriptions,
  parseJsonArray,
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

  it('parses unified prescription items only when they carry a name and a Herb/Medication type', () => {
    const good = '[{"itemType":"Herb","herbId":"51703e83-3e19-48c6-bf10-863a34a17721","name":"Matricaria chamomilla","dosage":"2g","frequency":"Once daily","duration":"14 days"}]';
    expect(parseJsonArray(good, isPrescriptionItem)).toHaveLength(1);
    expect(parseJsonArray('[{"itemType":"Herb","herbId":"x","name":null}]', isPrescriptionItem)).toBeNull();
    expect(parseJsonArray('[{"itemType":"Tea","name":"Chamomile","dosage":"1 tsp"}]', isPrescriptionItem)).toBeNull();
  });
});

describe('normalizePrescriptionItem', () => {
  it('normalizes the PascalCase value the backend serializes', () => {
    // The backend serializes item objects with PascalCase keys, while
    // the outer DTOs are camelCase — both casings are accepted.
    const live =
      '{"ItemType": "Herb", "Dosage": "4", "HerbId": "7d40887b-010a-4736-9b43-f8e721cf9fd1", "Name": "زنجبيل", "Frequency": null, "Duration": "7 days", "Instructions": "nj"}';
    expect(normalizePrescriptionItem(JSON.parse(live))).toEqual({
      id: null,
      itemType: 'Herb',
      herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
      name: 'زنجبيل',
      dosage: '4',
      frequency: null,
      duration: '7 days',
      instructions: 'nj',
    });
  });

  it('normalizes the camelCase equivalent to the same shape', () => {
    const camel =
      '{"itemType":"Medication","herbId":null,"name":"Paracetamol 500mg","dosage":"1 tablet","frequency":null,"duration":null,"instructions":"After meals"}';
    expect(normalizePrescriptionItem(JSON.parse(camel))).toEqual({
      id: null,
      itemType: 'Medication',
      herbId: null,
      name: 'Paracetamol 500mg',
      dosage: '1 tablet',
      frequency: null,
      duration: null,
      instructions: 'After meals',
    });
  });

  it('returns null for items without a name, without a Herb/Medication type, and non-objects', () => {
    expect(normalizePrescriptionItem({ itemType: 'Herb', name: null })).toBeNull();
    expect(normalizePrescriptionItem({ itemType: 'Herb' })).toBeNull();
    expect(normalizePrescriptionItem({ itemType: 'Herb', name: '' })).toBeNull();
    expect(normalizePrescriptionItem({ itemType: 'Tea', name: 'Chamomile', dosage: '1 tsp' })).toBeNull();
    expect(normalizePrescriptionItem(null)).toBeNull();
    expect(normalizePrescriptionItem('nope')).toBeNull();
  });
});

describe('parseActiveHerbalPrescriptions', () => {
  // The EXACT string rendered raw on the detail page 2026-11-30
  // (clinical summary → "الوصفات النشطة", RX-20261130-70263328):
  // an array of prescription objects, NOT the flat herb array of
  // prescribedHerbsJson — the old code fed it to the string-list parser,
  // which rejected it and fell back to the raw JSON.
  // Same RX as the 2026-11-30 screenshot, in the NEW unified shape:
  // an `Items` array of Herb/Medication items (name + free-text
  // duration), not the old `Herbs` array with HerbName/DurationDays.
  const screenshotJson =
    '[{"Items":[{"ItemType":"Herb","Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","Name":"زنجبيل","Frequency":null,"Duration":null,"Instructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';

  it('parses the exact PascalCase value from the screenshot', () => {
    expect(parseActiveHerbalPrescriptions(screenshotJson)).toEqual([
      {
        prescriptionNumber: 'RX-20261130-70263328',
        prescriptionId: 'fb27733f-e375-476d-b224-b7f3a0fba168',
        consultationId: 'c2f7c5c9-52a8-4a83-9872-c681c67046c7',
        issuedAtUtc: '2026-11-30T02:32:30.9877642+00:00',
        items: [
          {
            id: null,
            itemType: 'Herb',
            herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
            name: 'زنجبيل',
            dosage: '4',
            instructions: 'nj',
            frequency: null,
            duration: null,
          },
        ],
      },
    ]);
  });

  it('parses the camelCase equivalent to the same normalized shape', () => {
    const camel =
      '[{"items":[{"itemType":"Herb","herbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","name":"زنجبيل","dosage":"4","instructions":"nj","frequency":null,"duration":null}],"issuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","consultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","prescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","prescriptionNumber":"RX-20261130-70263328"}]';
    expect(parseActiveHerbalPrescriptions(camel)).toEqual(
      parseActiveHerbalPrescriptions(screenshotJson),
    );
  });

  it('parses a Medication item alongside a Herb item', () => {
    const mixed =
      '[{"Items":[{"ItemType":"Herb","HerbId":null,"Name":"بابونج","Dosage":"1 tsp","Frequency":null,"Duration":"7 days","Instructions":"Boil"},{"ItemType":"Medication","HerbId":null,"Name":"Paracetamol 500mg","Dosage":"1 tablet","Frequency":"three times daily","Duration":"5 days","Instructions":"After meals"}],"PrescriptionNumber":"RX-1","IssuedAtUtc":null}]';
    expect(parseActiveHerbalPrescriptions(mixed)).toEqual([
      {
        prescriptionNumber: 'RX-1',
        prescriptionId: null,
        consultationId: null,
        issuedAtUtc: null,
        items: [
          {
            id: null,
            itemType: 'Herb',
            herbId: null,
            name: 'بابونج',
            dosage: '1 tsp',
            frequency: null,
            duration: '7 days',
            instructions: 'Boil',
          },
          {
            id: null,
            itemType: 'Medication',
            herbId: null,
            name: 'Paracetamol 500mg',
            dosage: '1 tablet',
            frequency: 'three times daily',
            duration: '5 days',
            instructions: 'After meals',
          },
        ],
      },
    ]);
  });

  it('a prescription without Items parses with an empty items list', () => {
    expect(
      parseActiveHerbalPrescriptions('[{"PrescriptionNumber":"RX-1","IssuedAtUtc":null}]'),
    ).toEqual([
      {
        prescriptionNumber: 'RX-1',
        prescriptionId: null,
        consultationId: null,
        issuedAtUtc: null,
        items: [],
      },
    ]);
  });

  it('parses "[]" to an empty array', () => {
    expect(parseActiveHerbalPrescriptions('[]')).toEqual([]);
  });

  it('returns null for malformed JSON, non-arrays, non-object items, a non-array Items, and items without a name or type', () => {
    expect(parseActiveHerbalPrescriptions('[not json')).toBeNull();
    expect(parseActiveHerbalPrescriptions('{"PrescriptionNumber":"RX-1"}')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[null]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Items":"nope"}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Items":[{"Name":null}]}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Items":[{"HerbId":"x"}]}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions('[{"Items":[{"ItemType":"Tea","Name":"Chamomile","Dosage":"1 tsp"}]}]')).toBeNull();
    expect(parseActiveHerbalPrescriptions(null)).toBeNull();
    expect(parseActiveHerbalPrescriptions('')).toBeNull();
  });
});
