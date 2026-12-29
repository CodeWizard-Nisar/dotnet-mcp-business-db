import { useState } from "react";
import { useOverview } from "../api/queries";
import { CallsPerDayChart } from "../components/CallsPerDayChart";
import { DeniedPerRoleChart } from "../components/DeniedPerRoleChart";
import { Message } from "../components/Message";
import { Panel } from "../components/Panel";

const windows = [7, 14, 30];

export function OverviewPage() {
  const [days, setDays] = useState(14);
  const { data, isPending, error } = useOverview(days);

  if (error) {
    return (
      <Message title="The overview could not be loaded" tone="problem">
        {error.message}
      </Message>
    );
  }

  return (
    <Panel
      title="How the server is being used"
      note="Counted from the audit log, so it describes what actually happened rather than what was configured."
      actions={
        <div className="flex gap-1">
          {windows.map((option) => (
            <button
              key={option}
              type="button"
              onClick={() => setDays(option)}
              aria-pressed={days === option}
              className={`border px-3 py-1.5 text-sm ${
                days === option
                  ? "border-rule-strong bg-rule-strong text-paper"
                  : "border-rule hover:border-ink"
              }`}
            >
              {option} days
            </button>
          ))}
        </div>
      }
    >
      {isPending ? (
        <Message title="Counting…" />
      ) : (
        <>
          <section aria-label="Totals for this window" className="mb-6">
            <dl className="grid gap-px border border-rule bg-rule sm:grid-cols-4">
              <Figure label="Calls" value={data.totalCalls} />
              <Figure label="Refused" value={data.deniedCalls} tone="denied" />
              <Figure label="Previewed, not applied" value={data.previewCalls} tone="masked" />
              <Figure label="Errors" value={data.errorCalls} tone={data.errorCalls > 0 ? "denied" : undefined} />
            </dl>
          </section>

          {/* items-start: each figure keeps its own height, so a short one does not leave a void. */}
          <div className="grid items-start gap-6 lg:grid-cols-2">
            <CallsPerDayChart data={data.callsPerDay} />
            <DeniedPerRoleChart data={data.deniedPerRole} />
          </div>

          {data.busiestTools.length > 0 ? (
            <div className="mt-6 border border-rule bg-surface">
              <h3 className="border-b border-rule px-4 py-3 font-medium">Most used tools</h3>
              <table className="w-full border-collapse text-sm">
                <tbody>
                  {data.busiestTools.map((tool) => (
                    <tr key={tool.toolName} className="border-b border-rule last:border-0">
                      <td className="px-4 py-2 font-mono text-xs">{tool.toolName}</td>
                      <td className="px-4 py-2 text-right">{tool.calls}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ) : null}
        </>
      )}
    </Panel>
  );
}

function Figure({
  label,
  value,
  tone,
}: {
  label: string;
  value: number;
  tone?: "denied" | "masked";
}) {
  const colour = tone === "denied" ? "text-denied" : tone === "masked" ? "text-masked" : "text-ink";

  return (
    <div className="bg-surface px-4 py-3">
      <dt className="text-sm text-muted">{label}</dt>
      <dd className={`mt-1 text-3xl font-semibold tabular-nums ${colour}`}>{value}</dd>
    </div>
  );
}
