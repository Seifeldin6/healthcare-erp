import type { ComponentType, ReactNode } from 'react';
import AnalyticsOutlined from '@mui/icons-material/AnalyticsOutlined';
import AssessmentOutlined from '@mui/icons-material/AssessmentOutlined';
import AssignmentOutlined from '@mui/icons-material/AssignmentOutlined';
import BadgeOutlined from '@mui/icons-material/BadgeOutlined';
import BookOnlineOutlined from '@mui/icons-material/BookOnlineOutlined';
import BusinessOutlined from '@mui/icons-material/BusinessOutlined';
import DashboardOutlined from '@mui/icons-material/DashboardOutlined';
import EventAvailableOutlined from '@mui/icons-material/EventAvailableOutlined';
import ForumOutlined from '@mui/icons-material/ForumOutlined';
import GroupOutlined from '@mui/icons-material/GroupOutlined';
import HistoryOutlined from '@mui/icons-material/HistoryOutlined';
import LocalHospitalOutlined from '@mui/icons-material/LocalHospitalOutlined';
import MedicalServicesOutlined from '@mui/icons-material/MedicalServicesOutlined';
import NotificationsOutlined from '@mui/icons-material/NotificationsOutlined';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import PersonAddOutlined from '@mui/icons-material/PersonAddOutlined';
import ReceiptOutlined from '@mui/icons-material/ReceiptOutlined';
import SettingsOutlined from '@mui/icons-material/SettingsOutlined';
import SpaOutlined from '@mui/icons-material/SpaOutlined';
import SupervisorAccountOutlined from '@mui/icons-material/SupervisorAccountOutlined';
import BedOutlined from '@mui/icons-material/BedOutlined';
import HotelOutlined from '@mui/icons-material/HotelOutlined';
import PendingActionsOutlined from '@mui/icons-material/PendingActionsOutlined';
import SyncAltOutlined from '@mui/icons-material/SyncAltOutlined';
import SettingsSuggestOutlined from '@mui/icons-material/SettingsSuggestOutlined';
import PersonSearchOutlined from '@mui/icons-material/PersonSearchOutlined';
import InsightsOutlined from '@mui/icons-material/InsightsOutlined';
import { BedBoardPage } from '@/features/inpatient/pages/BedBoardPage';
import { AdmissionRequestsPage } from '@/features/inpatient/pages/AdmissionRequestsPage';
import { AdmissionsPage } from '@/features/inpatient/pages/AdmissionsPage';
import { AdmissionDetailPage } from '@/features/inpatient/pages/AdmissionDetailPage';
import { HandoverPage } from '@/features/inpatient/pages/HandoverPage';
import { InpatientSetupPage } from '@/features/inpatient/pages/InpatientSetupPage';
import { PatientRegistryPage } from '@/features/patients/pages/PatientRegistryPage';
import { ReportsEnginePage } from '@/features/reports/pages/ReportsEnginePage';
import PointOfSaleOutlined from '@mui/icons-material/PointOfSaleOutlined';
import WeekendOutlined from '@mui/icons-material/WeekendOutlined';
import HourglassEmptyOutlined from '@mui/icons-material/HourglassEmptyOutlined';
import StarRateOutlined from '@mui/icons-material/StarRateOutlined';
import EventBusyOutlined from '@mui/icons-material/EventBusyOutlined';
import { CashDrawerPage } from '@/features/front-desk/pages/CashDrawerPage';
import { QueuePage } from '@/features/front-desk/pages/QueuePage';
import { FeedbackPage, WaitlistPage } from '@/features/front-desk/pages/WaitlistFeedbackPages';
import { ScheduleRulesPage } from '@/features/front-desk/pages/ScheduleRulesPage';
import DevicesOutlined from '@mui/icons-material/DevicesOutlined';
import BrandingWatermarkOutlined from '@mui/icons-material/BrandingWatermarkOutlined';
import CurrencyExchangeOutlined from '@mui/icons-material/CurrencyExchangeOutlined';
import WorkspacePremiumOutlined from '@mui/icons-material/WorkspacePremiumOutlined';
import ManageHistoryOutlined from '@mui/icons-material/ManageHistoryOutlined';
import AccountCircleOutlined from '@mui/icons-material/AccountCircleOutlined';
import { DevicesPage } from '@/features/admin/pages/DevicesPage';
import { BrandingPage } from '@/features/admin/pages/BrandingPage';
import { RefundSettingsPage } from '@/features/admin/pages/RefundSettingsPage';
import { SubscriptionPage } from '@/features/admin/pages/SubscriptionPage';
import { StaffActivityPage } from '@/features/admin/pages/StaffActivityPage';
import { MyAccountPage } from '@/features/account/pages/MyAccountPage';
import MenuBookOutlined from '@mui/icons-material/MenuBookOutlined';
import RequestQuoteOutlined from '@mui/icons-material/RequestQuoteOutlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import { BillingCatalogPage } from '@/features/billing/pages/BillingCatalogPage';
import { PriceListsPage } from '@/features/billing/pages/PriceListsPage';
import { PriceListDetailPage } from '@/features/billing/pages/PriceListDetailPage';
import { PatientChargesPage } from '@/features/billing/pages/PatientChargesPage';
import SellOutlined from '@mui/icons-material/SellOutlined';
import GavelOutlined from '@mui/icons-material/GavelOutlined';
import NotificationsActiveOutlined from '@mui/icons-material/NotificationsActiveOutlined';
import OutboxOutlined from '@mui/icons-material/OutboxOutlined';
import StorefrontOutlined from '@mui/icons-material/StorefrontOutlined';
import { ConsultantPayoutsPage } from '@/features/admin/pages/ConsultantPayoutsPage';
import { TenantSubscriptionAdminPage } from '@/features/admin/pages/TenantSubscriptionAdminPage';
import { PlansAndPricesPage } from '@/features/admin/pages/PlansAndPricesPage';
import { SubscriptionReportsPage } from '@/features/admin/pages/SubscriptionReportsPage';
import { LegalDocumentsPage } from '@/features/admin/pages/LegalDocumentsPage';
import { NotificationTemplatesPage } from '@/features/admin/pages/NotificationTemplatesPage';
import { OutboxPage } from '@/features/admin/pages/OutboxPage';
import { SubscribersPage } from '@/features/admin/pages/SubscribersPage';
import { SubscriberDetailPage } from '@/features/admin/pages/SubscriberDetailPage';
import type { AccessRequirement } from '@/features/access-control/policy';
import { CONSULTANT_ROLES, DOCTOR_ROLES, RECEPTION_ROLES, STAFF_ROLES, SUPERADMIN_ROLES, TENANTADMIN_ROLES } from '@/features/access-control/policy';
import { AddConsultantPage } from '@/features/admin/pages/AddConsultantPage';
import { AdminDashboardPage } from '@/features/admin/pages/AdminDashboardPage';
import { AdminHistoryPage } from '@/features/admin/pages/AdminHistoryPage';
import { AdminPaymentsPage } from '@/features/admin/pages/AdminPaymentsPage';
import { SuperadminsPage } from '@/features/admin/pages/SuperadminsPage';
import { TenantsPage } from '@/features/admin/pages/TenantsPage';
import { TenantPaymentsPage } from '@/features/admin/pages/TenantPaymentsPage';
import { TenantSettingsPage } from '@/features/admin/pages/TenantSettingsPage';
import { TenantStaffPage } from '@/features/admin/pages/TenantStaffPage';
import { UsersPage } from '@/features/admin/pages/UsersPage';
import { ConsoleHomePage } from '@/app/pages/ConsoleHomePage';
import { NotificationsPage } from '@/features/notifications/pages/NotificationsPage';
import { AvailabilityPage } from '@/features/consultation/pages/AvailabilityPage';
import { ConsultationsPage } from '@/features/consultation/pages/ConsultationsPage';
import { ConsultationDetailPage } from '@/features/consultation/pages/ConsultationDetailPage';
import { ConsultantPaymentsPage } from '@/features/consultation/pages/ConsultantPaymentsPage';
import { EarningsPage } from '@/features/consultation/pages/EarningsPage';
import { HerbsPage } from '@/features/consultation/pages/HerbsPage';
import { HistoryPage } from '@/features/consultation/pages/HistoryPage';
import { MessagesPage } from '@/features/consultation/pages/MessagesPage';
import { AnalyticsPage } from '@/features/hospital-bookings/pages/AnalyticsPage';
import { BookingDetailPage } from '@/features/hospital-bookings/pages/BookingDetailPage';
import { BookingsPage } from '@/features/hospital-bookings/pages/BookingsPage';
import { DoctorHistoryPage } from '@/features/hospital-bookings/pages/DoctorHistoryPage';
import { HospitalsPage } from '@/features/hospital-bookings/pages/HospitalsPage';
import { PatientVisitsPage } from '@/features/hospital-bookings/pages/PatientVisitsPage';
import { ReportsPage } from '@/features/hospital-bookings/pages/ReportsPage';
import { RevenuePage } from '@/features/hospital-bookings/pages/RevenuePage';
import { SlotsPage } from '@/features/hospital-bookings/pages/SlotsPage';
import { VisitPage } from '@/features/hospital-bookings/pages/VisitPage';

