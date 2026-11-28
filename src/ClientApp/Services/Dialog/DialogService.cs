namespace eShop.ClientApp.Services;

public class DialogService : IDialogService
{
    public Task ShowAlertAsync(string message, string title, string buttonLabel)
    {
        return AppShell.Current.DisplayAlertAsync(title, message, buttonLabel);
    }

    public Task<bool> ShowConfirmAsync(string message, string title, string acceptLabel, string cancelLabel)
    {
        return AppShell.Current.DisplayAlertAsync(title, message, acceptLabel, cancelLabel);
    }
}
