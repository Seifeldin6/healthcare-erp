import { afterEach } from 'vitest';
import { cleanup, configure } from '@testing-library/react';

if (!window.matchMedia) {
  window.matchMedia = ((query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addListener() {},
    removeListener() {},
    addEventListener() {},
    removeEventListener() {},
    dispatchEvent: () => false,
  })) as unknown as typeof window.matchMedia;
}

// First renders compile lazily-imported pages on demand; give async queries more room than the 1s default.
configure({ asyncUtilTimeout: 6000 });

afterEach(() => cleanup());