/**
 * Typed route metadata — the single source of truth for BOTH routing and
 * the sidebar. An entry with a `component` renders that page (guarded by
 * `access`); an entry without one renders the Soon placeholder page, which
 * says which step builds it. Unlike the old project, Soon entries are
 * still clickable nav items (with a "Soon" chip) — the placeholder page is
 * the point of the step, and a disabled button would hide it.
 *
 * Access notes (API_CONTRACT.md §2.5):
 * - The /app index renders one home per role (ConsoleHomePage):
 *   TenantAdmin / Doctor / Reception / SuperAdmin get their own
 *   dashboards, and consultants keep the pharmacist dashboard. The
 *   consultant's `consultation.dashboard.view` permission is still
 *   enforced — inside ConsoleHomePage, not by this entry — so a
 *   pending pharmacist still gets the in-shell access-denied message
 *   at /app, and the sidebar hides the entry from them. Everyone
 *   lands on /app after login (useLogin + the /login loader).
 * - The consultations pages require the 'consultation' module AND a
 *   consultant role (CONSULTANT_ROLES in policy.ts: Pharmacist,
 *   Consultant). TenantAdmin is deliberately NOT in that list — the
 *   backend answers 403 for him on those endpoints, so the sidebar
 *   must not show him entries he cannot open. The Doctor is
 *   deliberately NOT in that list either (decision 2026-12-09): the
 *   profile-less seeded doctor has no consultant profile, so
 *   GET /api/consultations 404s CONSULTANT_NOT_FOUND for him and
 *   the detail pages 403 — he has no cases list/detail, messages,
 *   earnings, history or herbs entry at all. His scope in this
 *   console is his own bookings/slots/history plus analytics (see
 *   the HospitalBookings entries below). The patient lives in the
 *   Flutter mobile app, not in this console: a Patient can never log
 *   in (authService rejects them), and a patient token that somehow
 *   reached these routes gets /unauthorized from the role check.
 * - Availability is consultant-only (`roles: CONSULTANT_ROLES`): the
 *   backend endpoint is ClinicalStaff, and a patient must never see the
 *   entry. There is deliberately NO permission on this entry: the backend
 *   issues no availability-manage permission at all (permissions.ts), so
 *   the page is gated on module + role and the backend enforces the rest
 *   (PharmacistOnly, Approved required to go available — Step 4).
 *
 * Deliberate omission vs the old project: there is NO separate
 * hospital console shell in this registry. The HospitalBookings
 * module lives in the same console as its own sidebar section
 * ("حجز المستشفيات", entries below) — backed by the repo backend's
 * `/api/hospital-bookings/*` endpoints
 * (`HospitalDirectoryEndpoints.cs`, `BookingEndpoints.cs`,
 * `VisitEndpoints.cs`, `ReportEndpoints.cs`,
 * `AnalyticsEndpoints.cs`). Like the admin entries, the HB entries
 * are gated on the role alone (no module, no permission): the
 * backend issues no permission keys to SuperAdmin / TenantAdmin /
 * Reception / Doctor / Nurse, and the endpoints enforce their
 * HospitalAdmin / HospitalFrontDesk / HospitalDoctor / HospitalStaff
 * policies (spec §2). SuperAdmin has exactly ONE HospitalBookings
 * entry — the Hospitals directory (`hb-hospitals`, decision
 * 2026-12-09, "بضيف مستشفي جوه الموسسه بتاعه المدير مفروض من
 * السوبر ادمن الاول"): he creates the hospital inside the tenant's
 * institution and the TenantAdmin then manages it. This PARTIALLY
 * REVERSES the earlier "remove all HospitalBookings from SuperAdmin"
 * decision — he keeps the directory page only, and loses ALL other
 * HB pages (slots, bookings, visit, patient visits, reports,
 * analytics, doctor history): no other entry below lists
 * SUPERADMIN_ROLES. He keeps the admin console only (add
 * consultant, consultant subscriptions, admin dashboard, super
 * admins, organizations, users, admin payments) plus the TenantAdmin
 * entries (staff, payments, settings) — all backed by the repo
 * backend's `/api/admin/*`, `/api/tenant/*` and
 * `/api/consultations/herbs` endpoints (`AdminEndpoints.cs`,
 * `TenantEndpoints.cs`, `AdminPaymentEndpoints.cs`,
 * `AdminConsultantEndpoints.cs`, `RefundEndpoints.cs`,
 * `HospitalDirectoryEndpoints.cs`, `HerbsEndpoints.cs`). The admin
 * entries are the deliberate exception to the module+permission
 * rule: SuperAdmin is platform-wide and the backend issues it no
 * permission keys, so the entries are gated on the role alone (see
 * policy.ts SUPERADMIN_ROLES).
 */
