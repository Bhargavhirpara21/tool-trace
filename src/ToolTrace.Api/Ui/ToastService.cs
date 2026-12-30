namespace ToolTrace.Api.Ui;

/// <summary>A short message after an action.</summary>
public sealed record Toast(string Text, bool IsError);

/// <summary>
/// Carries toasts from the pages to the layout's toast area, per circuit. The area lives in the layout, so a message
/// raised just before a navigation is still shown.
/// </summary>
public sealed class ToastService
{
    public event Action<Toast>? Shown;

    public void Success(string text) => Show(new Toast(text, IsError: false));

    public void Error(string text) => Show(new Toast(text, IsError: true));

    public const string Gone = "It no longer exists.";

    /// <summary>
    /// Shows why an action was refused, or the success text; returns whether it succeeded. A handler that answers with
    /// nothing (null, or false) did not find the record.
    /// </summary>
    public bool Report<T>(UiResult<T> result, string success)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Error is { } error)
        {
            Error(error);
            return false;
        }

        if (result.Value is null || Equals(result.Value, false))
        {
            Error(Gone);
            return false;
        }

        Success(success);
        return true;
    }

    private void Show(Toast toast) => Shown?.Invoke(toast);
}
