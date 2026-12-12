using CommunityToolkit.Mvvm.ComponentModel;

namespace IAConector.Desktop.Services;

public sealed class ConfirmRequest {

    private readonly TaskCompletionSource<bool> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConfirmRequest(string title, string message, string confirmText, bool isDestructive = false, string cancelText = "Cancelar") {
        Title = title;
        Message = message;
        ConfirmText = confirmText;
        IsDestructive = isDestructive;
        CancelText = cancelText;
    }

    public string Title { get; }

    public string Message { get; }

    public string ConfirmText { get; }

    public string CancelText { get; }

    public bool IsDestructive { get; }

    public Task<bool> Result => _result.Task;

    public void Complete(bool confirmed) {
        _result.TrySetResult(confirmed);
    }
}

public interface IDialogService {
    Task<bool> ConfirmAsync(ConfirmRequest request);
}

public sealed partial class DialogService : ObservableObject, IDialogService {

    [ObservableProperty]
    public partial ConfirmRequest? Current { get; private set; }

    public async Task<bool> ConfirmAsync(ConfirmRequest request) {
        Current?.Complete(false);
        Current = request;
        try {
            return await request.Result;
        } finally {
            if(Current == request) {
                Current = null;
            }
        }
    }
}
