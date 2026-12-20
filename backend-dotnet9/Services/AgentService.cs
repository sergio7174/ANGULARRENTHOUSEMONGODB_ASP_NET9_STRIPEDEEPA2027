// backend_dotnet9/Services/AgentService.cs
using System.Text.Json;
using backend_dotnet9.Controllers;
using MongoDB.Bson;
using MongoDB.Driver;

namespace backend_dotnet9;

public sealed class AgentRunDocument
{
    public ObjectId Id { get; set; }
    public string ThreadId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Status { get; set; } = "running"; // "running" | "awaiting_approval" | "completed" | "failed" | "rejected"
    public string Prompt { get; set; } = string.Empty;
    public List<AgentStepTraceDocument> Steps { get; set; } = [];
    public ObjectId? PendingApprovalId { get; set; }
    public object? Output { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class AgentStepTraceDocument
{
    public int StepIndex { get; set; }
    public string NodeOrAgent { get; set; } = string.Empty;
    public string? ToolName { get; set; }
    public string Summary { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
}

public sealed class AgentApprovalDocument
{
    public ObjectId Id { get; set; }
    public ObjectId RunId { get; set; }
    public string ThreadId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ToolName { get; set; } = string.Empty;
    public string ActionSummary { get; set; } = string.Empty;
    public Dictionary<string, object?> ProposedPayload { get; set; } = [];
    public string Status { get; set; } = "pending"; // "pending" | "approved" | "rejected"
    public string? DecisionNote { get; set; }
    public DateTime? DecidedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class AgentService(
    IMongoCollection<AgentRunDocument> runsCollection,
    IMongoCollection<AgentApprovalDocument> approvalsCollection,
    IPythonAgentGateway pythonAgentGateway) : IAgentService
{
    public async Task<AgentRunResponseDto> StartRunAsync(
        string userId,
        StartAgentRunDto dto,
        CancellationToken cancellationToken = default)
    {
        var threadId = string.IsNullOrWhiteSpace(dto.ThreadId)
            ? $"thread_{Guid.NewGuid()}"
            : dto.ThreadId.Trim();

        var now = DateTime.UtcNow;
        var run = new AgentRunDocument
        {
            Id = ObjectId.GenerateNewId(),
            ThreadId = threadId,
            UserId = userId,
            Status = "running",
            Prompt = dto.Prompt.Trim(),
            Steps = [],
            PendingApprovalId = null,
            Output = null,
            Error = null,
            CreatedAt = now,
            UpdatedAt = now,
        };

        await runsCollection.InsertOneAsync(run, cancellationToken: cancellationToken);

        try
        {
            var pyResponse = await pythonAgentGateway.InvokeRunAsync(
                new PythonAgentInvokeRequest(
                    RunId: run.Id.ToString(),
                    ThreadId: threadId,
                    UserId: userId,
                    Prompt: run.Prompt,
                    Context: SerializeRunContext(dto.Context)),
                cancellationToken);

            return await ApplyPythonOutcomeAsync(run, pyResponse, cancellationToken);
        }
        catch (Exception ex)
        {
            run.Status = "failed";
            run.Error = ex.Message;
            run.UpdatedAt = DateTime.UtcNow;
            await ReplaceRunAsync(run, cancellationToken);
            return ToResponseDto(run);
        }
    }

    public async Task<IReadOnlyList<AgentRunResponseDto>> ListRunsAsync(
        string userId,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var safeLimit = Math.Clamp(limit, 1, 100);

        var runs = await runsCollection
            .Find(r => r.UserId == userId)
            .SortByDescending(r => r.CreatedAt)
            .Limit(safeLimit)
            .ToListAsync(cancellationToken);

        var pendingApprovalIds = runs
            .Where(r => r.PendingApprovalId.HasValue)
            .Select(r => r.PendingApprovalId!.Value)
            .Distinct()
            .ToList();

        var approvalsById = new Dictionary<ObjectId, AgentApprovalDocument>();
        if (pendingApprovalIds.Count > 0)
        {
            var filter = Builders<AgentApprovalDocument>.Filter.And(
                Builders<AgentApprovalDocument>.Filter.In(a => a.Id, pendingApprovalIds),
                Builders<AgentApprovalDocument>.Filter.Eq(a => a.UserId, userId));

            var approvals = await approvalsCollection
                .Find(filter)
                .ToListAsync(cancellationToken);

            foreach (var approval in approvals)
            {
                approvalsById[approval.Id] = approval;
            }
        }

        return runs.Select(run =>
        {
            AgentApprovalDocument? linkedApproval = null;
            if (run.PendingApprovalId.HasValue &&
                approvalsById.TryGetValue(run.PendingApprovalId.Value, out var found))
            {
                linkedApproval = found;
            }

            return ToResponseDto(run, linkedApproval);
        }).ToList();
    }

    public async Task<AgentRunResponseDto> GetRunByIdAsync(
        string userId,
        string runId,
        CancellationToken cancellationToken = default)
    {
        var run = await FindOwnedRunAsync(userId, runId, cancellationToken);

        AgentApprovalDocument? pendingApproval = null;
        if (run.PendingApprovalId.HasValue)
        {
            pendingApproval = await approvalsCollection
                .Find(a => a.Id == run.PendingApprovalId.Value)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return ToResponseDto(run, pendingApproval);
    }

    public async Task<IReadOnlyList<PendingApprovalSummaryDto>> ListPendingApprovalsAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var docs = await approvalsCollection
            .Find(a => a.UserId == userId && a.Status == "pending")
            .SortByDescending(a => a.CreatedAt)
            .ToListAsync(cancellationToken);

        return docs.Select(ToPendingApprovalSummary).ToList();
    }

    public async Task<AgentRunResponseDto> ResolveApprovalAsync(
        string userId,
        string approvalId,
        ResolveApprovalDto dto,
        CancellationToken cancellationToken = default)
    {
        if (!ObjectId.TryParse(approvalId, out var approvalObjectId))
        {
            throw new ArgumentException("Invalid approval ID", nameof(approvalId));
        }

        var existing = await approvalsCollection
            .Find(a => a.Id == approvalObjectId)
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is null)
        {
            throw new KeyNotFoundException("Approval request not found");
        }

        if (!string.Equals(existing.UserId, userId, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("You do not own this approval request");
        }

        var normalizedDecision = dto.Decision?.Trim().ToLowerInvariant();
        if (normalizedDecision is not ("approve" or "reject"))
        {
            throw new ArgumentException("Decision must be 'approve' or 'reject'", nameof(dto));
        }

        var nextApprovalStatus = normalizedDecision == "approve" ? "approved" : "rejected";
        var decidedAt = DateTime.UtcNow;
        var cleanNote = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim();

        // Atomic transition from 'pending' prevents concurrent double-approval race conditions
        var filter = Builders<AgentApprovalDocument>.Filter.And(
            Builders<AgentApprovalDocument>.Filter.Eq(a => a.Id, existing.Id),
            Builders<AgentApprovalDocument>.Filter.Eq(a => a.UserId, userId),
            Builders<AgentApprovalDocument>.Filter.Eq(a => a.Status, "pending"));

        var update = Builders<AgentApprovalDocument>.Update
            .Set(a => a.Status, nextApprovalStatus)
            .Set(a => a.DecisionNote, cleanNote)
            .Set(a => a.DecidedAt, decidedAt);

        var findOptions = new FindOneAndUpdateOptions<AgentApprovalDocument>
        {
            ReturnDocument = ReturnDocument.After,
        };

        var claimedApproval = await approvalsCollection.FindOneAndUpdateAsync(
            filter,
            update,
            findOptions,
            cancellationToken);

        if (claimedApproval is null)
        {
            throw new InvalidOperationException($"Approval request is already {existing.Status}");
        }

        var run = await FindOwnedRunAsync(userId, claimedApproval.RunId.ToString(), cancellationToken);

        if (normalizedDecision == "reject")
        {
            run.Status = "rejected";
            run.PendingApprovalId = null;
            run.Output = new Dictionary<string, object?>
            {
                ["approved"] = false,
                ["reason"] = cleanNote ?? "Action rejected by user",
            };
            run.UpdatedAt = DateTime.UtcNow;
            await ReplaceRunAsync(run, cancellationToken);
            return ToResponseDto(run, claimedApproval);
        }

        run.Status = "running";
        run.PendingApprovalId = null;
        run.UpdatedAt = DateTime.UtcNow;
        await ReplaceRunAsync(run, cancellationToken);

        try
        {
            var pyResponse = await pythonAgentGateway.ResumeRunAsync(
                new PythonAgentResumeRequest(
                    RunId: run.Id.ToString(),
                    ThreadId: run.ThreadId,
                    UserId: userId,
                    ApprovalId: claimedApproval.Id.ToString(),
                    Approved: true,
                    Payload: claimedApproval.ProposedPayload,
                    Note: dto.Note),
                cancellationToken);

            return await ApplyPythonOutcomeAsync(run, pyResponse, cancellationToken);
        }
        catch (Exception ex)
        {
            run.Status = "failed";
            run.Error = ex.Message;
            run.UpdatedAt = DateTime.UtcNow;
            await ReplaceRunAsync(run, cancellationToken);
            return ToResponseDto(run);
        }
    }

    private static Dictionary<string, object?>? SerializeRunContext(AgentRunContextDto? context)
    {
        if (context is null)
        {
            return null;
        }

        var serialized = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(context.Role))
        {
            serialized["role"] = context.Role.Trim();
        }
        if (!string.IsNullOrWhiteSpace(context.HouseCode))
        {
            serialized["houseCode"] = context.HouseCode.Trim();
        }
        if (!string.IsNullOrWhiteSpace(context.PropertyId))
        {
            serialized["propertyId"] = context.PropertyId.Trim();
        }
        if (!string.IsNullOrWhiteSpace(context.CheckIn))
        {
            serialized["checkIn"] = context.CheckIn.Trim();
        }
        if (!string.IsNullOrWhiteSpace(context.CheckOut))
        {
            serialized["checkOut"] = context.CheckOut.Trim();
        }

        return serialized;
    }

