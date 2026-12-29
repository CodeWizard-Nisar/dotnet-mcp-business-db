import type { ReactElement, ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import { adminKey } from "../api/client";

/**
 * Renders a page with its own query client, so one test's cache never answers another's request.
 * Retries are off: a test that asserts an error should see it at once rather than after backoff.
 */
export function renderWithQuery(ui: ReactElement) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: 0 } },
  });

  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );

  return { queryClient, ...render(ui, { wrapper }) };
}

/** The console reads its key from session storage before every request. */
export function giveTestsAnAdminKey() {
  adminKey.write("erpk_testkey01");
}

/** A fetch stand-in that answers from a path-to-body map and records what was asked for. */
export function stubFetch(routes: Record<string, unknown>) {
  const calls: string[] = [];

  const fetchStub = async (input: RequestInfo | URL) => {
    const url = typeof input === "string" ? input : input.toString();
    calls.push(url);

    const match = Object.keys(routes).find((path) => url.includes(path));

    if (!match) {
      return new Response(JSON.stringify({ message: `No stub for ${url}` }), { status: 404 });
    }

    const body = routes[match];

    if (body instanceof Response) {
      return body.clone();
    }

    return new Response(JSON.stringify(body), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    });
  };

  globalThis.fetch = fetchStub as typeof fetch;
  return { calls };
}
