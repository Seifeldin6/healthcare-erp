import { describe, expect, it } from 'vitest';
import { evaluateAccess } from './policy';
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
