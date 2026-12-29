import type { AuditStatus } from "../api/types";

/**
 * One audit status, drawn as a ruled tag. Colour is a reinforcement, never the only signal: the
 * word is always there, so the table reads the same in greyscale.
 */
const appearance: Record<AuditStatus, string> = {
  Success: "border-allowed/40 bg-allowed-wash text-allowed",
  Denied: "border-denied/40 bg-denied-wash text-denied",
  Error: "border-denied/40 bg-denied-wash text-denied",
  RateLimited: "border-masked/40 bg-masked-wash text-masked",
  PreviewOnly: "border-masked/40 bg-masked-wash text-masked",
};

const wording: Record<AuditStatus, string> = {
  Success: "Success",
  Denied: "Denied",
  Error: "Error",
  RateLimited: "Rate limited",
  PreviewOnly: "Preview only",
};

export function StatusTag({ status }: { status: AuditStatus }) {
  return (
    <span
      className={`inline-block border px-2 py-0.5 text-[0.8125rem] leading-5 ${
        appearance[status] ?? "border-rule bg-surface text-muted"
      }`}
    >
      {wording[status] ?? status}
    </span>
  );
}
