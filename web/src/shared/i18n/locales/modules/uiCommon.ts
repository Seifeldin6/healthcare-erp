/**
 * Strings of the shared "precision instrument" components (PageHeader,
 * DataTable, FilterBar, Pager…). Keys are read as `uiCommon.<key>`.
 */
export const uiCommonLocale = {
  en: {
    back: 'Back',
    breadcrumb: 'Breadcrumb',
    pagination: 'Pages',
    clearFilters: 'Clear filters',
    activeFilters: 'Filters applied: {{count}}',
    emptyTitle: 'No records to show',
    emptyFiltered: 'Nothing matches these filters. Change or clear them to see more.',
    noValue: 'No reading',
  },
  ar: {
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