    private async Task<AgentRunResponseDto> ApplyPythonOutcomeAsync(
        AgentRunDocument run,
        PythonAgentInvokeResponse pyResponse,
        CancellationToken cancellationToken)
    {
        if (pyResponse.Steps is { Count: > 0 })
        {
            run.Steps = pyResponse.Steps
                .Select((step, index) => new AgentStepTraceDocument
                {
                    StepIndex = step.StepIndex ?? index,
                    NodeOrAgent = step.NodeOrAgent,
                    ToolName = step.ToolName,
                    Summary = step.Summary,
                    Timestamp = step.Timestamp ?? DateTime.UtcNow,
                })
                .ToList();
        }

        if (string.Equals(pyResponse.Status, "awaiting_approval", StringComparison.OrdinalIgnoreCase))
        {
            if (pyResponse.ProposedAction is null)
            {
                throw new ArgumentException("Agent paused for approval without providing proposedAction");
            }

            var approval = new AgentApprovalDocument
            {
                Id = ObjectId.GenerateNewId(),
                RunId = run.Id,
                ThreadId = run.ThreadId,
                UserId = run.UserId,
                ToolName = pyResponse.ProposedAction.ToolName,
                ActionSummary = pyResponse.ProposedAction.ActionSummary,
                ProposedPayload = NormalizePayload(pyResponse.ProposedAction.Payload),
                Status = "pending",
                DecisionNote = null,
                DecidedAt = null,
                CreatedAt = DateTime.UtcNow,
            };

            await approvalsCollection.InsertOneAsync(approval, cancellationToken: cancellationToken);

            run.Status = "awaiting_approval";
            run.PendingApprovalId = approval.Id;
            run.UpdatedAt = DateTime.UtcNow;
            await ReplaceRunAsync(run, cancellationToken);

            return ToResponseDto(run, approval);
        }

        if (string.Equals(pyResponse.Status, "failed", StringComparison.OrdinalIgnoreCase))
        {
            run.Status = "failed";
            run.PendingApprovalId = null;
            run.Error = string.IsNullOrWhiteSpace(pyResponse.Error)
                ? "Agent execution failed"
                : pyResponse.Error;
            run.UpdatedAt = DateTime.UtcNow;
            await ReplaceRunAsync(run, cancellationToken);
            return ToResponseDto(run);
        }

        run.Status = "completed";
        run.PendingApprovalId = null;
        run.Output = NormalizeJsonValue(pyResponse.Output);
        run.Error = null;
        run.UpdatedAt = DateTime.UtcNow;
        await ReplaceRunAsync(run, cancellationToken);
        return ToResponseDto(run);
    }

