import { Box, Card, CardContent, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';

export type TimelineEventType =
  | 'received'
  | 'accepted'
  | 'chatOpened'
  | 'videoStarted'
  | 'videoEnded'
  | 'prescriptionIssued'
  | 'completed';
export type TimelineActor = 'system' | 'patient' | 'pharmacist';

export interface TimelineEvent {
  id: string;
  type: TimelineEventType;
  at: string;
  actor: TimelineActor;
  note?: string;
}

const dot: Record<TimelineActor, string> = { system: 'text.disabled', patient: 'info.main', pharmacist: 'primary.main' };

/**
 * Old-project timeline: newest first, a dot per event, time + actor
 * under the label. Events are built ONLY from real timestamps by the
 * caller — an event with no timestamp is never invented.
 */
export function CaseTimeline({ events }: { events: TimelineEvent[] }) {
  const { t } = useTranslation();
  const lang = useUiStore((s) => s.language);
  const ordered = [...events].sort((a, b) => Date.parse(b.at) - Date.parse(a.at));

  return (
    <Card sx={{ height: '100%' }}>
      <CardContent>
        <Typography variant="h6" sx={{ mb: 2 }}>{t('consultation.detail.timeline.title')}</Typography>
        <Box component="ol" sx={{ listStyle: 'none', m: 0, p: 0 }}>
          {ordered.map((e, i) => (
            <Box component="li" key={e.id} sx={{ display: 'flex', gap: 1.5, pb: i === ordered.length - 1 ? 0 : 2, position: 'relative' }}>
              <Box aria-hidden sx={{ display: 'flex', flexDirection: 'column', alignItems: 'center', pt: 0.6 }}>
                <Box sx={{ width: 10, height: 10, borderRadius: '50%', bgcolor: dot[e.actor], flexShrink: 0 }} />
                {i < ordered.length - 1 && <Box sx={{ width: 2, flex: 1, bgcolor: 'divider', mt: 0.5 }} />}
              </Box>
              <Box sx={{ minWidth: 0 }}>
                <Typography sx={{ fontWeight: 500 }}>{t(`consultation.detail.timeline.events.${e.type}`)}</Typography>
                <Typography variant="caption" color="text.secondary">
                  {formatDateTime(e.at, lang)} · {t(`consultation.detail.timeline.actors.${e.actor}`)}
                </Typography>
                {e.note && <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }} dir="auto">{e.note}</Typography>}
              </Box>
            </Box>
          ))}
        </Box>
      </CardContent>
    </Card>
  );
}
