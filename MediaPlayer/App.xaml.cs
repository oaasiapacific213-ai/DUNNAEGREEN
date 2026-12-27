using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using DunnaePlayer.Services;
using DunnaePlayer.ViewModels;

namespace DunnaePlayer;

public partial class App : Application
{
    private bool _showingError;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) => args.SetObserved();

        ClearSubtitleCache();

        var dialogs = new WpfDialogService();
        var viewModel = new MainViewModel(new ConfigService(AppPaths.ConfigFile), dialogs, new WpfDispatcher(Dispatcher));
        var window = new MainWindow(viewModel, e.Args);
        dialogs.Owner = window;
        MainWindow = window;
        window.Show();
    }

    /// <summary>Extract the embedded LibVLC binaries and start the engine.</summary>
    public static VlcMediaEngine CreateEngine()
    {
        var assembly = typeof(App).Assembly;
        var version = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "LibVlcPackageVersion")?.Value ?? "current";

        var directory = LibVlcExtractor.EnsureExtracted(
            () => assembly.GetManifestResourceStream("libvlc.zip"),
            AppPaths.LibVlcRoot,
            version);
        return new VlcMediaEngine(directory);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (MainWindow?.DataContext is MainViewModel viewModel)
            viewModel.StatusMessage = $"오류가 발생했습니다: {e.Exception.Message}";

        if (_showingError) return;
        _showingError = true;
        try
        {
            MessageBox.Show("예기치 않은 오류가 발생했습니다.\n\n" + e.Exception.Message,
                "둔내 미디어 플레이어", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _showingError = false;
        }
    }

    private static void ClearSubtitleCache()
    {
        try
        {
            if (Directory.Exists(AppPaths.SubtitleCache)) Directory.Delete(AppPaths.SubtitleCache, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
