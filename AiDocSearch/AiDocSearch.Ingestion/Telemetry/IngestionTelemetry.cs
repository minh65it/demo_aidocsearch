using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AiDocSearch.Ingestion.Telemetry;

public static class IngestionTelemetry
{
    public const string Name = "AiDocSearch";

    public static readonly ActivitySource ActivitySource = new(Name);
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
    public static StageScope Stage(string stage) => new(stage);

    public readonly struct StageScope : IDisposable
    {
        private readonly string _stage;
        private readonly long _start;
        private readonly Activity? _activity;

        public StageScope(string stage)
        {
            _stage = stage;
            _start = Stopwatch.GetTimestamp();
            _activity = ActivitySource.StartActivity(stage);
        }

        public void Dispose()
        {
            StageDuration.Record(Stopwatch.GetElapsedTime(_start).TotalMilliseconds, new KeyValuePair<string, object?>("stage", _stage));
            _activity?.Dispose();
        }
    }
}