    private async Task<AgentRunDocument> FindOwnedRunAsync(
        string userId,
        string runId,
        CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(runId, out var runObjectId))
        {
            throw new ArgumentException("Invalid run ID", nameof(runId));
        }

        var run = await runsCollection
            .Find(r => r.Id == runObjectId)
            .FirstOrDefaultAsync(cancellationToken);

        if (run is null)
        {
            throw new KeyNotFoundException("Agent run not found");
        }

        if (!string.Equals(run.UserId, userId, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("You do not own this agent run");
        }

        return run;
    }

    private Task ReplaceRunAsync(AgentRunDocument run, CancellationToken cancellationToken)
    {
        return runsCollection.ReplaceOneAsync(
            r => r.Id == run.Id,
            run,
            cancellationToken: cancellationToken);
    }

    private static Dictionary<string, object?> NormalizePayload(
        Dictionary<string, object?>? payload)
    {
        return payload is null
            ? []
            : payload.ToDictionary(
                pair => pair.Key,
                pair => NormalizeJsonValue(pair.Value));
    }

    private static object? NormalizeJsonValue(object? value)
    {
        if (value is not JsonElement element)
        {
            return value;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => NormalizeNumber(element),
            JsonValueKind.Array => element.EnumerateArray()
                .Select(item => NormalizeJsonValue(item))
                .ToList(),
            JsonValueKind.Object => element.EnumerateObject()
                .ToDictionary(
                    property => property.Name,
                    property => NormalizeJsonValue(property.Value)),
            JsonValueKind.Undefined => throw new InvalidOperationException(
                "The Python agent returned an undefined JSON value."),
            _ => throw new InvalidOperationException(
                $"The Python agent returned unsupported JSON value kind '{element.ValueKind}'."),
        };
    }

