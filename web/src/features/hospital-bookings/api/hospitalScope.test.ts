import { describe, expect, it } from 'vitest';
import { firstTenantHospital, tenantHospitals } from './hospitalScope';
import type { HospitalCenterResponse } from './types';

const hospital = (id: string, tenantId: string | null): HospitalCenterResponse =>
  ({
    id,
    tenantId,
    name: `Hospital ${id}`,
    centerType: 'Hospital',
    address: null,
    phone: null,
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [],
  }) as HospitalCenterResponse;

describe('tenantHospitals', () => {
  const hospitals = [hospital('h1', 't1'), hospital('h2', 't2'), hospital('h3', 't1')];

  it('keeps only the hospitals of the given tenant', () => {
    expect(tenantHospitals(hospitals, 't1').map((h) => h.id)).toEqual(['h1', 'h3']);
  });

  it('matches nothing when the tenant id is null', () => {
    expect(tenantHospitals(hospitals, null)).toEqual([]);
  });

  it('matches nothing when the tenant id is undefined', () => {
    expect(tenantHospitals(hospitals, undefined)).toEqual([]);
  });

  it('excludes hospitals with a null tenant id', () => {
    expect(tenantHospitals([hospital('h9', null)], 't1')).toEqual([]);
  });
});

describe('firstTenantHospital', () => {
  it('returns the first hospital of the tenant', () => {
    const hospitals = [hospital('h1', 't2'), hospital('h2', 't1'), hospital('h3', 't1')];
    expect(firstTenantHospital(hospitals, 't1')?.id).toBe('h2');
  });

  it('returns null when the tenant has no hospitals', () => {
    expect(firstTenantHospital([hospital('h1', 't2')], 't1')).toBeNull();
  });
});
