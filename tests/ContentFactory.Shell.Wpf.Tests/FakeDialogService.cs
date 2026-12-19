using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.Tests;

internal sealed class FakeDialogService : IDialogService
{
    public bool ConfirmAnswer { get; set; } = true;

    public string? FileToPick { get; set; }

    public List<string> Confirmations { get; } = [];

    public List<string> Errors { get; } = [];

    public bool Confirm(string message)
    {
        Confirmations.Add(message);
        return ConfirmAnswer;
    }

    public void ShowError(string message) => Errors.Add(message);

    public string? PickTextFile() => FileToPick;
}
