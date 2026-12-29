import type { ReactNode } from "react";

/**
 * A chart and the numbers behind it. Every chart here ships with a table, because a reader who
 * cannot use the picture should not be left with nothing, and because a table settles arguments
 * a bar chart only starts.
 */
export function Figure({
  title,
  summary,
  children,
  table,
}: {
  title: string;
  summary: string;
  children: ReactNode;
  table: ReactNode;
}) {
  return (
    <figure className="m-0 border border-rule bg-surface">
      <figcaption className="border-b border-rule px-4 py-3">
        <h3 className="font-medium">{title}</h3>
        <p className="mt-0.5 text-sm text-muted">{summary}</p>
      </figcaption>
      <div className="px-4 py-4">{children}</div>
      <details className="border-t border-rule">
        <summary className="cursor-pointer px-4 py-2 text-sm text-muted hover:text-ink">
          Show the numbers
        </summary>
        <div className="overflow-x-auto px-4 pb-4">{table}</div>
      </details>
    </figure>
  );
}

export function Legend({ items }: { items: { label: string; className: string }[] }) {
  return (
    <ul className="mb-3 flex flex-wrap items-center gap-x-4 gap-y-1 text-sm text-muted">
      {items.map((item) => (
        <li key={item.label} className="flex items-center gap-2">
          <span className={`inline-block h-3 w-3 ${item.className}`} aria-hidden="true" />
          {item.label}
        </li>
      ))}
    </ul>
  );
}
