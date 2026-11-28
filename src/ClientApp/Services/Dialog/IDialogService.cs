namespace eShop.ClientApp.Services;

public interface IDialogService
{
    Task ShowAlertAsync(string message, string title, string buttonLabel);

    Task<bool> ShowConfirmAsync(string message, string title, string acceptLabel, string cancelLabel);
}
