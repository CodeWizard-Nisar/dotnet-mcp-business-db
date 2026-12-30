export interface AutoRefreshControlProps {
  /** How long a full countdown lasts, in seconds. */
  intervalSeconds: number;
  /** Whether the table is currently refreshing itself. */
  enabled: boolean;
  /** True while a refetch is in flight, so the control can say so instead of counting. */
  isRefreshing: boolean;
  /** Called with the state the control should move to when the button is pressed. */
  onToggle: (next: boolean) => void;
}

/**
 * Shows whether the audit table is refreshing itself and how long until it does it again, and
 * lets the reader stop it.
 *
 * TODO: this one is yours to write. The contract is above and the tests are in
 * AutoRefreshControl.test.tsx — run them with `npm run test:exercise:watch` and build until
 * they pass.
 *
 * What it must do:
 *   - When `enabled` is false, render a button reading "Resume auto-refresh" and nothing else.
 *   - When `enabled` is true, count down from `intervalSeconds` once a second, showing
 *     "Refreshing in Ns", and render a button reading "Pause auto-refresh".
 *   - When the count reaches zero, start again from `intervalSeconds`.
 *   - While `isRefreshing` is true, show "Refreshing…" in place of the countdown.
 *   - Pressing the button calls `onToggle` with the opposite of `enabled`.
 *
 * Until it is written, the table still refreshes on its own; there is just no way to see the
 * countdown or stop it.
 */
export function AutoRefreshControl({ enabled, onToggle }: AutoRefreshControlProps) {
  return (
    <button type="button" onClick={() => onToggle(!enabled)}>
      {enabled ? 'Pause auto-refresh' : 'Resume auto-refresh'}
    </button>
  )
  
}
