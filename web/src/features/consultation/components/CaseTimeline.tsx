import type { ReactNode } from 'react';
import { Box, Typography } from '@mui/material';
import InboxOutlined from '@mui/icons-material/InboxOutlined';
import CancelOutlined from '@mui/icons-material/CancelOutlined';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import ForumOutlined from '@mui/icons-material/ForumOutlined';
import VideocamOutlined from '@mui/icons-material/VideocamOutlined';
import VideocamOffOutlined from '@mui/icons-material/VideocamOffOutlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import TaskAltOutlined from '@mui/icons-material/TaskAltOutlined';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import { IconBadge, SectionCard, type Tone } from './detailUi';

export type TimelineEventType =
  | 'received'
  | 'accepted'
  | 'chatOpened'
  | 'videoStarted'
  | 'videoEnded'
  | 'prescriptionIssued'
  | 'completed'
  | 'cancelled';
export type TimelineActor = 'system' | 'patient' | 'pharmacist';

export interface TimelineEvent {
  id: string;
  type: TimelineEventType;
  at: string;
  actor: TimelineActor;
  note?: string;
}

const tone: Record<TimelineActor, Tone> = { system: 'secondary', patient: 'info', pharmacist: 'primary' };

const icon: Record<TimelineEventType, ReactNode> = {
  received: <InboxOutlined />,
  accepted: <CheckCircleOutlined />,
  chatOpened: <ForumOutlined />,
  videoStarted: <VideocamOutlined />,
  videoEnded: <VideocamOffOutlined />,
  prescriptionIssued: <ReceiptLongOutlined />,
  completed: <TaskAltOutlined />,
  cancelled: <CancelOutlined />,
};

/**
 * Case timeline, newest first: one row per event on the work surface,
 * divided by inner hairlines. The latest event carries the selection
 * pattern (blue tint + 3px inline-start bar). Time is tabular and LTR;
 * the icon colour says who acted. Events are built ONLY from real
 * timestamps by the caller; an event with no timestamp is never invented.
 */
export function CaseTimeline({ events }: { events: TimelineEvent[] }) {
  const { t } = useTranslation();
  const lang = useUiStore((s) => s.language);
  const ordered = [...events].sort((a, b) => Date.parse(b.at) - Date.parse(a.at));

  return (
    <SectionCard title={t('consultation.detail.timeline.title')}>
      <Box component="ol" sx={{ listStyle: 'none', m: 0, p: 0 }}>
        {ordered.map((e, i) => (
          <Box
            component="li"
            key={e.id}
            sx={{
              display: 'flex',
              alignItems: 'flex-start',
              gap: 1.25,
              px: 1.25,
              py: 1,
              borderTop: i === 0 ? 0 : '1px solid',
              borderColor: 'surface.line2',
              ...(i === 0 && { bgcolor: 'action.selected', borderInlineStart: '3px solid', borderInlineStartColor: 'primary.main' }),
            }}
          >
            <Box sx={{ pt: 0.25, display: 'flex', '& svg': { fontSize: 20 } }}>
              <IconBadge icon={icon[e.type]} tone={tone[e.actor]} size={20} />
            </Box>
            <Box sx={{ flex: 1, minWidth: 0 }}>
              <Typography component="p" sx={{ fontSize: 13.5, fontWeight: 600, overflowWrap: 'anywhere' }}>
                {t(`consultation.detail.timeline.events.${e.type}`)}
              </Typography>
              <Typography variant="caption" component="p" sx={{ color: 'text.secondary' }}>
                <Box component="time" dateTime={e.at} sx={{ ...numericSx, ...ltrIsolateSx }}>{formatDateTime(e.at, lang)}</Box>
                {' · '}
                {t(`consultation.detail.timeline.actors.${e.actor}`)}
              </Typography>
              {e.note && (
                <Typography variant="body2" dir="auto" sx={{ mt: 0.25, color: 'text.secondary', overflowWrap: 'anywhere' }}>
                  {e.note}
                </Typography>
              )}
            </Box>
          </Box>
        ))}
      </Box>
    </SectionCard>
  );
}
