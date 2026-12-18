import { screen, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';

/** The combobox of a themed MUI Select, from its hidden input (where `inputProps['data-testid']` lands). */
export function selectCombobox(input: HTMLElement): HTMLElement {
  const combo = input.parentElement?.querySelector<HTMLElement>('[role="combobox"]');
  if (!combo) throw new Error('No MUI select combobox next to this input');
  return combo;
}

/** Opens a MUI Select and picks the option with this value (or, failing that, this label). */
export async function pickOption(user: UserEvent, input: HTMLElement, value: string) {
  const { waitFor } = await import('@testing-library/react');
  await waitFor(async () => {
    if (!(await menuOption(input, value)) && !(await menuOptions(input)).some((o) => o.textContent === value)) throw new Error(`option ${value} not there yet`);
  });
  await user.click(selectCombobox(input));
  const listbox = await screen.findByRole('listbox');
  const byValue = listbox.querySelector<HTMLElement>(`[role="option"][data-value="${CSS.escape(value)}"]`);
  await user.click(byValue ?? within(listbox).getByRole('option', { name: value }));
}


interface MenuOption {
  value: string;
  textContent: string | null;
}

/** Reads a MUI Select's options without a user: opens the menu with mouseDown, reads it, closes it. */
export async function menuOptions(input: HTMLElement): Promise<MenuOption[]> {
  const { act, fireEvent } = await import('@testing-library/react');
  const combo = selectCombobox(input);
  if (combo.getAttribute('aria-disabled') === 'true') return [];
  await act(async () => {
    fireEvent.mouseDown(combo);
  });
  const listbox = screen.queryByRole('listbox');
  const out = listbox
    ? [...listbox.querySelectorAll('[role="option"]')].map((o) => ({ value: o.getAttribute('data-value') ?? '', textContent: o.textContent }))
    : [];
  if (listbox) {
    await act(async () => {
      fireEvent.keyDown(listbox, { key: 'Escape' });
    });
  }
  return out;
}

/** One option of a MUI Select by value, or null. */
export async function menuOption(input: HTMLElement, value: string): Promise<MenuOption | null> {
  return (await menuOptions(input)).find((o) => o.value === value) ?? null;
}
