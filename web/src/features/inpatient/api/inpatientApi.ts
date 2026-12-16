import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/*
 * Inpatient module — `/api/inpatient/*` (backend `Erp.Modules.Inpatient`).
 * Every type below mirrors the backend DTOs field for field; enums travel
 * as their PascalCase member names. Nothing here invents a field.
 */

export type WardType =
  | 'General' | 'Surgical' | 'Medical' | 'Pediatric' | 'Maternity'
  | 'IntensiveCare' | 'Isolation' | 'Emergency' | 'Other';
export const WARD_TYPES: readonly WardType[] = [
  'General', 'Surgical', 'Medical', 'Pediatric', 'Maternity', 'IntensiveCare', 'Isolation', 'Emergency', 'Other',
];
export type GenderPolicy = 'Mixed' | 'Male' | 'Female';
export const GENDER_POLICIES: readonly GenderPolicy[] = ['Mixed', 'Male', 'Female'];
export type BedStatus = 'Available' | 'Reserved' | 'Occupied' | 'Cleaning' | 'OutOfService';
export const BED_STATUSES: readonly BedStatus[] = ['Available', 'Reserved', 'Occupied', 'Cleaning', 'OutOfService'];
export type AdmissionType = 'Elective' | 'Emergency';
export type AdmissionRequestStatus = 'Pending' | 'BedReserved' | 'Admitted' | 'Cancelled' | 'Expired';
export const ADMISSION_REQUEST_STATUSES: readonly AdmissionRequestStatus[] = ['Pending', 'BedReserved', 'Admitted', 'Cancelled', 'Expired'];
export type AdmissionStatus = 'Admitted' | 'DischargeOrdered' | 'Discharged' | 'Cancelled';
export const ADMISSION_STATUSES: readonly AdmissionStatus[] = ['Admitted', 'DischargeOrdered', 'Discharged', 'Cancelled'];
export type DischargeType = 'Routine' | 'TransferToOtherFacility' | 'AgainstMedicalAdvice' | 'Death';
export const DISCHARGE_TYPES: readonly DischargeType[] = ['Routine', 'TransferToOtherFacility', 'AgainstMedicalAdvice', 'Death'];
export type CareTeamRole = 'Attending' | 'Consulting' | 'PrimaryNurse';
export type DepositMethod = 'Cash' | 'Card' | 'POS' | 'BankTransfer';
export const DEPOSIT_METHODS: readonly DepositMethod[] = ['Cash', 'Card', 'POS', 'BankTransfer'];
export type ClinicalCorrectionKind = 'EnteredInError' | 'Amended';
export type SpO2Scale = 'Scale1' | 'Scale2';
export type Consciousness = 'Alert' | 'NewConfusion' | 'Voice' | 'Pain' | 'Unresponsive';
export const CONSCIOUSNESS_LEVELS: readonly Consciousness[] = ['Alert', 'NewConfusion', 'Voice', 'Pain', 'Unresponsive'];
export type EarlyWarningBand = 'Low' | 'LowMedium' | 'Medium' | 'High';
export type MedicationRoute =
  | 'Oral' | 'Intravenous' | 'Intramuscular' | 'Subcutaneous' | 'Topical' | 'Inhaled' | 'Rectal' | 'Sublingual' | 'Other';
export const MEDICATION_ROUTES: readonly MedicationRoute[] = [
  'Oral', 'Intravenous', 'Intramuscular', 'Subcutaneous', 'Topical', 'Inhaled', 'Rectal', 'Sublingual', 'Other',
];
export type MedicationScheduleType = 'Scheduled' | 'Prn' | 'Once';
export type MedicationOrderStatus = 'Active' | 'Discontinued';
export type AdministrationOutcome = 'Given' | 'Held' | 'Refused' | 'NotAvailable';
export const ADMINISTRATION_OUTCOMES: readonly AdministrationOutcome[] = ['Given', 'Held', 'Refused', 'NotAvailable'];
export type ClinicalNoteKind = 'Nursing' | 'DoctorProgress';
export type HandoverStatus = 'Draft' | 'Given' | 'Acknowledged';
export type WardTaskStatus = 'Open' | 'Done' | 'Cancelled';
export type DoseStatus = 'Upcoming' | 'Due' | 'Overdue' | 'Given' | 'Held' | 'Refused' | 'NotAvailable';

