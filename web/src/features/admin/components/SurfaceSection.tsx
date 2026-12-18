import { PageSection } from '@/shared/components/PageSection';
import type { ReactNode } from 'react';

interface SurfaceSectionProps {
  title: ReactNode;
  description?: ReactNode;
  /** Controls at the end of the heading row (a switch, a select, a count badge). */
  actions?: ReactNode;
  children: ReactNode;
  testId?: string;
}

/**
 * One section of the white work surface (tenant administration and "My
 * account" pages): a 16px heading with an optional one-line description,
 * separated from the previous section by a 1px rule instead of a boxed card.
 * The first section of a run has no rule, so a page reads as one surface
 * divided by headings and hairlines.
 */
export function SurfaceSection({ title, description, actions, children, testId }: SurfaceSectionProps) {
  return <PageSection title={title} note={description} actions={actions} testId={testId}>{children}</PageSection>;
}
