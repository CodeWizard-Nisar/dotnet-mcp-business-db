import { useEffect, useState } from "react";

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
 * <p>
 * The countdown is this component's own state rather than something the page hands down. Nothing
 * else needs to know what second it is on, and a value that ticks every second would re-render
 * the whole table for no reason if it were held higher up. What the page does own is whether
 * auto-refresh is on at all, because the query that refetches is hung off that.
 * </p>
 */
export function AutoRefreshControl({
  intervalSeconds,
  enabled,
  isRefreshing,
  onToggle,
}: AutoRefreshControlProps) {
  const [secondsLeft, setSecondsLeft] = useState(intervalSeconds);

  useEffect(() => {
    if (!enabled) {
      return;
    }

    // Start from a full interval each time this is switched on, rather than resuming wherever
    // the count happened to stop.
    setSecondsLeft(intervalSeconds);

    const timer = setInterval(() => {
      // Updating from the previous value, not from secondsLeft: this callback is created once
      // and would otherwise go on seeing the value captured when the effect ran.
      setSecondsLeft((remaining) => (remaining <= 1 ? intervalSeconds : remaining - 1));
    }, 1000);

    // React calls this before the effect runs again and when the component is removed. Without
    // it the interval keeps firing at a component that is no longer on the page.
    return () => clearInterval(timer);
  }, [enabled, intervalSeconds]);

  return (
    <div className="flex items-center gap-2 text-sm">
      {/*
        No aria-live here on purpose: a number that changes every second would be read out every
        second. The button's own label carries the state that matters.
      */}
      <span className="text-muted tabular-nums">
        {!enabled ? null : isRefreshing ? "Refreshing…" : `Refreshing in ${secondsLeft}s`}
      </span>

      <button
        type="button"
        onClick={() => onToggle(!enabled)}
        className="border border-rule px-3 py-1.5 hover:border-ink"
      >
        {enabled ? "Pause auto-refresh" : "Resume auto-refresh"}
      </button>
    </div>
  );
}
