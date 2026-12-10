using AiDocSearch.Common.Options;
using AiDocSearch.Data;
using AiDocSearch.Ingestion;

namespace AiDocSearch.WorkerService;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.AddServiceDefaults();

        builder.Services.AddOptions<IngestionOptions>().BindConfiguration(IngestionOptions.SectionName);
        builder.Services.AddOptions<AzureOpenAIOptions>().BindConfiguration(AzureOpenAIOptions.SectionName);
        builder.Services.AddOptions<DocumentIntelligenceOptions>().BindConfiguration(DocumentIntelligenceOptions.SectionName);
        builder.Services.AddDataServices(builder.Configuration);
        builder.Services.AddIngestion();
        builder.Services.AddHostedService<IngestionWorker>();

        var host = builder.Build();
        host.Run();
    }
}