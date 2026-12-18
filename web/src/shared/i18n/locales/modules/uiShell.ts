/** App shell strings: sidebar, top bar (theme + language switches) and the auth frame. Keys: `uiShell.*`. */
export const uiShellLocale = {
  en: {
    theme: {
      label: 'Theme',
      white: 'White',
      blue: 'Blue',
    },
    language: {
      label: 'Language',
    },
    user: {
      branch: 'Branch: {{name}}',
    },
  },
  ar: {
    theme: {
      label: 'المظهر',
      white: 'أبيض',
      blue: 'أزرق',
    },
    language: {
      label: 'اللغة',
    },
    user: {
      branch: 'الفرع: {{name}}',
    },
  },
} as const;
