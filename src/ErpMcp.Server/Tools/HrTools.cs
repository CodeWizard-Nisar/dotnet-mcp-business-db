using System.ComponentModel;
using ErpMcp.Data;
using ErpMcp.Domain;
using ErpMcp.Security;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Tools;

/// <summary>Employees and leave requests.</summary>
[McpServerToolType]
public sealed class HrTools(ErpDbContext db, IAccessPolicy policy, IErpCallerAccessor callerAccessor)
{
    [McpServerTool(Name = "list_employees", Title = "List employees", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadEmployees)]
    [Description(
        "Lists employees with their department and job title. Annual salary is included only when " +
        "the caller's role allows it; otherwise annualSalary is null and masked is true.")]
    public async Task<EmployeeListResult> ListEmployeesAsync(
        [Description("Free text matched against name, employee number and job title.")] string? query = null,
        [Description("Exact department name: Operations, Sales, Finance or Engineering.")] string? department = null,
        [Description("Include people who have left. Defaults to false.")] bool includeInactive = false,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var caller = callerAccessor.Caller;
        var showSalary = policy.IsAllowed(caller, Permission.ReadSalary);
        var take = ToolDefaults.Clamp(limit);

        var employees = db.Employees.AsNoTracking().Include(e => e.Department).AsQueryable();

        if (!includeInactive)
        {
            employees = employees.Where(e => e.IsActive);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            employees = employees.Where(e =>
                EF.Functions.Like(e.FirstName, $"%{term}%") ||
                EF.Functions.Like(e.LastName, $"%{term}%") ||
                EF.Functions.Like(e.EmployeeNumber, $"%{term}%") ||
                EF.Functions.Like(e.JobTitle, $"%{term}%"));
        }

        if (!string.IsNullOrWhiteSpace(department))
        {
            var exact = department.Trim();
            employees = employees.Where(e => e.Department!.Name == exact);
        }

        var total = await employees.CountAsync(cancellationToken);

        var rows = await employees
            .OrderBy(e => e.LastName).ThenBy(e => e.FirstName)
            .Take(take)
            .Select(e => new
            {
                e.Id,
                e.EmployeeNumber,
                FullName = e.FirstName + " " + e.LastName,
                e.JobTitle,
                Department = e.Department!.Name,
                e.Email,
                e.HireDate,
                e.IsActive,
                e.AnnualSalary,
            })
            .ToListAsync(cancellationToken);

        var summaries = rows
            .Select(e => new EmployeeSummary(
                e.Id, e.EmployeeNumber, e.FullName, e.JobTitle, e.Department, e.Email, e.HireDate, e.IsActive,
                showSalary ? e.AnnualSalary : null, Masked: !showSalary))
            .ToList();

        return new EmployeeListResult(summaries, total, total > summaries.Count);
    }

    [McpServerTool(Name = "get_employee", Title = "Get an employee", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadEmployees)]
    [Description(
        "Returns one employee by numeric id or employee number such as 'EMP-0007'. Annual salary " +
        "is masked unless the caller's role allows it.")]
    public async Task<EmployeeSummary> GetEmployeeAsync(
        [Description("The employee's numeric id. Give this or employeeNumber.")] int? employeeId = null,
        [Description("The employee number, for example 'EMP-0007'. Give this or employeeId.")] string? employeeNumber = null,
        CancellationToken cancellationToken = default)
    {
        if (employeeId is null && string.IsNullOrWhiteSpace(employeeNumber))
        {
            throw new McpException("Give either employeeId or employeeNumber.");
        }

        var caller = callerAccessor.Caller;
        var showSalary = policy.IsAllowed(caller, Permission.ReadSalary);

        var employees = db.Employees.AsNoTracking().Include(e => e.Department).AsQueryable();

        employees = employeeId is not null
            ? employees.Where(e => e.Id == employeeId)
            : employees.Where(e => e.EmployeeNumber == employeeNumber!.Trim());

        var employee = await employees.FirstOrDefaultAsync(cancellationToken)
            ?? throw new McpException(
                $"No employee found for {(employeeId is not null ? $"id {employeeId}" : $"number '{employeeNumber}'")}.");

        return new EmployeeSummary(
            employee.Id,
            employee.EmployeeNumber,
            employee.FullName,
            employee.JobTitle,
            employee.Department!.Name,
            employee.Email,
            employee.HireDate,
            employee.IsActive,
            showSalary ? employee.AnnualSalary : null,
            Masked: !showSalary);
    }

    [McpServerTool(Name = "list_leave_requests", Title = "List leave requests", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadLeaveRequests)]
    [Description(
        "Lists leave requests, soonest start date first. Filter by status with one of Pending, " +
        "Approved, Rejected or Cancelled, and by date range to answer questions such as " +
        "'who has pending leave next week'.")]
    public async Task<LeaveRequestListResult> ListLeaveRequestsAsync(
        [Description("Status name: Pending, Approved, Rejected or Cancelled.")] string? status = null,
        [Description("Restrict to one employee id.")] int? employeeId = null,
        [Description("Exact department name: Operations, Sales, Finance or Engineering.")] string? department = null,
        [Description("Only leave starting on or after this date (inclusive).")] DateOnly? startingFrom = null,
        [Description("Only leave starting on or before this date (inclusive).")] DateOnly? startingTo = null,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var take = ToolDefaults.Clamp(limit);

        var requests = db.LeaveRequests.AsNoTracking()
            .Include(l => l.Employee).ThenInclude(e => e!.Department)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<LeaveStatus>(status.Trim(), ignoreCase: true, out var parsed))
            {
                throw new McpException(
                    $"Unknown status '{status}'. Use one of: {string.Join(", ", Enum.GetNames<LeaveStatus>())}.");
            }

            requests = requests.Where(l => l.Status == parsed);
        }

        if (employeeId is not null)
        {
            requests = requests.Where(l => l.EmployeeId == employeeId);
        }

        if (!string.IsNullOrWhiteSpace(department))
        {
            var exact = department.Trim();
            requests = requests.Where(l => l.Employee!.Department!.Name == exact);
        }

        if (startingFrom is not null)
        {
            requests = requests.Where(l => l.StartDate >= startingFrom);
        }

        if (startingTo is not null)
        {
            requests = requests.Where(l => l.StartDate <= startingTo);
        }

        var total = await requests.CountAsync(cancellationToken);

        var rows = await requests
            .OrderBy(l => l.StartDate).ThenBy(l => l.Id)
            .Take(take)
            .Select(l => new
            {
                l.Id,
                l.EmployeeId,
                EmployeeName = l.Employee!.FirstName + " " + l.Employee.LastName,
                Department = l.Employee.Department!.Name,
                l.Type,
                l.Status,
                l.StartDate,
                l.EndDate,
                l.Reason,
                l.RequestedAt,
                l.DecidedAt,
                l.DecisionNote,
            })
            .ToListAsync(cancellationToken);

        var summaries = rows
            .Select(l => new LeaveRequestSummary(
                l.Id, l.EmployeeId, l.EmployeeName, l.Department,
                l.Type.ToString(), l.Status.ToString(),
                l.StartDate, l.EndDate, l.EndDate.DayNumber - l.StartDate.DayNumber + 1,
                l.Reason, l.RequestedAt, l.DecidedAt, l.DecisionNote))
            .ToList();

        return new LeaveRequestListResult(summaries, total, total > summaries.Count);
    }
}
