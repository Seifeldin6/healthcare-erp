import { useState } from 'react';
import { createPortal } from 'react-dom';
import {
  Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, GlobalStyles, Stack, ToggleButton, ToggleButtonGroup, Typography,
} from '@mui/material';
import LocalPrintshopOutlined from '@mui/icons-material/LocalPrintshopOutlined';
import { keepPreviousData, useQuery, type QueryKey } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import {
  THERMAL_COLUMNS, type PrintField, type PrintLetterhead, type PrintableDocument, type ThermalLine, type ThermalPaper,
} from '@/features/front-desk/api/printApi';

/*
 * Client-side rendering of the backend PrintableDocument (queue ticket, booking receipt, deposit receipt):
 * - "a4": the structured sections (letterhead, title, label/value fields, footer) as a page;
 * - "thermal": the backend's ready-made thermalLines (already wrapped to thermalColumns characters).
 * The thermal layout uses the theme font, not a monospace one: padded "label ... value" lines are matched back to
 * their section field and laid out as a justified row, dash separators become rules, and the column is
 * thermalColumns `ch` wide. Printing goes through window.print() with a print-only portal: every other child of
 * <body> (the app, this dialog) is hidden by @media print, so only the document comes out.
 */

export type PrintLayout = 'thermal' | 'a4';

const PRINT_ROOT_CLASS = 'printable-document-print-root';

/** Paper width → printable width (mm) of common thermal printers. */
const PRINTABLE_MM: Record<ThermalPaper, number> = { 58: 48, 80: 72 };

function paperFor(columns: number): ThermalPaper {
  return columns <= THERMAL_COLUMNS[58] ? 58 : 80;
}

/** The logo is shown only through its short-lived signed link, and never once that link has expired. */
function usableLogoUrl(letterhead: PrintLetterhead | null | undefined): string | null {
  if (!letterhead?.logoUrl) return null;
  if (letterhead.logoUrlExpiresAtUtc) {
    const expires = Date.parse(letterhead.logoUrlExpiresAtUtc);
    if (!Number.isNaN(expires) && expires <= Date.now()) return null;
  }
  return letterhead.logoUrl;
}

/** Milliseconds until the logo link should be renewed (30 s before it expires, at least a minute apart), or false. */
function logoRefreshMs(letterhead: PrintLetterhead | null | undefined): number | false {
  if (!letterhead?.logoUrl || !letterhead.logoUrlExpiresAtUtc) return false;
  const expires = Date.parse(letterhead.logoUrlExpiresAtUtc);
  if (Number.isNaN(expires)) return false;
  return Math.max(expires - Date.now() - 30_000, 60_000);
}

type LineShape =
  | { kind: 'rule' }
  | { kind: 'pair'; label: string; value: string }
  | { kind: 'indent'; text: string }
  | { kind: 'text'; text: string };

/** Recognizes the backend's thermal line shapes (PrintableDocumentBuilder): separators, padded fields, wrapped values. */
function shapeOf(line: ThermalLine, columns: number, fields: PrintField[]): LineShape {
  const { text } = line;
  if (text.length >= columns && /^-+$/.test(text)) return { kind: 'rule' };
  if (line.align === 'left' && !line.bold && text.length === columns) {
    const field = fields.find((f) =>
      f.label.length + f.value.length + 1 <= columns
      && text.startsWith(f.label)
      && text.endsWith(f.value)
      && text.slice(f.label.length, text.length - f.value.length).trim() === '');
    if (field) return { kind: 'pair', label: field.label, value: field.value };
  }
  if (line.align === 'left' && text.startsWith('  ')) return { kind: 'indent', text: text.slice(2) };
  return { kind: 'text', text };
}

/** Logical alignment: the RTL Emotion cache flips left/right inside sx, start/end stay put under dir="ltr". */
const ALIGN = { left: 'start', center: 'center', right: 'end' } as const;

interface ViewProps {
  document: PrintableDocument;
  layout: PrintLayout;
  /** Black on white for paper, whatever the screen theme. */
  forPrint?: boolean;
}

/** Renders one PrintableDocument as a thermal receipt or an A4-style page. */
export function PrintableDocumentView({ document: doc, layout, forPrint = false }: ViewProps) {
  return layout === 'thermal' ? <ThermalView doc={doc} forPrint={forPrint} /> : <A4View doc={doc} forPrint={forPrint} />;
}

