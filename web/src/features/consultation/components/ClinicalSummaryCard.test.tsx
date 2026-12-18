import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import type { PatientClinicalSummaryDetailResponse } from '../api/consultationApi';
import type { HerbResponse } from '../api/herbApi';
import { buildHerbLookup, resolveHerbName } from '../utils/herbs';
import { ClinicalSummaryCard } from './ClinicalSummaryCard';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const PATIENT_ID = '44444444-4444-4444-4444-444444444444';

// The string rendered raw on the detail page 2026-11-30
// (clinical summary → "الوصفات النشطة", RX-20261130-70263328),
// rebuilt in the NEW unified shape: an `Items` array of
// Herb/Medication items (name + free-text duration), not the old
// `Herbs` array with HerbName/DurationDays.
const SCREENSHOT_JSON =
  '[{"Items":[{"ItemType":"Herb","Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","Name":"زنجبيل","Frequency":null,"Duration":null,"Instructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';

function summary(activeHerbalPrescriptionsJson: string | null): PatientClinicalSummaryDetailResponse {
  return {
    patient: {
      id: PATIENT_ID,
      userId: '33333333-3333-3333-3333-333333333333',
      fullName: 'Ahmed Mahmoud',
      email: 'patient@erp.local',
      nationalId: '29001011234567',
      dateOfBirth: '1990-01-01',
      gender: 'Male',
      bloodType: 'APositive',
      weightKg: 75.5,
      heightCm: 178,
      emergencyContactName: 'Mona Mahmoud',
      emergencyContactPhone: '+201000000003',
    },
    clinicalSummary: {
      id: 's1',
      patientId: PATIENT_ID,
      allergiesJson: '["Penicillin"]',
      chronicConditionsJson: '["Mild Hypertension"]',
      activeMedicationsJson: '["Amlodipine 5mg daily"]',
      activeHerbalPrescriptionsJson,
      majorSurgeriesJson: '["Appendectomy (2018)"]',
      lastUpdatedAtUtc: '2026-11-01T00:00:00Z',
    },
  };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('ClinicalSummaryCard — active prescriptions', () => {
  it('renders the screenshot JSON as prescription rows, never as raw JSON', async () => {
    mockApiFetch.mockResolvedValue(summary(SCREENSHOT_JSON));
    renderWithProviders(<ClinicalSummaryCard patientId={PATIENT_ID} />);

    expect(await screen.findByText('RX-20261130-70263328')).toBeTruthy();
    expect(screen.getByText('زنجبيل · 4')).toBeTruthy();
    // No JSON keys or ids leak onto the screen.
    expect(screen.queryByText(/"Name"/)).toBeNull();
    expect(screen.queryByText(/"PrescriptionId"/)).toBeNull();
    expect(screen.queryByText(/fb27733f/)).toBeNull();
    expect(screen.queryByText(/"Items"/)).toBeNull();
    // The patient id shows short (first 8 chars) like everywhere else —
    // the full GUID never appears next to the name.
    expect(screen.getByText('44444444')).toBeTruthy();
    expect(screen.queryByText('44444444-4444-4444-4444-444444444444')).toBeNull();
  });

  it('an empty prescriptions array renders as "none"', async () => {
    mockApiFetch.mockResolvedValue(summary('[]'));
    renderWithProviders(<ClinicalSummaryCard patientId={PATIENT_ID} />);

    expect(await screen.findByText('الوصفات النشطة')).toBeTruthy();
    // The other sections are non-empty, so this "none" is the herbs one.
    expect(screen.getByText('لا يوجد')).toBeTruthy();
  });

  it('malformed JSON still falls back to the raw string instead of crashing', async () => {
    mockApiFetch.mockResolvedValue(summary('{not json'));
    renderWithProviders(<ClinicalSummaryCard patientId={PATIENT_ID} />);

    expect(await screen.findByText('{not json')).toBeTruthy();
  });
});

describe('ClinicalSummaryCard — herb names follow the UI language', () => {
  // The seeded catalog ginger — the same id stored in RX-20261130-70263328.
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
  const lookup = buildHerbLookup([GINGER]);

  const CUSTOM_RX_JSON =
    '[{"Items":[{"ItemType":"Herb","Dosage":"1 tsp","HerbId":null,"Name":"بابونج","Frequency":null,"Duration":null,"Instructions":"Boil"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';
  const UNKNOWN_RX_JSON =
    '[{"Items":[{"ItemType":"Herb","Dosage":"4","HerbId":"no-such-herb","Name":"زنجبيل","Frequency":null,"Duration":null,"Instructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';

  it('English UI shows "Ginger" for the seeded RX (catalog id resolves)', async () => {
    mockApiFetch.mockResolvedValue(summary(SCREENSHOT_JSON));
    renderWithProviders(
      <ClinicalSummaryCard
        patientId={PATIENT_ID}
        resolveHerbName={(h) => resolveHerbName(h, lookup, 'en')}
      />,
    );

    expect(await screen.findByText('RX-20261130-70263328')).toBeTruthy();
    expect(screen.getByText('Ginger · 4')).toBeTruthy();
    expect(screen.queryByText('زنجبيل · 4')).toBeNull();
  });

  it('Arabic UI shows "زنجبيل" for the same RX', async () => {
    mockApiFetch.mockResolvedValue(summary(SCREENSHOT_JSON));
    renderWithProviders(
      <ClinicalSummaryCard
        patientId={PATIENT_ID}
        resolveHerbName={(h) => resolveHerbName(h, lookup, 'ar')}
      />,
    );

    expect(await screen.findByText('زنجبيل · 4')).toBeTruthy();
    expect(screen.queryByText('Ginger · 4')).toBeNull();
  });

  it('a custom herb shows its typed text in the English UI', async () => {
    mockApiFetch.mockResolvedValue(summary(CUSTOM_RX_JSON));
    renderWithProviders(
      <ClinicalSummaryCard
        patientId={PATIENT_ID}
        resolveHerbName={(h) => resolveHerbName(h, lookup, 'en')}
      />,
    );

    expect(await screen.findByText('بابونج · 1 tsp')).toBeTruthy();
  });

  it('a custom herb shows its typed text in the Arabic UI', async () => {
    mockApiFetch.mockResolvedValue(summary(CUSTOM_RX_JSON));
    renderWithProviders(
      <ClinicalSummaryCard
        patientId={PATIENT_ID}
        resolveHerbName={(h) => resolveHerbName(h, lookup, 'ar')}
      />,
    );

    expect(await screen.findByText('بابونج · 1 tsp')).toBeTruthy();
  });

  it('a Medication item shows its stored name with its free-text duration', async () => {
    const MED_RX_JSON =
      '[{"Items":[{"ItemType":"Medication","Dosage":"1 tablet","HerbId":null,"Name":"Paracetamol 500mg","Frequency":"three times daily","Duration":"5 days","Instructions":"After meals"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';
    mockApiFetch.mockResolvedValue(summary(MED_RX_JSON));
    renderWithProviders(
      <ClinicalSummaryCard
        patientId={PATIENT_ID}
        resolveHerbName={(h) => resolveHerbName(h, lookup, 'en')}
      />,
    );

    expect(
      await screen.findByText('Paracetamol 500mg · 1 tablet · three times daily · 5 days'),
    ).toBeTruthy();
  });

  it('an unknown herbId falls back to the stored name', async () => {
    mockApiFetch.mockResolvedValue(summary(UNKNOWN_RX_JSON));
    renderWithProviders(
      <ClinicalSummaryCard
        patientId={PATIENT_ID}
        resolveHerbName={(h) => resolveHerbName(h, lookup, 'en')}
      />,
    );

    expect(await screen.findByText('زنجبيل · 4')).toBeTruthy();
  });
});
