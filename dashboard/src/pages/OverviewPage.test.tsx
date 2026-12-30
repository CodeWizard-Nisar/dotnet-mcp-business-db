import { describe, expect, it, beforeEach } from "vitest";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { OverviewPage } from "./OverviewPage";
import { giveTestsAnAdminKey, renderWithQuery, stubFetch } from "../test/harness";
import type { Overview } from "../api/types";

const overview: Overview = {
  days: 7,
  totalCalls: 30,
  deniedCalls: 4,
  previewCalls: 2,
  errorCalls: 0,
  callsPerDay: [
    { date: "2026-12-23", total: 0, denied: 0 },
    { date: "2026-12-24", total: 10, denied: 1 },
    { date: "2026-12-25", total: 20, denied: 3 },
  ],
  deniedPerRole: [
    { role: "SalesRep", denied: 3 },
    { role: "HrManager", denied: 1 },
  ],
  busiestTools: [{ toolName: "search_products", calls: 12 }],
};

describe("OverviewPage", () => {
  beforeEach(() => {
    giveTestsAnAdminKey();
    stubFetch({ "/overview": overview });
  });

  it("leads with the totals", async () => {
    renderWithQuery(<OverviewPage />);

    // Scoped: "Refused" is also a column in the chart's own table.
    const totals = within(await screen.findByRole("region", { name: /totals for this window/i }));

    expect(totals.getByText("30")).toBeInTheDocument();
    expect(totals.getByText("Refused")).toBeInTheDocument();
    expect(totals.getByText("Previewed, not applied")).toBeInTheDocument();
  });

  it("gives the numbers behind each chart as a table", async () => {
    renderWithQuery(<OverviewPage />);

    // A reader who cannot use the picture is not left with nothing.
    await screen.findByRole("region", { name: /totals for this window/i });
    const tables = screen.getAllByRole("table");

    expect(within(tables[0]).getByText("Allowed")).toBeInTheDocument();
    expect(within(tables[0]).getByText("Refused")).toBeInTheDocument();
    expect(within(tables[0]).getByText("Dec 25")).toBeInTheDocument();
  });

  it("names each role beside its own bar", async () => {
    renderWithQuery(<OverviewPage />);

    expect(await screen.findByTitle("SalesRep: 3 refusals")).toBeInTheDocument();
    expect(screen.getByTitle("HrManager: 1 refusal")).toBeInTheDocument();
  });

  it("asks the server again for a different window", async () => {
    const user = userEvent.setup();
    const { calls } = stubFetch({ "/overview": overview });

    renderWithQuery(<OverviewPage />);
    await screen.findByText("30");

    await user.click(screen.getByRole("button", { name: "30 days" }));

    expect(calls.some((url) => url.includes("days=30"))).toBe(true);
  });

  it("says plainly when nothing has been refused", async () => {
    stubFetch({ "/overview": { ...overview, deniedPerRole: [] } });

    renderWithQuery(<OverviewPage />);

    expect(await screen.findByText(/Every call in this window was allowed/i)).toBeInTheDocument();
  });
});

describe("the calls-a-day chart's scale label", () => {
  beforeEach(giveTestsAnAdminKey);

  it("reports no calls rather than a peak of one when the window is empty", async () => {
    stubFetch({
      "/overview": {
        ...overview,
        totalCalls: 0, deniedCalls: 0, previewCalls: 0,
        callsPerDay: [{ date: "2026-12-29", total: 0, denied: 0 }],
        deniedPerRole: [], busiestTools: [],
      },
    });

    renderWithQuery(<OverviewPage />);

    // A divisor floored at 1 keeps the bars from dividing by zero. Printing that same floor as
    // the peak made an untouched server claim a busiest day of one call beside a total of none.
    expect(await screen.findByText("no calls in this window")).toBeInTheDocument();
    expect(screen.queryByText(/peak 1 call/)).not.toBeInTheDocument();
  });

  it("reports the real busiest day when there are calls", async () => {
    stubFetch({ "/overview": overview });

    renderWithQuery(<OverviewPage />);

    expect(await screen.findByText("peak 20 calls")).toBeInTheDocument();
  });
});