interface LogoProps { name: string; maxHeight: number; centered?: boolean }

function Logo({ letterhead, ...rest }: LogoProps & { letterhead: PrintLetterhead | null | undefined }) {
  const src = usableLogoUrl(letterhead);
  return src ? <LogoImage key={src} src={src} {...rest} /> : null;
}

/** Renders nothing (no empty gap either) when the link fails to load; a new link remounts it. */
function LogoImage({ src, name, maxHeight, centered = false }: LogoProps & { src: string }) {
  const { t } = useTranslation();
  const [failed, setFailed] = useState(false);
  if (failed) return null;
  return (
    <Box component="img" src={src} alt={t('thermalPrint.logoAlt', { name })} onError={() => setFailed(true)}
      sx={{ display: 'block', maxHeight, maxWidth: '100%', objectFit: 'contain', ...(centered ? { mx: 'auto', mb: 1 } : {}) }} />
  );
}

function ThermalView({ doc, forPrint }: { doc: PrintableDocument; forPrint: boolean }) {
  const columns = doc.thermalColumns;
  const paper = paperFor(columns);
  const fields = doc.sections.flatMap((s) => s.fields);
  const printable = PRINTABLE_MM[paper];
  return (
    <Box
      dir="ltr"
      sx={(theme) => ({
        boxSizing: 'content-box',
        fontVariantNumeric: 'tabular-nums',
        lineHeight: 1.35,
        ...(forPrint
          ? {
            width: `${printable}mm`,
            px: `${(paper - printable) / 2}mm`,
            py: '3mm',
            // `columns` characters across the printable width (average glyph ≈ 0.56em).
            fontSize: `calc(${printable}mm / ${(columns * 0.56).toFixed(2)})`,
            color: theme.palette.common.black,
            bgcolor: theme.palette.common.white,
          }
          : {
            width: `${columns}ch`,
            maxWidth: '100%',
            fontSize: 13,
            p: 2,
            color: 'text.primary',
            bgcolor: 'background.paper',
            border: 1,
            borderColor: 'divider',
            borderRadius: 1,
          }),
      })}
    >
      <Logo letterhead={doc.letterhead} name={doc.organizationName} maxHeight={forPrint ? 64 : 56} centered />
      {doc.thermalLines.map((line, i) => {
        const shape = shapeOf(line, columns, fields);
        const key = `${i}-${line.text}`;
        if (shape.kind === 'rule') {
          return <Box key={key} role="separator" sx={{ borderTop: '1px dashed', borderColor: forPrint ? 'common.black' : 'divider', my: '0.6em' }} />;
        }
        if (shape.kind === 'pair') {
          return (
            <Box key={key} sx={{ display: 'flex', justifyContent: 'space-between', gap: '1ch' }}>
              <Box component="span" dir="auto">{shape.label}</Box>
              <Box component="span" dir="auto" sx={{ textAlign: 'end', overflowWrap: 'anywhere' }}>{shape.value}</Box>
            </Box>
          );
        }
        return (
          <Box key={key} dir="auto"
            sx={{
              textAlign: ALIGN[line.align] ?? 'start',
              fontWeight: line.bold ? 700 : 400,
              whiteSpace: 'pre-wrap',
              overflowWrap: 'anywhere',
              paddingInlineStart: shape.kind === 'indent' ? '2ch' : 0,
              minHeight: '1.35em',
            }}
          >
            {shape.text}
          </Box>
        );
      })}
    </Box>
  );
}

