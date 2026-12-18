import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import {
  Alert,
  Badge,
  Button,
  Chip,
  CssBaseline,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  Tab,
  Tabs,
  TextField,
  ThemeProvider,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import { createAppTheme, modeColors, tokens } from './theme';

const combos = [
  ['light', 'rtl'],
  ['light', 'ltr'],
  ['dark', 'rtl'],
  ['dark', 'ltr'],
] as const;

describe('createAppTheme', () => {
  it.each(combos)('builds the %s theme (%s) with the shared custom palette keys', (mode, direction) => {
    const theme = createAppTheme(mode, direction);
    expect(theme.direction).toBe(direction);
    expect(theme.palette.mode).toBe(mode);
    expect(Object.keys(theme.palette.surface).sort()).toEqual(Object.keys(createAppTheme('light', 'rtl').palette.surface).sort());
    expect(Object.keys(theme.palette.status).sort()).toEqual(Object.keys(createAppTheme('light', 'rtl').palette.status).sort());
    expect(theme.shape.borderRadius).toBe(6);
    expect(theme.typography.button.textTransform).toBe('none');
    expect(theme.typography.overline.textTransform).toBe('none');
  });

  it('uses the approved light tokens (reference redesign 2026-12-16)', () => {
    const t = createAppTheme('light', 'rtl');
    expect(t.palette.primary.main).toBe('#0B1F4B');
    expect(t.palette.background.default).toBe('#FFFFFF');
    expect(t.palette.text.primary).toBe('#101828');
    expect(t.palette.divider).toBe('#EAECF0');
    expect(t.palette.surface.faceplate).toBe('#FFFFFF');
    expect(t.palette.surface.sunk).toBe('#F9FAFB');
    expect(t.palette.error.main).toBe('#B42318');
  });

  it('uses the approved eye-comfort blue tokens for dark mode (never black, never pure white text)', () => {
    const t = createAppTheme('dark', 'rtl');
    expect(t.palette.primary.main).toBe('#82B1E6');
    expect(t.palette.surface.chrome).toBe('#151E2E');
    expect(t.palette.background.default).toBe('#192232');
    expect(t.palette.surface.sunk).toBe('#1D2739');
    expect(t.palette.surface.faceplate).toBe('#1F2C42');
    expect(t.palette.surface.primarySolid).toBe('#6A9FDB');
    expect(t.palette.surface.onPrimarySolid).toBe('#0F1828');
    expect(t.palette.text.primary).toBe('#D9E1EC');
    expect(t.palette.status.alarmSolid).toBe('#C9505B');
    for (const value of Object.values(modeColors.dark)) {
      expect(value.toUpperCase()).not.toBe('#000000');
      expect(value.toUpperCase()).not.toBe('#FFFFFF');
    }
  });

  it('has no resting shadows and one overlay shadow for elevation 8+', () => {
    const t = createAppTheme('light', 'ltr');
    expect(t.shadows.slice(0, 8).every((s) => s === 'none')).toBe(true);
    expect(new Set(t.shadows.slice(8)).size).toBe(1);
    expect(t.shadows[8]).not.toBe('none');
  });

  it('keeps the legacy token names for existing imports', () => {
    expect(tokens.sidebarWidth).toBe(264);
    expect(tokens.topBarHeight).toBe(56);
    expect(tokens.pagePadX).toEqual({ xs: '16px', md: '28px' });
    expect(typeof tokens.teal).toBe('string');
    expect(typeof tokens.radius).toBe('string');
  });

  it.each(combos)('renders the overridden components in %s / %s without errors', (mode, direction) => {
    render(
      <ThemeProvider theme={createAppTheme(mode, direction)}>
        <CssBaseline />
        <Button variant="contained">Save</Button>
        <Button variant="outlined" color="warning">
          Discharge
        </Button>
        <Chip label="Open" color="error" size="small" />
        <Chip label="Filter" onClick={() => undefined} />
        <TextField label="Search" />
        <TextField label="Notes" multiline minRows={2} size="small" />
        <Tabs value={0}>
          <Tab label="Overview" />
          <Tab label="Vitals" />
        </Tabs>
        <ToggleButtonGroup value="light" exclusive>
          <ToggleButton value="light">White</ToggleButton>
          <ToggleButton value="dark">Blue</ToggleButton>
        </ToggleButtonGroup>
        <Alert severity="warning">Check</Alert>
        <Alert severity="error" variant="filled">
          Alarm
        </Alert>
        <Badge badgeContent={3} color="error">
          <span>Bell</span>
        </Badge>
        <Typography variant="readout">75.9</Typography>
        <Table>
          <TableHead>
            <TableRow>
              <TableCell>Name</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            <TableRow selected>
              <TableCell>Row</TableCell>
            </TableRow>
          </TableBody>
        </Table>
      </ThemeProvider>,
    );
    expect(screen.getByRole('button', { name: 'Save' })).toBeTruthy();
    expect(screen.getByText('75.9')).toBeTruthy();
  });
});
