using Microsoft.AspNetCore.Components;
using ToolTrace.Api.Ui;

namespace ToolTrace.Api.Components.Forms;

/// <summary>
/// A page that is one form. It sends once at a time, says why something was refused, and leaves for the page of what it
/// has saved.
/// </summary>
public abstract class FormPage : ComponentBase
{
    [Inject]
    protected UiDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private ToastService Notify { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Why the last attempt was refused, or null.</summary>
    protected string? Error { get; set; }

    /// <summary>Whether it was refused because somebody else has saved in the meantime.</summary>
    protected bool IsStale { get; set; }

    protected bool Busy { get; private set; }

    /// <param name="send">Sends the form to its use case.</param>
    /// <param name="saved">The page to open afterwards and what to say there.</param>
    protected async Task SubmitAsync<T>(Func<Task<UiResult<T>>> send, Func<T, (string Page, string Message)> saved)
    {
        ArgumentNullException.ThrowIfNull(send);
        ArgumentNullException.ThrowIfNull(saved);
        if (Busy)
        {
            return;
        }

        Busy = true;
        try
        {
            UiResult<T> result = await send();
            (Error, IsStale) = (result.Error, result.IsStale);
            if (!result.Succeeded)
            {
                return;
            }

            if (result.Value is { } value)
            {
                (string page, string message) = saved(value);
                Notify.Success(message);
                Navigation.NavigateTo(page);
            }
            else
            {
                Error = ToastService.Gone;
            }
        }
        finally
        {
            Busy = false;
        }
    }
}
