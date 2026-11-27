using eShop.HybridApp.Services;
using Microsoft.Extensions.Logging;
#if DEBUG
using Microsoft.Maui.DevFlow.Agent;
using Microsoft.Maui.DevFlow.Blazor;
#endif

namespace eShop.HybridApp;

public static class MauiProgram
{
    // NOTE: Must have a trailing slash on base URLs to ensure the full BaseAddress URL is used to resolve relative URLs
    internal static string MobileBffHost = GetMobileBffHost();

    // Prefer the endpoint that the Aspire AppHost injects when it launches the app.
    private static string GetMobileBffHost()
    {
        var aspireEndpoint = GetVariable("services__mobile-bff__https__0") ?? GetVariable("services__mobile-bff__http__0");

        if (aspireEndpoint is not null)
        {
            return aspireEndpoint.TrimEnd('/') + "/";
        }

        return DeviceInfo.Platform == DevicePlatform.Android ? "http://10.0.2.2:11632/" : "http://localhost:11632/";
    }

    // Android receives the variable names upper-cased, so match them case-insensitively.
    private static string? GetVariable(string name) =>
        Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .Where(e => string.Equals((string)e.Key, name, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Value as string)
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));


    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
		builder.AddMauiDevFlowAgent();
		builder.AddMauiBlazorDevFlowTools();
#endif


        builder.Services.AddHttpClient<CatalogService>(o => o.BaseAddress = new(MobileBffHost));
        builder.Services.AddSingleton<WebAppComponents.Services.IProductImageUrlProvider, ProductImageUrlProvider>();

        return builder.Build();
    }
}
