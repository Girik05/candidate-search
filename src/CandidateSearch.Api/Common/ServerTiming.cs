using System.Diagnostics;
using System.Globalization;

namespace CandidateSearch.Api.Common;

/// <summary>
/// Opt-in W3C Server-Timing header, for the Task 13 benchmark: it lets a load
/// generator split end-to-end latency into "waiting on PostgreSQL (via EF/Npgsql)"
/// and "everything else". Off by default — timing headers reveal server-side
/// detail — and enabled only with Diagnostics:ServerTiming=true.
/// </summary>
public sealed class ServerTimingOptions
{
    public bool Enabled { get; set; }
}

/// <summary>Per-request collector of named durations. A no-op when disabled.</summary>
public sealed class ServerTimingRecorder(ServerTimingOptions options)
{
    private readonly List<(string Metric, double Ms)> _entries = [];

    public bool Enabled { get; } = options.Enabled;

    public IReadOnlyList<(string Metric, double Ms)> Entries => _entries;

    /// <summary>Records the time since <paramref name="startTimestamp"/> (Stopwatch.GetTimestamp()).</summary>
    public void Record(string metric, long startTimestamp)
    {
        if (Enabled) _entries.Add((metric, Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds));
    }
}

/// <summary>
/// Writes the collected durations plus <c>app</c> — server time from this
/// middleware to the start of the response — as one Server-Timing header.
/// </summary>
public sealed class ServerTimingMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext ctx, ServerTimingRecorder recorder)
    {
        var start = Stopwatch.GetTimestamp();
        ctx.Response.OnStarting(() =>
        {
            var parts = recorder.Entries
                .Select(e => Format(e.Metric, e.Ms))
                .Append(Format("app", Stopwatch.GetElapsedTime(start).TotalMilliseconds));
            ctx.Response.Headers.Append("Server-Timing", string.Join(", ", parts));
            return Task.CompletedTask;
        });
        await next(ctx);
    }

    private static string Format(string metric, double ms) =>
        $"{metric};dur={ms.ToString("0.###", CultureInfo.InvariantCulture)}";
}