// ---- Setup ---------------------------------------------------------------
export interface RoomTypeResponse { id: string; code: string; name: string; electiveDepositAmount: number | null; isActive: boolean }
export interface WardResponse { id: string; branchId: string; code: string; name: string; wardType: WardType; genderPolicy: GenderPolicy; isActive: boolean }
export interface RoomResponse { id: string; wardId: string; roomTypeId: string; code: string; isActive: boolean }
export interface BedResponse {
  id: string; roomId: string; label: string; status: BedStatus; statusChangedAtUtc: string;
  reservedForRequestId: string | null; currentAdmissionId: string | null; isActive: boolean;
}
export interface InpatientSettingsResponse { censusLocalTime: string; minimumChargedDays: number; requireElectiveDeposit: boolean; timeZone: string }

// ---- Bed board -----------------------------------------------------------
export interface BedBoardBed {
  bedId: string; label: string; roomId: string; roomCode: string; roomTypeCode: string;
  status: BedStatus; statusSinceUtc: string;
  admissionId: string | null; admissionNumber: string | null; patientName: string | null; fileNumber: number | null;
  admittedAtUtc: string | null; expectedDischargeDate: string | null;
  dischargeOrdered: boolean; attendingDoctorName: string | null;
}
export interface BedBoardWard {
  wardId: string; code: string; name: string; wardType: WardType; genderPolicy: GenderPolicy;
  bedsByStatus: Record<BedStatus, number>;
  occupancyRate: number; expectedDischargesToday: number; beds: BedBoardBed[];
}
export interface BedBoardResponse { branchId: string; today: string; pendingAdmissionRequests: number; wards: BedBoardWard[] }

// ---- Admission requests --------------------------------------------------
export interface AdmissionRequestResponse {
  id: string; branchId: string; patientId: string; patientName: string | null;
  sourceType: 'OutpatientBooking' | 'Direct'; sourceBookingId: string | null;
  requestedByUserId: string; requestedByRole: string;
  attendingDoctorUserId: string; attendingDoctorName: string | null;
  admissionType: AdmissionType; requestedWardType: WardType | null; requestedRoomTypeId: string | null;
  expectedAdmissionDate: string | null; expectedLengthOfStayDays: number | null; payerId: string | null;
  status: AdmissionRequestStatus; expiresAtUtc: string; admissionId: string | null; cancelReason: string | null;
  createdAtUtc: string; clinicalReason: string | null; provisionalDiagnosisCode: string | null;
}
export interface CreateAdmissionRequestRequest {
  patientId: string; branchId: string; attendingDoctorUserId: string; admissionType: AdmissionType;
  sourceBookingId?: string | null; requestedWardType?: WardType | null; requestedRoomTypeId?: string | null;
  expectedAdmissionDate?: string | null; expectedLengthOfStayDays?: number | null; payerId?: string | null;
  clinicalReason?: string | null; provisionalDiagnosisCode?: string | null;
}

