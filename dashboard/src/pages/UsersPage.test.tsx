import { describe, expect, it, beforeEach } from "vitest";
import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { UsersPage } from "./UsersPage";
import { giveTestsAnAdminKey, renderWithQuery, stubFetch } from "../test/harness";
import type { User } from "../api/types";

const users: User[] = [
  {
    id: 1,
    username: "admin",
    displayName: "Ava Admin",
    roles: ["Admin"],
    warehouses: [],
    isActive: true,
    createdAt: "2026-01-01T00:00:00Z",
    apiKeyPrefix: "erpk_abc123",
  },
  {
    id: 2,
    username: "wh.manager",
    displayName: "Wes Warehouse",
    roles: ["WarehouseManager"],
    warehouses: ["WH1", "WH2"],
    isActive: true,
    createdAt: "2026-01-01T00:00:00Z",
    apiKeyPrefix: "erpk_def456",
  },
];

describe("UsersPage", () => {
  beforeEach(() => {
    giveTestsAnAdminKey();
    stubFetch({ "/users": users });
  });

  it("shows each user's roles and warehouses", async () => {
    renderWithQuery(<UsersPage />);

    expect(await screen.findByText("wh.manager")).toBeInTheDocument();
    expect(screen.getByText("WH1, WH2")).toBeInTheDocument();
    expect(screen.getByText("All")).toBeInTheDocument();
  });

  it("shows only the key prefix, never a whole key", async () => {
    renderWithQuery(<UsersPage />);

    expect(await screen.findByText("erpk_abc123…")).toBeInTheDocument();
  });

  it("asks before rotating, because the old key stops working", async () => {
    const user = userEvent.setup();
    renderWithQuery(<UsersPage />);

    const buttons = await screen.findAllByRole("button", { name: "Rotate key" });
    await user.click(buttons[0]);

    expect(screen.getByText(/current key stops working/i)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Issue a new key" })).toBeInTheDocument();
  });

  it("shows the issued key once, and says it cannot be shown again", async () => {
    const user = userEvent.setup();
    stubFetch({
      "/users/1/rotate-key": { userId: 1, username: "admin", apiKey: "erpk_brandnewkey" },
      "/users": users,
    });

    renderWithQuery(<UsersPage />);

    await user.click((await screen.findAllByRole("button", { name: "Rotate key" }))[0]);
    await user.click(screen.getByRole("button", { name: "Issue a new key" }));

    const alert = await screen.findByRole("alert");
    expect(alert).toHaveTextContent("erpk_brandnewkey");
    expect(alert).toHaveTextContent(/cannot be shown again/i);
  });

  it("keeps the key when the rotation is called off", async () => {
    const user = userEvent.setup();
    renderWithQuery(<UsersPage />);

    await user.click((await screen.findAllByRole("button", { name: "Rotate key" }))[0]);
    await user.click(screen.getByRole("button", { name: "Keep it" }));

    await waitFor(() =>
      expect(screen.queryByRole("button", { name: "Issue a new key" })).not.toBeInTheDocument(),
    );
  });
});
