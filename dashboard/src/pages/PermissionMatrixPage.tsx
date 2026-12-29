import { usePermissionMatrix } from "../api/queries";
import { Message } from "../components/Message";
import { Panel } from "../components/Panel";
import type { Access, PermissionCell } from "../api/types";

const markClass: Record<Access, string> = {
  allowed: "mark mark-allowed",
  masked: "mark mark-masked",
  denied: "mark mark-denied",
};

/** What each mark means, said in full for a screen reader and in the legend for everyone else. */
function describe(cell: PermissionCell): string {
  if (cell.access === "denied") {
    return "Denied";
  }

  const parts = [cell.access === "masked" ? `Allowed, ${cell.maskedFields.join(" and ")} withheld` : "Allowed"];

  if (cell.rowScope) {
    parts.push(cell.rowScope);
  }

  return parts.join("; ");
}

export function PermissionMatrixPage() {
  const { data, isPending, error } = usePermissionMatrix();

  if (isPending) {
    return <Message title="Loading the matrix…" />;
  }

  if (error) {
    return (
      <Message title="The matrix could not be loaded" tone="problem">
        {error.message}
      </Message>
    );
  }

  const byRoleAndTool = new Map(data.cells.map((cell) => [`${cell.role}|${cell.tool}`, cell]));

  return (
    <>
      <Panel
        title="What each role may do"
        note={
          <>
            Built from the policy the server enforces, not from a list kept beside it. A role that
            loses a permission changes this grid on the next request.
          </>
        }
        actions={<Legend />}
      >
        <div className="overflow-x-auto border border-rule bg-surface">
          <table className="w-full border-collapse text-sm">
            <caption className="sr-only">
              Tools by role. Each cell says whether the role may call the tool, and which fields
              are withheld when it may.
            </caption>
            <thead>
              <tr>
                <th scope="col" className="border-b-2 border-r border-rule-strong border-r-rule px-3 py-2 text-left font-semibold">
                  Tool
                </th>
                {data.roles.map((role) => (
                  <th
                    key={role.role}
                    scope="col"
                    className="border-b-2 border-l border-rule-strong border-l-rule px-3 py-2 text-left font-semibold"
                  >
                    {role.role}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {data.tools.map((tool) => (
                <tr key={tool.name} className="border-t border-rule first:border-t-0">
                  <th scope="row" className="border-r border-rule px-3 py-2 text-left font-normal">
                    <span className="font-mono text-[0.8125rem]">{tool.name}</span>
                    {tool.isWrite ? (
                      <span className="ml-2 border border-masked/50 bg-masked-wash px-1.5 py-px text-[0.6875rem] text-masked">
                        writes
                      </span>
                    ) : null}
                    {tool.requiredPermission ? (
                      <span className="mt-0.5 block text-xs text-faint">{tool.requiredPermission}</span>
                    ) : null}
                  </th>
                  {data.roles.map((role) => {
                    const cell = byRoleAndTool.get(`${role.role}|${tool.name}`);

                    return (
                      <td key={role.role} className="border-l border-rule px-3 py-2 align-top">
                        {cell ? (
                          <>
                            <span className={markClass[cell.access]} aria-hidden="true" />
                            <span className="sr-only">{describe(cell)}</span>
                            {cell.maskedFields.length > 0 ? (
                              <span className="mt-1 block font-mono text-xs text-masked">
                                {cell.maskedFields.join(", ")}
                              </span>
                            ) : null}
                          </>
                        ) : null}
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Panel>

      <Panel
        title="Which rows each role sees"
        note="Beyond whole tools and single fields, the policy narrows results row by row."
      >
        <dl className="grid gap-px border border-rule bg-rule sm:grid-cols-2">
          {data.roles.map((role) => (
            <div key={role.role} className="bg-surface px-4 py-3">
              <dt className="font-medium">{role.role}</dt>
              <dd className="mt-1 text-sm text-muted">
                {role.rowScope ? `Sees ${role.rowScope}.` : "Sees every row these tools can return."}
              </dd>
              <dd className="mt-2 text-xs text-faint">
                {role.permissions.length} permission{role.permissions.length === 1 ? "" : "s"}
              </dd>
            </div>
          ))}
        </dl>
      </Panel>
    </>
  );
}

function Legend() {
  const items: { access: Access; label: string }[] = [
    { access: "allowed", label: "Allowed" },
    { access: "masked", label: "Some fields withheld" },
    { access: "denied", label: "Denied" },
  ];

  return (
    <ul className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm text-muted">
      {items.map((item) => (
        <li key={item.access} className="flex items-center gap-2">
          <span className={markClass[item.access]} aria-hidden="true" />
          {item.label}
        </li>
      ))}
    </ul>
  );
}
