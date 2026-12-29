import type { ReactNode } from "react";

/**
 * A titled section of a page. Ruled off rather than boxed in: the heavy top rule groups what
 * follows without wrapping it in a floating card.
 */
export function Panel({
  title,
  note,
  actions,
  children,
}: {
  title: string;
  note?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section className="mb-10">
      <div className="flex flex-wrap items-end justify-between gap-3 border-b-2 border-rule-strong pb-2">
        <div>
          <h2 className="text-xl font-semibold tracking-tight">{title}</h2>
          {note ? <p className="mt-1 max-w-[70ch] text-sm text-muted">{note}</p> : null}
        </div>
        {actions ? <div className="flex items-center gap-2">{actions}</div> : null}
      </div>
      <div className="mt-4">{children}</div>
    </section>
  );
}
