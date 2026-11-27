using eShop.ClientApp.ViewModels.Base;
using Microsoft.Extensions.Logging;

namespace eShop.ClientApp.Views;

public abstract class ContentPageBase : ContentPage
{
    public ContentPageBase()
    {
        NavigationPage.SetBackButtonTitle(this, string.Empty);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (BindingContext is not IViewModelBase ivmb)
        {
            return;
        }

        try
        {
            await ivmb.InitializeAsyncCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            // An exception escaping an async void handler would terminate the app, so report it instead.
            Handler?.MauiContext?.Services.GetService<ILogger<ContentPageBase>>()?.LogError(ex, "Error initializing {Page}", GetType().Name);
            await DisplayAlertAsync("Something went wrong", ex.Message, "Ok");
        }
    }
}
