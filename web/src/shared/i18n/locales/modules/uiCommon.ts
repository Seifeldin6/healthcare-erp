/**
 * Strings of the shared "precision instrument" components (PageHeader,
 * DataTable, FilterBar, Pager…). Keys are read as `uiCommon.<key>`.
 */
export const uiCommonLocale = {
  en: {
    back: 'Back',
    requiredNote: 'Fields marked * are required.',
    export: 'Export',
    rowsShown_one: '{{count}} record',
    rowsShown_other: '{{count}} records',
    breadcrumb: 'Breadcrumb',
    pagination: 'Pages',
    clearFilters: 'Clear filters',
    activeFilters: 'Filters applied: {{count}}',
    emptyTitle: 'No records to show',
    emptyFiltered: 'Nothing matches these filters. Change or clear them to see more.',
    noValue: 'No reading',
  },
  ar: {
    requiredNote: 'الحقول اللي عليها * إجبارية.',
    export: 'تصدير',
    rowsShown_zero: 'لا توجد سجلات',
    rowsShown_one: 'سجل واحد',
    rowsShown_two: 'سجلان',
    rowsShown_few: '{{count}} سجلات',
    rowsShown_many: '{{count}} سجلًا',
    rowsShown_other: '{{count}} سجل',
    back: 'رجوع',
    breadcrumb: 'مسار التنقل',
    pagination: 'الصفحات',
    clearFilters: 'مسح عوامل التصفية',
    activeFilters: 'عوامل التصفية المطبّقة: {{count}}',
    emptyTitle: 'لا توجد سجلات لعرضها',
    emptyFiltered: 'لا توجد نتائج تطابق عوامل التصفية. غيّرها أو امسحها لعرض المزيد.',
    noValue: 'لا توجد قراءة',
  },
} as const;