    private static object NormalizeNumber(JsonElement element)
    {
        if (element.TryGetInt64(out var integer))
        {
            return integer;
        }

        if (element.TryGetDecimal(out var decimalNumber))
        {
            return decimalNumber;
        }

        return element.GetDouble();
    }

    private static PendingApprovalSummaryDto ToPendingApprovalSummary(AgentApprovalDocument doc)
    {
        return new PendingApprovalSummaryDto(
            Id: doc.Id.ToString(),
            RunId: doc.RunId.ToString(),
            ToolName: doc.ToolName,
            ActionSummary: doc.ActionSummary,
            ProposedPayload: doc.ProposedPayload,
            Status: doc.Status,
            CreatedAt: doc.CreatedAt);
    }

    private static AgentRunResponseDto ToResponseDto(
        AgentRunDocument run,
        AgentApprovalDocument? pendingApproval = null)
    {
        var stepDtos = run.Steps
            .Select(s => new AgentStepTraceDto(
                StepIndex: s.StepIndex,
                NodeOrAgent: s.NodeOrAgent,
                ToolName: s.ToolName,
                Summary: s.Summary,
                Timestamp: s.Timestamp))
            .ToList();

        var pendingDto = pendingApproval is { Status: "pending" }
            ? ToPendingApprovalSummary(pendingApproval)
            : null;

        return new AgentRunResponseDto(
            Id: run.Id.ToString(),
            ThreadId: run.ThreadId,
            UserId: run.UserId,
            Status: run.Status,
            Prompt: run.Prompt,
            Steps: stepDtos,
            PendingApproval: pendingDto,
            Output: run.Output,
            Error: run.Error,
            CreatedAt: run.CreatedAt,
            UpdatedAt: run.UpdatedAt);
    }
}