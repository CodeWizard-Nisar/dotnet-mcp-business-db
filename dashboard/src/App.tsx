import { useState } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { NavLink, Navigate, Route, HashRouter, Routes } from "react-router-dom";
import { adminKey } from "./api/client";
import { KeyGate } from "./components/KeyGate";
import { AuditLogPage } from "./pages/AuditLogPage";
import { PermissionMatrixPage } from "./pages/PermissionMatrixPage";
import { OverviewPage } from "./pages/OverviewPage";
import { UsersPage } from "./pages/UsersPage";

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      // A rejected key or a 403 will not fix itself by asking again.
      retry: false,
      refetchOnWindowFocus: false,
    },
  },
});

const pages = [
  { to: "/audit", label: "Audit log" },
  { to: "/permissions", label: "Permissions" },
  { to: "/users", label: "Users" },
  { to: "/overview", label: "Overview" },
];

export function App() {
  const [hasKey, setHasKey] = useState(() => adminKey.read() !== "");

  if (!hasKey) {
    return <KeyGate onAccepted={() => setHasKey(true)} />;
  }

  return (
    <QueryClientProvider client={queryClient}>
      <HashRouter>
        <div className="min-h-dvh">
          <header className="border-b-4 border-rule-strong bg-surface">
            <div className="mx-auto flex max-w-[82rem] flex-wrap items-center justify-between gap-4 px-6 pt-5 pb-3">
              <div>
                <h1 className="text-2xl font-semibold tracking-tight">ErpMcp console</h1>
                <p className="text-sm text-muted">
                  What the assistant was asked, and what it was allowed to answer.
                </p>
              </div>
              <button
                type="button"
                onClick={() => {
                  adminKey.clear();
                  queryClient.clear();
                  setHasKey(false);
                }}
                className="border border-rule px-3 py-1.5 text-sm hover:border-ink"
              >
                Forget key
              </button>
            </div>

            <nav aria-label="Sections" className="mx-auto max-w-[82rem] px-6">
              <ul className="-mb-1 flex gap-1">
                {pages.map((page) => (
                  <li key={page.to}>
                    {/*
                      The active section is a filled tab sitting on the rule, like the tab on a
                      file divider. An underline would be invisible here: the rule under the
                      header is already a heavy line of the same colour.
                    */}
                    <NavLink
                      to={page.to}
                      className={({ isActive }) =>
                        `inline-block px-3 py-2 text-sm font-medium ${
                          isActive
                            ? "bg-rule-strong text-paper"
                            : "text-muted hover:bg-paper hover:text-ink"
                        }`
                      }
                    >
                      {page.label}
                    </NavLink>
                  </li>
                ))}
              </ul>
            </nav>
          </header>

          <main className="mx-auto max-w-[82rem] px-6 py-8">
            <Routes>
              <Route path="/audit" element={<AuditLogPage />} />
              <Route path="/permissions" element={<PermissionMatrixPage />} />
              <Route path="/users" element={<UsersPage />} />
              <Route path="/overview" element={<OverviewPage />} />
              <Route path="*" element={<Navigate to="/audit" replace />} />
            </Routes>
          </main>
        </div>
      </HashRouter>
    </QueryClientProvider>
  );
}
