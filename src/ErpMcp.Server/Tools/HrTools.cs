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
    [MaskedField(Permission.ReadSalary, "annualSalary")]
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
    [MaskedField(Permission.ReadSalary, "annualSalary")]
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

    [McpServerTool(Name = "approve_leave_request", Title = "Approve or reject a leave request", UseStructuredContent = true)]
    [RequiresPermission(Permission.ApproveLeaveRequest)]
    [WriteTool]
    [Description(
        "Approves or rejects one pending leave request. Call it first without confirm to see who " +
        "and which dates it covers; nothing is decided until you call it again with confirm set " +
        "to true. Only a request that is still pending can be decided.")]
    public async Task<LeaveDecisionResult> ApproveLeaveRequestAsync(
        [Description("The leave request to decide, as returned by list_leave_requests.")]
        int leaveRequestId,
        [Description("True to approve, false to reject. Defaults to approving.")]
        bool approve = true,
        [Description("A note stored with the decision, for example why it was rejected.")]
        string? note = null,
        [Description("Set to true to record the decision. Omit or false to preview it.")]
        bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        var caller = callerAccessor.Caller;

        var request = await db.LeaveRequests
            .Include(l => l.Employee)
            .FirstOrDefaultAsync(l => l.Id == leaveRequestId, cancellationToken)
            ?? throw new McpException($"No leave request found for id {leaveRequestId}.");

        if (request.Status != LeaveStatus.Pending)
        {
            throw new McpException(
                $"Leave request {leaveRequestId} is already {request.Status} and cannot be decided again.");
        }

        if (!approve && string.IsNullOrWhiteSpace(note))
        {
            throw new McpException("A note is required when rejecting a leave request, so the employee is told why.");
        }

        var before = request.Status;
        var after = approve ? LeaveStatus.Approved : LeaveStatus.Rejected;

        request.Status = after;
        request.DecidedAt = DateTime.UtcNow;
        request.DecidedByUserId = caller.UserId;
        request.DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

        // Saved either way; WriteGuard rolls this back when confirm was not passed, so an
        // unconfirmed call leaves the request pending.
        await db.SaveChangesAsync(cancellationToken);

        var employeeName = request.Employee is null
            ? $"employee {request.EmployeeId}"
            : $"{request.Employee.FirstName} {request.Employee.LastName}";

        var verb = confirm
            ? (approve ? "Approved" : "Rejected")
            : (approve ? "Would approve" : "Would reject");

        return new LeaveDecisionResult(
            Applied: confirm,
            Summary: $"{verb} {request.DayCount} day(s) of {request.Type} leave for {employeeName}, " +
                     $"{request.StartDate:yyyy-MM-dd} to {request.EndDate:yyyy-MM-dd}.",
            LeaveRequestId: request.Id,
            EmployeeName: employeeName,
            LeaveType: request.Type.ToString(),
            StartDate: request.StartDate,
            EndDate: request.EndDate,
            DayCount: request.DayCount,
            StatusBefore: before.ToString(),
            StatusAfter: after.ToString(),
            DecisionNote: request.DecisionNote);
    }
}
