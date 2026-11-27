using eShop.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddForwardedHeaders();
builder.AddAzureContainerAppEnvironment("aca");

var redis = builder.AddRedis("redis");
var rabbitMq = builder.AddRabbitMQ("eventbus")
    .WithLifetime(ContainerLifetime.Persistent);
var postgres = builder.AddPostgres("postgres")
    .WithImage("ankane/pgvector")
    .WithImageTag("latest")
    .WithLifetime(ContainerLifetime.Persistent);

var catalogDb = postgres.AddDatabase("catalogdb");
var identityDb = postgres.AddDatabase("identitydb");
var orderDb = postgres.AddDatabase("orderingdb");
var webhooksDb = postgres.AddDatabase("webhooksdb");

var launchProfileName = ShouldUseHttpForEndpoints() ? "http" : "https";

// Services
var identityApi = builder.AddDotnetProject("identity-api", "../Identity.API", o => o.LaunchProfileName = launchProfileName)
    .WithExternalHttpEndpoints()
    .WithReference(identityDb)
    .WithHttpHealthCheck("/health");

var identityEndpoint = identityApi.GetEndpoint(launchProfileName);
    
var basketApi = builder.AddDotnetProject("basket-api", "../Basket.API")
    .WithReference(redis)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithEnvironment("Identity__Url", identityEndpoint);
redis.WithParentRelationship(basketApi);

var catalogApi = builder.AddDotnetProject("catalog-api", "../Catalog.API")
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(catalogDb);

var orderingApi = builder.AddDotnetProject("ordering-api", "../Ordering.API")
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(orderDb).WaitFor(orderDb)
    .WithHttpHealthCheck("/health")
    .WithEnvironment("Identity__Url", identityEndpoint);

builder.AddDotnetProject("order-processor", "../OrderProcessor")
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(orderDb)
    .WaitFor(orderingApi); // wait for the orderingApi to be ready because that contains the EF migrations
    
builder.AddDotnetProject("payment-processor", "../PaymentProcessor")
    .WithReference(rabbitMq).WaitFor(rabbitMq);

var webHooksApi = builder.AddDotnetProject("webhooks-api", "../Webhooks.API")
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(webhooksDb)
    .WithEnvironment("Identity__Url", identityEndpoint);

// Reverse proxies
var mobileBff = builder.AddYarp("mobile-bff")
    .WithExternalHttpEndpoints()
    .ConfigureMobileBffRoutes(catalogApi, orderingApi, identityApi, basketApi);

