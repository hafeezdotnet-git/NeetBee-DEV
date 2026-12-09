using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using iTutor.Web.Models;
using iTutor.Web.Services;

namespace iTutor.Web.Controllers;

/// <summary>
/// JSON API for the Study Planner, used by /js/planner.js and the dashboard's Today's Plan.
/// Member-level authorization: the member id always comes from the sign-in cookie (never from the request),
/// and every query is limited to that member's active plan, so one member can never read or change another's plan.
/// Changes require the anti-forgery token in the RequestVerificationToken header.
/// </summary>
[ApiController]
[Authorize]
[Route("api/planner")]
public sealed class PlannerApiController(IPlannerService planner, ILogger<PlannerApiController> logger) : ControllerBase
{
    // ------------------------------------------------------------------ plan

    [HttpGet("overview")]
    public Task<IActionResult> Overview(CancellationToken ct) =>
        RunAsync(userId => planner.GetOverviewAsync(userId, ct));

    [HttpGet("chapters")]
    public Task<IActionResult> Chapters(CancellationToken ct) =>
        RunAsync(_ => planner.GetCatalogueAsync(ct));

    [HttpPost("plan")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CreatePlan([FromBody] CreatePlanRequest request, CancellationToken ct) =>
        RunAsync(userId => planner.CreatePlanAsync(userId, request, ct));

    [HttpPut("plan/settings")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateSettings([FromBody] UpdatePlanSettingsRequest request, CancellationToken ct) =>
        RunAsync(userId => planner.UpdateSettingsAsync(userId, request, ct));

    [HttpPost("plan/regenerate")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Regenerate(CancellationToken ct) =>
        RunAsync(userId => planner.RegenerateAsync(userId, ct));

    [HttpDelete("plan")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> DeletePlan(CancellationToken ct) =>
        RunAsync(async userId => { await planner.DeletePlanAsync(userId, ct); return new { deleted = true }; });

    // ------------------------------------------------------------------ tasks

    [HttpGet("tasks")]
    public Task<IActionResult> Tasks([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        RunAsync(userId => planner.GetTasksAsync(userId, from, to, ct));

    [HttpGet("calendar")]
    public Task<IActionResult> Calendar([FromQuery] int year, [FromQuery] int month, CancellationToken ct) =>
        RunAsync(userId => planner.GetCalendarAsync(userId, year, month, ct));

    [HttpPost("tasks")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AddTask([FromBody] PlannerTaskRequest request, CancellationToken ct) =>
        RunAsync(userId => planner.AddTaskAsync(userId, request, ct));

    [HttpPut("tasks/{id:int}")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateTask(int id, [FromBody] PlannerTaskRequest request, CancellationToken ct) =>
        RunAsync(userId => planner.UpdateTaskAsync(userId, id, request, ct));

    [HttpDelete("tasks/{id:int}")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> DeleteTask(int id, CancellationToken ct) =>
        RunAsync(async userId => { await planner.DeleteTaskAsync(userId, id, ct); return new { deleted = true }; });

    [HttpPost("tasks/{id:int}/complete")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> CompleteTask(int id, [FromBody] TaskCompletionRequest request, CancellationToken ct) =>
        RunAsync(userId => planner.SetTaskCompletedAsync(userId, id, request.IsCompleted, ct));

    [HttpPost("tasks/reschedule-overdue")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RescheduleOverdue(CancellationToken ct) =>
        RunAsync(async userId => new { moved = await planner.RescheduleOverdueAsync(userId, ct) });

    // ------------------------------------------------------------------ progress, targets, reports

    [HttpGet("progress")]
    public Task<IActionResult> Progress(CancellationToken ct) =>
        RunAsync(userId => planner.GetProgressAsync(userId, ct));

    [HttpPut("chapters/{id:int}/status")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ChapterStatus(int id, [FromBody] ChapterStatusRequest request, CancellationToken ct) =>
        RunAsync(async userId => { await planner.SetChapterStatusAsync(userId, id, request.Status, ct); return new { saved = true }; });

    [HttpGet("report/weekly")]
    public Task<IActionResult> WeeklyReport([FromQuery] DateOnly? weekStart, CancellationToken ct) =>
        RunAsync(userId => planner.GetWeeklyReportAsync(userId, weekStart, ct));

    [HttpGet("targets")]
    public Task<IActionResult> Target([FromQuery] DateOnly? weekStart, CancellationToken ct) =>
        RunAsync(userId => planner.GetWeeklyTargetAsync(userId, weekStart, ct));

    [HttpPut("targets")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> SaveTarget([FromBody] WeeklyTargetRequest request, CancellationToken ct) =>
        RunAsync(userId => planner.SaveWeeklyTargetAsync(userId, request, ct));

    // ------------------------------------------------------------------ helpers

    /// <summary>
    /// Resolves the signed-in member and runs the action, turning planner errors into JSON:
    /// 400 for input problems, 404 for a plan or task that is not the member's, 503 when the database is unavailable.
    /// </summary>
    private async Task<IActionResult> RunAsync<T>(Func<int, Task<T>> action)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized(new { error = "Please sign in again." });

        try
        {
            return Ok(await action(userId));
        }
        catch (PlannerValidationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (PlannerNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (SqlException ex)
        {
            logger.LogError(ex, "Planner database error for UserId {UserId} on {Path}", userId, Request.Path);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "The planner could not reach the database right now. Please try again in a moment." });
        }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
        {
            return new EmptyResult();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Planner request failed for UserId {UserId} on {Path}", userId, Request.Path);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { error = "Something went wrong while updating your planner. Please try again." });
        }
    }
}
