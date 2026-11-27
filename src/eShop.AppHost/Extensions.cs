using Aspire.Hosting.Dotnet;
using Aspire.Hosting.Eventing;
using Aspire.Hosting.DevTunnels;
using Aspire.Hosting.Foundry;
using Aspire.Hosting.Lifecycle;
using Aspire.Hosting.Maui;
using Aspire.Hosting.Yarp;
using Aspire.Hosting.Yarp.Transforms;
using Microsoft.Extensions.Configuration;
using System.Net;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;

namespace eShop.AppHost;

internal static class Extensions
{
    public static bool IsFoundryEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["UseFoundry"], out var useFoundry) && useFoundry;

    public static bool IsMauiAppsEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration["UseMauiApps"], out var useMauiApps) && useMauiApps;

    /// <summary>
    /// Groups the MAUI project's platform resources under a single entry in the dashboard.
    /// </summary>
    /// <remarks>
    /// The MAUI project resource is intentionally not part of the app model, so the dashboard can't show it.
    /// The platform resources already name it as their parent, so a visible stand-in with the same name groups them.
    /// Call this after adding the platform resources: WithOtlpDevTunnel adds a dev tunnel with the project's name instead.
    /// The dashboard matches parents by instance name, which for the tunnel has a random suffix (maui-native-abcdefgh),
    /// so the platform resources are pointed at the tunnel's instance once it's known.
    /// </remarks>
    public static IResourceBuilder<MauiProjectResource> WithDashboardGroup(this IResourceBuilder<MauiProjectResource> builder)
    {
        var project = builder.Resource;
        var appBuilder = builder.ApplicationBuilder;
        if (appBuilder.Resources.Any(r => string.Equals(r.Name, project.Name, StringComparison.OrdinalIgnoreCase)))
        {
            var platforms = appBuilder.Resources
                .OfType<IResourceWithParent<MauiProjectResource>>()
                .Where(r => r.Parent == project)
                .ToList();

            foreach (var platform in platforms)
            {
                appBuilder.CreateResourceBuilder(platform).OnInitializeResource(async (resource, e, ct) =>
                {
                    var group = await e.Notifications.WaitForResourceAsync(project.Name, _ => true, ct);
                    await e.Notifications.PublishUpdateAsync(resource, s => s with
                    {
                        Properties = [.. s.Properties.Where(p => p.Name != "resource.parentName"), new("resource.parentName", group.ResourceId)]
                    });
                });
            }

            return builder;
        }

        builder.ApplicationBuilder.AddResource(new MauiAppGroupResource(project.Name))
            .WithInitialState(new CustomResourceSnapshot
            {
                ResourceType = "MAUI",
                Properties = [new(CustomResourceKnownProperties.Source, Path.GetFileName(project.ProjectPath))]
            })
            .ExcludeFromManifest();

        return builder;
    }

    private sealed class MauiAppGroupResource(string name) : Resource(name);

    /// <summary>
    /// Adds a dev tunnel that exposes the services the mobile ClientApp calls.
    /// </summary>
    /// <remarks>
    /// The iOS Simulator and Android devices can't reach the host's localhost, so they reach the services through this tunnel.
    /// </remarks>
    public static IResourceBuilder<DevTunnelResource> AddMobileDevTunnel(this IDistributedApplicationBuilder builder,
        [ResourceName] string name,
        IResourceBuilder<YarpResource> mobileBff,
        IResourceBuilder<DotnetProjectResource> identityApi,
        IResourceBuilder<DotnetProjectResource> basketApi,
        IResourceBuilder<DotnetProjectResource> orderingApi)
    {
        // The tunnel serves HTTPS publicly, so it targets the HTTP endpoints and devices never see the local dev certificate.
        var tunnel = builder.AddDevTunnel(name)
            .WithAnonymousAccess()
            .WithReference(mobileBff.GetEndpoint("http"))
            .WithReference(identityApi.GetEndpoint("http"));

        // Tokens issued through the tunnel carry the tunnel URL as their issuer.
        var tunneledIdentityUrl = tunnel.GetEndpoint(identityApi.GetEndpoint("http"));
        identityApi.WithEnvironment("ForwardedHeaders__ForwardHost", "true");
        basketApi.WithEnvironment("Identity__ValidIssuers__0", tunneledIdentityUrl);
        orderingApi.WithEnvironment("Identity__ValidIssuers__0", tunneledIdentityUrl);

        return tunnel;
    }

    /// <summary>
    /// Adds a hook to set the ASPNETCORE_FORWARDEDHEADERS_ENABLED environment variable to true for all projects in the application.
    /// </summary>
    public static IDistributedApplicationBuilder AddForwardedHeaders(this IDistributedApplicationBuilder builder)
    {
        builder.Services.TryAddEventingSubscriber<AddForwardHeadersSubscriber>();
        return builder;
    }

    private class AddForwardHeadersSubscriber : IDistributedApplicationEventingSubscriber
    {
        public Task SubscribeAsync(IDistributedApplicationEventing eventing, DistributedApplicationExecutionContext executionContext, CancellationToken cancellationToken)
        {
            eventing.Subscribe<BeforeStartEvent>((@event, ct) =>
            {
                foreach (var p in @event.Model.Resources.OfType<DotnetProjectResource>())
                {
                    p.Annotations.Add(new EnvironmentCallbackAnnotation(context =>
                    {
                        context.EnvironmentVariables["ASPNETCORE_FORWARDEDHEADERS_ENABLED"] = "true";
                    }));
                }

                return Task.CompletedTask;
            });

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Configures eShop projects to use Microsoft Foundry for text embedding and chat.
    /// </summary>
    public static IDistributedApplicationBuilder AddFoundry(this IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> catalogApi,
        IResourceBuilder<DotnetProjectResource> webApp)
    {
        var foundry = builder.AddFoundry("foundry");
        var chat = foundry.AddDeployment("chatModel", "gpt-4.1-mini", "2025-04-14", "OpenAI")
            .WithProperties(d =>
            {
                d.SkuName = "GlobalStandard";
                d.SkuCapacity = 50;
            });
        var textEmbedding = foundry.AddDeployment("textEmbeddingModel", "text-embedding-3-small", "1", "OpenAI")
            .WithProperties(d =>
            {
                d.SkuCapacity = 20; // 20k tokens per minute are needed to seed the initial embeddings
            });

        catalogApi.WithReference(textEmbedding).WaitFor(textEmbedding);
        webApp.WithReference(chat).WaitFor(chat);

        return builder;
    }

    /// <summary>
    /// Configures eShop projects to use Ollama for text embedding and chat.
    /// </summary>
    public static IDistributedApplicationBuilder AddOllama(this IDistributedApplicationBuilder builder,
        IResourceBuilder<DotnetProjectResource> catalogApi,
        IResourceBuilder<DotnetProjectResource> webApp)
    {
        var ollama = builder.AddOllama("ollama")
            .WithDataVolume()
            .WithGPUSupport()
            .WithOpenWebUI();
        var embeddings = ollama.AddModel("embedding", "all-minilm");
        var chat = ollama.AddModel("chat", "llama3.1");

        catalogApi.WithReference(embeddings)
            .WithEnvironment("OllamaEnabled", "true")
            .WaitFor(embeddings);
        webApp.WithReference(chat)
            .WithEnvironment("OllamaEnabled", "true")
            .WaitFor(chat);

        return builder;
    }

    public static IResourceBuilder<YarpResource> ConfigureMobileBffRoutes(this IResourceBuilder<YarpResource> builder,
        IResourceBuilder<DotnetProjectResource> catalogApi,
        IResourceBuilder<DotnetProjectResource> orderingApi,
        IResourceBuilder<DotnetProjectResource> identityApi,
        IResourceBuilder<DotnetProjectResource> basketApi)
    {
        return builder.WithConfiguration(yarp =>
        {
            var catalogCluster = yarp.AddCluster(catalogApi);

            yarp.AddRoute("/catalog-api/api/catalog/items", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/by", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/{id}", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/by/{name}", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/withsemanticrelevance/{text}", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/withsemanticrelevance", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/type/{typeId}/brand/{brandId?}", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/type/all/brand/{brandId?}", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/catalogTypes", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/catalogBrands", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            yarp.AddRoute("/catalog-api/api/catalog/items/{id}/pic", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }])
                .WithTransformPathRemovePrefix("/catalog-api");

            // Generic catalog catch-all route
            yarp.AddRoute("/api/catalog/{*any}", catalogCluster)
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1", "2.0"], Mode = QueryParameterMatchMode.Exact }]);

            // Ordering routes
            yarp.AddRoute("/api/orders/{*any}", orderingApi.GetEndpoint("http"))
                .WithMatchRouteQueryParameter([new() { Name = "api-version", Values = ["1.0", "1"], Mode = QueryParameterMatchMode.Exact }]);

            // Identity routes
            yarp.AddRoute("/identity/{*any}", identityApi.GetEndpoint("http"))
                .WithTransformPathRemovePrefix("/identity");

            // Basket is a gRPC service that only accepts HTTP/2. Mobile clients send gRPC-Web, which also works over
            // HTTP/1.1 (dev tunnels forward requests over HTTP/1.1), and the proxy forwards it to Basket over HTTP/2.
            var basketCluster = yarp.AddCluster(basketApi)
                .WithForwarderRequestConfig(new ForwarderRequestConfig
                {
                    Version = HttpVersion.Version20,
                    VersionPolicy = HttpVersionPolicy.RequestVersionExact
                });

            yarp.AddRoute("/BasketApi.Basket/{*any}", basketCluster);
        });
    }
}