export interface AppRouteDef {
  id: string;
  /** Relative to /app; '' is the index route. */
  path: string;
  /** i18n key under `nav.*`. */
  labelKey: string;
  icon: ReactNode;
  access: AccessRequirement;
  component?: ComponentType;
  /** Which rebuild step builds this page (shown on the Soon placeholder). */
  comingInStep?: number;
  /** Routable but not a menu entry. */
  hideInNav?: boolean;
  /**
   * Sidebar section this entry belongs to (e.g. 'hospital-bookings'
   * for the HospitalBookings entries). Entries without a section
   * render under the default menu caption; the first entry of a
   * section renders a section caption above it (see Sidebar).
   */
  section?: string;
}

export const routeRegistry: readonly AppRouteDef[] = [
  {
    id: 'dashboard',
    path: '',
    labelKey: 'dashboard',
    icon: <DashboardOutlined />,
    // Role-routed home (ConsoleHomePage): every console role lands
    // here, and the component picks the dashboard — the consultant
    // permission gate lives inside it, so the other roles are not
    // blocked by `consultation.dashboard.view`.
    access: {
      roles: [...CONSULTANT_ROLES, ...TENANTADMIN_ROLES, ...DOCTOR_ROLES, ...RECEPTION_ROLES, ...SUPERADMIN_ROLES],
    },
    component: ConsoleHomePage,
  },
  {
    id: 'consultations',
    path: 'consultations',
    labelKey: 'cases',
    icon: <AssignmentOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: ConsultationsPage,
  },
  {
    id: 'consultation-detail',
    path: 'consultations/:id',
    labelKey: 'cases',
    icon: <AssignmentOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: ConsultationDetailPage,
    hideInNav: true,
  },
  {
    id: 'messages',
    path: 'messages',
    labelKey: 'messages',
    icon: <ForumOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: MessagesPage,
  },
  {
    id: 'availability',
    path: 'availability',
    labelKey: 'availability',
    icon: <EventAvailableOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: AvailabilityPage,
  },
  {
    id: 'earnings',
    path: 'earnings',
    labelKey: 'earnings',
    icon: <PaymentsOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: EarningsPage,
  },
  {
    id: 'consultant-payments',
    path: 'payments',
    labelKey: 'consultantPayments',
    icon: <ReceiptOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: ConsultantPaymentsPage,
  },
  {
    id: 'history',
    path: 'history',
    labelKey: 'history',
    icon: <HistoryOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: HistoryPage,
  },
  {
    id: 'herbs',
    path: 'herbs',
    labelKey: 'herbs',
    icon: <SpaOutlined />,
    access: { module: 'consultation', roles: CONSULTANT_ROLES },
    component: HerbsPage,
  },
  {
    id: 'notifications',
    path: 'notifications',
    labelKey: 'notifications',
    icon: <NotificationsOutlined />,
    // Every staff role + SuperAdmin (the bell is in the Navbar for all
    // of them). Hidden from the sidebar on purpose: the bell is the
    // entry point.
    access: { roles: [...STAFF_ROLES, ...SUPERADMIN_ROLES] },
    component: NotificationsPage,
    hideInNav: true,
  },
  {
    id: 'add-consultant',
    path: 'admin/add-consultant',
    labelKey: 'addConsultant',
    icon: <PersonAddOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: AddConsultantPage,
  },
  {
    id: 'admin-history',
    path: 'admin/history',
    labelKey: 'adminHistory',
    icon: <HistoryOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: AdminHistoryPage,
  },
  {
    id: 'admin-dashboard',
    path: 'admin/dashboard',
    labelKey: 'adminDashboard',
    icon: <DashboardOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: AdminDashboardPage,
    // Same page as the /app home for SuperAdmin ("لوحة التحكم"), so it
    // stays routable but is not a second menu entry.
    hideInNav: true,
  },
  {
    id: 'superadmins',
    path: 'admin/superadmins',
    labelKey: 'superadmins',
    icon: <SupervisorAccountOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: SuperadminsPage,
  },
  {
    id: 'tenants',
    path: 'admin/tenants',
    labelKey: 'tenants',
    icon: <BusinessOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: TenantsPage,
  },
  {
    id: 'users',
    path: 'admin/users',
    labelKey: 'users',
    icon: <GroupOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: UsersPage,
  },
  {
    id: 'admin-payments',
    path: 'admin/payments',
    labelKey: 'adminPayments',
    icon: <PaymentsOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: AdminPaymentsPage,
  },
  {
    id: 'tenant-staff',
    path: 'tenant/staff',
    labelKey: 'tenantStaff',
    icon: <BadgeOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: TenantStaffPage,
  },
  {
    id: 'tenant-payments',
    path: 'tenant/payments',
    labelKey: 'tenantPayments',
    icon: <ReceiptOutlined />,
    // TenantRefundApprove = TenantAdmin + Reception (RefundEndpoints).
    access: { roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES] },
    component: TenantPaymentsPage,
  },
  {
    id: 'tenant-settings',
    path: 'tenant/settings',
    labelKey: 'tenantSettings',
    icon: <SettingsOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: TenantSettingsPage,
  },
  // --- HospitalBookings (§19): own sidebar section "حجز المستشفيات".
  // Role-only access (see the header note): the backend policies are
  // HospitalAdmin (hospitals), HospitalFrontDesk + HospitalAdmin
  // (slots/bookings), HospitalDoctor (visit) and HospitalStaff
  // (patient visits / reports). SuperAdmin has exactly ONE HB entry
  // — the Hospitals directory below (decision 2026-12-09: he creates
  // the hospital inside the tenant's institution; the TenantAdmin
  // then manages it). Every other HB entry stays SuperAdmin-free.
  // Reception's HB sidebar is bookings + patient record + slots
  // (Adel, 2026-12-09: "الاستقبال بيشوف مواعيد الدكاتره" — she
  // sees the doctors' slots, free and taken, for each doctor, so
  // she can book walk-ins into free ones; SlotsPage is read-only
  // for her). Reports stays TenantAdmin/Nurse only.
  // The Doctor keeps the patient record
  // (client-side scoping in PatientVisitsPage) and analytics, but
  // has NO reports entry (decision 2026-12-09).
  // The Doctor's own history (DoctorHistoryPage) is the last entry
  // of the section, Doctor-only.
  {
    id: 'hb-hospitals',
    path: 'hospital-bookings/hospitals',
    labelKey: 'hospitals',
    icon: <LocalHospitalOutlined />,
    // SuperAdmin + TenantAdmin: the SuperAdmin creates the hospital
    // (inside the tenant's institution, picking the tenant in the
    // dialog); the TenantAdmin manages it afterwards — list,
    // reception-permission toggle, departments. The TenantAdmin
    // cannot create (HospitalsPage gates the button SuperAdmin-only).
    access: { roles: [...TENANTADMIN_ROLES, ...SUPERADMIN_ROLES] },
    component: HospitalsPage,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-slots',
    path: 'hospital-bookings/slots',
    labelKey: 'hbSlots',
    icon: <EventAvailableOutlined />,
    access: { roles: [...TENANTADMIN_ROLES, ...DOCTOR_ROLES, ...RECEPTION_ROLES] },
    component: SlotsPage,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-bookings',
    path: 'hospital-bookings/bookings',
    labelKey: 'hbBookings',
    icon: <BookOnlineOutlined />,
    access: { roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES] },
    component: BookingsPage,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-booking-detail',
    path: 'hospital-bookings/bookings/:id',
    labelKey: 'hbBookings',
    icon: <BookOnlineOutlined />,
    access: { roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES] },
    component: BookingDetailPage,
    hideInNav: true,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-visit',
    path: 'hospital-bookings/bookings/:id/visit',
    labelKey: 'hbBookings',
    icon: <MedicalServicesOutlined />,
    // Visit write + print are Doctor-only (HospitalClinicalWrite / HospitalVisitPrint).
    access: { roles: DOCTOR_ROLES },
    component: VisitPage,
    hideInNav: true,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-patient-visits',
    path: 'hospital-bookings/patient-visits',
    labelKey: 'patientVisits',
    icon: <HistoryOutlined />,
    // Doctor included with client-side scoping (decision
    // 2026-12-09): PatientVisitsPage shows him only his own patients
    // (picker) and his own visits (doctorUserId filter), so he keeps
    // the patient-record route + sidebar entry. SuperAdmin stays out
    // (no HB access at all). Nurse keeps it (§19: patient record +
    // reports only).
    // GET /patients/{id}/visits is HospitalClinicalRead (Doctor, Nurse).
    access: { roles: [...DOCTOR_ROLES, 'Nurse'] },
    component: PatientVisitsPage,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-reports',
    path: 'hospital-bookings/reports',
    labelKey: 'hbReports',
    icon: <AssessmentOutlined />,
    // Reception removed (approved sidebar design) and Doctor removed
    // (decision 2026-12-09): reports is TenantAdmin + Nurse only.
    access: { roles: [...TENANTADMIN_ROLES, 'Nurse'] },
    component: ReportsPage,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-analytics',
    path: 'hospital-bookings/analytics',
    labelKey: 'hbAnalytics',
    icon: <AnalyticsOutlined />,
    // Doctor removed (decision 2026-12-09, "التحليلات تتشال من
    // الدكتور برضو"): analytics is TenantAdmin only.
    access: { roles: [...TENANTADMIN_ROLES] },
    component: AnalyticsPage,
    section: 'hospital-bookings',
  },
  {
    id: 'hb-revenue',
    path: 'hospital-bookings/revenue',
    labelKey: 'hbRevenue',
    icon: <PaymentsOutlined />,
    // Rebuilt on the reports engine: `hospital.revenue` is a TenantAdmin-scope
    // report, so the Doctor (who would get 403) no longer sees the entry.
    access: { roles: [...TENANTADMIN_ROLES] },
    component: RevenuePage,
    section: 'hospital-bookings',
  },
  {
    id: 'doctor-history',
    path: 'hospital-bookings/doctor-history',
    labelKey: 'doctorHistory',
    icon: <HistoryOutlined />,
    access: { roles: DOCTOR_ROLES },
    component: DoctorHistoryPage,
    section: 'hospital-bookings',
  },
  {
    id: 'my-account',
    path: 'account',
    labelKey: 'account',
    icon: <AccountCircleOutlined />,
    access: { roles: [...SUPERADMIN_ROLES, ...TENANTADMIN_ROLES, ...DOCTOR_ROLES, ...RECEPTION_ROLES, ...CONSULTANT_ROLES, 'Nurse'] },
    component: MyAccountPage,
  },
  {
    id: 'tenant-staff-activity',
    path: 'tenant/staff-activity',
    labelKey: 'staffSessions',
    icon: <ManageHistoryOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: StaffActivityPage,
    section: 'organization',
  },
  {
    id: 'tenant-devices',
    path: 'tenant/devices',
    labelKey: 'devices',
    icon: <DevicesOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: DevicesPage,
    section: 'organization',
  },
  {
    id: 'tenant-branding',
    path: 'tenant/branding',
    labelKey: 'branding',
    icon: <BrandingWatermarkOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: BrandingPage,
    section: 'organization',
  },
  {
    id: 'tenant-refund-settings',
    path: 'tenant/refund-settings',
    labelKey: 'refundSettings',
    icon: <CurrencyExchangeOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: RefundSettingsPage,
    section: 'organization',
  },
  {
    id: 'tenant-subscription',
    path: 'tenant/subscription',
    labelKey: 'subscription',
    icon: <WorkspacePremiumOutlined />,
    access: { roles: TENANTADMIN_ROLES },
    component: SubscriptionPage,
    section: 'organization',
  },
  // ---- Platform console (SuperAdmin; /api/admin/* = Policies.SuperAdmin) ----
  {
    id: 'admin-subscribers',
    path: 'admin/subscribers',
    labelKey: 'subscribers',
    icon: <StorefrontOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: SubscribersPage,
    section: 'platform',
  },
  {
    id: 'admin-subscriber-detail',
    path: 'admin/subscribers/:type/:subscriberId',
    labelKey: 'subscribers',
    icon: <StorefrontOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: SubscriberDetailPage,
    hideInNav: true,
    section: 'platform',
  },
  {
    id: 'tenant-subscription-admin',
    path: 'admin/tenants/:id/subscription',
    labelKey: 'tenantSubscriptionAdmin',
    icon: <BusinessOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: TenantSubscriptionAdminPage,
    hideInNav: true,
    section: 'platform',
  },
  {
    id: 'admin-billing-catalog',
    path: 'admin/billing/catalog',
    labelKey: 'platformPlans',
    icon: <SellOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: PlansAndPricesPage,
    section: 'platform',
  },
  {
    id: 'admin-billing-reports',
    path: 'admin/billing/reports',
    labelKey: 'subscriptionReports',
    icon: <AssessmentOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: SubscriptionReportsPage,
    section: 'platform',
  },
  {
    id: 'consultant-payouts',
    path: 'admin/payouts',
    labelKey: 'consultantPayouts',
    icon: <PaymentsOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: ConsultantPayoutsPage,
    section: 'platform',
  },
  {
    id: 'admin-herbs',
    path: 'admin/herbs',
    labelKey: 'herbsCatalog',
    icon: <SpaOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: HerbsPage,
    section: 'platform',
  },
  {
    id: 'admin-legal-documents',
    path: 'admin/legal-documents',
    labelKey: 'legalDocuments',
    icon: <GavelOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: LegalDocumentsPage,
    section: 'platform',
  },
  {
    id: 'admin-notification-templates',
    path: 'admin/notification-templates',
    labelKey: 'notificationTemplates',
    icon: <NotificationsActiveOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: NotificationTemplatesPage,
    section: 'platform',
  },
  {
    id: 'admin-outbox',
    path: 'admin/outbox',
    labelKey: 'outbox',
    icon: <OutboxOutlined />,
    access: { roles: SUPERADMIN_ROLES },
    component: OutboxPage,
    section: 'platform',
  },
  // ---- Front desk -------------------------------------------------------
  {
    id: 'patient-registry',
    path: 'patients',
    labelKey: 'patientRegistry',
    icon: <PersonSearchOutlined />,
    // PatientConsentDesk (TenantAdmin, Reception) — register, merge, consents.
    access: { roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES] },
    component: PatientRegistryPage,
    section: 'front-desk',
  },
  {
    id: 'front-desk-queue',
    path: 'front-desk/queue',
    labelKey: 'queue',
    icon: <WeekendOutlined />,
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: QueuePage,
    section: 'front-desk',
  },
  {
    id: 'front-desk-cash-drawer',
    path: 'front-desk/cash-drawer',
    labelKey: 'cashDrawer',
    icon: <PointOfSaleOutlined />,
    // HospitalFrontDeskWrite / CashDrawerRead (SuperAdmin has no branch session here).
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES] },
    component: CashDrawerPage,
    section: 'front-desk',
  },
  {
    id: 'front-desk-waitlist',
    path: 'front-desk/waitlist',
    labelKey: 'waitlist',
    icon: <HourglassEmptyOutlined />,
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: WaitlistPage,
    section: 'front-desk',
  },
  {
    id: 'front-desk-schedule-rules',
    path: 'front-desk/schedule-rules',
    labelKey: 'scheduleRules',
    icon: <EventBusyOutlined />,
    // Writes are HospitalSlotWrite (TenantAdmin, Reception, Doctor).
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES] },
    component: ScheduleRulesPage,
    section: 'front-desk',
  },
  {
    id: 'front-desk-feedback',
    path: 'front-desk/feedback',
    labelKey: 'feedback',
    icon: <StarRateOutlined />,
    access: { module: 'hospitalBookings', roles: TENANTADMIN_ROLES },
    component: FeedbackPage,
    section: 'insights',
  },
  // ---- Inpatient (module 'inpatient'; TenantStaff unless noted) ----------
  {
    id: 'inpatient-bed-board',
    path: 'inpatient/bed-board',
    labelKey: 'bedBoard',
    icon: <BedOutlined />,
    access: { module: 'inpatient', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: BedBoardPage,
    section: 'inpatient',
  },
  {
    id: 'inpatient-requests',
    path: 'inpatient/requests',
    labelKey: 'admissionRequests',
    icon: <PendingActionsOutlined />,
    access: { module: 'inpatient', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: AdmissionRequestsPage,
    section: 'inpatient',
  },
  {
    id: 'inpatient-admissions',
    path: 'inpatient/admissions',
    labelKey: 'admissions',
    icon: <HotelOutlined />,
    access: { module: 'inpatient', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: AdmissionsPage,
    section: 'inpatient',
  },
  {
    id: 'inpatient-admission-detail',
    path: 'inpatient/admissions/:id',
    labelKey: 'admissions',
    icon: <HotelOutlined />,
    access: { module: 'inpatient', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: AdmissionDetailPage,
    hideInNav: true,
    section: 'inpatient',
  },
  {
    id: 'inpatient-handover',
    path: 'inpatient/handover',
    labelKey: 'handover',
    icon: <SyncAltOutlined />,
    // Every handover endpoint is Nurse-only in the handler.
    access: { module: 'inpatient', roles: ['Nurse'] },
    component: HandoverPage,
    section: 'inpatient',
  },
  {
    id: 'inpatient-setup',
    path: 'inpatient/setup',
    labelKey: 'inpatientSetup',
    icon: <SettingsSuggestOutlined />,
    access: { module: 'inpatient', roles: TENANTADMIN_ROLES },
    component: InpatientSetupPage,
    section: 'inpatient',
  },
  // ---- Billing (Accounting module; gated by HospitalBookings) -----------
  {
    id: 'billing-patient-charges',
    path: 'billing/patient-charges',
    labelKey: 'patientCharges',
    icon: <ReceiptLongOutlined />,
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES] },
    component: PatientChargesPage,
    section: 'billing',
  },
  {
    id: 'billing-price-lists',
    path: 'billing/price-lists',
    labelKey: 'priceLists',
    icon: <RequestQuoteOutlined />,
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: PriceListsPage,
    section: 'billing',
  },
  {
    id: 'billing-price-list-detail',
    path: 'billing/price-lists/:id',
    labelKey: 'priceLists',
    icon: <RequestQuoteOutlined />,
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: PriceListDetailPage,
    hideInNav: true,
    section: 'billing',
  },
  {
    id: 'billing-catalog',
    path: 'billing/catalog',
    labelKey: 'billingCatalog',
    icon: <MenuBookOutlined />,
    access: { module: 'hospitalBookings', roles: [...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES, 'Nurse'] },
    component: BillingCatalogPage,
    section: 'billing',
  },
  // ---- Reports engine (ReportsRead: SuperAdmin, TenantAdmin, Reception, Doctor)
  {
    id: 'reports-engine',
    path: 'reports',
    labelKey: 'reportsEngine',
    icon: <InsightsOutlined />,
    access: { roles: [...SUPERADMIN_ROLES, ...TENANTADMIN_ROLES, ...RECEPTION_ROLES, ...DOCTOR_ROLES] },
    component: ReportsEnginePage,
    section: 'insights',
  },
];

/** Absolute path of a registry entry under /app. */
export const pathFor = (r: AppRouteDef): string => `/app${r.path ? `/${r.path}` : ''}`;