function A4View({ doc, forPrint }: { doc: PrintableDocument; forPrint: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const lh = doc.letterhead;
  const muted = forPrint ? 'common.black' : 'text.secondary';
  const rule = forPrint ? 'common.black' : 'divider';
  const meta: Array<{ label?: string; value: string; ltr?: boolean }> = [
    ...(lh?.legalName && lh.legalName !== doc.organizationName ? [{ value: lh.legalName }] : []),
    ...(doc.organizationAddress ? [{ value: doc.organizationAddress }] : []),
    ...(doc.organizationPhone ? [{ value: doc.organizationPhone, ltr: true }] : []),
    ...(lh?.email ? [{ label: t('thermalPrint.email'), value: lh.email, ltr: true }] : []),
    ...(lh?.taxRegistrationNumber ? [{ label: t('thermalPrint.taxNo'), value: lh.taxRegistrationNumber, ltr: true }] : []),
    ...(lh?.commercialRegistrationNumber ? [{ label: t('thermalPrint.crNo'), value: lh.commercialRegistrationNumber, ltr: true }] : []),
  ];
  return (
    <Box
      sx={(theme) => ({
        fontVariantNumeric: 'tabular-nums',
        ...(forPrint
          ? { color: theme.palette.common.black, bgcolor: theme.palette.common.white }
          : { p: { xs: 2, sm: 4 }, color: 'text.primary', bgcolor: 'background.paper', border: 1, borderColor: 'divider', borderRadius: 1 }),
      })}
    >
      <Stack direction="row" spacing={2} sx={{ alignItems: 'center', pb: 2, borderBottom: 2, borderColor: rule }}>
        <Logo letterhead={lh} name={doc.organizationName} maxHeight={72} />
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="h6" dir="auto" sx={{ fontWeight: 700, color: 'inherit' }}>{doc.organizationName}</Typography>
          {meta.map((m, i) => (
            <Typography key={i} variant="body2" sx={{ color: muted }}>
              {m.label && <>{m.label}: </>}
              <Box component="span" dir={m.ltr ? 'ltr' : 'auto'}>{m.value}</Box>
            </Typography>
          ))}
        </Box>
      </Stack>

      <Typography variant="h5" dir="auto" sx={{ fontWeight: 700, textAlign: 'center', mt: 3, color: 'inherit' }}>{doc.title}</Typography>
      <Stack direction="row" spacing={3} useFlexGap sx={{ justifyContent: 'center', flexWrap: 'wrap', mt: 1, mb: 3, color: muted }}>
        <Typography variant="body2" sx={{ color: 'inherit' }}>
          {t('thermalPrint.documentNo')}: <Box component="span" dir="ltr" sx={{ fontWeight: 600 }}>{doc.documentNumber}</Box>
        </Typography>
        <Typography variant="body2" sx={{ color: 'inherit' }}>
          {t('thermalPrint.issuedAt')}: <Box component="span" dir="ltr">{formatDateTime(doc.issuedAtUtc, language)}</Box>
        </Typography>
      </Stack>

      <Stack spacing={2.5}>
        {doc.sections.map((s, si) => (
          <Box key={si}>
            {s.heading && <Typography variant="subtitle1" dir="auto" sx={{ fontWeight: 700, mb: 0.5, color: 'inherit' }}>{s.heading}</Typography>}
            <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: 'minmax(120px, 35%) 1fr', borderTop: 1, borderColor: rule }}>
              {s.fields.map((f, fi) => (
                <FieldRow key={fi} label={f.label} value={f.value} rule={rule} muted={muted} />
              ))}
            </Box>
          </Box>
        ))}
      </Stack>

      {doc.footerText && (
        <Typography variant="body2" dir="auto" sx={{ textAlign: 'center', mt: 4, color: muted, whiteSpace: 'pre-line' }}>{doc.footerText}</Typography>
      )}
    </Box>
  );
}

function FieldRow({ label, value, rule, muted }: { label: string; value: string; rule: string; muted: string }) {
  const cell = { py: 0.75, px: 1, borderBottom: 1, borderColor: rule, m: 0 } as const;
  return (
    <>
      <Box component="dt" dir="auto" sx={{ ...cell, color: muted }}>{label}</Box>
      <Box component="dd" dir="auto" sx={{ ...cell, fontWeight: 600, whiteSpace: 'pre-line', overflowWrap: 'anywhere' }}>{value || '—'}</Box>
    </>
  );
}

interface DialogProps {
  open: boolean;
  onClose: () => void;
  /** Base query key; the requested column count is appended. */
  queryKey: QueryKey;
  /** Loads the document for `columns` characters per thermal line. */
  load: (columns: number) => Promise<PrintableDocument>;
  /** Feature error codes → i18n keys (e.g. RECEIPT_NOT_AVAILABLE). */
  errorCodes?: Record<string, string>;
  /** Initial layout; the user can switch. */
  initialLayout?: PrintLayout;
}

