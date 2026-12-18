import { Fragment, type ReactNode } from 'react';
import { Box, Link, Stack, Typography } from '@mui/material';
import { useTheme } from '@mui/material/styles';
import ChevronLeft from '@mui/icons-material/ChevronLeft';
import ChevronRight from '@mui/icons-material/ChevronRight';
import { Link as RouterLink, type To } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { fontStackArabic, tokens } from '@/shared/theme/theme';
import { BackArrowIcon } from './BackArrowIcon';

/**
 * PageHeader — the "faceplate": a full-bleed pale band every page opens
 * with (surface.faceplate, bottom rule surface.faceplateLine). Negative
 * margins match the shell's page padding tokens, so the band runs edge to
 * edge of the content column while its content stays on the page grid.
 *
 *   <PageHeader title={t('x.title')} subtitle={t('x.subtitle')} actions={<Button…/>} />
 *
 * Optional slots (all additive):
 *   back        { to, label? } — a "back" link above the title.
 *   breadcrumbs [{ label, to? }] — trail above the title (last = current page).
 *   titleAdornment — badges/tags beside the title.
 *   instrument  — the page's main instrument under the title row (bed scale, readouts, filter chips).
 *   meta        — an info grid (label over value, hairline-separated), like the admission ID band.
 *   tabs        — a <Tabs> element sitting on the band's bottom edge.
 */
export interface PageHeaderMetaItem {
  id?: string;
  label: ReactNode;
  value: ReactNode;
  /** A dimmer note after the value (e.g. "day 3"). */
  hint?: ReactNode;
  /** The first, emphasised cell (e.g. the patient's location). */
  emphasis?: boolean;
}

export interface PageHeaderCrumb {
  label: string;
  to?: To;
}

interface PageHeaderProps {
  title: ReactNode;
  subtitle?: ReactNode;
  actions?: ReactNode;
  back?: { to: To; label?: string };
  breadcrumbs?: PageHeaderCrumb[];
  titleAdornment?: ReactNode;
  instrument?: ReactNode;
  meta?: PageHeaderMetaItem[];
  tabs?: ReactNode;
  testId?: string;
}

const topPad = tokens.pagePadTop;

export function PageHeader({ title, subtitle, actions, back, breadcrumbs, titleAdornment, instrument, meta, tabs, testId }: PageHeaderProps) {
  const { t } = useTranslation();
  const theme = useTheme();
  const hasMeta = Boolean(meta && meta.length > 0);
  const hasTop = Boolean(back) || Boolean(breadcrumbs && breadcrumbs.length > 0);
  const Sep = theme.direction === 'rtl' ? ChevronLeft : ChevronRight;

  return (
    <Box
      component="header"
      data-testid={testId}
      sx={{
        position: 'relative',
        bgcolor: 'surface.faceplate',
        borderBottom: tabs ? 0 : '1px solid',
        borderColor: 'surface.faceplateLine',
        mx: tokens.pagePadXNegative,
        mt: `-${topPad}`,
        mb: tokens.sectionGap,
        px: tokens.pagePadX,
        pt: hasTop ? '10px' : topPad,
        pb: tabs || hasMeta ? 0 : topPad,
      }}
    >
      {hasTop && (
        <Box sx={{ mb: '2px', display: 'flex', alignItems: 'center', minHeight: 26 }}>
          {breadcrumbs && breadcrumbs.length > 0 ? (
            <Box component="nav" aria-label={t('uiCommon.breadcrumb')}>
              <Box component="ol" sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', gap: '2px', m: 0, p: 0, listStyle: 'none', fontSize: 13 }}>
                {breadcrumbs.map((c, i) => {
                  const last = i === breadcrumbs.length - 1;
                  return (
                    <Fragment key={`${c.label}-${i}`}>
                      <Box component="li" sx={{ display: 'inline-flex', alignItems: 'center' }}>
                        {c.to && !last ? (
                          <Link component={RouterLink} to={c.to} underline="hover" sx={{ fontWeight: 600, color: 'primary.main' }}>
                            {c.label}
                          </Link>
                        ) : (
                          <Box component="span" aria-current={last ? 'page' : undefined} sx={{ color: 'text.secondary' }}>
                            {c.label}
                          </Box>
                        )}
                      </Box>
                      {!last && (
                        <Box component="li" aria-hidden sx={{ display: 'inline-flex', color: 'text.disabled' }}>
                          <Sep sx={{ fontSize: 16 }} />
                        </Box>
                      )}
                    </Fragment>
                  );
                })}
              </Box>
            </Box>
          ) : (
            back && (
              <Link
                component={RouterLink}
                to={back.to}
                underline="none"
                sx={{
                  display: 'inline-flex',
                  alignItems: 'center',
                  gap: '4px',
                  height: 26,
                  px: '6px',
                  marginInlineStart: '-6px',
                  borderRadius: tokens.radius,
                  color: 'primary.main',
                  fontSize: 13,
                  fontWeight: 600,
                  '&:hover': { bgcolor: 'action.selected' },
                }}
              >
                <BackArrowIcon aria-hidden sx={{ fontSize: 17 }} />
                {back.label ?? t('uiCommon.back')}
              </Link>
            )
          )}
        </Box>
      )}

      <Stack
        direction="row"
        sx={{ alignItems: { xs: 'flex-start', sm: 'flex-end' }, flexWrap: { xs: 'wrap', sm: 'nowrap' }, gap: { xs: 1.5, sm: 2 } }}
      >
        <Box sx={{ minWidth: 0, flex: '1 1 auto' }}>
          <Stack direction="row" sx={{ alignItems: 'center', gap: 1.25, flexWrap: 'wrap', minWidth: 0 }}>
            <Typography
              component="h1"
              sx={{
                fontFamily: fontStackArabic,
                fontSize: { xs: 22, md: 28 },
                fontWeight: 800,
                letterSpacing: '-0.01em',
                lineHeight: 1.25,
                color: 'text.primary',
                textWrap: 'balance',
                overflowWrap: 'anywhere',
              }}
            >
              {title}
            </Typography>
            {titleAdornment}
          </Stack>
          {subtitle && (
            <Typography component="div" sx={{ fontSize: 13.5, lineHeight: 1.5, color: 'text.secondary', mt: '4px', maxWidth: 760 }}>
              {subtitle}
            </Typography>
          )}
        </Box>
        {actions && (
          <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', alignItems: 'center', flexShrink: 0, marginInlineStart: { sm: 'auto' } }}>
            {actions}
          </Stack>
        )}
      </Stack>

      {instrument && <Box sx={{ mt: '14px', minWidth: 0 }}>{instrument}</Box>}

      {hasMeta && meta && <MetaGrid items={meta} ruleBelow={Boolean(tabs)} />}

      {tabs && (
        <Box
          sx={{
            mt: hasMeta ? 0 : '10px',
            minWidth: 0,
            '& .MuiTabs-root': { minHeight: 42 },
            '& .MuiTab-root': { minHeight: 42 },
          }}
        >
          {tabs}
        </Box>
      )}
    </Box>
  );
}