// ---- Admissions ----------------------------------------------------------
export interface CareTeamMemberResponse { id: string; userId: string; name: string | null; role: CareTeamRole; addedAtUtc: string }
export interface DepositResponse {
  id: string; admissionId: string; amount: number; currency: string; method: DepositMethod;
  receiptNumber: string; provisionalReceiptReference: string | null; receivedByUserId: string; receivedAtUtc: string;
}
export interface AdmissionResponse {
  id: string; admissionNumber: string; branchId: string; patientId: string; patientName: string | null; fileNumber: number | null;
  admissionRequestId: string | null; sourceBookingId: string | null;
  wardId: string; wardName: string | null; bedId: string; bedLabel: string | null; roomTypeCode: string | null;
  attendingDoctorUserId: string; attendingDoctorName: string | null; payerId: string | null;
  admissionType: AdmissionType; status: AdmissionStatus; admittedAtUtc: string; expectedDischargeDate: string | null;
  dischargeType: DischargeType | null; dischargeOrderedAtUtc: string | null; dischargedAtUtc: string | null;
  summaryPending: boolean; cancelReason: string | null; careTeam: CareTeamMemberResponse[]; initialDeposit: DepositResponse | null;
}
export interface AdmissionHistoryResponse {
  id: string; action: string; actorUserId: string; actorRole: string;
  fromBedId: string | null; toBedId: string | null; reason: string | null; occurredAtUtc: string;
}
export interface DischargeMedication { name: string; dose: string | null; frequency: string | null; duration: string | null; instructions: string | null }
export interface DischargeSummaryResponse {
  id: string; admissionId: string; version: number; primaryDiagnosisCode: string; secondaryDiagnosisCodes: string[];
  summary: string; dischargeMedications: DischargeMedication[]; followUpInstructions: string | null;
  authorDoctorUserId: string; createdAtUtc: string;
}
export interface AdmitPatientRequest {
  bedId: string; admissionRequestId?: string | null; patientId?: string | null; attendingDoctorUserId?: string | null;
  admissionType?: AdmissionType | null; expectedDischargeDate?: string | null; payerId?: string | null;
  overrideGenderPolicy?: boolean; overrideReason?: string | null;
  initialDeposit?: { amount: number; method: DepositMethod; provisionalReceiptReference?: string | null } | null;
}
export interface OrderDischargeRequest {
  dischargeType: DischargeType;
  summary: {
    primaryDiagnosisCode: string; summary: string; secondaryDiagnosisCodes?: string[] | null;
    dischargeMedications?: DischargeMedication[] | null; followUpInstructions?: string | null;
  };
  expectedDischargeDate?: string | null;
}
export interface AdmissionListQuery {
  pageNumber?: number; pageSize?: number; branchId?: string; wardId?: string; status?: AdmissionStatus; attendingDoctorUserId?: string;
}

// ---- Deposits ------------------------------------------------------------
/** 201 body of POST /inpatient/admissions/{id}/deposit-refunds/approval-codes. */
export interface DepositRefundApprovalCodeResponse {
  codeId: string; admissionId: string; amount: number; code: string; expiresAtUtc: string;
}
export interface DepositRefundResponse {
  id: string; admissionId: string; amount: number; currency: string; method: DepositMethod; reason: string; refundedByUserId: string; refundedAtUtc: string;
}
export interface AdmissionDepositsResponse {
  admissionId: string; deposits: DepositResponse[]; refunds: DepositRefundResponse[];
  totalDeposited: number; totalRefunded: number; balance: number;
}

// ---- Vitals / early warning ---------------------------------------------
export interface VitalSignsResponse {
  id: string; admissionId: string;
  respirationRate: number | null; spO2: number | null; spO2Scale: SpO2Scale; onOxygen: boolean | null;
  oxygenFlowLitresPerMinute: number | null; oxygenDevice: string | null;
  systolicPressure: number | null; diastolicPressure: number | null; pulse: number | null;
  consciousness: Consciousness | null; temperatureCelsius: number | null; painScore: number | null;
  bloodGlucose: number | null; weightKg: number | null; takenAtUtc: string;
  earlyWarningScore: number | null; earlyWarningBand: EarlyWarningBand | null; anySingleParameterThree: boolean | null;
  scoringScheme: string | null; policyVersion: string | null; earlyWarningPolicyReviewed: boolean;
  notScoredReason: string | null; nextObservationDueAtUtc: string | null; alertId: string | null;
  authorUserId: string; authorRole: string; recordedOnDeviceAtUtc: string | null; createdAtUtc: string;
  correctsRecordId: string | null; correctionKind: ClinicalCorrectionKind | null; correctionReason: string | null; superseded: boolean;
}
export interface RecordVitalsRequest {
  respirationRate?: number | null; spO2?: number | null; spO2Scale?: SpO2Scale | null; onOxygen?: boolean | null;
  oxygenFlowLitresPerMinute?: number | null; oxygenDevice?: string | null;
  systolicPressure?: number | null; diastolicPressure?: number | null; pulse?: number | null;
  consciousness?: Consciousness | null; temperatureCelsius?: number | null; painScore?: number | null;
  bloodGlucose?: number | null; weightKg?: number | null; takenAtUtc?: string | null;
  correctsRecordId?: string | null; correctionKind?: ClinicalCorrectionKind | null; correctionReason?: string | null;
  id?: string | null;
}
export interface EarlyWarningAlertResponse {
  id: string; admissionId: string; wardId: string; vitalSignsRecordId: string; band: EarlyWarningBand; score: number;
  openedAtUtc: string; acknowledgedAtUtc: string | null; acknowledgedByUserId: string | null; responseNote: string | null;
}

