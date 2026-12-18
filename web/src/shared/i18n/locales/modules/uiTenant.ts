/**
 * New strings of the tenant group's "precision instrument" pass that have no
 * home in an existing module (the notifications page). Keys are read as
 * `uiTenant.<key>`. Tenant-administration strings live in tenantAdmin.ts
 * (`tenantAdmin.ui.*`).
 */
export const uiTenantLocale = {
  en: {
    notifications: {
      show: 'Show',
      unread: 'Unread',
      readAt: 'Read {{time}}',
      emptyHint: 'Alerts about bookings, payments and your account will appear here as they arrive.',
      emptyUnreadHint: 'You are all caught up. Show all notifications to see earlier ones.',
      showAll: 'Show all notifications',
      deleteConfirm: 'Delete “{{title}}”? A deleted notification cannot be restored.',
    },
  },
  ar: {
    notifications: {
      show: 'عرض',
      unread: 'غير مقروء',
      readAt: 'قُرئ {{time}}',
      emptyHint: 'تظهر هنا تنبيهات الحجوزات والمدفوعات وحسابك فور وصولها.',
      emptyUnreadHint: 'قرأت كل إشعاراتك. اعرض كل الإشعارات لرؤية السابقة.',
      showAll: 'عرض كل الإشعارات',
      deleteConfirm: 'حذف «{{title}}»؟ لا يمكن استعادة الإشعار بعد حذفه.',
    },
  },
} as const;
