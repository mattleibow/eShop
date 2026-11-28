using ClientApp.UnitTests.Mocks;
using CommunityToolkit.Mvvm.Messaging;
using eShop.ClientApp.Messages;
using eShop.ClientApp.Models.Catalog;
using eShop.ClientApp.Services.Identity;

namespace ClientApp.UnitTests.ViewModels;

[TestClass]
public class CatalogItemViewModelTests
{
    private readonly INavigationService _navigationService;
    private readonly IAppEnvironmentService _appEnvironmentService;
    private readonly IIdentityService _identityService;

    public CatalogItemViewModelTests()
    {
        _navigationService = new MockNavigationService();
        var mockCatalogService = new CatalogMockService();
        var mockOrderService = new OrderMockService();
        var mockIdentityService = new IdentityMockService();
        _identityService = mockIdentityService;
        var mockBasketService = new BasketMockService();

        _appEnvironmentService =
            new AppEnvironmentService(
                mockBasketService, mockBasketService,
                mockCatalogService, mockCatalogService,
                mockOrderService, mockOrderService,
                mockIdentityService, mockIdentityService);

        _appEnvironmentService.UpdateDependencies(true);
    }

    [TestMethod]
    public void AddCatalogItemCommandIsNotNullTest()
    {
        var CatalogItemViewModel = new CatalogItemViewModel(_appEnvironmentService, _navigationService, new MockDialogService());
        Assert.IsNotNull(CatalogItemViewModel.AddCatalogItemCommand);
    }
    
    [TestMethod]
    public async Task AddCatalogItemCommandSendsAddProductMessageTest()
    {
        bool messageReceived = false;
        await _identityService.SignInAsync();

        var catalogItemViewModel = new CatalogItemViewModel(_appEnvironmentService, _navigationService, new MockDialogService());

        catalogItemViewModel.CatalogItem = new CatalogItem {Id = 123, Name = "test", Price = 1.23m,};
        
        WeakReferenceMessenger.Default
            .Register<CatalogItemViewModelTests, ProductCountChangedMessage>(
                this,
                (_, message) =>
                {
                    messageReceived = true;
                });
        
        await catalogItemViewModel.AddCatalogItemCommand.ExecuteUntilComplete();

        Assert.IsTrue(messageReceived);
    }

    [TestMethod]
    public async Task AddCatalogItemCommandAsGuestDoesNotAddProductTest()
    {
        bool messageReceived = false;

        var catalogItemViewModel = new CatalogItemViewModel(_appEnvironmentService, _navigationService, new MockDialogService());

        catalogItemViewModel.CatalogItem = new CatalogItem {Id = 123, Name = "test", Price = 1.23m,};

        WeakReferenceMessenger.Default
            .Register<CatalogItemViewModelTests, ProductCountChangedMessage>(
                this,
                (_, message) =>
                {
                    messageReceived = true;
                });

        await catalogItemViewModel.AddCatalogItemCommand.ExecuteUntilComplete();

        Assert.IsFalse(messageReceived);
    }

    [TestMethod]
    public async Task AddCatalogItemCommandAsGuestNavigatesToLoginWhenConfirmedTest()
    {
        var navigationService = new MockNavigationService();
        var catalogItemViewModel = new CatalogItemViewModel(
            _appEnvironmentService, navigationService, new MockDialogService { ConfirmResult = true });

        catalogItemViewModel.CatalogItem = new CatalogItem {Id = 123, Name = "test", Price = 1.23m,};

        await catalogItemViewModel.AddCatalogItemCommand.ExecuteUntilComplete();

        Assert.AreEqual("//Login", navigationService.LastRoute);
    }

}