// ---- Medication ----------------------------------------------------------
export interface MedicationOrderResponse {
  id: string; admissionId: string; drugName: string; drugCatalogCode: string | null;
  doseAmount: number; doseUnit: string; route: MedicationRoute; scheduleType: MedicationScheduleType;
  timesOfDay: string[]; intervalHours: number | null; prnMinIntervalMinutes: number | null; prnMaxDosesPer24Hours: number | null;
  startAtUtc: string; endAtUtc: string | null; instructions: string | null; isHighAlert: boolean; isTimeCritical: boolean;
  priceListCode: string | null; replacesOrderId: string | null; orderedByUserId: string;
  status: MedicationOrderStatus; discontinuedAtUtc: string | null; discontinueReason: string | null; createdAtUtc: string;
}
export interface CreateMedicationOrderRequest {
  drugName: string; drugCatalogCode?: string | null; doseAmount: number; doseUnit: string;
  route: MedicationRoute; scheduleType: MedicationScheduleType; timesOfDay?: string[] | null; intervalHours?: number | null;
  prnMinIntervalMinutes?: number | null; prnMaxDosesPer24Hours?: number | null;
  startAtUtc?: string | null; endAtUtc?: string | null; instructions?: string | null;
  isHighAlert: boolean; isTimeCritical: boolean; priceListCode?: string | null; replacesOrderId?: string | null; id?: string | null;
}
export interface MedicationDoseResponse {
  doseId: string; medicationOrderId: string; drugName: string; doseAmount: number; doseUnit: string; route: MedicationRoute;
  isHighAlert: boolean; isTimeCritical: boolean; scheduledForUtc: string; status: DoseStatus; administrationId: string | null;
}
export interface MedicationScheduleResponse { admissionId: string; fromUtc: string; toUtc: string; doses: MedicationDoseResponse[]; prnOrders: MedicationOrderResponse[] }
export interface MedicationAdministrationResponse {
  id: string; admissionId: string; medicationOrderId: string; doseId: string | null; scheduledForUtc: string | null;
  outcome: AdministrationOutcome; outcomeReason: string | null; amountGiven: number | null; unit: string | null;
  route: MedicationRoute | null; site: string | null; administeredAtUtc: string;
  patientIdScanned: boolean; medicationScanned: boolean; witnessUserId: string | null; recordedOffline: boolean;
  possibleDuplicate: boolean; duplicateAcknowledged: boolean; duplicateReason: string | null;
  authorUserId: string; authorRole: string; createdAtUtc: string;
  correctsRecordId: string | null; correctionKind: ClinicalCorrectionKind | null; correctionReason: string | null;
  superseded: boolean; safetyFlagId: string | null;
}
export interface RecordAdministrationRequest {
  medicationOrderId: string; scheduledForUtc?: string | null; outcome: AdministrationOutcome; outcomeReason?: string | null;
  amountGiven?: number | null; unit?: string | null; route?: MedicationRoute | null; site?: string | null;
  administeredAtUtc?: string | null; patientIdScanned: boolean; medicationScanned: boolean; witnessUserId?: string | null;
  recordedOffline: boolean; acknowledgeDuplicate: boolean; duplicateReason?: string | null; id?: string | null;
}
export interface MedicationSafetyFlagResponse {
  id: string; admissionId: string; medicationOrderId: string; administrationId: string; kind: string;
  raisedAtUtc: string; reviewedAtUtc: string | null; reviewedByUserId: string | null; reviewOutcome: string | null;
}

