// backend_dotnet9/Controllers/AgentController.cs
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace backend_dotnet9.Controllers;

[ApiController]
[Authorize]
[Route("api/agent")]
public sealed class AgentController(IAgentService agentService) : ControllerBase
{
    [HttpPost("runs")]
    [ProducesResponseType(typeof(AgentRunResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AgentRunResponseDto>> StartRun(
        [FromBody] StartAgentRunDto dto,
        CancellationToken cancellationToken)
    {
        var userId = ExtractUserId(User);
        var result = await agentService.StartRunAsync(userId, dto, cancellationToken);
        return Ok(result);
    }

    [HttpGet("runs")]
    [ProducesResponseType(typeof(IReadOnlyList<AgentRunResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<AgentRunResponseDto>>> ListRuns(
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        var userId = ExtractUserId(User);
        var safeLimit = limit is > 0 ? Math.Min(limit.Value, 100) : 20;
        var runs = await agentService.ListRunsAsync(userId, safeLimit, cancellationToken);
        return Ok(runs);
    }

    [HttpGet("runs/{runId}")]
    [ProducesResponseType(typeof(AgentRunResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AgentRunResponseDto>> GetRun(
        string runId,
        CancellationToken cancellationToken)
    {
        var userId = ExtractUserId(User);
        var run = await agentService.GetRunByIdAsync(userId, runId, cancellationToken);
        return Ok(run);
    }

    [HttpGet("approvals/pending")]
    [ProducesResponseType(typeof(IReadOnlyList<PendingApprovalSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<PendingApprovalSummaryDto>>> GetPendingApprovals(
        CancellationToken cancellationToken)
    {
        var userId = ExtractUserId(User);
        var approvals = await agentService.ListPendingApprovalsAsync(userId, cancellationToken);
        return Ok(approvals);
    }

    [HttpPost("approvals/{approvalId}/decision")]
    [ProducesResponseType(typeof(AgentRunResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AgentRunResponseDto>> ResolveApproval(
        string approvalId,
        [FromBody] ResolveApprovalDto dto,
        CancellationToken cancellationToken)
    {
        var userId = ExtractUserId(User);
        var result = await agentService.ResolveApprovalAsync(
            userId,
            approvalId,
            dto,
            cancellationToken);
        return Ok(result);
    }

    private static string ExtractUserId(ClaimsPrincipal? principal)
    {
        var rawUserId =
            principal?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal?.FindFirstValue("sub")
            ?? principal?.FindFirstValue("userId")
            ?? principal?.FindFirstValue("id");

        if (string.IsNullOrWhiteSpace(rawUserId))
        {
            throw new UnauthorizedAccessException("Authenticated user ID is missing");
        }

        return rawUserId.Trim();
    }
}

public interface IAgentService
{
    Task<AgentRunResponseDto> StartRunAsync(
        string userId,
        StartAgentRunDto dto,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AgentRunResponseDto>> ListRunsAsync(
        string userId,
        int limit = 20,
        CancellationToken cancellationToken = default);

    Task<AgentRunResponseDto> GetRunByIdAsync(
        string userId,
        string runId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PendingApprovalSummaryDto>> ListPendingApprovalsAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<AgentRunResponseDto> ResolveApprovalAsync(
        string userId,
        string approvalId,
        ResolveApprovalDto dto,
        CancellationToken cancellationToken = default);
}

public sealed record StartAgentRunDto(
    string Prompt,
    string? ThreadId = null,
    AgentRunContextDto? Context = null);

public sealed record AgentRunContextDto(
    string? Role = null,
    string? HouseCode = null,
    string? PropertyId = null,
    string? CheckIn = null,
    string? CheckOut = null);

public sealed record ResolveApprovalDto(
    string Decision, // "approve" | "reject"
    string? Note = null);

public sealed record AgentStepTraceDto(
    int StepIndex,
    string NodeOrAgent,
    string? ToolName,
    string Summary,
    DateTime Timestamp);

public sealed record PendingApprovalSummaryDto(
    string Id,
    string RunId,
    string ToolName,
    string ActionSummary,
    Dictionary<string, object?> ProposedPayload,
    string Status,
    DateTime? CreatedAt);

public sealed record AgentRunResponseDto(
    string Id,
    string ThreadId,
    string UserId,
    string Status,
    string Prompt,
    IReadOnlyList<AgentStepTraceDto> Steps,
    PendingApprovalSummaryDto? PendingApproval,
    object? Output,
    string? Error,
    DateTime? CreatedAt,
    DateTime? UpdatedAt);