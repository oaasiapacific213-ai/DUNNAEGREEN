using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace DunnaePlayer.Services;

public sealed class WpfDialogService : IDialogService
{
    public Window? Owner { get; set; }

    public IReadOnlyList<string> PickMediaFiles()
    {
        var dialog = new OpenFileDialog { Title = "파일 열기", Filter = MediaFiles.DialogFilter(), Multiselect = true };
        return Show(dialog) ? dialog.FileNames : Array.Empty<string>();
    }

    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "폴더 열기" };
        return Show(dialog) ? dialog.FolderName : null;
    }

    public string? PickSubtitle()
    {
        var dialog = new OpenFileDialog { Title = "자막 열기", Filter = MediaFiles.SubtitleFilter() };
        return Show(dialog) ? dialog.FileName : null;
    }

    private bool Show(CommonDialog dialog)
    {
        var result = Owner is null ? dialog.ShowDialog() : dialog.ShowDialog(Owner);
        return result == true;
    }
}

public sealed class WpfDispatcher : IUiDispatcher
{
    private readonly Dispatcher _dispatcher;

    public WpfDispatcher(Dispatcher dispatcher) => _dispatcher = dispatcher;

    public void Post(Action action)
    {
        if (_dispatcher.HasShutdownStarted) return;
        _dispatcher.BeginInvoke(action, DispatcherPriority.Normal);
    }
}