// ---- Notes, procedures, consumables, tasks --------------------------------
export interface ClinicalNoteResponse {
  id: string; admissionId: string; kind: ClinicalNoteKind; text: string; authorUserId: string; authorRole: string;
  recordedOnDeviceAtUtc: string | null; createdAtUtc: string;
  correctsRecordId: string | null; correctionKind: ClinicalCorrectionKind | null; correctionReason: string | null; superseded: boolean;
}
export interface WriteClinicalNoteRequest {
  kind: ClinicalNoteKind; text: string; correctsRecordId?: string | null;
  correctionKind?: ClinicalCorrectionKind | null; correctionReason?: string | null; id?: string | null;
}
export interface ProcedureResponse {
  id: string; admissionId: string; serviceCode: string; performedByUserId: string; performedAtUtc: string; notes: string | null;
  authorUserId: string; createdAtUtc: string;
  correctsRecordId: string | null; correctionKind: ClinicalCorrectionKind | null; correctionReason: string | null; superseded: boolean;
}
export interface ConsumableResponse {
  id: string; admissionId: string; serviceCode: string; quantity: number; procedureRecordId: string | null; usedAtUtc: string;
  authorUserId: string; createdAtUtc: string;
  correctsRecordId: string | null; correctionKind: ClinicalCorrectionKind | null; correctionReason: string | null; superseded: boolean;
}
export interface WardTaskResponse {
  id: string; admissionId: string; wardId: string; title: string; details: string | null; dueAtUtc: string | null; shiftCode: string | null;
  createdByUserId: string; status: WardTaskStatus; completedAtUtc: string | null; completedByUserId: string | null;
  cancelledAtUtc: string | null; cancelReason: string | null; createdAtUtc: string;
}

// ---- Handover ------------------------------------------------------------
export interface HandoverEntry { admissionId: string; situation: string | null; background: string | null; assessment: string | null; recommendation: string | null }
export interface HandoverEntryResponse extends HandoverEntry { id: string }
export interface HandoverResponse {
  id: string; wardId: string; shiftDate: string; shiftCode: string; outgoingNurseUserId: string; receivingNurseUserId: string;
  status: HandoverStatus; givenAtUtc: string | null; acknowledgedAtUtc: string | null; acknowledgmentNote: string | null;
  createdAtUtc: string; entries: HandoverEntryResponse[];
}
export interface HandoverDraftPatient {
  admissionId: string; admissionNumber: string; patientId: string; patientName: string | null; bedLabel: string | null; admittedAtUtc: string;
  latestEarlyWarningScore: number | null; latestEarlyWarningBand: EarlyWarningBand | null; latestVitalsAtUtc: string | null;
  openAlerts: number; activeMedicationOrders: number; dosesDueOrOverdueNextHours: number; notesSinceLastHandover: number;
}
export interface HandoverDraftResponse { wardId: string; generatedAtUtc: string; lastAcknowledgedHandoverAtUtc: string | null; patients: HandoverDraftPatient[] }

/** Client-generated record id: the backend replays (200) instead of duplicating on retry. */
export const newRecordId = (): string => crypto.randomUUID();

const B = '/inpatient';
const A = (id: string) => `${B}/admissions/${id}`;

export const inpatientKeys = {
  all: ['inpatient'] as const,
  bedBoard: (branchId: string | null) => ['inpatient', 'bed-board', branchId] as const,
  wards: (branchId: string | null) => ['inpatient', 'wards', branchId] as const,
  roomTypes: ['inpatient', 'room-types'] as const,
  settings: ['inpatient', 'settings'] as const,
  requests: (q: object) => ['inpatient', 'requests', q] as const,
  request: (id: string) => ['inpatient', 'request', id] as const,
  admissions: (q: object) => ['inpatient', 'admissions', q] as const,
  admission: (id: string) => ['inpatient', 'admission', id] as const,
  chart: (id: string, part: string, extra?: unknown) => ['inpatient', 'admission', id, part, extra] as const,
  handovers: (wardId: string) => ['inpatient', 'handovers', wardId] as const,
  handover: (id: string) => ['inpatient', 'handover', id] as const,
  handoverDraft: (wardId: string) => ['inpatient', 'handover-draft', wardId] as const,
};

