using Microsoft.Extensions.Hosting.WindowsServices;
using Volo.Abp.Autofac;

namespace Restaurant.SiteController;

public class Program
{
    public static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Kutu, oturum açmış bir kullanıcı olmadan çalışmak zorundadır: şube bilgisayarı açıldığında
        // kimse giriş yapmasa bile mutfak yazıcısı ve API ayakta olmalı. Windows servisi olarak
        // koşmak bunun karşılığıdır; konsoldan çalıştırıldığında bu çağrı etkisizdir.
        builder.Host.UseWindowsService(options => options.ServiceName = "Restaurant Site Controller");
        builder.Host.UseAutofac();

        if (WindowsServiceHelpers.IsWindowsService())
        {
            builder.Logging.AddEventLog(settings => settings.SourceName = "Restaurant Site Controller");
        }

        await builder.AddApplicationAsync<SiteControllerModule>();

        var app = builder.Build();
        await app.InitializeApplicationAsync();
        await app.RunAsync();

        return 0;
    }
}
