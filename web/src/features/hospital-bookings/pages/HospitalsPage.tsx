import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import { Controller, useForm, type Control } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  FormControlLabel,
  FormHelperText,
  Grid,
  InputLabel,
  Link as MuiLink,
  MenuItem,
  Select,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link as RouterLink } from 'react-router-dom';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { numericSx } from '@/shared/theme/theme';
import { useToast } from '@/shared/components/toastContext';
import { useAuthStore } from '@/app/store/authStore';
import { useAdminTenants } from '@/features/admin/hooks/useAdminTenants';
import {
  directoryApi,
  hospitalBookingsKeys,
} from '../api/directoryApi';
import { tenantHospitals } from '../api/hospitalScope';
import { PersonCell } from '@/shared/components/PersonCell';
import type {
  CreateDepartmentRequest,
  CreateHospitalRequest,
  DepartmentResponse,
  HospitalCenterResponse,
  HospitalCenterType,
  UpdateHospitalSettingsRequest,
} from '../api/types';

const HOSPITAL_CENTER_TYPES: readonly HospitalCenterType[] = [
  'Hospital',
  'MedicalCenter',
  'Clinic',
] as const;

const centerTypeKey: Record<HospitalCenterType, string> = {
  Hospital: 'hospitalBookings.hospitals.types.Hospital',
  MedicalCenter: 'hospitalBookings.hospitals.types.MedicalCenter',
  Clinic: 'hospitalBookings.hospitals.types.Clinic',
};

/**
 * Directory scoping — GET /hospitals has no server-side tenant
 * filter, so it returns every active hospital of every tenant.
 * SuperAdmin sees the full directory (he provisions hospitals for
 * tenants); every other role sees only the session tenant's
 * hospitals, fail-closed on a null tenantId (hospitalScope.ts).
 * Applied to the table AND the departments dialog, so no other
 * tenant's hospital — name, address, phone, departments, reception
 * toggle — can render for a scoped role in any form.
 */
function visibleHospitals(
  hospitals: readonly HospitalCenterResponse[],
  role: string | undefined,
  tenantId: string | null | undefined,
): HospitalCenterResponse[] {
  // DataTable takes mutable rows, so copy even the unfiltered branch.
  return role === 'SuperAdmin' ? [...hospitals] : tenantHospitals(hospitals, tenantId);
}

/**
 * Maps the directory endpoints' error codes to friendly locale keys
 * (same pattern as `tenantStaffErrorKey` in the admin batch). 403/404
 * are matched on status: the backend sends no distinct code for them
 * beyond FORBIDDEN / HOSPITAL_NOT_FOUND.
 */
function directoryErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'VALIDATION_ERROR') return 'hospitalBookings.errors.validation';
    if (e.code === 'SLOT_OVERLAP') return 'hospitalBookings.slots.errors.overlap';
    if (e.code === 'SUBSCRIPTION_INACTIVE')
      return 'hospitalBookings.slots.errors.subscriptionInactive';
    if (e.code === 'INVALID_AMOUNT') return 'hospitalBookings.slots.errors.invalidAmount';
    if (e.code === 'INVALID_STATUS_TRANSITION')
      return 'hospitalBookings.slots.errors.slotBooked';
    if (e.status === 403) return 'hospitalBookings.errors.forbidden';
    if (e.status === 404) return 'hospitalBookings.errors.notFound';
  }
  return null;
}

/**
 * GET /hospitals — the global list of active centers, ordered by
 * name, departments embedded. Fetched with pageSize 100 (the
 * tenant-settings precedent), so the page shows the whole directory
 * unless there are more than 100 centers — see the first-page note
 * below the table when `totalCount` exceeds that. There is no name
 * search and no tenant filter on the endpoint (spec §4.1, A8), so
 * this page scopes the list client-side via `visibleHospitals`
 * before rendering anything from it.
 */
export function useHospitals() {
  return useQuery({
    queryKey: hospitalBookingsKeys.hospitals(),
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
  });
}

/**
 * PUT /hospitals/{id}/settings — the ONLY mutable hospital field
 * (spec §4.3, A14: no edit/delete hospital endpoint exists). The
 * intended value is always sent explicitly (omitting it would send
 * `false`). On success the hospitals query refreshes and the switch
 * shows the saved value; on error the toast maps the code and the
 * switch keeps showing the server value (no optimistic update).
 */