const post = <T>(path: string, body: unknown = {}) => apiFetch<T>(path, { method: 'POST', body });
const put = <T>(path: string, body: unknown) => apiFetch<T>(path, { method: 'PUT', body });

export const inpatientApi = {
  // setup
  listRoomTypes: () => apiFetch<RoomTypeResponse[]>(`${B}/room-types`),
  createRoomType: (b: { code: string; name: string; electiveDepositAmount: number | null }) => post<RoomTypeResponse>(`${B}/room-types`, b),
  updateRoomType: (id: string, b: { name: string; electiveDepositAmount: number | null; isActive: boolean }) =>
    put<RoomTypeResponse>(`${B}/room-types/${id}`, b),
  listWards: (branchId?: string | null) => apiFetch<WardResponse[]>(`${B}/wards`, { query: { branchId: branchId ?? undefined } }),
  createWard: (b: { branchId: string; code: string; name: string; wardType: WardType; genderPolicy: GenderPolicy }) =>
    post<WardResponse>(`${B}/wards`, b),
  updateWard: (id: string, b: { name: string; wardType: WardType; genderPolicy: GenderPolicy; isActive: boolean }) =>
    put<WardResponse>(`${B}/wards/${id}`, b),
  createRoom: (wardId: string, b: { code: string; roomTypeId: string }) => post<RoomResponse>(`${B}/wards/${wardId}/rooms`, b),
  createBed: (roomId: string, b: { label: string }) => post<BedResponse>(`${B}/rooms/${roomId}/beds`, b),
  updateBed: (id: string, b: { label: string; isActive: boolean }) => put<BedResponse>(`${B}/beds/${id}`, b),
  markBedClean: (id: string) => post<BedResponse>(`${B}/beds/${id}/mark-clean`, {}),
  bedOutOfService: (id: string, reason: string) => post<BedResponse>(`${B}/beds/${id}/out-of-service`, { reason }),
  bedBackInService: (id: string) => post<BedResponse>(`${B}/beds/${id}/back-in-service`, {}),
  getSettings: () => apiFetch<InpatientSettingsResponse>(`${B}/settings`),
  updateSettings: (b: { censusLocalTime: string; minimumChargedDays: number; requireElectiveDeposit: boolean }) =>
    put<InpatientSettingsResponse>(`${B}/settings`, b),

  bedBoard: (branchId: string) => apiFetch<BedBoardResponse>(`${B}/bed-board`, { query: { branchId } }),

  // admission requests
  listRequests: (q: { pageNumber?: number; pageSize?: number; branchId?: string; status?: AdmissionRequestStatus }) =>
    apiFetch<PagedResult<AdmissionRequestResponse>>(`${B}/admission-requests`, { query: { ...q } }),
  /** One request (TenantStaff). clinicalReason / provisionalDiagnosisCode are filled only for a Nurse, or a Doctor treating the patient. */
  getRequest: (id: string) => apiFetch<AdmissionRequestResponse>(`${B}/admission-requests/${id}`),
  createRequest: (b: CreateAdmissionRequestRequest) => post<AdmissionRequestResponse>(`${B}/admission-requests`, { ...b, id: newRecordId() }),
  cancelRequest: (id: string, reason: string) => post<AdmissionRequestResponse>(`${B}/admission-requests/${id}/cancel`, { reason }),

  // admissions
  admit: (b: AdmitPatientRequest) => post<AdmissionResponse>(`${B}/admissions`, { ...b, id: newRecordId() }),
  listAdmissions: (q: AdmissionListQuery) => apiFetch<PagedResult<AdmissionResponse>>(`${B}/admissions`, { query: { ...q } }),
  getAdmission: (id: string) => apiFetch<AdmissionResponse>(A(id)),
  history: (id: string) => apiFetch<AdmissionHistoryResponse[]>(`${A(id)}/history`),
  transfer: (id: string, b: { toBedId: string; reason: string; overrideGenderPolicy: boolean }) =>
    post<AdmissionResponse>(`${A(id)}/transfer`, b),
  changeAttending: (id: string, b: { doctorUserId: string; reason: string | null }) => put<AdmissionResponse>(`${A(id)}/attending-doctor`, b),
  addCareTeam: (id: string, b: { userId: string; role: 'Consulting' | 'PrimaryNurse' }) => post<AdmissionResponse>(`${A(id)}/care-team`, b),
  removeCareTeam: (id: string, memberId: string) => apiFetch<AdmissionResponse>(`${A(id)}/care-team/${memberId}`, { method: 'DELETE' }),
  orderDischarge: (id: string, b: OrderDischargeRequest) => post<AdmissionResponse>(`${A(id)}/discharge-order`, b),
  withdrawDischargeOrder: (id: string, reason: string | null) =>
    apiFetch<AdmissionResponse>(`${A(id)}/discharge-order`, { method: 'DELETE', query: { reason: reason || undefined } }),
  dischargeSummary: (id: string) => apiFetch<DischargeSummaryResponse>(`${A(id)}/discharge-summary`),
  discharge: (id: string, b: { dischargeType?: DischargeType | null; dischargedAtUtc?: string | null }) =>
    post<AdmissionResponse>(`${A(id)}/discharge`, b),
  cancelAdmission: (id: string, reason: string) => post<AdmissionResponse>(`${A(id)}/cancel`, { reason }),

  // deposits
  deposits: (id: string) => apiFetch<AdmissionDepositsResponse>(`${A(id)}/deposits`),
  recordDeposit: (id: string, b: { amount: number; method: DepositMethod; provisionalReceiptReference: string | null }) =>
    post<DepositResponse>(`${A(id)}/deposits`, { ...b, id: newRecordId() }),
  /** `approvalCode` (6 digits) is needed only from Reception when the tenant refund mode is ReceptionWithApprovalCode. */
  refundDeposit: (id: string, b: { amount: number; method: DepositMethod; reason: string; overrideUnpaidCharges: boolean; approvalCode?: string }) =>
    post<DepositRefundResponse>(`${A(id)}/deposit-refunds`, { ...b, id: newRecordId() }),
  /**
   * POST `/deposit-refunds/approval-codes` (201). Policy RefundCodeIssuer (TenantAdmin, or an authorized Doctor/Nurse).
   * The code is bound to this admission and exactly this amount; single use, about 5 minutes. No Idempotency-Key:
   * the plain code is returned only once.
   */
  issueDepositRefundCode: (id: string, amount: number) =>
    apiFetch<DepositRefundApprovalCodeResponse>(`${A(id)}/deposit-refunds/approval-codes`, { method: 'POST', body: { amount }, idempotencyKey: false }),
  depositReceiptPdf: (depositId: string) => apiFetch<Blob>(`${B}/deposits/${depositId}/receipt.pdf`, { responseType: 'blob' }),

  // vitals / early warning
  vitals: (id: string) => apiFetch<VitalSignsResponse[]>(`${A(id)}/vitals`),
  recordVitals: (id: string, b: RecordVitalsRequest) => post<VitalSignsResponse>(`${A(id)}/vitals`, { ...b, id: newRecordId() }),
  alerts: (id: string) => apiFetch<EarlyWarningAlertResponse[]>(`${A(id)}/early-warning-alerts`),
  acknowledgeAlert: (id: string, alertId: string, responseNote: string | null) =>
    post<EarlyWarningAlertResponse>(`${A(id)}/early-warning-alerts/${alertId}/acknowledge`, { responseNote }),
  /**
   * PUT `/early-warning-exclusion` (204). Attending doctor only, open admission only; allowed while
   * the module is read-only. A reason (max 1000) excludes the admission from NEWS2 scoring — new
   * vitals are stored with notScoredReason "ExcludedByDoctor" and open no alert; null includes it
   * again. The current setting is not returned by any response DTO.
   */
  setEarlyWarningExclusion: (id: string, reason: string | null) =>
    put<void>(`${A(id)}/early-warning-exclusion`, { reason }),

  // medication
  medicationOrders: (id: string) => apiFetch<MedicationOrderResponse[]>(`${A(id)}/medication-orders`),
  createMedicationOrder: (id: string, b: CreateMedicationOrderRequest) =>
    post<MedicationOrderResponse>(`${A(id)}/medication-orders`, { ...b, id: newRecordId() }),
  discontinueOrder: (id: string, orderId: string, reason: string) =>
    post<MedicationOrderResponse>(`${A(id)}/medication-orders/${orderId}/discontinue`, { reason }),
  medicationSchedule: (id: string, fromUtc?: string, toUtc?: string) =>
    apiFetch<MedicationScheduleResponse>(`${A(id)}/medication-schedule`, { query: { fromUtc, toUtc } }),
  administrations: (id: string) => apiFetch<MedicationAdministrationResponse[]>(`${A(id)}/medication-administrations`),
  recordAdministration: (id: string, b: RecordAdministrationRequest) =>
    post<MedicationAdministrationResponse>(`${A(id)}/medication-administrations`, { ...b, id: newRecordId() }),
  safetyFlags: (id: string) => apiFetch<MedicationSafetyFlagResponse[]>(`${A(id)}/medication-safety-flags`),
  reviewSafetyFlag: (id: string, flagId: string, outcome: string) =>
    post<MedicationSafetyFlagResponse>(`${A(id)}/medication-safety-flags/${flagId}/review`, { outcome }),

  // notes / procedures / consumables / tasks
  notes: (id: string) => apiFetch<ClinicalNoteResponse[]>(`${A(id)}/notes`),
  writeNote: (id: string, b: WriteClinicalNoteRequest) => post<ClinicalNoteResponse>(`${A(id)}/notes`, { ...b, id: newRecordId() }),
  procedures: (id: string) => apiFetch<ProcedureResponse[]>(`${A(id)}/procedures`),
  recordProcedure: (id: string, b: { serviceCode: string; notes: string | null; performedAtUtc?: string | null }) =>
    post<ProcedureResponse>(`${A(id)}/procedures`, { ...b, id: newRecordId() }),
  consumables: (id: string) => apiFetch<ConsumableResponse[]>(`${A(id)}/consumables`),
  recordConsumable: (id: string, b: { serviceCode: string; quantity: number; procedureRecordId: string | null }) =>
    post<ConsumableResponse>(`${A(id)}/consumables`, { ...b, id: newRecordId() }),
  tasks: (id: string) => apiFetch<WardTaskResponse[]>(`${A(id)}/tasks`),
  createTask: (id: string, b: { title: string; details: string | null; dueAtUtc: string | null; shiftCode: string | null }) =>
    post<WardTaskResponse>(`${A(id)}/tasks`, { ...b, id: newRecordId() }),
  completeTask: (id: string, taskId: string) => post<WardTaskResponse>(`${A(id)}/tasks/${taskId}/complete`, undefined),
  cancelTask: (id: string, taskId: string, reason: string) => post<WardTaskResponse>(`${A(id)}/tasks/${taskId}/cancel`, { reason }),

  // handover (Nurse only)
  handoverDraft: (wardId: string) => apiFetch<HandoverDraftResponse>(`${B}/wards/${wardId}/handover-draft`),
  listHandovers: (wardId: string) => apiFetch<HandoverResponse[]>(`${B}/handovers`, { query: { wardId } }),
  getHandover: (id: string) => apiFetch<HandoverResponse>(`${B}/handovers/${id}`),
  startHandover: (b: { wardId: string; shiftDate: string; shiftCode: string; receivingNurseUserId: string; entries: HandoverEntry[] }) =>
    post<HandoverResponse>(`${B}/handovers`, { ...b, id: newRecordId() }),
  replaceHandoverEntries: (id: string, entries: HandoverEntry[]) => put<HandoverResponse>(`${B}/handovers/${id}/entries`, { entries }),
  giveHandover: (id: string) => post<HandoverResponse>(`${B}/handovers/${id}/give`, undefined),
  acknowledgeHandover: (id: string, note: string | null) => post<HandoverResponse>(`${B}/handovers/${id}/acknowledge`, { note }),
};
