import type { ReactElement } from 'react';
import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import { evaluateAccess } from '../policy';
import { PERMISSIONS as P } from '../permissions';
import type { Entitlements } from '../types';
import { AccessContext, type AccessContextValue } from '../hooks/useAccess';
import { ModuleGate } from './ModuleGate';
import { Can } from './Can';
import { RouteGuard } from './RouteGuard';

const pharmacistEnt: Entitlements = {
  tenant: { id: 't', name: 'T' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [P.consultationCaseView, P.consultationCaseManage, P.consultationMessageSend],
};

const patientEnt: Entitlements = {
  tenant: null,
  planName: null,
  subscriptionStatus: null,
  modules: [],
  permissions: [],
};

function accessValue(ent: Entitlements, role: string | null): AccessContextValue {
  return {
    status: 'ready',
    entitlements: ent,
    role,
    refresh: async () => {},
    check: (req) => evaluateAccess(ent, role, req),
    hasModule: (m) => evaluateAccess(ent, role, { module: m }).allowed,
    can: (p) => evaluateAccess(ent, role, { permission: p }).allowed,
  };
}

function renderWithAccess(ui: ReactElement, value: AccessContextValue) {
  return renderWithProviders(<AccessContext.Provider value={value}>{ui}</AccessContext.Provider>);
}

describe('ModuleGate', () => {
  it('renders children when the module is enabled', () => {
    renderWithAccess(
      <ModuleGate module="consultation" fallback={<div>nope</div>}>
        <div>content</div>
      </ModuleGate>,
      accessValue(pharmacistEnt, 'Pharmacist'),
    );
    expect(screen.getByText('content')).toBeTruthy();
    expect(screen.queryByText('nope')).toBeNull();
  });

  it('renders the fallback when the module is disabled', () => {
    renderWithAccess(
      <ModuleGate module="consultation" fallback={<div>nope</div>}>
        <div>content</div>
      </ModuleGate>,
      accessValue({ ...pharmacistEnt, modules: [] }, 'Pharmacist'),
    );
    expect(screen.getByText('nope')).toBeTruthy();
    expect(screen.queryByText('content')).toBeNull();
  });

  it('a patient with empty entitlements does NOT pass the consultation gate (staff-only console)', () => {
    renderWithAccess(
      <ModuleGate module="consultation" fallback={<div>nope</div>}>
        <div>content</div>
      </ModuleGate>,
      accessValue(patientEnt, 'Patient'),
    );
    expect(screen.getByText('nope')).toBeTruthy();
    expect(screen.queryByText('content')).toBeNull();
  });
});

describe('Can', () => {
  it('renders children when the permission is held', () => {
    renderWithAccess(
      <Can permission={P.consultationCaseManage} fallback={<div>nope</div>}>
        <div>content</div>
      </Can>,
      accessValue(pharmacistEnt, 'Pharmacist'),
    );
    expect(screen.getByText('content')).toBeTruthy();
  });

  it('renders the fallback for a missing permission, and for anyOf with no match', () => {
    renderWithAccess(
      <Can permission={P.consultationDashboardView} fallback={<div>nope</div>}>
        <div>content</div>
      </Can>,
      accessValue(pharmacistEnt, 'Pharmacist'),
    );
    expect(screen.getByText('nope')).toBeTruthy();

    renderWithAccess(
      <Can anyOf={[P.consultationDashboardView]} fallback={<div>nope2</div>}>
        <div>content2</div>
      </Can>,
      accessValue(pharmacistEnt, 'Pharmacist'),
    );
    expect(screen.getByText('nope2')).toBeTruthy();
  });

  it('a patient never passes a permission check', () => {
    renderWithAccess(
      <Can permission={P.consultationCaseView} fallback={<div>nope</div>}>
        <div>content</div>
      </Can>,
      accessValue(patientEnt, 'Patient'),
    );
    expect(screen.getByText('nope')).toBeTruthy();
  });
});

describe('RouteGuard', () => {
  it('renders children when access is allowed', () => {
    renderWithAccess(
      <RouteGuard access={{ module: 'consultation' }}>
        <div>page</div>
      </RouteGuard>,
      accessValue(pharmacistEnt, 'Pharmacist'),
    );
    expect(screen.getByText('page')).toBeTruthy();
  });

  it('renders the module-denied message when the module is off', () => {
    renderWithAccess(
      <RouteGuard access={{ module: 'consultation' }}>
        <div>page</div>
      </RouteGuard>,
      accessValue({ ...pharmacistEnt, modules: [] }, 'Pharmacist'),
    );
    expect(screen.getByText('الموديول ده مش مفعّل في خطتك')).toBeTruthy();
    expect(screen.queryByText('page')).toBeNull();
  });

  it('renders the permission-denied message when the role is wrong', () => {
    renderWithAccess(
      <RouteGuard access={{ module: 'consultation', roles: ['Pharmacist'] }}>
        <div>page</div>
      </RouteGuard>,
      accessValue(patientEnt, 'Patient'),
    );
    expect(screen.getByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
  });
});
