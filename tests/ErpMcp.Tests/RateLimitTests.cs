using ErpMcp.Domain;
using ErpMcp.Server.Configuration;
using ErpMcp.Server.Startup;
using ErpMcp.Server.Tools;
using ErpMcp.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace ErpMcp.Tests;

/// <summary>
/// The per-caller call budget, tested at two levels: the counter on its own with a controlled
/// clock, and the whole server with the limit turned down so a test can actually reach it.
/// </summary>
public sealed class RateLimitTests
{
    private static FixedWindowRateLimiter Limiter(RateLimitOptions options, TimeProvider time) =>
        new(Options.Create(options), time);

    private static ErpCaller Caller(int id = 7) =>
        new(id, $"user{id}", $"User {id}", new HashSet<ErpRole> { ErpRole.SalesRep }, []);

    [Fact]
    public void Calls_are_allowed_until_the_window_is_spent()
    {
        var time = new FakeTimeProvider();
        var limiter = Limiter(new RateLimitOptions { PermitsPerWindow = 3, WindowSeconds = 60 }, time);

        limiter.Check(Caller()).Should().BeEquivalentTo(new { Allowed = true, Remaining = 2 });
        limiter.Check(Caller()).Should().BeEquivalentTo(new { Allowed = true, Remaining = 1 });
        limiter.Check(Caller()).Should().BeEquivalentTo(new { Allowed = true, Remaining = 0 });

        var refused = limiter.Check(Caller());
        refused.Allowed.Should().BeFalse();
        refused.RetryAfterSeconds.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(60);
    }

    [Fact]
    public void The_budget_returns_once_the_window_has_passed()
    {
        var time = new FakeTimeProvider();
        var limiter = Limiter(new RateLimitOptions { PermitsPerWindow = 1, WindowSeconds = 60 }, time);

        limiter.Check(Caller()).Allowed.Should().BeTrue();
        limiter.Check(Caller()).Allowed.Should().BeFalse();

        time.Advance(TimeSpan.FromSeconds(59));
        limiter.Check(Caller()).Allowed.Should().BeFalse("the window has not closed yet");

        time.Advance(TimeSpan.FromSeconds(2));
        limiter.Check(Caller()).Allowed.Should().BeTrue("a new window has started");
    }

    [Fact]
    public void One_caller_spending_their_budget_does_not_affect_another()
    {
        var time = new FakeTimeProvider();
        var limiter = Limiter(new RateLimitOptions { PermitsPerWindow = 1, WindowSeconds = 60 }, time);

        limiter.Check(Caller(1)).Allowed.Should().BeTrue();
        limiter.Check(Caller(1)).Allowed.Should().BeFalse();

        limiter.Check(Caller(2)).Allowed.Should().BeTrue("budgets are per caller, not shared");
    }

    [Fact]
    public void Turning_the_limit_off_allows_everything()
    {
        var time = new FakeTimeProvider();
        var limiter = Limiter(new RateLimitOptions { Enabled = false, PermitsPerWindow = 1 }, time);

        for (var i = 0; i < 50; i++)
        {
            limiter.Check(Caller()).Allowed.Should().BeTrue();
        }
    }

    // ---------- against the real server ----------

    [Fact]
    public async Task The_server_refuses_calls_past_the_limit_and_records_them()
    {
        // Three calls per minute, so the limit is reachable without a thousand requests.
        await using var factory = new ErpServerFactory();
        factory.WithConfiguration(new()
        {
            ["Erp:RateLimit:Enabled"] = "true",
            ["Erp:RateLimit:PermitsPerWindow"] = "3",
            ["Erp:RateLimit:WindowSeconds"] = "60",
        });
        await factory.InitializeAsync();

        await using var sales = await McpTestClient.ConnectAsync(factory, "sales.rep");

        for (var i = 0; i < 3; i++)
        {
            var allowed = await sales.CallRawAsync("search_products", new { limit = 1 });
            allowed.IsError.Should().NotBe(true, "call {0} is within the budget", i + 1);
        }

        var refused = await sales.CallExpectingErrorAsync("search_products", new { limit = 1 });
        refused.Should().Contain("Rate limit reached").And.Contain("Try again in");

        // admin has their own budget, so the refusal above was about the caller, not the server.
        await using var admin = await McpTestClient.ConnectAsync(factory, "admin");
        var log = await admin.CallAsync<AuditLogResult>("get_audit_log", new { status = "RateLimited", limit = 10 });

        log.Entries.Should().ContainSingle().Which.Username.Should().Be("sales.rep");
    }

    [Fact]
    public async Task The_limit_is_spent_before_the_permission_check_so_denied_calls_count_too()
    {
        await using var factory = new ErpServerFactory();
        factory.WithConfiguration(new()
        {
            ["Erp:RateLimit:Enabled"] = "true",
            ["Erp:RateLimit:PermitsPerWindow"] = "2",
            ["Erp:RateLimit:WindowSeconds"] = "60",
        });
        await factory.InitializeAsync();

        await using var sales = await McpTestClient.ConnectAsync(factory, "sales.rep");

        // Two calls the caller is not allowed to make at all.
        (await sales.CallExpectingErrorAsync("list_employees")).Should().Contain("Access denied");
        (await sales.CallExpectingErrorAsync("list_employees")).Should().Contain("Access denied");

        // The budget is gone, so even a tool they may use is refused.
        var refused = await sales.CallExpectingErrorAsync("search_products", new { limit = 1 });
        refused.Should().Contain("Rate limit reached",
            "a flood of calls a caller may not make is still a flood");
    }
}

/// <summary>A clock the tests move by hand, so no test has to wait for a window to pass.</summary>
public sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
