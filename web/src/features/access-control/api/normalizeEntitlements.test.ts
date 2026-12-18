import { describe, expect, it } from 'vitest';
import { normalizeEntitlements } from './normalizeEntitlements';

const base = {
  userId: 'u1',
  role: 'ClinicAdmin',
  fullName: 'Dr Test',
  tenantId: 'tenant-1',
  tenantName: 'Example Clinic',
  modules: [
    { name: 'Consultations', access: 'Enabled' },
    { name: 'HospitalBookings', access: 'ReadOnly' },
    { name: 'Inpatient', access: 'NotEnabled' },
  ],
};

describe('normalizeEntitlements (/core/me)', () => {
  it('maps tenant, profile and module access levels', () => {
    const e = normalizeEntitlements(base);
    expect(e.tenant).toEqual({ id: 'tenant-1', name: 'Example Clinic' });
    expect(e.planName).toBeNull();
    expect(e.subscriptionStatus).toBeNull();
    expect(e.permissions).toEqual([]);
    expect(e.moduleAccess).toEqual({
      consultation: 'Enabled',
      hospitalBookings: 'ReadOnly',
      inpatient: 'NotEnabled',
    });
    expect(e.modules).toEqual(['consultation', 'hospitalBookings']);
    expect(e.profile?.userId).toBe('u1');
    expect(e.profile?.fullName).toBe('Dr Test');
    expect(e.profile?.role).toBe('ClinicAdmin');
  });

  it('treats unlisted modules and unknown access strings as NotEnabled for a tenant user', () => {
    const e = normalizeEntitlements({
      ...base,
      modules: [{ name: 'Consultations', access: 'Weird' }, { name: 'Unknown', access: 'Enabled' }],
    });
    expect(e.modules).toEqual([]);
    expect(e.moduleAccess?.consultation).toBe('NotEnabled');
  });

  it('enables every module for a caller without a tenant', () => {
    const e = normalizeEntitlements({ userId: 'u2', role: 'SuperAdmin', modules: [] });
    expect(e.tenant).toBeNull();
    expect(e.modules).toEqual(['consultation', 'hospitalBookings', 'inpatient']);
  });

  it('throws on an invalid response', () => {
    expect(() => normalizeEntitlements(null)).toThrow('Invalid profile response');
    expect(() => normalizeEntitlements('nope')).toThrow('Invalid profile response');
    expect(() => normalizeEntitlements({ role: 'x' })).toThrow('Invalid profile response');
  });
});
