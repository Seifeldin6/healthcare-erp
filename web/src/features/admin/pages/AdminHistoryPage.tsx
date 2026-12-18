import { useMemo, useState } from 'react';
import {
  Box,
  Button,
  FormControl,
  IconButton,
  InputLabel,
  ListItemText,
  Menu,
  MenuItem,
  Select,
  Stack,
  Typography,
} from '@mui/material';
import MoreVertOutlined from '@mui/icons-material/MoreVertOutlined';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatFee } from '@/shared/utils/format';
import type { StatusTone } from '@/shared/types/common';
import {
  CONSULTANT_SPECIALIZATIONS,
  type ConsultantSpecialization,
  type VerificationStatus,
} from '@/features/consultation/api/consultantApi';
import { consultantSpecializationLabel } from '@/features/consultation/components/PharmacistProfileForm';
import {
  CONSULTANT_ACCOUNT_STATUSES,
  consultantAccountStatusOf,
  type AdminConsultantResponse,
  type ConsultantAccountStatus,
} from '../api/adminConsultantApi';
import { useAdminConsultants, useUpdateConsultantStatus, useVerifyConsultant } from '../hooks/useAdminConsultants';
import { toneIndicator } from '../components/toneIndicator';
import { ConsultantStatusDialog } from '../components/ConsultantSubscriptionDialog';
import { VerifyConsultantDialog } from '../components/VerifyConsultantDialog';
import { CommissionDialog, LedgerAdjustmentDialog, PayoutHoldDialog } from '../components/ConsultantPayoutDialogs';
import { PersonCell } from '@/shared/components/PersonCell';

const PAGE_SIZE = 20;
/** The payouts page (route `admin/payouts`). */
const PAYOUTS_PATH = '/app/admin/payouts';

/**
 * VerificationStatus -> profile status locale key (same keys the profile
 * form uses — `consultation.profile.status.*`).
 */
const verificationStatusKey: Record<VerificationStatus, string> = {
  PendingReview: 'consultation.profile.status.pendingReview',
  Approved: 'consultation.profile.status.approved',
  Rejected: 'consultation.profile.status.rejected',
  Suspended: 'consultation.profile.status.suspended',
};

const verificationTone: Record<VerificationStatus, StatusTone> = {
  PendingReview: 'warning',
  Approved: 'success',
  Rejected: 'error',
  Suspended: 'neutral',
};

const accountTone: Record<ConsultantAccountStatus, StatusTone> = { Active: 'success', Suspended: 'error' };

type MoneyDialog = 'commission' | 'hold' | 'adjustment';

/**
 * SuperAdmin consultants list — GET /api/admin/consultants, newest first,
 * with server-side specialization / accountStatus filters. SuperAdmin-only
 * (registry: SUPERADMIN_ROLES; every endpoint used here is on the
 * Policies.SuperAdmin group), so no further role gating is needed.
 *
 * Per row: change the account status (PATCH /status), verify the license
 * (POST /verify — hidden once Approved), and the money actions: commission
 * rate, payout hold, ledger adjustment, and the consultant's payouts.
 *
 * The response carries NO email, phone or created-date, so the table shows
 * only the fields the backend returns.
 */
