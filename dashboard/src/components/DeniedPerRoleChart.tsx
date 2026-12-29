import { Figure } from "./Chart";

/**
 * Which roles are being turned away, and how often.
 *
 * One series, so no legend: the role names sit against their own bars. Horizontal because the
 * labels are words, and a word reads better beside a bar than under a tilted one.
 */
export function DeniedPerRoleChart({ data }: { data: { role: string; denied: number }[] }) {
  const peak = Math.max(1, ...data.map((d) => d.denied));

  if (data.length === 0) {
    return (
      <Figure
        title="Refusals by role"
        summary="Nothing has been refused in this window."
        table={<p className="py-2 text-sm text-muted">No refusals to count.</p>}
      >
        <p className="py-6 text-sm text-muted">
          Every call in this window was allowed. A refusal appears here as soon as one happens.
        </p>
      </Figure>
    );
  }

  return (
    <Figure
      title="Refusals by role"
      summary="Who is asking for things their role does not grant."
      table={
        <table className="w-full border-collapse text-sm">
          <thead>
            <tr className="border-b border-rule text-left">
              <th scope="col" className="py-1 pr-4 font-medium">Role</th>
              <th scope="col" className="py-1 text-right font-medium">Refusals</th>
            </tr>
          </thead>
          <tbody>
            {data.map((row) => (
              <tr key={row.role} className="border-b border-rule/60 last:border-0">
                <td className="py-1 pr-4">{row.role}</td>
                <td className="py-1 text-right">{row.denied}</td>
              </tr>
            ))}
          </tbody>
        </table>
      }
    >
      <ul className="space-y-3">
        {data.map((row) => (
          <li key={row.role}>
            <div className="flex items-baseline justify-between text-sm">
              <span>{row.role}</span>
              <span className="font-mono text-xs text-muted">{row.denied}</span>
            </div>
            <div className="mt-1 h-3 bg-paper">
              <div
                className="h-3 bg-[var(--color-chart-denied)]"
                style={{ width: `${(row.denied / peak) * 100}%` }}
                title={`${row.role}: ${row.denied} refusal${row.denied === 1 ? "" : "s"}`}
              />
            </div>
          </li>
        ))}
      </ul>
    </Figure>
  );
}
