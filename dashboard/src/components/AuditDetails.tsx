import { useEffect, useRef } from "react";
import type { AuditEntry } from "../api/types";
import { formatJson, formatTimestamp } from "../lib/format";
import { StatusTag } from "./StatusTag";

/**
 * The drawer that opens beside a chosen audit row. It shows the arguments as the server stored
 * them: redacted, with the names kept and the values replaced. That is the point of the panel —
 * you can see that a key was passed without the key being here to read.
 */
export function AuditDetails({ entry, onClose }: { entry: AuditEntry; onClose: () => void }) {
  const closeButton = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    closeButton.current?.focus();
  }, [entry.id]);

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if (event.key === "Escape") {
        onClose();
      }
    }

    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, [onClose]);

  return (
    <aside
      aria-label={`Call ${entry.id}`}
      className="border border-rule bg-surface"
    >
      <div className="flex items-start justify-between gap-3 border-b-2 border-rule-strong px-4 py-3">
        <div>
          <p className="font-mono text-sm">{entry.toolName}</p>
          <p className="mt-0.5 text-xs text-muted">
            {entry.username} · {formatTimestamp(entry.occurredAt)}
          </p>
        </div>
        <button
          ref={closeButton}
          type="button"
          onClick={onClose}
          className="border border-rule px-2 py-1 text-sm hover:border-ink"
        >
          Close
        </button>
      </div>

      <dl className="divide-y divide-rule text-sm">
        <div className="flex items-center justify-between px-4 py-2">
          <dt className="text-muted">Outcome</dt>
          <dd>
            <StatusTag status={entry.status} />
          </dd>
        </div>
        <div className="flex items-center justify-between px-4 py-2">
          <dt className="text-muted">Took</dt>
          <dd className="font-mono">{entry.durationMs} ms</dd>
        </div>
        <div className="px-4 py-2">
          <dt className="text-muted">Arguments, as stored</dt>
          <dd>
            <pre className="mt-2 overflow-x-auto bg-paper p-3 font-mono text-xs leading-5">
              {formatJson(entry.argumentsRedacted)}
            </pre>
            <p className="mt-2 text-xs text-muted">
              Names are kept; anything that looked like a secret was replaced before this was
              written.
            </p>
          </dd>
        </div>
        {entry.detail ? (
          <div className="px-4 py-2">
            <dt className="text-muted">Detail</dt>
            <dd className="mt-1">{entry.detail}</dd>
          </div>
        ) : null}
      </dl>
    </aside>
  );
}
