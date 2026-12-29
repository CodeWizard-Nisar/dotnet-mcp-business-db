import { describe, expect, it, vi, beforeEach, afterEach } from "vitest";
import { render, screen, act } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { AutoRefreshControl } from "./AutoRefreshControl";

/**
 * These drive the clock by hand rather than waiting ten real seconds, so the suite stays fast.
 * `vi.advanceTimersByTime` moves fake time forward; the `act` wrapper lets React apply the state
 * changes that result.
 */
describe("AutoRefreshControl", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  const tick = (ms: number) => act(() => void vi.advanceTimersByTime(ms));

  it("offers to resume when auto-refresh is off", () => {
    render(
      <AutoRefreshControl intervalSeconds={10} enabled={false} isRefreshing={false} onToggle={() => {}} />,
    );

    expect(screen.getByRole("button", { name: /resume auto-refresh/i })).toBeInTheDocument();
    expect(screen.queryByText(/refreshing in/i)).not.toBeInTheDocument();
  });

  it("counts down while auto-refresh is on", () => {
    render(
      <AutoRefreshControl intervalSeconds={10} enabled={true} isRefreshing={false} onToggle={() => {}} />,
    );

    expect(screen.getByText(/refreshing in 10s/i)).toBeInTheDocument();

    tick(1000);
    expect(screen.getByText(/refreshing in 9s/i)).toBeInTheDocument();

    tick(3000);
    expect(screen.getByText(/refreshing in 6s/i)).toBeInTheDocument();
  });

  it("starts the countdown again when it reaches zero", () => {
    render(
      <AutoRefreshControl intervalSeconds={5} enabled={true} isRefreshing={false} onToggle={() => {}} />,
    );

    tick(5000);

    expect(screen.getByText(/refreshing in 5s/i)).toBeInTheDocument();
  });

  it("says it is refreshing instead of counting while a refresh is in flight", () => {
    render(
      <AutoRefreshControl intervalSeconds={10} enabled={true} isRefreshing={true} onToggle={() => {}} />,
    );

    expect(screen.getByText(/refreshing…/i)).toBeInTheDocument();
    expect(screen.queryByText(/refreshing in/i)).not.toBeInTheDocument();
  });

  it("asks for the opposite state when the button is pressed", async () => {
    const onToggle = vi.fn();
    const user = userEvent.setup({ advanceTimers: vi.advanceTimersByTime });

    render(
      <AutoRefreshControl intervalSeconds={10} enabled={true} isRefreshing={false} onToggle={onToggle} />,
    );

    await user.click(screen.getByRole("button", { name: /pause auto-refresh/i }));

    expect(onToggle).toHaveBeenCalledWith(false);
  });

  it("stops its timer when it leaves the page", () => {
    const clearInterval = vi.spyOn(globalThis, "clearInterval");

    const { unmount } = render(
      <AutoRefreshControl intervalSeconds={10} enabled={true} isRefreshing={false} onToggle={() => {}} />,
    );
    unmount();

    expect(clearInterval).toHaveBeenCalled();
  });
});
