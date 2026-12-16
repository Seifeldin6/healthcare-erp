import { useMemo } from 'react';
import type { AdmissionResponse } from '../api/inpatientApi';
import { useInpatientContext } from './useInpatientContext';

/** What the caller may do on this admission, mirroring the backend's policies and in-handler checks. */
export function useAdmissionPerms(a: AdmissionResponse | undefined) {
  const ctx = useInpatientContext();
  return useMemo(() => {
    const open = a ? a.status === 'Admitted' || a.status === 'DischargeOrdered' : false;
    const mine = a?.careTeam.find((m) => m.userId === ctx.userId);
    const treatingDoctor = ctx.isDoctor && (mine?.role === 'Attending' || mine?.role === 'Consulting');
    const isAttending = ctx.isDoctor && a?.attendingDoctorUserId === ctx.userId;
    const w = !ctx.readOnly;
    return {
      open, treatingDoctor, isAttending,
      transfer: w && open,
      changeAttending: w && open && (ctx.isDesk || isAttending),
      editCareTeam: w && open && (ctx.isDesk || isAttending),
      orderDischarge: w && a?.status === 'Admitted' && treatingDoctor,
      withdrawOrder: w && a?.status === 'DischargeOrdered' && treatingDoctor,
      discharge: w && (a?.status === 'DischargeOrdered' || (a?.status === 'Admitted' && ctx.isClinician)),
      cancel: w && a?.status === 'Admitted' && ctx.isDesk,
      recordCare: w && (ctx.isNurse || treatingDoctor),
      order: w && treatingDoctor,
    };
  }, [a, ctx]);
}
