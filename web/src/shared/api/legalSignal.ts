/**
 * A tiny pub/sub the HTTP client uses to announce that the backend refused
 * an action with `403 LEGAL_ACCEPTANCE_REQUIRED` (API_Integration_Guide
 * §8.1). The legal-acceptance UI subscribes and re-checks the pending
 * documents, so the user can accept them and retry. Kept outside React so
 * the client stays framework-free.
 */
type Listener = () => void;
const listeners = new Set<Listener>();

export function onLegalRequired(listener: Listener): () => void {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

export function notifyLegalRequired(): void {
  for (const l of listeners) l();
}
