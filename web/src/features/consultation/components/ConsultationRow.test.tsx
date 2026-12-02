import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import { ConsultationRow } from './ConsultationRow';

describe('ConsultationRow — shared fixed grid (list + dashboard)', () => {
  it('a list row shows the fee column next to the status, complaint, patient id, and date', () => {
    renderWithProviders(
      <ConsultationRow
        id="c1"
        patientId="44444444-4444-4444-4444-444444444444"
        status="Pending"
        chiefComplaintAndSymptoms="صداع مستمر من أسبوع"
        agreedFeeAmount={150}
        requestedAtUtc="2026-11-30T10:00:00Z"
      />,
    );

    expect(screen.getByText('بانتظار القبول')).toBeTruthy();
    expect(screen.getByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.getByText(/معرّف المريض: 44444444/)).toBeTruthy();
    expect(screen.getByText(/الرسوم: 150 ج\.م\./)).toBeTruthy();
    expect(screen.getByText(/طُلبت في/)).toBeTruthy();
    expect(screen.getByRole('link').getAttribute('href')).toBe('/app/consultations/c1');
  });

  it('a dashboard row has no fee column', () => {
    renderWithProviders(
      <ConsultationRow
        id="c1"
        patientId="44444444-4444-4444-4444-444444444444"
        status="ActiveChat"
        chiefComplaintAndSymptoms="صداع مستمر من أسبوع"
        requestedAtUtc="2026-11-30T10:00:00Z"
      />,
    );

    expect(screen.getByText('محادثة نشطة')).toBeTruthy();
    expect(screen.queryByText(/الرسوم:/)).toBeNull();
  });
});