export function AdminHistoryPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const navigate = useNavigate();
  const [pageNumber, setPageNumber] = useState(1);
  // Filters live in the URL (shareable, survive a reload); paging resets on change.
  const urlFilters = useUrlFilters({ specialization: 'all', accountStatus: 'all' });
  const specializationFilter = urlFilters.filters.specialization as 'all' | ConsultantSpecialization;
  const statusFilter = urlFilters.filters.accountStatus as 'all' | ConsultantAccountStatus;
  const [editingConsultant, setEditingConsultant] = useState<AdminConsultantResponse | null>(null);
  const [verifyingConsultant, setVerifyingConsultant] = useState<AdminConsultantResponse | null>(null);
  const [menu, setMenu] = useState<{ anchor: HTMLElement; consultant: AdminConsultantResponse } | null>(null);
  const [moneyDialog, setMoneyDialog] = useState<{ kind: MoneyDialog; consultant: AdminConsultantResponse } | null>(null);

  const query = useAdminConsultants({
    pageNumber,
    pageSize: PAGE_SIZE,
    specialization: specializationFilter === 'all' ? undefined : specializationFilter,
    accountStatus: statusFilter === 'all' ? undefined : statusFilter,
  });
  const updateStatus = useUpdateConsultantStatus(() => setEditingConsultant(null));
  const verifyConsultant = useVerifyConsultant();

  // The verify handler has no state guard (AdminConsultantEndpoints.cs
  // VerifyConsultant): approve / reject work from any state. The button is
  // hidden only once Approved, so a rejected or suspended profile can be
  // verified again.
  const canVerify = (c: AdminConsultantResponse) => c.verificationStatus !== 'Approved';

  const items = useMemo(() => query.data?.items ?? [], [query.data]);
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = query.data?.totalPages ?? 1;

  const accountStatusCell = (c: AdminConsultantResponse) => {
    const status = consultantAccountStatusOf(c);
    return (
      <Stack spacing={0.25} sx={{ alignItems: 'flex-start' }}>
        <StatusBadge tone={accountTone[status]} indicator={toneIndicator[accountTone[status]]} label={t(`adminPayouts.accountStatus.${status}`)} />
        {c.statusChangedAtUtc && (
          <Typography variant="caption" sx={{ color: 'text.secondary' }}>
            {t('adminPayouts.history.statusSince', { date: formatDate(c.statusChangedAtUtc, language) })}
          </Typography>
        )}
        {status === 'Suspended' && c.statusReason && (
          <Typography variant="caption" dir="auto" sx={{ color: 'text.secondary' }}>
            {c.statusReason}
          </Typography>
        )}
      </Stack>
    );
  };

  const rowActions = (c: AdminConsultantResponse) => (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
      <Button variant="outlined" size="small" onClick={() => setEditingConsultant(c)}>
        {t('adminPayouts.history.changeStatus')}
      </Button>
      {canVerify(c) && (
        <Button variant="outlined" size="small" onClick={() => setVerifyingConsultant(c)}>
          {t('admin.history.verify')}
        </Button>
      )}
      <IconButton
        size="small"
        aria-label={t('adminPayouts.history.moreActions', { name: c.fullName ?? c.syndicateLicenseNumber })}
        aria-haspopup="menu"
        onClick={(e) => setMenu({ anchor: e.currentTarget, consultant: c })}
      >
        <MoreVertOutlined fontSize="small" />
      </IconButton>
    </Stack>
  );

  const columns: Column<AdminConsultantResponse>[] = [
    {
      id: 'name',
      header: t('admin.history.columns.name'),
      render: (c) => (
        <PersonCell name={c.fullName}>
          <Stack spacing={0.25}>
            <Typography sx={{ fontWeight: 600 }}>{c.fullName ?? '—'}</Typography>
            <Typography variant="body2" dir="ltr" sx={{ fontSize: 12.5, color: 'text.secondary', textAlign: 'start' }}>
              {c.syndicateLicenseNumber}
            </Typography>
          </Stack>
        </PersonCell>
      ),
      sortValue: (c) => c.fullName ?? '',
    },
    {
      id: 'specialization',
      header: t('admin.history.columns.specialization'),
      render: (c) => consultantSpecializationLabel(c.specialization, t),
    },
    {
      id: 'fee',
      header: t('admin.history.columns.fee'),
      render: (c) => formatFee(c.consultationFee, language),
      sortValue: (c) => c.consultationFee,
      numeric: true,
      nowrap: true,
    },
    {
      id: 'accountStatus',
      header: t('adminPayouts.history.accountStatus'),
      render: accountStatusCell,
    },
    {
      id: 'verification',
      header: t('admin.history.columns.verification'),
      render: (c) => (
        <StatusBadge
          tone={verificationTone[c.verificationStatus]}
          indicator={toneIndicator[verificationTone[c.verificationStatus]]}
          label={t(verificationStatusKey[c.verificationStatus])}
        />
      ),
    },
    {
      id: 'availability',
      header: t('admin.history.columns.availability'),
      render: (c) => (
        <StatusBadge
          tone={c.isAvailableForRequests ? 'success' : 'neutral'}
          indicator={c.isAvailableForRequests ? 'dot' : 'ring'}
          label={c.isAvailableForRequests ? t('admin.history.available') : t('admin.history.unavailable')}
        />
      ),
    },
    {
      id: 'actions',
      header: t('admin.history.columns.actions'),
      render: rowActions,
    },
  ];

  const pagination = query.isSuccess && totalPages > 0 && (
    <Pager pageNumber={pageNumber} totalPages={totalPages} totalCount={totalCount} disabled={query.isFetching} onChange={setPageNumber} />
  );

  const openMoney = (kind: MoneyDialog) => {
    if (menu) setMoneyDialog({ kind, consultant: menu.consultant });
    setMenu(null);
  };

  return (
    <Box>
      <PageHeader title={t('admin.history.title')} subtitle={t('admin.history.subtitle')} />
      <FilterBar
        direction="row"
        sx={{ gap: 1.5, flexWrap: 'wrap' }}
        onClear={() => {
          urlFilters.clear();
          setPageNumber(1);
        }}
        canClear={urlFilters.activeCount > 0}
      >
        <FormControl sx={{ minWidth: 200 }}>
          <InputLabel id="admin-history-specialization-filter">
            {t('admin.history.filters.specialization')}
          </InputLabel>
          <Select
            labelId="admin-history-specialization-filter"
            label={t('admin.history.filters.specialization')}
            value={specializationFilter}
            onChange={(e) => {
              urlFilters.setFilter('specialization', e.target.value);
              setPageNumber(1);
            }}
          >
            <MenuItem value="all">{t('admin.history.filters.all')}</MenuItem>
            {CONSULTANT_SPECIALIZATIONS.map((spec) => (
              <MenuItem key={spec} value={spec}>
                {consultantSpecializationLabel(spec, t)}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
        <FormControl sx={{ minWidth: 180 }}>
          <InputLabel id="admin-history-account-status-filter">
            {t('adminPayouts.history.accountStatus')}
          </InputLabel>
          <Select
            labelId="admin-history-account-status-filter"
            label={t('adminPayouts.history.accountStatus')}
            value={statusFilter}
            onChange={(e) => {
              urlFilters.setFilter('accountStatus', e.target.value);
              setPageNumber(1);
            }}
          >
            <MenuItem value="all">{t('admin.history.filters.all')}</MenuItem>
            {CONSULTANT_ACCOUNT_STATUSES.map((status) => (
              <MenuItem key={status} value={status}>
                {t(`adminPayouts.accountStatus.${status}`)}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
      </FilterBar>
      {query.isPending && <LoadingState minHeight={220} />}
      {query.isError && <ErrorState onRetry={() => void query.refetch()} />}
      {query.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(c) => c.id}
            fetching={query.isFetching}
            caption={t('admin.history.title')}
            emptyTitle={t('admin.history.emptyTitle')}
            emptyDescription={t(urlFilters.activeCount > 0 ? 'uiCommon.emptyFiltered' : 'admin.history.emptyBody')}
            renderCard={(c) => (
              <Stack spacing={0.75}>
                <Typography sx={{ fontWeight: 600 }}>{c.fullName ?? '—'}</Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {consultantSpecializationLabel(c.specialization, t)} · {formatFee(c.consultationFee, language)}
                </Typography>
                <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
                  {accountStatusCell(c)}
                  <StatusBadge
                    tone={verificationTone[c.verificationStatus]}
                    indicator={toneIndicator[verificationTone[c.verificationStatus]]}
                    label={t(verificationStatusKey[c.verificationStatus])}
                  />
                </Stack>
                <Box>{rowActions(c)}</Box>
              </Stack>
            )}
          />
          {items.length > 0 && pagination}
        </>
      )}
      <Menu anchorEl={menu?.anchor ?? null} open={Boolean(menu)} onClose={() => setMenu(null)}>
        <MenuItem onClick={() => openMoney('commission')}>
          <ListItemText>{t('adminPayouts.history.commission')}</ListItemText>
        </MenuItem>
        <MenuItem onClick={() => openMoney('hold')}>
          <ListItemText>{t('adminPayouts.history.payoutHold')}</ListItemText>
        </MenuItem>
        <MenuItem onClick={() => openMoney('adjustment')}>
          <ListItemText>{t('adminPayouts.history.adjustment')}</ListItemText>
        </MenuItem>
        <MenuItem
          onClick={() => {
            if (menu) {
              void navigate(`${PAYOUTS_PATH}?consultantUserId=${encodeURIComponent(menu.consultant.userId)}`, {
                state: { consultantName: menu.consultant.fullName ?? null },
              });
            }
            setMenu(null);
          }}
        >
          <ListItemText>{t('adminPayouts.history.viewPayouts')}</ListItemText>
        </MenuItem>
      </Menu>
      {editingConsultant && (
        <ConsultantStatusDialog
          open
          consultant={editingConsultant}
          loading={updateStatus.isPending}
          onClose={() => setEditingConsultant(null)}
          onConfirm={(request) => updateStatus.mutate({ consultantId: editingConsultant.id, request })}
        />
      )}
      {verifyingConsultant && (
        <VerifyConsultantDialog
          open
          consultant={verifyingConsultant}
          loading={verifyConsultant.isPending}
          onClose={() => setVerifyingConsultant(null)}
          onConfirm={(request) => {
            verifyConsultant.mutate(
              { consultantId: verifyingConsultant.id, request },
              { onSuccess: () => setVerifyingConsultant(null) },
            );
          }}
        />
      )}
      {moneyDialog?.kind === 'commission' && (
        <CommissionDialog consultant={moneyDialog.consultant} onClose={() => setMoneyDialog(null)} />
      )}
      {moneyDialog?.kind === 'hold' && (
        <PayoutHoldDialog consultant={moneyDialog.consultant} onClose={() => setMoneyDialog(null)} />
      )}
      {moneyDialog?.kind === 'adjustment' && (
        <LedgerAdjustmentDialog consultant={moneyDialog.consultant} onClose={() => setMoneyDialog(null)} />
      )}
    </Box>
  );
}
