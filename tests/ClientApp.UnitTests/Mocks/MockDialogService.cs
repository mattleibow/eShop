namespace ClientApp.UnitTests.Mocks;

public class MockDialogService : IDialogService
{
    public Task ShowAlertAsync(string message, string title, string buttonLabel)
    {
        return Task.CompletedTask;
    }

    public bool ConfirmResult { get; set; }

    public Task<bool> ShowConfirmAsync(string message, string title, string acceptLabel, string cancelLabel)
    {
        return Task.FromResult(ConfirmResult);
    }
}

