import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import { calculateAge, formatDate } from '@/shared/utils/format';
import type { PatientClinicalSummaryDetailResponse } from '../api/consultationApi';
import { PatientDataCard } from './PatientDataCard';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const PATIENT_ID = '44444444-4444-4444-4444-444444444444';

// Live-shaped patient (seeder values, 2026-11-30): the clinical-summary
// endpoint returns this whole object to the treating pharmacist.
function summary(
  patientOverrides: Partial<PatientClinicalSummaryDetailResponse['patient']> = {},
): PatientClinicalSummaryDetailResponse {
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
      ...patientOverrides,
    },
    clinicalSummary: {
      id: 's1',
      patientId: PATIENT_ID,
      allergiesJson: '["Penicillin"]',
      chronicConditionsJson: '["Mild Hypertension"]',
      activeMedicationsJson: '["Amlodipine 5mg daily"]',
      activeHerbalPrescriptionsJson: null,
      majorSurgeriesJson: '["Appendectomy (2018)"]',
      lastUpdatedAtUtc: '2026-11-01T00:00:00Z',
    },
  };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('PatientDataCard', () => {
  it('shows the real patient data: name, short id, age from DOB, gender, blood type, weight, height, email, national id, emergency contact', async () => {
    mockApiFetch.mockResolvedValue(summary());
    renderWithProviders(<PatientDataCard patientId={PATIENT_ID} />);

    // Await the data first: the title renders while the query is loading.
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText('بيانات المريض')).toBeTruthy();
    expect(screen.getByText(/معرّف المريض: 44444444/)).toBeTruthy();
    expect(screen.getByText(`${calculateAge('1990-01-01')} سنة`)).toBeTruthy();
    expect(screen.getByText(formatDate('1990-01-01', 'ar'))).toBeTruthy();
    expect(screen.getByText('ذكر')).toBeTruthy();
    expect(screen.getByText('A+')).toBeTruthy();
    expect(screen.getByText('75.5 كجم')).toBeTruthy();
    expect(screen.getByText('178 سم')).toBeTruthy();
    expect(screen.getByText('patient@erp.local')).toBeTruthy();
    expect(screen.getByText('29001011234567')).toBeTruthy();
    expect(screen.getByText('جهة اتصال الطوارئ')).toBeTruthy();
    expect(screen.getByText(/Mona Mahmoud · \+201000000003/)).toBeTruthy();
  });

  it('shows the patient phone (BACKEND_FIXES.md #24 — now in the DTO) under its own label', async () => {
    mockApiFetch.mockResolvedValue(summary({ phoneNumber: '+201012345678' }));
    renderWithProviders(<PatientDataCard patientId={PATIENT_ID} />);

    await screen.findByText('Ahmed Mahmoud');
    expect(screen.getByText('هاتف المريض')).toBeTruthy();
    expect(screen.getByText('+201012345678')).toBeTruthy();
    // The emergency contact's phone stays under its own label.
    expect(screen.getByText(/Mona Mahmoud · \+201000000003/)).toBeTruthy();
  });

  it('shows a dash for the phone when the backend does not return one — never an invented number', async () => {
    mockApiFetch.mockResolvedValue(summary({ phoneNumber: null }));
    renderWithProviders(<PatientDataCard patientId={PATIENT_ID} />);

    await screen.findByText('Ahmed Mahmoud');
    expect(screen.getByText('هاتف المريض')).toBeTruthy();
    // The phone row is always rendered: a dash, not a missing row.
    const phoneLabel = screen.getByText('هاتف المريض');
    expect(phoneLabel.parentElement?.textContent).toContain('—');
  });

  it('a missing optional field simply has no row', async () => {
    mockApiFetch.mockResolvedValue(
      summary({ email: null, nationalId: null, emergencyContactName: null, emergencyContactPhone: null }),
    );
    renderWithProviders(<PatientDataCard patientId={PATIENT_ID} />);

    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.queryByText('البريد الإلكتروني')).toBeNull();
    expect(screen.queryByText('الرقم القومي')).toBeNull();
    expect(screen.queryByText('جهة اتصال الطوارئ')).toBeNull();
  });
});
