import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en';
import ar from './locales/ar';
import type { Direction, Language } from '@/shared/types/common';

export const STORAGE_KEY = 'merp.v2.language';
export const directionOf = (lng: Language): Direction => (lng === 'ar' ? 'rtl' : 'ltr');

const saved = (typeof localStorage !== 'undefined' && localStorage.getItem(STORAGE_KEY)) as Language | null;

void i18n.use(initReactI18next).init({
  resources: { en: { translation: en }, ar: { translation: ar } },
  // Arabic-first: the default UI language is Arabic (the old project defaulted to English).
  lng: saved === 'ar' || saved === 'en' ? saved : 'ar',
  fallbackLng: 'ar',
  interpolation: { escapeValue: false },
});

export default i18n;
