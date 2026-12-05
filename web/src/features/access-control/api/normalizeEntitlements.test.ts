import { describe, expect, it } from 'vitest';
import { normalizeEntitlements } from './normalizeEntitlements';

const base = {
  tenant: { id: 'tenant-1', name: 'Example Clinic' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: ['consultation.case.view'],
};

describe('normalizeEntitlements', () => {
  it('passes a clean backend payload through unchanged', () => {
    expect(normalizeEntitlements(base)).toEqual(base);
  });

  it('maps the raw backend module name "TelePharmacy" to "consultation"', () => {
    expect(normalizeEntitlements({ ...base, modules: ['TelePharmacy'] }).modules).toEqual([
      'consultation',
    ]);
  });

  it('drops "Core" and unknown module names', () => {
    expect(
      normalizeEntitlements({ ...base, modules: ['Core', 'patients', 'consultation', 'TelePharmacy'] })
        .modules,
    ).toEqual(['consultation']);
  });

  it('accepts the object form { key, enabled } and skips disabled ones', () => {
    expect(
      normalizeEntitlements({
        ...base,
        modules: [{ key: 'consultation', enabled: true }, { key: 'TelePharmacy', enabled: false }],
      }).modules,
    ).toEqual(['consultation']);
  });

  it('maps "grace_period" to null — the backend never returns it (contract §2.5)', () => {
    expect(normalizeEntitlements({ ...base, subscriptionStatus: 'grace_period' }).subscriptionStatus).toBeNull();
  });

  it('accepts the three real subscription statuses and maps anything else to null', () => {
    for (const s of ['active', 'expired', 'suspended'] as const) {
      expect(normalizeEntitlements({ ...base, subscriptionStatus: s }).subscriptionStatus).toBe(s);
    }
    expect(normalizeEntitlements({ ...base, subscriptionStatus: 'weird' }).subscriptionStatus).toBeNull();
  });

  it('reads planName from a nested plan object and nulls a malformed tenant', () => {
    expect(
      normalizeEntitlements({ ...base, planName: undefined, plan: { name: 'Enterprise' } }).planName,
    ).toBe('Enterprise');
    expect(normalizeEntitlements({ ...base, tenant: { id: 't' } }).tenant).toBeNull();
  });

  it('deduplicates permissions and tolerates missing arrays', () => {
    expect(
      normalizeEntitlements({ ...base, permissions: ['a', 'a', 'b'] }).permissions,
    ).toEqual(['a', 'a', 'b'].filter((v, i, a) => a.indexOf(v) === i));
    expect(
      normalizeEntitlements({ tenant: null, planName: null, subscriptionStatus: null }),
    ).toEqual({
      tenant: null,
      planName: null,
      subscriptionStatus: null,
      modules: [],
      permissions: [],
    });
  });

  it('throws on a non-object response', () => {
    expect(() => normalizeEntitlements(null)).toThrow('Invalid entitlements response');
    expect(() => normalizeEntitlements('nope')).toThrow('Invalid entitlements response');
  });
});