/** The ID-band info grid: label over value, hairline-separated, two columns on phones. */
function MetaGrid({ items, ruleBelow }: { items: PageHeaderMetaItem[]; ruleBelow: boolean }) {
  const n = items.length;
  const emphasisFirst = Boolean(items[0]?.emphasis);
  const mdCols = emphasisFirst && n > 1 ? `minmax(0,1.35fr) repeat(${n - 1}, minmax(0,1fr))` : `repeat(${n}, minmax(0,1fr))`;
  return (
    <Box
      component="dl"
      sx={{
        m: 0,
        mt: '12px',
        display: 'grid',
        gridTemplateColumns: { xs: 'repeat(2, minmax(0,1fr))', md: mdCols },
        borderTop: '1px solid',
        borderBottom: ruleBelow ? '1px solid' : 0,
        borderColor: 'surface.faceplateLine',
        // Hairlines between cells; on phones a new row starts flush with a rule above it.
        '& > div': {
          minWidth: 0,
          py: '8px',
          paddingInline: '18px',
          borderInlineStart: '1px solid',
          borderColor: 'surface.faceplateLine',
        },
        '& > div:first-of-type': { borderInlineStart: 0, paddingInlineStart: 0 },
        '@media (max-width: 899.95px)': {
          '& > div:nth-of-type(odd)': { borderInlineStart: 0, paddingInlineStart: 0 },
          // Width + style only: the colour stays the faceplate rule set above.
          '& > div:nth-of-type(n+3)': { borderTopWidth: '1px', borderTopStyle: 'solid' },
        },
      }}
    >
      {items.map((item, i) => (
        <Box key={item.id ?? i}>
          <Box component="dt" sx={{ fontSize: 12, lineHeight: 1.4, color: 'text.secondary' }}>
            {item.label}
          </Box>
          <Box
            component="dd"
            sx={{
              m: 0,
              mt: '1px',
              lineHeight: 1.5,
              fontSize: item.emphasis ? 15.5 : 14,
              fontWeight: item.emphasis ? 600 : 500,
              color: 'text.primary',
              overflowWrap: 'anywhere',
              fontVariantNumeric: 'tabular-nums lining-nums',
            }}
          >
            {item.value}
            {item.hint && (
              <Box component="span" sx={{ color: 'text.secondary', fontWeight: 400, fontSize: 12.5, marginInlineStart: '6px' }}>
                {item.hint}
              </Box>
            )}
          </Box>
        </Box>
      ))}
    </Box>
  );
}
