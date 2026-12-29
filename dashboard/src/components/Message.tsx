/**
 * What the page says when it has nothing to show or could not load. An empty screen states the
 * reason and what to do about it; it does not apologise and it is never vague.
 */
export function Message({
  title,
  children,
  tone = "quiet",
}: {
  title: string;
  children?: React.ReactNode;
  tone?: "quiet" | "problem";
}) {
  return (
    <div
      role={tone === "problem" ? "alert" : undefined}
      className={`border px-4 py-6 ${
        tone === "problem" ? "border-denied/40 bg-denied-wash" : "border-rule bg-surface"
      }`}
    >
      <p className={`font-medium ${tone === "problem" ? "text-denied" : "text-ink"}`}>{title}</p>
      {children ? <div className="mt-1 max-w-[70ch] text-sm text-muted">{children}</div> : null}
    </div>
  );
}
