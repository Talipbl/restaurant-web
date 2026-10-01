using Restaurant.BranchBox.Bootstrapper;
using System.Runtime.Versioning;

var rootPath = BootstrapperArguments.GetRequiredValue(args, "--root");
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "Restaurant BranchBox");
if (OperatingSystem.IsWindows())
{
    AddWindowsEventLog(builder);
}
builder.Services.AddSingleton(new BootstrapperOptions(Path.GetFullPath(rootPath)));
builder.Services.AddSingleton<BranchBoxStartupGuard>();
builder.Services.AddHostedService<BranchBoxProcessWorker>();

await builder.Build().RunAsync();

[SupportedOSPlatform("windows")]
static void AddWindowsEventLog(HostApplicationBuilder builder)
{
    builder.Logging.AddEventLog(settings => settings.SourceName = "Restaurant BranchBox");
}
