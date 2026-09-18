using System.Runtime.Versioning;
using Restaurant.BranchBox.UpdateAgent;

// bkz. REST-331 Faz 3 - yetkili güncelleme servisi. Kurulum kökü argümandan gelir; diğer bütün
// yollar ondan türetilir, istek dosyasından yol okunmaz.
var rootPath = GetRequiredValue(args, "--root");
var options = new UpdateAgentOptions(rootPath)
{
    ServiceName = GetValue(args, "--service-name") ?? "Restaurant BranchBox",
    HealthUri = new Uri(GetValue(args, "--health-url") ?? "https://127.0.0.1:8443/health")
};

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(service => service.ServiceName = "Restaurant BranchBox UpdateAgent");
if (OperatingSystem.IsWindows())
{
    AddWindowsEventLog(builder);
}

builder.Services.AddSingleton(options);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IUpdaterRunner, ProcessUpdaterRunner>();
builder.Services.AddSingleton<UpdateAgentProcessor>();
builder.Services.AddHostedService<UpdateAgentWorker>();

await builder.Build().RunAsync();

static string GetRequiredValue(string[] args, string name) =>
    GetValue(args, name) ?? throw new ArgumentException($"{name} zorunludur.");

static string? GetValue(string[] args, string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

[SupportedOSPlatform("windows")]
static void AddWindowsEventLog(HostApplicationBuilder builder)
{
    builder.Logging.AddEventLog(settings => settings.SourceName = "Restaurant BranchBox UpdateAgent");
}
