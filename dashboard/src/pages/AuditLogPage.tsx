import { useState } from "react";
import { AUDIT_REFRESH_SECONDS, useAuditFilterOptions, useAuditLog } from "../api/queries";
import { AuditDetails } from "../components/AuditDetails";
import { AuditFilters } from "../components/AuditFilters";
import { AutoRefreshControl } from "../components/AutoRefreshControl";
import { Message } from "../components/Message";
import { Panel } from "../components/Panel";
import { StatusTag } from "../components/StatusTag";
import type { AuditEntry, AuditQuery } from "../api/types";
import { formatTime } from "../lib/format";

export function AuditLogPage() {
  const [query, setQuery] = useState<AuditQuery>({ page: 1, pageSize: 25 });
  const [autoRefresh, setAutoRefresh] = useState(true);
  const [selected, setSelected] = useState<AuditEntry | null>(null);

  const { data, isPending, isFetching, error } = useAuditLog(query, autoRefresh);
  const { data: options } = useAuditFilterOptions();

  const page = data?.page ?? 1;
  const totalPages = data?.totalPages ?? 1;

  // An empty table has two quite different causes, and telling someone to clear filters they
  // never set sends them looking for a fault that is not there. A server nobody has called yet
  // is the normal state of a fresh install, so say that instead.
  const isFiltered = Boolean(
    query.username || query.toolName || query.status || query.from || query.to,
  );

  return (
    <Panel
      title="Every call, and how it ended"
      note="One row per tool call, newest first, whether it succeeded, was refused or only previewed a change."
      actions={
        <AutoRefreshControl
          intervalSeconds={AUDIT_REFRESH_SECONDS}
          enabled={autoRefresh}
          isRefreshing={isFetching}
          onToggle={setAutoRefresh}
        />
      }
    >
      <AuditFilters value={query} options={options} onChange={setQuery} />

      <div className="mt-4 grid gap-4 lg:grid-cols-[minmax(0,1fr)_22rem]">
        <div>
          {error ? (
            <Message title="The log could not be loaded" tone="problem">
              {error.message}
            </Message>
          ) : isPending ? (
            <Message title="Loading the log…" />
          ) : data.items.length === 0 ? (
            isFiltered ? (
              <Message title="No calls match these filters">
                Widen the date range, or clear the filters to see the whole log.
              </Message>
            ) : (
              <Message title="Nothing has called the server yet">
                This fills as tools are used. Point an MCP client at{" "}
                <span className="font-mono">http://localhost:5280</span> with one of the demo API
                keys and ask it something — every call lands here within ten seconds, refused ones
                included.
              </Message>
            )
          ) : (
            <>
              <div className="overflow-x-auto border border-rule bg-surface">
                <table className="w-full border-collapse text-sm">
                  <thead>
                    <tr className="border-b-2 border-rule-strong">
                      <th scope="col" className="px-3 py-2 text-left font-semibold">Time</th>
                      <th scope="col" className="px-3 py-2 text-left font-semibold">User</th>
                      <th scope="col" className="px-3 py-2 text-left font-semibold">Tool</th>
                      <th scope="col" className="px-3 py-2 text-left font-semibold">Outcome</th>
                      <th scope="col" className="px-3 py-2 text-right font-semibold">Took</th>
                      <th scope="col" className="px-3 py-2 text-right font-semibold">
                        <span className="sr-only">Details</span>
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.items.map((entry) => (
                      <tr
                        key={entry.id}
                        className={`border-t border-rule ${
                          selected?.id === entry.id ? "bg-paper" : ""
                        }`}
                      >
                        <td className="px-3 py-2 font-mono text-xs whitespace-nowrap">
                          {formatTime(entry.occurredAt)}
                        </td>
                        <td className="px-3 py-2 whitespace-nowrap">{entry.username}</td>
                        <td className="px-3 py-2 font-mono text-xs">{entry.toolName}</td>
                        <td className="px-3 py-2"><StatusTag status={entry.status} /></td>
                        <td className="px-3 py-2 text-right font-mono text-xs">{entry.durationMs} ms</td>
                        <td className="px-3 py-2 text-right">
                          <button
                            type="button"
                            onClick={() => setSelected(entry)}
                            className="border border-rule px-2 py-1 text-xs hover:border-ink"
                          >
                            Details
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="mt-3 flex flex-wrap items-center justify-between gap-3 text-sm">
                <p className="text-muted">
                  {data.total} call{data.total === 1 ? "" : "s"}, page {page} of {totalPages}
                </p>
                <div className="flex gap-2">
                  <button
                    type="button"
                    disabled={page <= 1}
                    onClick={() => setQuery({ ...query, page: page - 1 })}
                    className="border border-rule px-3 py-1.5 enabled:hover:border-ink disabled:text-faint"
                  >
                    Previous
                  </button>
                  <button
                    type="button"
                    disabled={page >= totalPages}
                    onClick={() => setQuery({ ...query, page: page + 1 })}
                    className="border border-rule px-3 py-1.5 enabled:hover:border-ink disabled:text-faint"
                  >
                    Next
                  </button>
                </div>
              </div>
            </>
          )}
        </div>

        {selected ? (
          <AuditDetails entry={selected} onClose={() => setSelected(null)} />
        ) : (
          <aside className="border border-dashed border-rule bg-surface px-4 py-6 text-sm text-muted">
            Choose <span className="text-ink">Details</span> on any row to see the arguments that
            call was made with.
          </aside>
        )}
      </div>
    </Panel>
  );
}
