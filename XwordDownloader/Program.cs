using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.ApplicationInsights;
using XwordDownloader;

#if DEBUG

await new NewYorkTimes().DownloadPuzzle();
await new WaPoSunday().DownloadPuzzle();
await new WallStreetJournalContest().DownloadPuzzle();

#else

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureServices(services => {
        services.AddApplicationInsightsTelemetryWorkerService();
        services.ConfigureFunctionsApplicationInsights();
    })
    .ConfigureLogging(logging => logging.AddFilter<ApplicationInsightsLoggerProvider>(
        typeof(NewYorkTimes).FullName, LogLevel.Information))
    .Build();

host.Run();

#endif
