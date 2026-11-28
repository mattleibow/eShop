namespace ClientApp.UnitTests.Mocks;

public class MockNavigationService : INavigationService
{
    public Task InitializeAsync()
    {
        return Task.CompletedTask;
    }

    public string? LastRoute { get; private set; }

    public Task NavigateToAsync(string route, IDictionary<string, object>? routeParameters = null)
    {
        LastRoute = route;
        return Task.CompletedTask;
    }

    public Task PopAsync()
    {
        return Task.CompletedTask;
    }
}

