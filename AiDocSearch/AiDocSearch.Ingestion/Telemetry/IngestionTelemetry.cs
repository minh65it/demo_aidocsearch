using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AiDocSearch.Ingestion.Telemetry;

/// <summary>Shared ActivitySource and Meter (registered with OpenTelemetry) for pipeline and query metrics.</summary>
public static class IngestionTelemetry
{
    /// <summary>Source/meter name to subscribe to.</summary>
    public const string Name = "AiDocSearch";

    /// <summary>Tracing source for stage activities.</summary>
    public static readonly ActivitySource ActivitySource = new(Name);
    /// <summary>Metrics meter.</summary>
    public static readonly Meter Meter = new(Name);

    public static readonly Counter<long> DocumentIntelligencePages =
        Meter.CreateCounter<long>("aidocsearch.docintel.pages", "pages", "Pages analyzed by Azure AI Document Intelligence (cost driver)");
    public static readonly Counter<long> EmbeddingTokens =
        Meter.CreateCounter<long>("aidocsearch.embedding.tokens", "tokens", "Approximate tokens sent for embedding");
    public static readonly Histogram<double> StageDuration =
        Meter.CreateHistogram<double>("aidocsearch.stage.duration", "ms", "Duration of pipeline/query stages");
    public static readonly Counter<long> ChatTokens =
        Meter.CreateCounter<long>("aidocsearch.chat.tokens", "tokens", "Chat completion tokens (input/output)");

    // Records the elapsed time of a stage as a metric and an activity.
    /// <summary>Times a stage; dispose the returned scope (use in a using) to record the duration.</summary>
    public static StageScope Stage(string stage) => new(stage);

    /// <summary>Disposable timer that starts an activity and records its elapsed milliseconds tagged with the stage name.</summary>
    public readonly struct StageScope : IDisposable
    {
        private readonly string _stage;
        private readonly long _start;
        private readonly Activity? _activity;

        /// <summary>Starts timing and an activity named <paramref name="stage"/>.</summary>
        public StageScope(string stage)
        {
            _stage = stage;
            _start = Stopwatch.GetTimestamp();
            _activity = ActivitySource.StartActivity(stage);
        }

        /// <summary>Records the duration metric and ends the activity.</summary>
        public void Dispose()
        {
            StageDuration.Record(Stopwatch.GetElapsedTime(_start).TotalMilliseconds, new KeyValuePair<string, object?>("stage", _stage));
            _activity?.Dispose();
        }
    }
}