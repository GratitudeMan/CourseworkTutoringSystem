using HomeworkTutor.Api.Auth;
using HomeworkTutor.Application.Auth;
using HomeworkTutor.Application.Reports;
using Microsoft.AspNetCore.Mvc;

namespace HomeworkTutor.Api.Controllers;

[ApiController]
[Route("api/v1/reports")]
public class ReportsController(IReportService reportService, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(DashboardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DashboardResponse>> GetDashboard(
        [FromQuery] string? subject = null,
        CancellationToken ct = default)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await reportService.GetDashboardAsync(studentId, subject, ct);
        if (result is null) return NotFound();
        return Ok(result);
    }

    [HttpGet("activities")]
    [ProducesResponseType(typeof(ActivityListResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ActivityListResponse>> ListActivities(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        if (currentUser.EnsureStudent(out var studentId) is { } err) return err;
        var result = await reportService.ListActivitiesAsync(studentId, page, pageSize, ct);
        return Ok(result);
    }
}
