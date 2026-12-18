import { useQuery } from '@tanstack/react-query';
import {
  PAYMENT_STATUSES,
  adminPaymentApi,
  adminPaymentKeys,
  resolvePaymentListQuery,
  type PaymentListQuery,
  type PaymentStatus,
  type PaymentStatusFilter,
} from '../api/adminPaymentApi';

/**
 * Turns a set of chosen statuses into the API's status filter.
 * - none chosen = 'default' (NO status param: the backend's
 *   RefundPending + RequiresManualReview queue);
 * - every status = 'all';
 * - one or more = their names, comma-separated, in PAYMENT_STATUSES
 *   order. GET /api/admin/payments splits `status` on ',' / '|'
 *   (AdminPaymentEndpoints.ParseStatusFilter), and
 *   resolvePaymentListQuery sends a non-'default'/'all' value through
 *   verbatim, so a comma list is a valid filter on the wire.
 */
export function paymentStatusFilterOf(statuses: readonly PaymentStatus[]): PaymentStatusFilter {
  const chosen = PAYMENT_STATUSES.filter((s) => statuses.includes(s));
  if (chosen.length === 0) return 'default';
  if (chosen.length === PAYMENT_STATUSES.length) return 'all';
  // A comma list is wider than the PaymentStatusFilter type declares (see above).
  return chosen.join(',') as PaymentStatusFilter;
}

/**
 * The SuperAdmin payments queue — GET /api/admin/payments, newest
 * first. The status filter lives in the query key (resolved, so the
 * key always matches what was actually sent): changing it refetches
 * the list. Pass either `statusFilter` or `statuses` (multi-select);
 * `statuses` wins when given.
 */
export function useAdminPayments(query: PaymentListQuery & { statuses?: readonly PaymentStatus[] } = {}) {
  const { statuses, ...rest } = query;
  const effective: PaymentListQuery = statuses ? { ...rest, statusFilter: paymentStatusFilterOf(statuses) } : rest;
  const resolved = resolvePaymentListQuery(effective);
  return useQuery({
    queryKey: adminPaymentKeys.list(resolved),
    // The API resolves the same query again, so the request always
    // matches the key (same input, same normalization).
    queryFn: () => adminPaymentApi.listPayments(effective),
  });
}
