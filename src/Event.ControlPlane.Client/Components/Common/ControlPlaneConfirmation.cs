// ABOUTME: Opens the standard typed confirmation dialog with one bounded options preset.
// ABOUTME: Centralizes confirmation semantics while leaving mutation authority to HAL-gated callers.

using MudBlazor;

namespace Event.ControlPlane.Client.Components.Common;

public static class ControlPlaneConfirmation
{
    private static readonly DialogOptions Options = new()
    {
        MaxWidth = MaxWidth.Small,
        FullWidth = true,
        CloseOnEscapeKey = true,
        BackdropClick = false,
        Position = DialogPosition.Center
    };

    public static async Task<bool> ShowAsync(
        IDialogService dialogs,
        string title,
        string description,
        string requiredPhrase,
        string confirmLabel,
        Color confirmColor = Color.Error)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        if (string.IsNullOrWhiteSpace(requiredPhrase) || requiredPhrase.Length > 320)
        {
            return false;
        }

        var parameters = new DialogParameters
        {
            [nameof(ControlPlaneTypedConfirmationDialog.Description)] = description,
            [nameof(ControlPlaneTypedConfirmationDialog.RequiredPhrase)] = requiredPhrase,
            [nameof(ControlPlaneTypedConfirmationDialog.ConfirmLabel)] = confirmLabel,
            [nameof(ControlPlaneTypedConfirmationDialog.ConfirmColor)] = confirmColor
        };
        var dialog = await dialogs.ShowAsync<ControlPlaneTypedConfirmationDialog>(
            title,
            parameters,
            Options);
        var result = await dialog.Result;
        return result is { Canceled: false };
    }
}
