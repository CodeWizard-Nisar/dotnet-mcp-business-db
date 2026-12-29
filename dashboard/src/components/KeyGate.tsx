import { useState, type FormEvent } from "react";
import { adminKey } from "../api/client";

/**
 * Asks for the admin API key before any page loads. The console holds no session of its own: the
 * key is the credential, it stays in session storage, and signing out is just forgetting it.
 */
export function KeyGate({ onAccepted }: { onAccepted: () => void }) {
  const [value, setValue] = useState("");

  function submit(event: FormEvent) {
    event.preventDefault();

    if (!value.trim()) {
      return;
    }

    adminKey.write(value);
    onAccepted();
  }

  return (
    <main className="mx-auto flex min-h-dvh max-w-xl flex-col justify-center px-6">
      <h1 className="text-3xl font-semibold tracking-tight">ErpMcp console</h1>
      <p className="mt-2 max-w-[60ch] text-muted">
        The audit log, the permission matrix and the user list, as the server sees them. An admin
        API key opens all three.
      </p>

      <form onSubmit={submit} className="mt-8">
        <label htmlFor="admin-key" className="block text-sm font-medium">
          Admin API key
        </label>
        <input
          id="admin-key"
          name="admin-key"
          type="password"
          autoComplete="off"
          spellCheck={false}
          value={value}
          onChange={(event) => setValue(event.target.value)}
          placeholder="erpk_…"
          className="mt-2 w-full border border-rule bg-surface px-3 py-2 font-mono text-sm"
        />
        <p className="mt-2 text-sm text-muted">
          The server prints the demo keys once, the first time it seeds its database. They are in
          the server log, next to the username each one belongs to.
        </p>
        <button
          type="submit"
          className="mt-5 border-2 border-rule-strong bg-rule-strong px-4 py-2 font-medium text-paper hover:bg-ink hover:border-ink"
        >
          Open the console
        </button>
      </form>
    </main>
  );
}
