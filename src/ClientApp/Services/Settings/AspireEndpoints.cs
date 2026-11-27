namespace eShop.ClientApp.Services.Settings;

/// <summary>
/// Reads the service endpoints that the Aspire AppHost injects when it launches the app.
/// </summary>
public static class AspireEndpoints
{
    public static string MobileBff => Resolve("mobile-bff");

    public static string Identity => Resolve("identity-api");

    // The basket gRPC service is reached through the mobile BFF.
    public static string Basket => MobileBff;

    public static bool IsConfigured => MobileBff is not null;

    // Android receives the variable names upper-cased, so match them case-insensitively.
    private static string Resolve(string serviceName) =>
        Normalize(GetVariable($"services__{serviceName}__https__0") ?? GetVariable($"services__{serviceName}__http__0"));

    // Dev tunnel URLs include the default port (":443"), which wouldn't match the issuer Identity reports.
    private static string Normalize(string url) =>
        url is null ? null : new Uri(url).GetLeftPart(UriPartial.Authority);

    private static string GetVariable(string name) =>
        Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .Where(e => string.Equals((string)e.Key, name, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Value as string)
            .FirstOrDefault(v => !string.IsNullOrEmpty(v));
}
