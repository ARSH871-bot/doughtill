using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Functions;

/// <summary>
/// The emergency stop over HTTP. Function-key authorisation (the key is in the URL, so the URL is a secret and is never logged).
/// The level comes from the JSON body <c>{ "level": "labs" | "core" }</c>, or from <c>?level=</c> in the URL when the body has none
/// (a budget action group posts its own alert payload and cannot be told what to put in the body, but a webhook URL can carry the level).
/// labs = delete every lab now; core = also stop the core apps. Idempotent: a lease makes two calls at once do one run.
/// </summary>
public sealed class EmergencyStop
{
    private const int MaxBodyBytes = 64 * 1024;

    private readonly EmergencyStopper _stopper;
    private readonly ILogger<EmergencyStop> _logger;

    public EmergencyStop(EmergencyStopper stopper, ILogger<EmergencyStop> logger)
    {
        ArgumentNullException.ThrowIfNull(stopper);
        ArgumentNullException.ThrowIfNull(logger);
        _stopper = stopper;
        _logger = logger;
    }

    [Function("EmergencyStop")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post")] HttpRequestData request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var body = await ReadBodyAsync(request.Body, cancellationToken);
        if (!TryReadLevel(body, request.Url.Query, out var level, out var problem))
        {
            _logger.LogWarning("EmergencyStop refused a request: {Problem}", problem);
            return await JsonAsync(request, HttpStatusCode.BadRequest, new { status = "bad-request", problem }, cancellationToken);
        }

        EmergencyResult result;
        try
        {
            result = await _stopper.RunAsync(level, "an emergency stop was requested over HTTP (a budget alert or the owner)", cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The stopper reports every expected failure itself; this is a bug. Say so (redacted) and tell the caller.
            _logger.LogError("EmergencyStop crashed: {Error}", LogRedaction.Describe(ex));
            return await JsonAsync(request, HttpStatusCode.InternalServerError, new { status = "crashed", level = LevelText(level) }, cancellationToken);
        }

        _logger.LogWarning(
            "EmergencyStop {Level}: skipped={Skipped}, {Deleted} deleted, {Failed} failed.", LevelText(level), result.Skipped, result.Deleted.Count, result.Failed.Count);
        var status = result.Skipped ? "already-running" : result.HasProblems ? "completed-with-problems" : "completed";
        return await JsonAsync(
            request,
            result.HasProblems ? HttpStatusCode.InternalServerError : HttpStatusCode.OK,
            new
            {
                status,
                level = LevelText(level),
                deleted = result.Deleted,
                failed = result.Failed.Select(f => f.Name).ToList(),
                coreStopped = result.Core?.Stopped ?? (IReadOnlyList<string>)Array.Empty<string>(),
            },
            cancellationToken);
    }

    /// <summary>Reads the level: a valid <c>level</c> in the body wins; a body without one falls back to the URL; an invalid value is refused (never guessed).</summary>
    public static bool TryReadLevel(string? body, string? query, out EmergencyLevel level, out string problem)
    {
        level = default;
        problem = string.Empty;

        string? text = null;
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var json = JsonDocument.Parse(body);
                if (json.RootElement.ValueKind == JsonValueKind.Object
                    && json.RootElement.TryGetProperty("level", out var node))
                {
                    if (node.ValueKind != JsonValueKind.String)
                    {
                        problem = "level must be the text \"labs\" or \"core\".";
                        return false;
                    }

                    text = node.GetString();
                }
            }
            catch (JsonException)
            {
                // Not JSON we understand: only the URL can carry the level then.
            }
        }

        if (text is null && !string.IsNullOrEmpty(query))
        {
            text = System.Web.HttpUtility.ParseQueryString(query)["level"];
        }

        switch (text?.Trim().ToLowerInvariant())
        {
            case "labs":
                level = EmergencyLevel.Labs;
                return true;
            case "core":
                level = EmergencyLevel.Core;
                return true;
            default:
                problem = "Say what to stop: send {\"level\": \"labs\"} or {\"level\": \"core\"} (or ?level=labs in the URL).";
                return false;
        }
    }

    private static string LevelText(EmergencyLevel level) => level == EmergencyLevel.Core ? "core" : "labs";

    private static async Task<string> ReadBodyAsync(Stream body, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBodyBytes)
            {
                return string.Empty; // far too big to be ours: treated as "no level in the body"
            }
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static async Task<HttpResponseData> JsonAsync(HttpRequestData request, HttpStatusCode status, object payload, CancellationToken cancellationToken)
    {
        var response = request.CreateResponse(status);
        response.Headers.Add("Content-Type", "application/json; charset=utf-8");
        await response.WriteStringAsync(JsonSerializer.Serialize(payload), cancellationToken);
        return response;
    }
}
