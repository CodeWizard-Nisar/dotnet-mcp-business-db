import { describe, expect, it, beforeEach } from "vitest";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AuditLogPage } from "./AuditLogPage";
import { giveTestsAnAdminKey, renderWithQuery, stubFetch } from "../test/harness";
import type { AuditEntry, AuditFilterOptions, PagedResult } from "../api/types";

const entries: AuditEntry[] = [
  {
    id: 2,
    occurredAt: "2026-12-29T10:15:00Z",
    username: "sales.rep",
    toolName: "list_employees",
    status: "Denied",
    durationMs: 0,
    argumentsRedacted: "{}",
    detail: "Access denied: 'list_employees' requires the ReadEmployees permission.",
  },
  {
    id: 1,
    occurredAt: "2026-12-29T10:14:00Z",
    username: "wh.manager",
    toolName: "adjust_stock",
    status: "PreviewOnly",
    durationMs: 42,
    argumentsRedacted: '{"productId":7,"apiKey":"***"}',
    detail: null,
  },
];

const page: PagedResult<AuditEntry> = {
  items: entries,
  total: 2,
  page: 1,
  pageSize: 25,
  totalPages: 1,
};

const options: AuditFilterOptions = {
  usernames: ["sales.rep", "wh.manager"],
  toolNames: ["adjust_stock", "list_employees"],
  statuses: ["Success", "Denied", "PreviewOnly"],
};

describe("AuditLogPage", () => {
  beforeEach(() => {
    giveTestsAnAdminKey();
    stubFetch({ "/audit/filters": options, "/audit": page });
  });

  /** The filter dropdowns hold the same tool names, so table queries are scoped to the table. */
  const table = () => within(screen.getByRole("table"));

  it("lists the calls with their outcome", async () => {
    renderWithQuery(<AuditLogPage />);

    expect(await screen.findByRole("table")).toBeInTheDocument();
    expect(table().getByText("list_employees")).toBeInTheDocument();
    expect(table().getByText("Denied")).toBeInTheDocument();
    expect(table().getByText("Preview only")).toBeInTheDocument();
    expect(screen.getByText(/2 calls, page 1 of 1/)).toBeInTheDocument();
  });

  it("shows the redacted arguments when a row is opened", async () => {
    const user = userEvent.setup();
    renderWithQuery(<AuditLogPage />);

    const rows = await screen.findAllByRole("button", { name: "Details" });
    await user.click(rows[1]);

    const drawer = screen.getByRole("complementary", { name: /call 1/i });

    // The point of the panel: you can see a key was passed without the key being here to read.
    expect(within(drawer).getByText(/"apiKey": "\*\*\*"/)).toBeInTheDocument();
    expect(within(drawer).getByText("42 ms")).toBeInTheDocument();
  });

  it("asks the server for the chosen filters", async () => {
    const user = userEvent.setup();
    const { calls } = stubFetch({ "/audit/filters": options, "/audit": page });

    renderWithQuery(<AuditLogPage />);
    await screen.findByRole("table");

    await user.selectOptions(screen.getByLabelText("User"), "sales.rep");

    await waitFor(() =>
      expect(calls.some((url) => url.includes("username=sales.rep"))).toBe(true),
    );
  });

  it("returns to the first page when a filter changes", async () => {
    const user = userEvent.setup();
    const { calls } = stubFetch({
      "/audit/filters": options,
      "/audit": { ...page, page: 2, totalPages: 3, total: 60 },
    });

    renderWithQuery(<AuditLogPage />);
    await screen.findByRole("table");

    await user.click(screen.getByRole("button", { name: "Next" }));
    await waitFor(() => expect(calls.some((url) => url.includes("page=3"))).toBe(true));

    await user.selectOptions(screen.getByLabelText("Outcome"), "Denied");

    // Staying on page 3 of a narrower result would show an empty table.
    await waitFor(() =>
      expect(calls.some((url) => url.includes("status=Denied") && url.includes("page=1"))).toBe(true),
    );
  });

  it("tells a fresh install that nothing has called the server, not that filters matched nothing", async () => {
    stubFetch({
      "/audit/filters": options,
      "/audit": { items: [], total: 0, page: 1, pageSize: 25, totalPages: 1 },
    });

    renderWithQuery(<AuditLogPage />);

    // No filter is set, so advice about clearing filters would send the reader hunting for a
    // fault that is not there.
    expect(await screen.findByText("Nothing has called the server yet")).toBeInTheDocument();
    expect(screen.queryByText(/clear the filters/i)).not.toBeInTheDocument();
  });

  it("says so when a filter is what matched nothing", async () => {
    const user = userEvent.setup();
    stubFetch({
      "/audit/filters": options,
      "/audit": { items: [], total: 0, page: 1, pageSize: 25, totalPages: 1 },
    });

    renderWithQuery(<AuditLogPage />);
    await screen.findByText("Nothing has called the server yet");

    await user.selectOptions(screen.getByLabelText("User"), "sales.rep");

    expect(await screen.findByText("No calls match these filters")).toBeInTheDocument();
  });

  it("explains a rejected key instead of showing a blank page", async () => {
    stubFetch({
      "/audit/filters": options,
      "/audit": new Response("{}", { status: 401 }),
    });

    renderWithQuery(<AuditLogPage />);

    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(/was not accepted/i),
    );
  });
});
