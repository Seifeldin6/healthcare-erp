import { describe, expect, it } from 'vitest';
import { CONSULTANT_ROLES, STAFF_ROLES, SUPERADMIN_ROLES, evaluateAccess, getConsoleTitleKey, isConsultantRole, isDoctorRole, isReceptionRole, isSuperAdminRole, isTenantAdminRole } from './policy';
import { PERMISSIONS as P } from './permissions';
import type { Entitlements } from './types';

const ent = (over: Partial<Entitlements> = {}): Entitlements => ({
  tenant: { id: 't', name: 'T' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [P.consultationCaseView],
  ...over,
});

const patientEnt = (): Entitlements => ({
  tenant: null,
  planName: null,
  subscriptionStatus: null,
  modules: [],
  permissions: [],
});

describe('evaluateAccess', () => {
  it('allows when module and permission are both present', () => {
    expect(
      evaluateAccess(ent(), 'Pharmacist', {
        module: 'consultation',
        permission: P.consultationCaseView,
      }),
    ).toEqual({ allowed: true });
  });

  it('reports "module" when the tenant has not bought the module (even if the permission exists)', () => {
    expect(
      evaluateAccess(ent({ modules: [] }), 'Pharmacist', {
        module: 'consultation',
        permission: P.consultationCaseView,
      }),
    ).toEqual({ allowed: false, reason: 'module' });
  });

  it('reports "permission" when the module is on but the role lacks the permission', () => {
    expect(
      evaluateAccess(ent({ permissions: [] }), 'Pharmacist', {
        module: 'consultation',
        permission: P.consultationCaseManage,
      }),
    ).toEqual({ allowed: false, reason: 'permission' });
  });

  it('supports anyPermission', () => {
    expect(
      evaluateAccess(ent(), 'Pharmacist', { anyPermission: [P.consultationCaseManage, P.consultationCaseView] })
        .allowed,
    ).toBe(true);
    expect(
      evaluateAccess(ent(), 'Pharmacist', { anyPermission: [P.consultationCaseManage] }).allowed,
    ).toBe(false);
  });

  it('supports role requirements', () => {
    expect(
      evaluateAccess(ent(), 'Pharmacist', { module: 'consultation', roles: ['Pharmacist'] }),
    ).toEqual({ allowed: true });
    expect(
      evaluateAccess(ent(), 'Patient', { module: 'consultation', roles: ['Pharmacist'] }),
    ).toEqual({ allowed: false, reason: 'permission' });
    expect(
      evaluateAccess(ent(), null, { module: 'consultation', roles: ['Pharmacist'] }),
    ).toEqual({ allowed: false, reason: 'permission' });
  });

  it('denies when entitlements are not loaded', () => {
    expect(evaluateAccess(undefined, 'Pharmacist', {}).allowed).toBe(false);
    expect(evaluateAccess(null, 'Pharmacist', {}).allowed).toBe(false);
  });

  it('allows routes with no requirement once entitlements exist', () => {
    expect(evaluateAccess(ent(), 'Pharmacist', {}).allowed).toBe(true);
  });

  describe('staff-only console (no patient rule)', () => {
    it('a patient with EMPTY entitlements is denied the module — there is no patient rule any more', () => {
      expect(evaluateAccess(patientEnt(), 'Patient', { module: 'consultation' })).toEqual({
        allowed: false,
        reason: 'module',
      });
    });

    it('a patient is denied by the staff-role requirement even with the module on', () => {
      expect(
        evaluateAccess(ent(), 'Patient', {
          module: 'consultation',
          roles: ['Pharmacist', 'Doctor', 'TenantAdmin', 'SuperAdmin'],
        }),
      ).toEqual({ allowed: false, reason: 'permission' });
    });

    it('role is checked BEFORE module: a patient with empty entitlements gets "permission", not "module"', () => {
      // A patient would otherwise see the misleading "module not in
      // your plan" message for a module they were never meant to buy.
      expect(
        evaluateAccess(patientEnt(), 'Patient', {
          module: 'consultation',
          roles: ['Pharmacist', 'Doctor', 'TenantAdmin', 'SuperAdmin'],
        }),
      ).toEqual({ allowed: false, reason: 'permission' });
    });

    it('a pharmacist with empty modules is still denied the module', () => {
      expect(
        evaluateAccess(ent({ modules: [] }), 'Pharmacist', { module: 'consultation' }),
      ).toEqual({ allowed: false, reason: 'module' });
    });
  });

  it('does NOT enforce subscription status — SubscriptionGate owns that', () => {
    // An expired subscription empties modules server-side (contract §2.5),
    // so the module check still reports 'module'; but evaluateAccess
    // itself never blocks on the status value.
    expect(
      evaluateAccess(ent({ subscriptionStatus: 'expired' }), 'Pharmacist', {
        module: 'consultation',
      }),
    ).toEqual({ allowed: true });
  });
});

describe('isConsultantRole — Pharmacist OR Consultant (repo backend 679a664)', () => {
  it('accepts the old Pharmacist role and the new Consultant role', () => {
    expect(isConsultantRole('Pharmacist')).toBe(true);
    expect(isConsultantRole('Consultant')).toBe(true);
  });

  it('rejects every other role, including Patient, and null/undefined', () => {
    expect(isConsultantRole('Doctor')).toBe(false);
    expect(isConsultantRole('Patient')).toBe(false);
    expect(isConsultantRole('SuperAdmin')).toBe(false);
    expect(isConsultantRole(null)).toBe(false);
    expect(isConsultantRole(undefined)).toBe(false);
  });

  it('STAFF_ROLES and CONSULTANT_ROLES both contain the two consultant roles', () => {
    expect(STAFF_ROLES).toContain('Pharmacist');
    expect(STAFF_ROLES).toContain('Consultant');
    expect(CONSULTANT_ROLES).toEqual(['Pharmacist', 'Consultant']);
  });

  it('evaluateAccess allows a Consultant on a staff route', () => {
    expect(
      evaluateAccess(ent(), 'Consultant', {
        module: 'consultation',
        roles: STAFF_ROLES,
      }),
    ).toEqual({ allowed: true });
  });
});

describe('isSuperAdminRole + SuperAdmin scope (decision 2026-12-08)', () => {
  it('accepts only SuperAdmin', () => {
    expect(isSuperAdminRole('SuperAdmin')).toBe(true);
    expect(isSuperAdminRole('Pharmacist')).toBe(false);
    expect(isSuperAdminRole('Consultant')).toBe(false);
    expect(isSuperAdminRole(null)).toBe(false);
    expect(isSuperAdminRole(undefined)).toBe(false);
  });

  it('STAFF_ROLES does not contain SuperAdmin — the SuperAdmin never sees consultant entries', () => {
    expect(STAFF_ROLES).not.toContain('SuperAdmin');
    expect(STAFF_ROLES).toContain('Pharmacist');
    expect(STAFF_ROLES).toContain('Consultant');
  });

  it('evaluateAccess denies a SuperAdmin on a staff route (cases, messages, earnings, history)', () => {
    expect(
      evaluateAccess(ent(), 'SuperAdmin', { module: 'consultation', roles: STAFF_ROLES }),
    ).toEqual({ allowed: false, reason: 'permission' });
  });

  it('evaluateAccess allows a SuperAdmin on a SuperAdmin-only route and denies a pharmacist there', () => {
    expect(evaluateAccess(ent(), 'SuperAdmin', { roles: SUPERADMIN_ROLES })).toEqual({ allowed: true });
    expect(evaluateAccess(ent(), 'Pharmacist', { roles: SUPERADMIN_ROLES })).toEqual({
      allowed: false,
      reason: 'permission',
    });
  });
});

describe('isTenantAdminRole + getConsoleTitleKey (TenantAdmin nav fix, 2026-12-09)', () => {
  it('isTenantAdminRole accepts only TenantAdmin', () => {
    expect(isTenantAdminRole('TenantAdmin')).toBe(true);
    expect(isTenantAdminRole('SuperAdmin')).toBe(false);
    expect(isTenantAdminRole('Pharmacist')).toBe(false);
    expect(isTenantAdminRole('Doctor')).toBe(false);
    expect(isTenantAdminRole(null)).toBe(false);
    expect(isTenantAdminRole(undefined)).toBe(false);
  });

  it('getConsoleTitleKey gives each console its own title', () => {
    expect(getConsoleTitleKey('SuperAdmin')).toBe('nav.adminConsole');
    expect(getConsoleTitleKey('TenantAdmin')).toBe('nav.tenantConsole');
    expect(getConsoleTitleKey('Doctor')).toBe('nav.doctorConsole');
    expect(getConsoleTitleKey('Reception')).toBe('nav.receptionConsole');
    expect(getConsoleTitleKey('Pharmacist')).toBe('nav.console');
    expect(getConsoleTitleKey('Consultant')).toBe('nav.console');
    expect(getConsoleTitleKey('Nurse')).toBe('nav.console');
    expect(getConsoleTitleKey(null)).toBe('nav.console');
    expect(getConsoleTitleKey(undefined)).toBe('nav.console');
  });

  it('isDoctorRole / isReceptionRole accept only their own role', () => {
    expect(isDoctorRole('Doctor')).toBe(true);
    expect(isDoctorRole('Reception')).toBe(false);
    expect(isDoctorRole('Consultant')).toBe(false);
    expect(isDoctorRole(null)).toBe(false);
    expect(isReceptionRole('Reception')).toBe(true);
    expect(isReceptionRole('Doctor')).toBe(false);
    expect(isReceptionRole('TenantAdmin')).toBe(false);
    expect(isReceptionRole(undefined)).toBe(false);
  });

  it('CONSULTANT_ROLES is Pharmacist/Consultant only — no Doctor, no TenantAdmin, no SuperAdmin', () => {
    expect(CONSULTANT_ROLES).toEqual(['Pharmacist', 'Consultant']);
    // STAFF_ROLES itself is unchanged: TenantAdmin stays there so the
    // notifications entry remains visible to him.
    expect(STAFF_ROLES).toContain('TenantAdmin');
  });

  it('evaluateAccess denies a TenantAdmin AND a Doctor on consultation entries (consultant-only)', () => {
    expect(
      evaluateAccess(ent(), 'TenantAdmin', {
        module: 'consultation',
        roles: CONSULTANT_ROLES,
      }),
    ).toEqual({ allowed: false, reason: 'permission' });
    // The Doctor is out too (decision 2026-12-09): the profile-less
    // seeded doctor 404s CONSULTANT_NOT_FOUND on the list and 403s
    // on detail pages, so he has no consultation entries at all.
    expect(
      evaluateAccess(ent(), 'Doctor', { module: 'consultation', roles: CONSULTANT_ROLES }),
    ).toEqual({ allowed: false, reason: 'permission' });
    expect(
      evaluateAccess(ent(), 'Pharmacist', {
        module: 'consultation',
        roles: CONSULTANT_ROLES,
      }),
    ).toEqual({ allowed: true });
    expect(
      evaluateAccess(ent(), 'Consultant', {
        module: 'consultation',
        roles: CONSULTANT_ROLES,
      }),
    ).toEqual({ allowed: true });
  });

  it('evaluateAccess still allows a TenantAdmin on the notifications entry (STAFF_ROLES)', () => {
    expect(
      evaluateAccess(ent(), 'TenantAdmin', { roles: [...STAFF_ROLES, ...SUPERADMIN_ROLES] }),
    ).toEqual({ allowed: true });
  });

  it('evaluateAccess denies a Doctor on consultant-only entries, including the consultation list', () => {
    expect(
      evaluateAccess(ent(), 'Doctor', { module: 'consultation', roles: CONSULTANT_ROLES }),
    ).toEqual({ allowed: false, reason: 'permission' });
    expect(
      evaluateAccess(ent(), 'Pharmacist', { module: 'consultation', roles: CONSULTANT_ROLES }),
    ).toEqual({ allowed: true });
    expect(
      evaluateAccess(ent(), 'Consultant', { module: 'consultation', roles: CONSULTANT_ROLES }),
    ).toEqual({ allowed: true });
  });
});
