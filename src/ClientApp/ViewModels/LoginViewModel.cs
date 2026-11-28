using CommunityToolkit.Mvvm.Messaging;
using eShop.ClientApp.Messages;
using eShop.ClientApp.Services;
using eShop.ClientApp.Services.AppEnvironment;
using eShop.ClientApp.Services.OpenUrl;
using eShop.ClientApp.Services.Settings;
using eShop.ClientApp.ViewModels.Base;
using Microsoft.Extensions.Logging;

namespace eShop.ClientApp.ViewModels;

public partial class LoginViewModel : ViewModelBase
{
    private readonly IAppEnvironmentService _appEnvironmentService;
    private readonly IDialogService _dialogService;
    private readonly ILogger<LoginViewModel> _logger;
    private readonly IOpenUrlService _openUrlService;
    private readonly ISettingsService _settingsService;

    public LoginViewModel(
        IOpenUrlService openUrlService, IAppEnvironmentService appEnvironmentService,
        INavigationService navigationService, ISettingsService settingsService,
        IDialogService dialogService, ILogger<LoginViewModel> logger)
        : base(navigationService)
    {
        _settingsService = settingsService;
        _openUrlService = openUrlService;
        _appEnvironmentService = appEnvironmentService;
        _dialogService = dialogService;
        _logger = logger;
    }

    public override async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);

        if (query.ValueAsBool("Logout"))
        {
            await PerformLogoutAsync();
        }
    }

    public override Task InitializeAsync()
    {
        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        await IsBusyFor(
            async () =>
            {
                bool loginSuccess;

                try
                {
                    loginSuccess = await _appEnvironmentService.IdentityService.SignInAsync();
                }
                catch (Exception ex)
                {
                    // For example, the identity service is unreachable or returns an invalid discovery document.
                    _logger.LogError(ex, "Error signing in");
                    await _dialogService.ShowAlertAsync($"Unable to sign in. {ex.Message}", "Sign in failed", "Ok");
                    return;
                }

                if (loginSuccess)
                {
                    await NavigationService.NavigateToAsync("//Main/Catalog");
                }
            });
    }

    [RelayCommand]
    private Task ContinueAsGuestAsync()
    {
        // Browsing the catalog doesn't need a user; the basket and orders stay empty until the user signs in.
        return NavigationService.NavigateToAsync("//Main/Catalog");
    }

    [RelayCommand]
    private Task RegisterAsync()
    {
        return _openUrlService.OpenUrl(_settingsService.RegistrationEndpoint);
    }

    [RelayCommand]
    private async Task PerformLogoutAsync()
    {
        await _appEnvironmentService.IdentityService.SignOutAsync();

        // The basket belongs to the user who signed out, so stop showing its item count.
        WeakReferenceMessenger.Default.Send(new ProductCountChangedMessage(0));

        _settingsService.UseFakeLocation = false;
    }

    [RelayCommand]
    private Task SettingsAsync()
    {
        return NavigationService.NavigateToAsync("Settings");
    }
}