function useUpdateHospitalSettings() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: ({
      hospitalId,
      request,
    }: {
      hospitalId: string;
      request: UpdateHospitalSettingsRequest;
    }) => directoryApi.updateHospitalSettings(hospitalId, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.hospitals() });
      notify(t('hospitalBookings.hospitals.settingsSaved'));
    },
    onError: (e) => {
      const key = directoryErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/**
 * POST /hospitals — SuperAdmin only (decision 2026-12-09: hospital
 * creation moved from TenantAdmin to SuperAdmin — the SuperAdmin
 * creates the hospital inside the tenant's institution, and the
 * TenantAdmin then manages it). The SuperAdmin may pick a tenant in
 * the dialog, or leave it blank for a tenant-less hospital (spec
 * A18 — the subscription guard never applies to a tenant-less
 * hospital).
 *
 * The dialog renders its own inline error state, so this mutation
 * toasts nothing on error (admin-batch convention); the success
 * toast stays because the dialog closes on success.
 */
function useCreateHospital() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (request: CreateHospitalRequest) => directoryApi.createHospital(request),
    onSuccess: (created) => {
      void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.hospitals() });
      notify(t('hospitalBookings.hospitals.created', { name: created.name }));
    },
  });
}

/** POST /hospitals/{id}/departments — HospitalAdmin only (spec §4.4).
 * The departments dialog renders its own inline error state, so this
 * mutation toasts nothing on error (admin-batch convention). */
function useCreateDepartment() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: ({
      hospitalId,
      request,
    }: {
      hospitalId: string;
      request: CreateDepartmentRequest;
    }) => directoryApi.createDepartment(hospitalId, request),
    onSuccess: (created) => {
      void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.hospitals() });
      notify(t('hospitalBookings.hospitals.departmentCreated', { name: created.name }));
    },
  });
}

function createHospitalFormSchema(t: TFunction) {
  return z.object({
    name: z.string().trim().min(1, t('hospitalBookings.hospitals.validation.required')),
    centerType: z.enum(HOSPITAL_CENTER_TYPES as [HospitalCenterType, ...HospitalCenterType[]]),
    address: z.string().trim(),
    phone: z.string().trim(),
    allowReceptionRescheduleOrSwap: z.boolean(),
    /** '' = no tenant (SuperAdmin only — the field is hidden otherwise). */
    tenantId: z.string(),
  });
}

type CreateHospitalFormValues = z.infer<ReturnType<typeof createHospitalFormSchema>>;

/**
 * SuperAdmin-only tenant picker for the create-hospital dialog
 * (spec A18). The tenants query fires only when this field renders —
 * TenantAdmins never see it and never trigger the call. Blank =
 * tenant-less hospital; the hint says so plainly.
 */
function SuperAdminTenantField({ control }: { control: Control<CreateHospitalFormValues> }) {
  const { t } = useTranslation();
  const tenants = useAdminTenants({ pageNumber: 1, pageSize: 50 });
  return (
    <Controller
      name="tenantId"
      control={control}
      render={({ field }) => (
        <FormControl fullWidth>
          <InputLabel id="create-hospital-tenant">
            {t('hospitalBookings.hospitals.fields.tenant')}
          </InputLabel>
          <Select
            labelId="create-hospital-tenant"
            label={t('hospitalBookings.hospitals.fields.tenant')}
            {...field}
            disabled={tenants.isPending}
          >
            <MenuItem value="">{t('hospitalBookings.hospitals.fields.tenantNone')}</MenuItem>
            {(tenants.data?.items ?? []).map((tenant) => (
              <MenuItem key={tenant.id} value={tenant.id}>
                {tenant.name}
              </MenuItem>
            ))}
          </Select>
          <FormHelperText>{t('hospitalBookings.hospitals.fields.tenantHint')}</FormHelperText>
        </FormControl>
      )}
    />
  );
}

function CreateHospitalDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { t } = useTranslation();
  const role = useAuthStore((s) => s.user?.role);
  const create = useCreateHospital();

  const {
    register,
    control,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<CreateHospitalFormValues>({
    resolver: zodResolver(createHospitalFormSchema(t)),
    defaultValues: {
      name: '',
      centerType: 'Hospital',
      address: '',
      phone: '',
      allowReceptionRescheduleOrSwap: true,
      tenantId: '',
    },
  });

  const errorText = create.isError
    ? (() => {
        const key = directoryErrorKey(create.error);
        return key ? t(key) : create.error.message;
      })()
    : null;

  const handleClose = () => {
    reset();
    onClose();
  };

  const onSubmit = (values: CreateHospitalFormValues) => {
    const request: CreateHospitalRequest = {
      name: values.name.trim(),
      centerType: values.centerType,
      address: values.address.trim() || null,
      phone: values.phone.trim() || null,
      allowReceptionRescheduleOrSwap: values.allowReceptionRescheduleOrSwap,
      // Only SuperAdmin reaches this dialog (creation is
      // SuperAdmin-only, decision 2026-12-09): tenantId is sent only
      // when one is picked — blank means a tenant-less hospital.
      ...(role === 'SuperAdmin' && values.tenantId
        ? { tenantId: values.tenantId }
        : {}),
    };
    create.mutate(request, {
      onSuccess: () => {
        reset();
        onClose();
      },
    });
  };

  return (
    <Dialog open={open} onClose={create.isPending ? undefined : handleClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('hospitalBookings.hospitals.createDialog.title')} onClose={create.isPending ? undefined : handleClose} />
      <DialogContent>
        <Stack
          component="form"
          id="create-hospital-form"
          noValidate
          onSubmit={(e) => void handleSubmit(onSubmit)(e)}
          sx={{ gap: 2, pt: 1 }}
        >
          {create.isError && errorText && <Alert severity="error">{errorText}</Alert>}
          <Grid container spacing={2}>
            <Grid size={{ xs: 12 }}>
              <TextField
                fullWidth
                label={t('hospitalBookings.hospitals.fields.name')}
                required
                error={Boolean(errors.name)}
                helperText={errors.name?.message}
                {...register('name')}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 6 }}>
              <Controller
                name="centerType"
                control={control}
                render={({ field }) => (
                  <FormControl fullWidth error={Boolean(errors.centerType)}>
                    <InputLabel id="create-hospital-type">
                      {t('hospitalBookings.hospitals.fields.centerType')}
                    </InputLabel>
                    <Select
                      labelId="create-hospital-type"
                      label={t('hospitalBookings.hospitals.fields.centerType')}
                      {...field}
                    >
                      {HOSPITAL_CENTER_TYPES.map((type) => (
                        <MenuItem key={type} value={type}>
                          {t(centerTypeKey[type])}
                        </MenuItem>
                      ))}
                    </Select>
                  </FormControl>
                )}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 6 }}>
              <TextField
                fullWidth
                label={t('hospitalBookings.hospitals.fields.phone')}
                error={Boolean(errors.phone)}
                helperText={errors.phone?.message}
                {...register('phone')}
              />
            </Grid>
            <Grid size={{ xs: 12 }}>
              <TextField
                fullWidth
                label={t('hospitalBookings.hospitals.fields.address')}
                error={Boolean(errors.address)}
                helperText={errors.address?.message}
                {...register('address')}
              />
            </Grid>
            <Grid size={{ xs: 12 }}>
              <Controller
                name="allowReceptionRescheduleOrSwap"
                control={control}
                render={({ field }) => (
                  <FormControlLabel
                    control={
                      <Switch checked={field.value} onChange={(e) => field.onChange(e.target.checked)} />
                    }
                    label={
                      <Stack spacing={0.25}>
                        <Typography>
                          {t('hospitalBookings.hospitals.fields.allowReception')}
                        </Typography>
                        <Typography variant="body2" color="text.secondary">
                          {t('hospitalBookings.hospitals.fields.allowReceptionHint')}
                        </Typography>
                      </Stack>
                    }
                  />
                )}
              />
            </Grid>
            {role === 'SuperAdmin' && (
              <Grid size={{ xs: 12 }}>
                <SuperAdminTenantField control={control} />
              </Grid>
            )}
          </Grid>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={handleClose} disabled={create.isPending}>
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="create-hospital-form"
          variant="contained"
          disabled={create.isPending}
        >
          {create.isPending
            ? t('hospitalBookings.hospitals.submitting')
            : t('hospitalBookings.hospitals.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Departments of one hospital — list (embedded in GET /hospitals) +
 * create form. There is NO edit/delete-department endpoint (spec
 * §4.4, A14), so the dialog offers create only. The hospital is
 * looked up fresh from the hospitals query on every render, so a
 * just-created department appears after the invalidation.
 */
function DepartmentsDialog({
  open,
  hospitalId,
  canManage,
  onClose,
}: {
  open: boolean;
  hospitalId: string | null;
  canManage: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const role = useAuthStore((s) => s.user?.role);
  const sessionTenantId = useAuthStore((s) => s.user?.tenantId);
  const hospitals = useHospitals();
  const create = useCreateDepartment();
  const [name, setName] = useState('');
  const [specialty, setSpecialty] = useState('');
  const [roomNumber, setRoomNumber] = useState('');
  const [formError, setFormError] = useState<string | null>(null);

  // Scoped the same way as the table (visibleHospitals): the dialog
  // can only be opened from a rendered row, but the lookup must not
  // resolve another tenant's hospital even if the id were passed in.
  const hospital =
    visibleHospitals(hospitals.data?.items ?? [], role, sessionTenantId).find(
      (h) => h.id === hospitalId,
    ) ?? null;
  const departments: DepartmentResponse[] = hospital?.departments ?? [];

  const dialogErrorText = create.isError
    ? (() => {
        const key = directoryErrorKey(create.error);
        return key ? t(key) : create.error.message;
      })()
    : null;

  const handleClose = () => {
    setName('');
    setSpecialty('');
    setRoomNumber('');
    setFormError(null);
    onClose();
  };

  const submit = () => {
    if (!hospital) return;
    if (!name.trim() || !specialty.trim()) {
      setFormError(t('hospitalBookings.hospitals.validation.required'));
      return;
    }
    setFormError(null);
    create.mutate(
      {
        hospitalId: hospital.id,
        request: {
          name: name.trim(),
          specialty: specialty.trim(),
          roomNumber: roomNumber.trim() || null,
        },
      },
      {
        onSuccess: () => {
          setName('');
          setSpecialty('');
          setRoomNumber('');
        },
      },
    );
  };

  return (
    <Dialog open={open} onClose={create.isPending ? undefined : handleClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {t('hospitalBookings.hospitals.departmentsDialog.title', { name: hospital?.name ?? '' })}
      </DialogTitle>
      <DialogContent>
        <Stack sx={{ gap: 0, pt: 1 }}>
          {departments.length === 0 && (
            <Typography variant="body2" color="text.secondary">
              {t('hospitalBookings.hospitals.departmentsDialog.noDepartments')}
            </Typography>
          )}
          {departments.map((d) => (
            <Box
              key={d.id}
              sx={{
                display: 'flex',
                alignItems: 'center',
                gap: 2,
                flexWrap: 'wrap',
                py: 1.25,
                borderBottom: '1px solid',
                borderColor: 'surface.line2',
              }}
            >
              <Box sx={{ flex: 1, minWidth: 0 }}>
                <Typography sx={{ fontWeight: 600 }}>{d.name}</Typography>
                <Typography variant="body2" color="text.secondary">
                  {d.specialty}
                  {d.roomNumber && (
                    <Box component="span" dir="ltr" sx={{ ...numericSx, ms: 1.5 }}>{d.roomNumber}</Box>
                  )}
                </Typography>
              </Box>
              <StatusBadge
                tone={d.isActive ? 'success' : 'neutral'}
                indicator={d.isActive ? 'dot' : 'square'}
                label={
                  d.isActive
                    ? t('hospitalBookings.hospitals.active')
                    : t('hospitalBookings.hospitals.inactive')
                }
              />
            </Box>
          ))}
          {canManage && hospital && (
            <Stack sx={{ gap: 1.5, pt: 2, mt: 1 }}>
              {dialogErrorText && <Alert severity="error">{dialogErrorText}</Alert>}
              {formError && <Alert severity="error">{formError}</Alert>}
              <TextField
                fullWidth
                size="small"
                label={t('hospitalBookings.hospitals.fields.deptName')}
                required
                value={name}
                onChange={(e) => setName(e.target.value)}
                disabled={create.isPending}
              />
              <TextField
                fullWidth
                size="small"
                label={t('hospitalBookings.hospitals.fields.specialty')}
                required
                helperText={t('hospitalBookings.hospitals.fields.specialtyHint')}
                value={specialty}
                onChange={(e) => setSpecialty(e.target.value)}
                disabled={create.isPending}
              />
              <TextField
                fullWidth
                size="small"
                label={t('hospitalBookings.hospitals.fields.roomNumber')}
                value={roomNumber}
                onChange={(e) => setRoomNumber(e.target.value)}
                disabled={create.isPending}
              />
              <Box>
                <Button variant="contained" onClick={submit} disabled={create.isPending}>
                  {create.isPending
                    ? t('hospitalBookings.hospitals.addingDepartment')
                    : t('hospitalBookings.hospitals.addDepartment')}
                </Button>
              </Box>
            </Stack>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={handleClose}>{t('common.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Hospital directory — the list of hospitals / centers (GET
 * /hospitals, any authenticated user) with their departments and the
 * reception-permission flag, the source of truth for
 * `allowReceptionRescheduleOrSwap` (spec §7.8: there is no settings
 * GET). The directory endpoint has no tenant filter, so the list is
 * scoped client-side (visibleHospitals): SuperAdmin sees the full
 * directory, TenantAdmin (and any other non-SuperAdmin role) sees
 * only his own tenant's hospitals, fail-closed on a null tenantId.
 * Only SuperAdmin can create hospitals (decision 2026-12-09:
 * he provisions them inside a tenant's institution); SuperAdmin +
 * TenantAdmin can toggle the flag per hospital and add departments.
 * There is no edit/delete for hospitals or departments (spec A14) —
 * none is offered. The tenant-wide form lives on the existing tenant
 * settings page (/app/tenant/settings); this page links to it rather
 * than rebuilding it.
 */
export function HospitalsPage() {
  const { t } = useTranslation();
  const role = useAuthStore((s) => s.user?.role);
  const sessionTenantId = useAuthStore((s) => s.user?.tenantId);
  const canManage = role === 'SuperAdmin' || role === 'TenantAdmin';
  // Hospital creation is SuperAdmin-only (decision 2026-12-09) —
  // split from canManage so a TenantAdmin keeps the list, the
  // reception toggle and department management, but never sees the
  // create button (and so can never open the create dialog).
  const canCreateHospital = role === 'SuperAdmin';
  const [createOpen, setCreateOpen] = useState(false);
  const [departmentsHospitalId, setDepartmentsHospitalId] = useState<string | null>(null);

  const hospitals = useHospitals();
  const updateSettings = useUpdateHospitalSettings();

  // Scoped before anything renders from it (visibleHospitals): a
  // TenantAdmin sees only his own tenant's hospitals, never the
  // full directory. An empty scoped list renders the existing
  // no-hospitals empty state, not an error.
  const items = visibleHospitals(hospitals.data?.items ?? [], role, sessionTenantId);
  const totalCount = hospitals.data?.totalCount ?? 0;
  const showsPartialPage = totalCount > items.length;

  const toggleReception = (hospital: HospitalCenterResponse, next: boolean) => {
    if (updateSettings.isPending) return;
    updateSettings.mutate({
      hospitalId: hospital.id,
      request: { allowReceptionRescheduleOrSwap: next, reason: null },
    });
  };

  const columns: Column<HospitalCenterResponse>[] = [
    {
      id: 'name',
      header: t('hospitalBookings.hospitals.columns.name'),
      render: (h) => (
        <PersonCell name={h.name}>
          <Stack spacing={0.25}>
            <Typography sx={{ fontWeight: 600 }}>{h.name}</Typography>
            <Typography variant="body2" color="text.secondary" sx={{ fontSize: 12.5 }}>
              {[h.address, h.phone].filter(Boolean).join(' · ') || '—'}
            </Typography>
          </Stack>
        </PersonCell>
      ),
      sortValue: (h) => h.name,
    },
    {
      id: 'type',
      header: t('hospitalBookings.hospitals.columns.type'),
      render: (h) => t(centerTypeKey[h.centerType]),
    },
    {
      id: 'departments',
      header: t('hospitalBookings.hospitals.columns.departments'),
      render: (h) => (
        <Typography
          variant="body2"
          sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 260 }}
        >
          {h.departments.length > 0
            ? h.departments.map((d) => d.name).join(', ')
            : t('hospitalBookings.hospitals.departments.none')}
        </Typography>
      ),
    },
    {
      id: 'reception',
      header: t('hospitalBookings.hospitals.columns.reception'),
      render: (h) => {
        const pendingForThis =
          updateSettings.isPending && updateSettings.variables?.hospitalId === h.id;
        return (
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <StatusBadge
              tone={h.allowReceptionRescheduleOrSwap ? 'success' : 'neutral'}
              indicator={h.allowReceptionRescheduleOrSwap ? 'dot' : 'ring'}
              label={t(
                h.allowReceptionRescheduleOrSwap
                  ? 'hospitalBookings.hospitals.reception.enabled'
                  : 'hospitalBookings.hospitals.reception.disabled',
              )}
            />
            {canManage && (
              <Switch
                size="small"
                checked={h.allowReceptionRescheduleOrSwap}
                disabled={pendingForThis}
                onChange={(e) => toggleReception(h, e.target.checked)}
                slotProps={{
                  input: {
                    'aria-label': t('hospitalBookings.hospitals.reception.toggle', { name: h.name }),
                  },
                }}
              />
            )}
          </Stack>
        );
      },
      nowrap: true,
    },
    {
      id: 'status',
      header: t('hospitalBookings.hospitals.columns.status'),
      render: (h) => (
        <StatusBadge
          tone={h.isActive ? 'success' : 'neutral'}
          indicator={h.isActive ? 'dot' : 'square'}
          label={
            h.isActive
              ? t('hospitalBookings.hospitals.active')
              : t('hospitalBookings.hospitals.inactive')
          }
        />
      ),
    },
    {
      id: 'actions',
      header: '',
      render: (h) => (
        <Button variant="outlined" size="small" onClick={() => setDepartmentsHospitalId(h.id)}>
          {t('hospitalBookings.hospitals.manageDepartments')}
        </Button>
      ),
      nowrap: true,
    },
  ];

  return (
    <Box>
      <PageHeader
        title={t('hospitalBookings.hospitals.title')}
        subtitle={t('hospitalBookings.hospitals.subtitle')}
        actions={
          canCreateHospital ? (
            <Button variant="contained" onClick={() => setCreateOpen(true)}>
              {t('hospitalBookings.hospitals.create')}
            </Button>
          ) : undefined
        }
      />
      {role === 'TenantAdmin' && (
        <Typography variant="body2" color="text.secondary" sx={{ mb: 2 }}>
          {t('hospitalBookings.hospitals.tenantSettingsNote')}{' '}
          <MuiLink component={RouterLink} to="/app/tenant/settings">
            {t('hospitalBookings.hospitals.tenantSettingsLink')}
          </MuiLink>
        </Typography>
      )}
      {hospitals.isPending && <LoadingState minHeight={220} />}
      {hospitals.isError && <ErrorState onRetry={() => void hospitals.refetch()} />}
      {hospitals.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(h) => h.id}
            fetching={hospitals.isFetching}
            caption={t('hospitalBookings.hospitals.title')}
            emptyTitle={t('hospitalBookings.hospitals.emptyTitle')}
            emptyDescription={t('hospitalBookings.hospitals.emptyBody')}
            renderCard={(h) => (
              <Stack spacing={0.5}>
                <Typography sx={{ fontWeight: 600 }}>{h.name}</Typography>
                <Typography variant="body2" color="text.secondary">
                  {t(centerTypeKey[h.centerType])}
                  {h.departments.length > 0
                    ? ` · ${h.departments.map((d) => d.name).join(', ')}`
                    : ''}
                </Typography>
                <Box>
                  <StatusBadge
                    tone={h.allowReceptionRescheduleOrSwap ? 'success' : 'neutral'}
              indicator={h.allowReceptionRescheduleOrSwap ? 'dot' : 'ring'}
                    label={t(
                      h.allowReceptionRescheduleOrSwap
                        ? 'hospitalBookings.hospitals.reception.enabled'
                        : 'hospitalBookings.hospitals.reception.disabled',
                    )}
                  />
                </Box>
                <Box>
                  <Button
                    variant="outlined"
                    size="small"
                    onClick={() => setDepartmentsHospitalId(h.id)}
                  >
                    {t('hospitalBookings.hospitals.manageDepartments')}
                  </Button>
                </Box>
              </Stack>
            )}
          />
          {showsPartialPage && (
            <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
              {t('hospitalBookings.hospitals.firstPageNote', {
                shown: items.length,
                total: totalCount,
              })}
            </Typography>
          )}
        </>
      )}
      <CreateHospitalDialog open={createOpen} onClose={() => setCreateOpen(false)} />
      <DepartmentsDialog
        open={departmentsHospitalId !== null}
        hospitalId={departmentsHospitalId}
        canManage={canManage}
        onClose={() => setDepartmentsHospitalId(null)}
      />
    </Box>
  );
}
