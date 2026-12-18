/**
 * The registered-device key of THIS browser (Tenant admin > Devices). When it
 * is stored, staff sign-in sends it as `deviceKey` so the backend pins the
 * session to the device's branch. localStorage on purpose: a desk PC keeps it
 * across sessions. The key is a credential for branch pinning only, never a login.
 */
const STORAGE_KEY = 'erp.deviceKey';

export function getDeviceKey(): string | null {
  try {
    return localStorage.getItem(STORAGE_KEY) || null;
  } catch {
    return null;
  }
}

export function setDeviceKey(key: string): void {
  try {
    localStorage.setItem(STORAGE_KEY, key);
  } catch {
    /* storage unavailable: sign-in simply goes without a device key */
  }
}

export function clearDeviceKey(): void {
  try {
    localStorage.removeItem(STORAGE_KEY);
  } catch {
    /* ignore */
  }
}

/** Codes after which the stored key can never work again. */
export const DEAD_DEVICE_KEY_CODES: ReadonlySet<string> = new Set([
  'DEVICE_KEY_INVALID',
  'DEVICE_REVOKED',
  'DEVICE_TENANT_MISMATCH',
  'DEVICE_NOT_FOR_SIGN_IN',
]);
