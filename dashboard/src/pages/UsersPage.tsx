import { useState } from "react";
import { useRotateKey, useUsers } from "../api/queries";
import { Message } from "../components/Message";
import { Panel } from "../components/Panel";
import type { RotatedKey } from "../api/types";

export function UsersPage() {
  const { data, isPending, error } = useUsers();
  const rotate = useRotateKey();
  const [issued, setIssued] = useState<RotatedKey | null>(null);
  const [confirming, setConfirming] = useState<number | null>(null);

  if (error) {
    return (
      <Message title="The user list could not be loaded" tone="problem">
        {error.message}
      </Message>
    );
  }

  return (
    <Panel
      title="Who can call the server"
      note="A user's roles decide which tools they see; their warehouses decide which rows come back."
    >
      {issued ? <IssuedKey issued={issued} onDismiss={() => setIssued(null)} /> : null}

      {isPending ? (
        <Message title="Loading users…" />
      ) : (
        <div className="overflow-x-auto border border-rule bg-surface">
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="border-b-2 border-rule-strong">
                <th scope="col" className="px-3 py-2 text-left font-semibold">User</th>
                <th scope="col" className="px-3 py-2 text-left font-semibold">Roles</th>
                <th scope="col" className="px-3 py-2 text-left font-semibold">Warehouses</th>
                <th scope="col" className="px-3 py-2 text-left font-semibold">Key</th>
                <th scope="col" className="px-3 py-2 text-right font-semibold">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {data.map((user) => (
                <tr key={user.id} className="border-t border-rule">
                  <td className="px-3 py-2">
                    <span className="font-medium">{user.username}</span>
                    <span className="block text-xs text-muted">{user.displayName}</span>
                  </td>
                  <td className="px-3 py-2">{user.roles.join(", ")}</td>
                  <td className="px-3 py-2">
                    {user.warehouses.length > 0 ? user.warehouses.join(", ") : "All"}
                  </td>
                  <td className="px-3 py-2 font-mono text-xs text-muted">{user.apiKeyPrefix}…</td>
                  <td className="px-3 py-2 text-right">
                    {confirming === user.id ? (
                      <span className="inline-flex items-center gap-2">
                        <span className="text-xs text-muted">
                          {user.username}’s current key stops working.
                        </span>
                        <button
                          type="button"
                          disabled={rotate.isPending}
                          onClick={() => {
                            rotate.mutate(user.id, {
                              onSuccess: (result) => {
                                setIssued(result);
                                setConfirming(null);
                              },
                            });
                          }}
                          className="border border-denied bg-denied px-2 py-1 text-xs text-paper disabled:opacity-60"
                        >
                          {rotate.isPending ? "Issuing…" : "Issue a new key"}
                        </button>
                        <button
                          type="button"
                          onClick={() => setConfirming(null)}
                          className="border border-rule px-2 py-1 text-xs hover:border-ink"
                        >
                          Keep it
                        </button>
                      </span>
                    ) : (
                      <button
                        type="button"
                        onClick={() => setConfirming(user.id)}
                        className="border border-rule px-2 py-1 text-xs hover:border-ink"
                      >
                        Rotate key
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {rotate.isError ? (
        <div className="mt-4">
          <Message title="The key was not rotated" tone="problem">
            {rotate.error.message}
          </Message>
        </div>
      ) : null}
    </Panel>
  );
}

/**
 * The new key, shown once. The server stores only a hash of it, so this panel is the only place
 * it will ever exist; closing the panel is the last chance to have copied it.
 */
function IssuedKey({ issued, onDismiss }: { issued: RotatedKey; onDismiss: () => void }) {
  return (
    <div role="alert" className="mb-5 border-2 border-rule-strong bg-surface">
      <div className="flex items-start justify-between gap-3 border-b border-rule px-4 py-3">
        <div>
          <p className="font-medium">A new key for {issued.username}</p>
          <p className="mt-0.5 text-sm text-muted">
            Copy it now. Only its hash is stored, so it cannot be shown again. The previous key
            has already stopped working.
          </p>
        </div>
        <button
          type="button"
          onClick={onDismiss}
          className="border border-rule px-2 py-1 text-sm hover:border-ink"
        >
          Done
        </button>
      </div>
      <pre className="overflow-x-auto px-4 py-3 font-mono text-sm">{issued.apiKey}</pre>
    </div>
  );
}
