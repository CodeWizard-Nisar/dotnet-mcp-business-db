import { describe, expect, it, beforeEach } from "vitest";
import { screen, waitFor } from "@testing-library/react";
import { PermissionMatrixPage } from "./PermissionMatrixPage";
import { giveTestsAnAdminKey, renderWithQuery, stubFetch } from "../test/harness";
import type { PermissionMatrix } from "../api/types";

const matrix: PermissionMatrix = {
  roles: [
    { role: "Admin", permissions: ["ReadCostPrice", "ReadProducts"], rowScope: null },
    { role: "SalesRep", permissions: ["ReadProducts"], rowScope: "only their own sales orders" },
  ],
  tools: [
    {
      name: "search_products",
      title: "Search products",
      description: "Find products",
      requiredPermission: "ReadProducts",
      isWrite: false,
      maskableFields: ["costPrice"],
      rowScopes: [],
    },
    {
      name: "adjust_stock",
      title: "Adjust stock",
      description: "Change a stock level",
      requiredPermission: "AdjustStock",
      isWrite: true,
      maskableFields: [],
      rowScopes: ["Warehouse"],
    },
  ],
  cells: [
    { role: "Admin", tool: "search_products", access: "allowed", maskedFields: [], rowScope: null },
    { role: "Admin", tool: "adjust_stock", access: "allowed", maskedFields: [], rowScope: null },
    { role: "SalesRep", tool: "search_products", access: "masked", maskedFields: ["costPrice"], rowScope: null },
    { role: "SalesRep", tool: "adjust_stock", access: "denied", maskedFields: [], rowScope: null },
  ],
};

describe("PermissionMatrixPage", () => {
  beforeEach(() => {
    giveTestsAnAdminKey();
    stubFetch({ "/permissions": matrix });
  });

  it("lays the tools out against the roles", async () => {
    renderWithQuery(<PermissionMatrixPage />);

    expect(await screen.findByRole("columnheader", { name: "Admin" })).toBeInTheDocument();
    expect(screen.getByRole("columnheader", { name: "SalesRep" })).toBeInTheDocument();
    expect(screen.getByRole("rowheader", { name: /search_products/ })).toBeInTheDocument();
  });

  it("names the fields a masked cell withholds", async () => {
    renderWithQuery(<PermissionMatrixPage />);

    await screen.findByRole("columnheader", { name: "Admin" });

    // The mark itself is decoration; the words are what a screen reader reads out.
    expect(screen.getByText("Allowed, costPrice withheld")).toBeInTheDocument();
  });

  it("marks a tool that writes", async () => {
    renderWithQuery(<PermissionMatrixPage />);

    expect(await screen.findByText("writes")).toBeInTheDocument();
  });

  it("states the row limits a role lives under", async () => {
    renderWithQuery(<PermissionMatrixPage />);

    expect(await screen.findByText("Sees only their own sales orders.")).toBeInTheDocument();
    expect(screen.getByText("Sees every row these tools can return.")).toBeInTheDocument();
  });

  it("explains a refusal rather than showing an empty grid", async () => {
    stubFetch({
      "/permissions": new Response(JSON.stringify({}), { status: 403 }),
    });

    renderWithQuery(<PermissionMatrixPage />);

    await waitFor(() =>
      expect(screen.getByRole("alert")).toHaveTextContent(/not an admin key/i),
    );
  });
});