/** Preview + print of a PrintableDocument: thermal (58/80 mm) or A4, printed alone through a print-only portal. */
export function PrintableDocumentDialog({ open, onClose, queryKey, load, errorCodes, initialLayout = 'thermal' }: DialogProps) {
  const { t } = useTranslation();
  const [layout, setLayout] = useState<PrintLayout>(initialLayout);
  const [paper, setPaper] = useState<ThermalPaper>(80);
  const columns = THERMAL_COLUMNS[paper];
  // Never cached: each opening fetches a fresh short-lived logo link, and a dialog left open fetches a new one shortly
  // before the current link expires, so the printout keeps its logo.
  const q = useQuery({
    queryKey: [...queryKey, columns],
    queryFn: () => load(columns),
    enabled: open,
    staleTime: 0,
    gcTime: 0,
    placeholderData: keepPreviousData,
    refetchOnWindowFocus: false,
    refetchInterval: (query) => logoRefreshMs(query.state.data?.letterhead),
  });
  const doc = q.data;

  return (
    <>
      <Dialog open={open} onClose={onClose} fullWidth maxWidth={layout === 'a4' ? 'md' : 'sm'}>
        <DialogTitle>
          {t('thermalPrint.previewTitle')}
          {doc && <Typography component="span" variant="body2" dir="ltr" sx={{ color: 'text.secondary', marginInlineStart: 1 }}>{doc.documentNumber}</Typography>}
        </DialogTitle>
        <DialogContent>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ mb: 2, alignItems: { sm: 'center' } }}>
            <ToggleButtonGroup size="small" exclusive value={layout} aria-label={t('thermalPrint.layout')}
              onChange={(_, v: PrintLayout | null) => { if (v) setLayout(v); }}>
              <ToggleButton value="thermal">{t('thermalPrint.thermal')}</ToggleButton>
              <ToggleButton value="a4">{t('thermalPrint.a4')}</ToggleButton>
            </ToggleButtonGroup>
            {layout === 'thermal' && (
              <ToggleButtonGroup size="small" exclusive value={paper} aria-label={t('thermalPrint.paper')}
                onChange={(_, v: ThermalPaper | null) => { if (v) setPaper(v); }}>
                <ToggleButton value={58}>{t('thermalPrint.paper58')}</ToggleButton>
                <ToggleButton value={80}>{t('thermalPrint.paper80')}</ToggleButton>
              </ToggleButtonGroup>
            )}
          </Stack>
          <Box sx={{ bgcolor: 'action.hover', borderRadius: 1, p: 2, display: 'flex', justifyContent: 'center', minHeight: 200, opacity: q.isFetching && doc ? 0.6 : 1 }}>
            {q.isPending ? <LoadingState /> : q.isError ? (
              <ErrorState description={apiErrorMessage(q.error, t, errorCodes)} onRetry={() => void q.refetch()} minHeight={160} />
            ) : doc ? (
              <Box sx={{ width: layout === 'a4' ? '100%' : 'auto', maxWidth: '100%' }}>
                <PrintableDocumentView document={doc} layout={layout} />
              </Box>
            ) : null}
          </Box>
          <Typography variant="caption" sx={{ display: 'block', mt: 1, color: 'text.secondary' }}>
            {t(layout === 'thermal' ? 'thermalPrint.hint' : 'thermalPrint.hintA4')}
          </Typography>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t('thermalPrint.close')}</Button>
          <Button variant="contained" startIcon={<LocalPrintshopOutlined />} disabled={!doc || q.isFetching || q.isError} onClick={() => window.print()}>
            {t('thermalPrint.print')}
          </Button>
        </DialogActions>
      </Dialog>

      {open && doc && (
        <>
          <GlobalStyles
            styles={(theme) => ({
              [`.${PRINT_ROOT_CLASS}`]: { display: 'none' },
              '@media print': {
                'html, body': {
                  backgroundColor: `${theme.palette.common.white} !important`,
                  overflow: 'visible !important',
                  height: 'auto !important',
                },
                [`body > *:not(.${PRINT_ROOT_CLASS})`]: { display: 'none !important' },
                [`.${PRINT_ROOT_CLASS}`]: { display: 'block !important' },
              },
              '@page': layout === 'thermal' ? { margin: 0 } : { size: 'A4', margin: '12mm' },
            })}
          />
          {createPortal(
            <Box className={PRINT_ROOT_CLASS}>
              <PrintableDocumentView document={doc} layout={layout} forPrint />
            </Box>,
            document.body,
          )}
        </>
      )}
    </>
  );
}
