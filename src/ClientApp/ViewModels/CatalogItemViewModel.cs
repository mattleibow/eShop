using CommunityToolkit.Mvvm.Messaging;
using eShop.ClientApp.Messages;
using eShop.ClientApp.Models.Basket;
using eShop.ClientApp.Models.Catalog;
using eShop.ClientApp.Services;
using eShop.ClientApp.Services.AppEnvironment;
using eShop.ClientApp.ViewModels.Base;

namespace eShop.ClientApp.ViewModels;

public partial class CatalogItemViewModel : ViewModelBase
{
    private readonly IAppEnvironmentService _appEnvironmentService;
    private readonly IDialogService _dialogService;

    [ObservableProperty] public partial CatalogItem CatalogItem { get; set; }

    public CatalogItemViewModel(IAppEnvironmentService appEnvironmentService, INavigationService navigationService,
        IDialogService dialogService) :
        base(navigationService)
    {
        _appEnvironmentService = appEnvironmentService;
        _dialogService = dialogService;
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);

        CatalogItem = query.ValueAs<CatalogItem>("CatalogItem");
    }

    [RelayCommand]
    private async Task AddCatalogItemAsync()
    {
        if (CatalogItem is null)
        {
            return;
        }

        // The basket belongs to a user, so a guest has nowhere to save it.
        if (string.IsNullOrEmpty(await _appEnvironmentService.IdentityService.GetAuthTokenAsync()))
        {
            if (await _dialogService.ShowConfirmAsync("Log in to add items to your basket.", "Log in required", "Log in", "Not now"))
            {
                await NavigationService.NavigateToAsync("//Login");
            }

            return;
        }

        var basket = await _appEnvironmentService.BasketService.GetBasketAsync();
        if (basket is not null)
        {
            basket.AddItemToBasket(
                new BasketItem
                {
                    ProductId = CatalogItem.Id,
                    ProductName = CatalogItem.Name,
                    PictureUrl = CatalogItem.PictureUri,
                    UnitPrice = CatalogItem.Price,
                    Quantity = 1
                });

            var basketUpdate = await _appEnvironmentService.BasketService.UpdateBasketAsync(basket);

            WeakReferenceMessenger.Default
                .Send(new ProductCountChangedMessage(basketUpdate.ItemCount));

            await NavigationService.PopAsync();
        }
    }

    [RelayCommand]
    private async Task DismissAsync()
    {
        await NavigationService.PopAsync();
    }
}