// Set UseMauiApps=true to run the MAUI apps on Mac Catalyst, the iOS Simulator, an Android emulator and an attached Android device.
if (Extensions.IsMauiAppsEnabled(builder.Configuration))
{
    var mobileTunnel = builder.AddMobileDevTunnel("mobile-tunnel",
        mobileBff, identityApi, basketApi, orderingApi);

    // Optional: the UDID of the iOS Simulator to use. Without it, the booted simulator is used.
    // Use the "Choose simulator" command in the dashboard to switch simulators while the AppHost runs.
    var iOSSimulatorId = builder.Configuration["MauiApps:iOSSimulatorId"];

    // Native MAUI app: the full shopping experience (sign-in, catalog, basket and orders).
    var mauiNative = builder.AddMauiProject("maui-native", "../ClientApp/ClientApp.csproj");

    // Mac Catalyst runs on this machine, so it reaches the services on localhost.
    mauiNative.AddMacCatalystDevice()
        .WithReference(mobileBff)
        .WithReference(identityApi);

    // The iOS Simulator and Android devices reach the services, and send telemetry, through dev tunnels.
    mauiNative.AddiOSSimulator("maui-native-ios-simulator")
        .WithSimulatorPicker(iOSSimulatorId)
        .WithOtlpDevTunnel()
        .WithReference(mobileBff, mobileTunnel)
        .WithReference(identityApi, mobileTunnel);

    mauiNative.AddAndroidDevice()
        .WithOtlpDevTunnel()
        .WithReference(mobileBff, mobileTunnel)
        .WithReference(identityApi, mobileTunnel);

    mauiNative.AddAndroidEmulator()
        .WithOtlpDevTunnel()
        .WithReference(mobileBff, mobileTunnel)
        .WithReference(identityApi, mobileTunnel);

    // Blazor Hybrid MAUI app: browses the catalog with the web store's shared Razor components.
    var mauiHybrid = builder.AddMauiProject("maui-hybrid", "../HybridApp/HybridApp.csproj");

    mauiHybrid.AddMacCatalystDevice()
        .WithReference(mobileBff);

    mauiHybrid.AddiOSSimulator("maui-hybrid-ios-simulator")
        .WithSimulatorPicker(iOSSimulatorId)
        .WithOtlpDevTunnel()
        .WithReference(mobileBff, mobileTunnel);

    mauiHybrid.AddAndroidDevice()
        .WithOtlpDevTunnel()
        .WithReference(mobileBff, mobileTunnel);

    mauiHybrid.AddAndroidEmulator()
        .WithOtlpDevTunnel()
        .WithReference(mobileBff, mobileTunnel);

    // Show each app's platform targets together in the dashboard.
    mauiNative.WithDashboardGroup();
    mauiHybrid.WithDashboardGroup();
}

// Apps
var webhooksClient = builder.AddDotnetProject("webhooksclient", "../WebhookClient", o => o.LaunchProfileName = launchProfileName)
    .WithReference(webHooksApi)
    .WithEnvironment("IdentityUrl", identityEndpoint);

var webApp = builder.AddDotnetProject("webapp", "../WebApp", o => o.LaunchProfileName = launchProfileName)
    .WithExternalHttpEndpoints()
    .WithUrls(c => c.Urls.ForEach(u => u.DisplayText = $"Online Store ({u.Endpoint?.EndpointName})"))
    .WithReference(basketApi)
    .WithReference(catalogApi)
    .WithReference(orderingApi)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WaitFor(identityApi)
    .WithEnvironment("IdentityUrl", identityEndpoint);

// Set UseFoundry=true to provision Microsoft Foundry for chat and embeddings.
bool useFoundry = Extensions.IsFoundryEnabled(builder.Configuration);
if (useFoundry)
{
    builder.AddFoundry(catalogApi, webApp);
}

bool useOllama = false;
if (useOllama)
{
    builder.AddOllama(catalogApi, webApp);
}

// Wire up the callback urls (self referencing)
webApp.WithEnvironment("CallBackUrl", webApp.GetEndpoint(launchProfileName));
webhooksClient.WithEnvironment("CallBackUrl", webhooksClient.GetEndpoint(launchProfileName));

// Identity has a reference to all of the apps for callback urls, this is a cyclic reference
identityApi.WithEnvironment("BasketApiClient", basketApi.GetEndpoint("http"))
           .WithEnvironment("OrderingApiClient", orderingApi.GetEndpoint("http"))
           .WithEnvironment("WebhooksApiClient", webHooksApi.GetEndpoint("http"))
           .WithEnvironment("WebhooksWebClient", webhooksClient.GetEndpoint(launchProfileName))
           .WithEnvironment("WebAppClient", webApp.GetEndpoint(launchProfileName));

builder.Build().Run();

// For test use only.
// Looks for an environment variable that forces the use of HTTP for all the endpoints. We
// are doing this for ease of running the Playwright tests in CI.
static bool ShouldUseHttpForEndpoints()
{
    const string EnvVarName = "ESHOP_USE_HTTP_ENDPOINTS";
    var envValue = Environment.GetEnvironmentVariable(EnvVarName);

    // Attempt to parse the environment variable value; return true if it's exactly "1".
    return int.TryParse(envValue, out int result) && result == 1;
}
