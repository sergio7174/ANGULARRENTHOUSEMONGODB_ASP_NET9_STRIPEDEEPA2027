// backend_dotnet9/Services/HttpPythonAgentGateway.cs
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace backend_dotnet9;

public sealed class PythonAgentOptions
{
    public const string SectionName = "PythonAgent";

    //public string BaseUrl { get; set; } = "http://localhost:8000";
    public string BaseUrl { get; set; } = "http://127.0.0.1:8000";
    public string InvokePath { get; set; } = "/api/agent/invoke";
    public string ResumePath { get; set; } = "/api/agent/resume";
    public string? InternalKey { get; set; }
    public int TimeoutSeconds { get; set; } = 60;
}

public interface IPythonAgentGateway
{
    Task<PythonAgentInvokeResponse> InvokeRunAsync(
        PythonAgentInvokeRequest request,
        CancellationToken cancellationToken = default);

    Task<PythonAgentInvokeResponse> ResumeRunAsync(
        PythonAgentResumeRequest request,
        CancellationToken cancellationToken = default);
}

public sealed record PythonAgentInvokeRequest(
    string RunId,
    string ThreadId,
    string UserId,
    string Prompt,
    Dictionary<string, object?>? Context);

public sealed record PythonAgentResumeRequest(
    string RunId,
    string ThreadId,
    string UserId,
    string ApprovalId,
    bool Approved,
    Dictionary<string, object?> Payload,
    string? Note);

public sealed record PythonProposedAction(
    string ToolName,
    string ActionSummary,
    Dictionary<string, object?> Payload);

public sealed record PythonStepTrace(
    int? StepIndex,
    string NodeOrAgent,
    string? ToolName,
    string Summary,
    DateTime? Timestamp);

public sealed record PythonAgentInvokeResponse(
    string Status, // "completed" | "awaiting_approval" | "failed"
    IReadOnlyList<PythonStepTrace>? Steps = null,
    PythonProposedAction? ProposedAction = null,
    object? Output = null,
    string? Error = null);

public sealed class HttpPythonAgentGateway(
    HttpClient httpClient,
    IOptions<PythonAgentOptions> options,
    ILogger<HttpPythonAgentGateway> logger) : IPythonAgentGateway
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly PythonAgentOptions _options = options.Value;

    public async Task<PythonAgentInvokeResponse> InvokeRunAsync(
        PythonAgentInvokeRequest request,
        CancellationToken cancellationToken = default)
    {
        return await PostJsonAsync(_options.InvokePath, request, cancellationToken);
    }

    public async Task<PythonAgentInvokeResponse> ResumeRunAsync(
        PythonAgentResumeRequest request,
        CancellationToken cancellationToken = default)
    {
        return await PostJsonAsync(_options.ResumePath, request, cancellationToken);
    }

    private async Task<PythonAgentInvokeResponse> PostJsonAsync<TPayload>(
        string relativePath,
        TPayload payload,
        CancellationToken cancellationToken)
    {
        var normalizedPath = relativePath.StartsWith('/') ? relativePath : $"/{relativePath}";

        using var response = await httpClient.PostAsJsonAsync(
            normalizedPath,
            payload,
            SerializerOptions,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var bodySnippet = await response.Content.ReadAsStringAsync(cancellationToken);
            if (bodySnippet.Length > 500)
            {
                bodySnippet = bodySnippet[..500];
            }

            logger.LogWarning(
                "Python agent service returned {StatusCode} for {Path}: {Body}",
                (int)response.StatusCode,
                normalizedPath,
                bodySnippet);

            response.EnsureSuccessStatusCode();
        }

        var parsed = await response.Content.ReadFromJsonAsync<PythonAgentInvokeResponse>(
            SerializerOptions,
            cancellationToken);

        return parsed
               ?? throw new InvalidOperationException("Python agent service returned an empty response body.");
    }
}