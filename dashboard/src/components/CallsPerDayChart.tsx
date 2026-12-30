import type { DailyCalls } from "../api/types";
import { formatDay } from "../lib/format";
import { Figure, Legend } from "./Chart";

/**
 * Calls a day, split into the ones that were allowed and the ones that were refused.
 *
 * Stacked rather than two lines on purpose: a refusal is one of the calls, not a separate
 * quantity measured alongside them, so the two segments add up to the bar and the eye reads
 * "how many, and how much of that was turned away" in one go. Two lines would suggest the
 * figures are independent, and two y-axes would make the comparison a lie.
 */
export function CallsPerDayChart({ data }: { data: DailyCalls[] }) {
  const height = 180;
  // Two different numbers that were once one, to their cost: the busiest day as it really
  // was, and a divisor that must never be zero. Sharing a floor of 1 made an empty window
  // report "peak 1 call" beside a total of none.
  const peak = Math.max(0, ...data.map((d) => d.total));
  const scaleMax = Math.max(1, peak);
  const barWidth = 100 / Math.max(data.length, 1);

  return (
    <Figure
      title="Calls a day"
      summary={`The last ${data.length} days, with refusals stacked on top of the calls that went through.`}
      table={
        <table className="w-full border-collapse text-sm">
          <thead>
            <tr className="border-b border-rule text-left">
              <th scope="col" className="py-1 pr-4 font-medium">Day</th>
              <th scope="col" className="py-1 pr-4 text-right font-medium">Allowed</th>
              <th scope="col" className="py-1 pr-4 text-right font-medium">Refused</th>
              <th scope="col" className="py-1 text-right font-medium">Total</th>
            </tr>
          </thead>
          <tbody>
            {data.map((day) => (
              <tr key={day.date} className="border-b border-rule/60 last:border-0">
                <td className="py-1 pr-4">{formatDay(day.date)}</td>
                <td className="py-1 pr-4 text-right">{day.total - day.denied}</td>
                <td className="py-1 pr-4 text-right">{day.denied}</td>
                <td className="py-1 text-right">{day.total}</td>
              </tr>
            ))}
          </tbody>
        </table>
      }
    >
      <Legend
        items={[
          { label: "Went through", className: "bg-[var(--color-chart-allowed)]" },
          { label: "Refused", className: "bg-[var(--color-chart-denied)]" },
        ]}
      />

      {/* The peak is labelled so the bars have a scale without a grid behind them. With no
          calls at all there is no scale to describe, so the label stays away. */}
      <p className="mb-1 text-xs text-muted">
        {peak === 0 ? "no calls in this window" : `peak ${peak} call${peak === 1 ? "" : "s"}`}
      </p>

      <svg
        viewBox={`0 0 100 ${height}`}
        preserveAspectRatio="none"
        role="img"
        aria-label={`Calls a day for the last ${data.length} days. The numbers are in the table below.`}
        className="h-44 w-full"
      >
        {/* A quiet baseline. No gridlines: the table carries the exact figures. */}
        <line x1="0" y1={height - 0.5} x2="100" y2={height - 0.5} stroke="var(--color-rule)" strokeWidth="1" vectorEffect="non-scaling-stroke" />

        {data.map((day, index) => {
          const allowed = day.total - day.denied;
          const scale = (value: number) => (value / scaleMax) * (height - 8);
          const x = index * barWidth + barWidth * 0.18;
          const width = barWidth * 0.64;
          const deniedHeight = scale(day.denied);
          const allowedHeight = scale(allowed);

          return (
            <g key={day.date}>
              <title>
                {`${formatDay(day.date)}: ${day.total} call${day.total === 1 ? "" : "s"}, ${day.denied} refused`}
              </title>
              {allowed > 0 ? (
                <rect
                  x={x}
                  y={height - allowedHeight}
                  width={width}
                  height={allowedHeight}
                  fill="var(--color-chart-allowed)"
                />
              ) : null}
              {day.denied > 0 ? (
                <rect
                  x={x}
                  /* A 2px gap keeps the two segments from reading as one block. */
                  y={height - allowedHeight - deniedHeight - (allowed > 0 ? 2 : 0)}
                  width={width}
                  height={deniedHeight}
                  fill="var(--color-chart-denied)"
                />
              ) : null}
            </g>
          );
        })}
      </svg>

      <div className="mt-2 flex justify-between text-xs text-muted">
        <span>{data.length > 0 ? formatDay(data[0].date) : ""}</span>
        <span>{data.length > 0 ? formatDay(data[data.length - 1].date) : ""}</span>
      </div>
    </Figure>
  );
}
