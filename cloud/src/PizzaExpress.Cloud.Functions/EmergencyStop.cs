using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PizzaExpress.Cloud.Guard.Adapters;
using PizzaExpress.Cloud.Guard.Operations;

namespace PizzaExpress.Cloud.Functions;

/// <summary>
/// The emergency stop over HTTP. Function-key authorisation (the key is in the URL, so the URL is a secret and is never logged).
/// The level comes from the JSON body <c>{ "level": "labs" | "core" }</c>, or from <c>?level=</c> in the URL when the body has none
/// (a budget action group posts its own alert payload and cannot be told what to put in the body, but a webhook URL can carry the level).
/// labs = delete every lab now; core = also stop the core apps.
/// <para>
/// A stop takes minutes (every resource group delete is checked until it is really gone) and an HTTP answer cannot wait that long, so
/// the call is answered at once with <c>202 accepted</c>. The request is written down first; the stop then runs in the background on
/// the HOST's shutdown token, not on the request's (a caller that hangs up does not stop it); and if the host dies mid-stop the written
/// request is finished by the next reaper run. The result reaches the owner by email, as always.
/// </para>
/// </summary>
public sealed class EmergencyStop
{
    private const int MaxBodyBytes = 64 * 1024;

    private readonly EmergencyStopper _stopper;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<EmergencyStop> _logger;
    private readonly ConcurrentDictionary<Task, byte> _running = new();

    public EmergencyStop(EmergencyStopper stopper, IHostApplicationLifetime lifetime, ILogger<EmergencyStop> logger)
    {
        ArgumentNullException.ThrowIfNull(stopper);
        ArgumentNullException.ThrowIfNull(lifetime);
        ArgumentNullException.ThrowIfNull(logger);
        _stopper = stopper;
        _lifetime = lifetime;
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

        // Written down BEFORE the stop starts: if this host dies, the next reaper run finishes the job. The stop does not depend on the note.
        try
        {
            await _stopper.RequestAsync(level, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("EmergencyStop could not write the request down (the stop runs anyway): {Error}", LogRedaction.Describe(ex));
        }

        StartInBackground(level);
        _logger.LogWarning("EmergencyStop {Level}: accepted.", LevelText(level));
        return await JsonAsync(
            request,
            HttpStatusCode.Accepted,
            new { status = "accepted", level = LevelText(level), note = "The stop is running; the owner is told by email when it has finished." },
            cancellationToken);
    }

    /// <summary>Completes when every stop started by this instance has finished (used by tests and by a graceful shutdown).</summary>
    public Task WaitForRunsAsync() => Task.WhenAll(_running.Keys);

    private void StartInBackground(EmergencyLevel level)
    {
        var work = Task.Run(
            async () =>
            {
                try
                {
                    var result = await _stopper.RunRequestedAsync(
                        level, "an emergency stop was requested over HTTP (a budget alert or the owner)", _lifetime.ApplicationStopping);
                    _logger.LogWarning(
                        "EmergencyStop {Level}: skipped={Skipped}, {Deleted} deleted, {Failed} failed.",
                        LevelText(level), result.Skipped, result.Deleted.Count, result.Failed.Count);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("EmergencyStop {Level}: interrupted by the host shutting down; the next reaper run finishes it.", LevelText(level));
                }
                catch (Exception ex)
                {
                    // The stopper reports every expected failure itself; this is a bug. The request stays written down for the reaper.
                    _logger.LogError("EmergencyStop {Level} crashed: {Error}", LevelText(level), LogRedaction.Describe(ex));
                }
            },
            CancellationToken.None);

        _running.TryAdd(work, 0);
        _ = work.ContinueWith(done => _running.TryRemove(done, out _), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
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
