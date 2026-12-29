using System.Text.Json;
using ErpMcp.Server.Startup;
using ErpMcp.Server.Tools;
using ErpMcp.Tests.Infrastructure;

namespace ErpMcp.Tests;

/// <summary>
/// The audit trail: that a call is recorded, that a refused call is recorded too, and that
/// sensitive argument values never reach the log.
/// </summary>
public sealed class AuditLogTests : IAsyncLifetime
{
    private ErpServerFixture _server = null!;

    public async ValueTask InitializeAsync()
    {
        _server = new ErpServerFixture();
        await _server.InitializeAsync();
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    /// <summary>Reads the audit log as admin, which is itself audited.</summary>
    private async Task<AuditLogResult> ReadLogAsync(object? filters = null)
    {
        await using var admin = await _server.ConnectAsync("admin");
        return await admin.CallAsync<AuditLogResult>("get_audit_log", filters ?? new { limit = 200 });
    }

    [Fact]
    public async Task A_successful_call_is_recorded_with_its_caller_and_arguments()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await sales.CallAsync<ProductSearchResult>("search_products", new { query = "Awesome", limit = 3 });

        var log = await ReadLogAsync(new { username = "sales.rep", toolName = "search_products", limit = 50 });

        var entry = log.Entries.Should().ContainSingle().Subject;
        entry.Username.Should().Be("sales.rep");
        entry.ToolName.Should().Be("search_products");
        entry.Status.Should().Be("Success");
        entry.ArgumentsRedacted.Should().Contain("Awesome").And.Contain("limit");
        entry.Detail.Should().BeNull();
        entry.DurationMs.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task A_denied_call_is_recorded_with_the_reason()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await sales.CallRawAsync("list_employees");

        var log = await ReadLogAsync(new { username = "sales.rep", status = "Denied", limit = 50 });

        var entry = log.Entries.Should().ContainSingle().Subject;
        entry.ToolName.Should().Be("list_employees");
        entry.Status.Should().Be("Denied");
        entry.Detail.Should().Contain("ReadEmployees");
    }

    [Fact]
    public async Task A_failing_call_is_recorded_as_an_error_without_a_stack_trace()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");
        await hr.CallRawAsync("get_employee", new { employeeId = 999_999 });

        var log = await ReadLogAsync(new { toolName = "get_employee", status = "Error", limit = 50 });

        var entry = log.Entries.Should().ContainSingle().Subject;
        entry.Status.Should().Be("Error");
        entry.Detail.Should().NotBeNullOrWhiteSpace();
        entry.Detail.Should().NotContainAny("at ErpMcp.", ".cs:line", "Microsoft.EntityFrameworkCore");
    }

    [Fact]
    public async Task Reading_the_audit_log_is_itself_audited()
    {
        await ReadLogAsync();

        var log = await ReadLogAsync(new { toolName = "get_audit_log", limit = 50 });

        log.Entries.Should().NotBeEmpty("an audit trail that omits who read it is not an audit trail");
        log.Entries.Should().AllSatisfy(e => e.Username.Should().Be("admin"));
    }

    [Fact]
    public async Task Entries_come_back_newest_first()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await sales.CallAsync<ProductSearchResult>("search_products", new { limit = 1 });
        await sales.CallAsync<StockLevelsResult>("get_stock_levels", new { limit = 1 });

        var log = await ReadLogAsync(new { username = "sales.rep", limit = 50 });

        log.Entries.Should().HaveCountGreaterThanOrEqualTo(2);
        log.Entries.Select(e => e.OccurredAt).Should().BeInDescendingOrder();
        log.Entries[0].ToolName.Should().Be("get_stock_levels");
    }

    [Fact]
    public async Task The_log_can_be_filtered_by_user_tool_status_and_date()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await using var hr = await _server.ConnectAsync("hr.manager");
        await sales.CallAsync<ProductSearchResult>("search_products", new { limit = 1 });
        await hr.CallAsync<EmployeeListResult>("list_employees", new { limit = 1 });

        var byUser = await ReadLogAsync(new { username = "hr.manager", limit = 50 });
        byUser.Entries.Should().NotBeEmpty();
        byUser.Entries.Should().AllSatisfy(e => e.Username.Should().Be("hr.manager"));

        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var todayOnly = await ReadLogAsync(new { occurredFrom = today.ToString("yyyy-MM-dd"), limit = 200 });
        todayOnly.Entries.Should().NotBeEmpty();

        var longAgo = await ReadLogAsync(new { occurredTo = "2020-01-01", limit = 50 });
        longAgo.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task An_unknown_status_filter_is_reported_with_the_values_that_would_work()
    {
        await using var admin = await _server.ConnectAsync("admin");

        var message = await admin.CallExpectingErrorAsync("get_audit_log", new { status = "Nope" });

        message.Should().Contain("Nope").And.Contain("Denied");
    }

    // ---------- redaction, unit-level so every branch is covered cheaply ----------

    [Theory]
    [InlineData("apiKey")]
    [InlineData("api_key")]
    [InlineData("ApiKeySecret")]
    [InlineData("password")]
    [InlineData("Authorization")]
    [InlineData("refresh_token")]
    [InlineData("passwordHash")]
    public void A_sensitive_argument_value_is_replaced_but_its_name_is_kept(string name)
    {
        var arguments = Arguments($$"""{"{{name}}": "super-secret-value", "limit": 5}""");

        var redacted = AuditLogWriter.Redact(arguments);

        redacted.Should().Contain(name, "knowing which argument was passed is the point of the log");
        redacted.Should().NotContain("super-secret-value");
        redacted.Should().Contain("***");
        redacted.Should().Contain("\"limit\":5", "an ordinary argument is kept as it was");
    }

    [Fact]
    public void Ordinary_arguments_are_stored_unchanged()
    {
        var arguments = Arguments("""{"query": "hammer", "limit": 10, "lowStockOnly": true}""");

        var redacted = AuditLogWriter.Redact(arguments);

        redacted.Should().Contain("hammer").And.Contain("10").And.Contain("true");
        redacted.Should().NotContain("***");
    }

    [Fact]
    public void No_arguments_is_stored_as_an_empty_object()
    {
        AuditLogWriter.Redact(null).Should().Be("{}");
        AuditLogWriter.Redact(Arguments("{}")).Should().Be("{}");
    }

    [Fact]
    public void A_very_long_argument_is_truncated_to_fit_the_column()
    {
        var arguments = Arguments($$"""{"query": "{{new string('x', 8000)}}"}""");

        var redacted = AuditLogWriter.Redact(arguments);

        redacted.Length.Should().BeLessThanOrEqualTo(4000);
        redacted.Should().EndWith("truncated\"");
    }

    private static Dictionary<string, JsonElement> Arguments(string json) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
}
