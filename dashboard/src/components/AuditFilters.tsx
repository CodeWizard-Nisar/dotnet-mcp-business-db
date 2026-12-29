import type { AuditFilterOptions, AuditQuery } from "../api/types";

/**
 * The filter row above the audit table. The dropdowns offer the users and tools that actually
 * appear in the log, so every choice returns something.
 */
export function AuditFilters({
  value,
  options,
  onChange,
}: {
  value: AuditQuery;
  options: AuditFilterOptions | undefined;
  onChange: (next: AuditQuery) => void;
}) {
  // Changing any filter returns to page 1: staying on page 7 of a narrower result shows nothing.
  const set = (patch: Partial<AuditQuery>) => onChange({ ...value, ...patch, page: 1 });

  const field = "border border-rule bg-surface px-2 py-1.5 text-sm";

  return (
    <div className="flex flex-wrap items-end gap-3">
      <label className="flex flex-col gap-1">
        <span className="text-xs text-muted">User</span>
        <select
          className={field}
          value={value.username ?? ""}
          onChange={(event) => set({ username: event.target.value || undefined })}
        >
          <option value="">Anyone</option>
          {options?.usernames.map((name) => (
            <option key={name} value={name}>
              {name}
            </option>
          ))}
        </select>
      </label>

      <label className="flex flex-col gap-1">
        <span className="text-xs text-muted">Tool</span>
        <select
          className={field}
          value={value.toolName ?? ""}
          onChange={(event) => set({ toolName: event.target.value || undefined })}
        >
          <option value="">Any tool</option>
          {options?.toolNames.map((name) => (
            <option key={name} value={name}>
              {name}
            </option>
          ))}
        </select>
      </label>

      <label className="flex flex-col gap-1">
        <span className="text-xs text-muted">Outcome</span>
        <select
          className={field}
          value={value.status ?? ""}
          onChange={(event) => set({ status: event.target.value || undefined })}
        >
          <option value="">Any outcome</option>
          {options?.statuses.map((status) => (
            <option key={status} value={status}>
              {status}
            </option>
          ))}
        </select>
      </label>

      <label className="flex flex-col gap-1">
        <span className="text-xs text-muted">From</span>
        <input
          type="date"
          className={field}
          value={value.from ?? ""}
          onChange={(event) => set({ from: event.target.value || undefined })}
        />
      </label>

      <label className="flex flex-col gap-1">
        <span className="text-xs text-muted">To</span>
        <input
          type="date"
          className={field}
          value={value.to ?? ""}
          onChange={(event) => set({ to: event.target.value || undefined })}
        />
      </label>

      <button
        type="button"
        onClick={() => onChange({ page: 1, pageSize: value.pageSize })}
        className="border border-rule px-3 py-1.5 text-sm hover:border-ink"
      >
        Clear filters
      </button>
    </div>
  );
}
