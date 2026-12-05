import { create } from 'zustand';
import i18n, { STORAGE_KEY, directionOf } from '@/shared/i18n';
import type { Direction, Language, ThemeMode } from '@/shared/types/common';

const THEME_KEY = 'merp.theme';

interface UiState {
  language: Language;
  direction: Direction;
  mode: ThemeMode;
  setLanguage: (l: Language) => void;
  toggleLanguage: () => void;
  toggleMode: () => void;
}

/** Arabic-first: the default UI language is Arabic (RTL). */
const initialLanguage = (): Language => (i18n.language === 'ar' || i18n.language === 'en' ? i18n.language : 'ar');

// Light is the default; the choice persists in localStorage (same
// approach as the old project, key 'merp.theme').
const initialMode = (): ThemeMode => {
  try {
    return localStorage.getItem(THEME_KEY) === 'dark' ? 'dark' : 'light';
  } catch {
    return 'light';
  }
};

/** UI-only preferences. Server data never lives here (TanStack Query owns it). */
export const useUiStore = create<UiState>((set, get) => ({
  language: initialLanguage(),
  direction: directionOf(initialLanguage()),
  mode: initialMode(),
  setLanguage: (language) => {
    localStorage.setItem(STORAGE_KEY, language);
    void i18n.changeLanguage(language);
    set({ language, direction: directionOf(language) });
  },
  toggleLanguage: () => {
    const language: Language = get().language === 'ar' ? 'en' : 'ar';
    get().setLanguage(language);
  },
  toggleMode: () => {
    const mode: ThemeMode = get().mode === 'dark' ? 'light' : 'dark';
    try {
      localStorage.setItem(THEME_KEY, mode);
    } catch {
      // Storage may be unavailable (private mode); the in-memory choice still applies.
    }
    set({ mode });
  },
}));
