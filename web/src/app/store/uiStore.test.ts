import { afterEach, describe, expect, it } from 'vitest';
import { useUiStore } from './uiStore';

describe('uiStore theme mode', () => {
  afterEach(() => {
    // Leave the store on light (the app default) for the next file.
    if (useUiStore.getState().mode !== 'light') useUiStore.getState().toggleMode();
  });

  it('defaults to light and persists the toggle in localStorage (old-project key)', () => {
    expect(useUiStore.getState().mode).toBe('light');
    expect(localStorage.getItem('merp.theme')).toBeNull();

    useUiStore.getState().toggleMode();
    expect(useUiStore.getState().mode).toBe('dark');
    expect(localStorage.getItem('merp.theme')).toBe('dark');

    useUiStore.getState().toggleMode();
    expect(useUiStore.getState().mode).toBe('light');
    expect(localStorage.getItem('merp.theme')).toBe('light');
  });
});
