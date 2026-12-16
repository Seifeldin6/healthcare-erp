/** Strings for the approved login design (brand panel hero, art, facts). */
export const uiAuthLocale = {
  en: {
    hero: {
      title: 'All your medical work in one place',
      body: 'From consultations to hospital bookings, inpatient care and billing — on the same data, and each role sees only what is theirs.',
    },
    artLabel: 'A patient monitor beside a hospital bed',
    facts: {
      roles: { title: 'Access per role', body: 'Everyone sees only their own work, and sign-in is protected.' },
      branch: { title: 'One branch per session', body: 'Pick the branch once, and all the data follows it.' },
      language: { title: 'Arabic and English', body: 'In a white or an eye-friendly blue theme.' },
    },
    signIn: 'Sign in to continue your work.',
  },
  ar: {
    hero: {
      title: 'كل شغلك الطبي في مكان واحد',
      body: 'من الاستشارة لحد حجز المستشفى والإقامة الداخلية والفوترة — بنفس البيانات، ولكل دور اللي يخصه بس.',
    },
    artLabel: 'جهاز مراقبة بجوار سرير مريض',
    facts: {
      roles: { title: 'صلاحيات لكل دور', body: 'كل واحد بيشوف شغله هو بس، والدخول محمي.' },
      branch: { title: 'فرع لكل جلسة', body: 'تختار الفرع مرة، وكل البيانات بتتظبط عليه.' },
      language: { title: 'عربي وإنجليزي', body: 'بثيم أبيض أو أزرق مريح للعين.' },
    },
    signIn: 'ادخل بحسابك وكمّل شغلك.',
  },
} as const;
