using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DunnaePlayer.Models;
using DunnaePlayer.Services;
using DunnaePlayer.ViewModels;

namespace DunnaePlayer;

public partial class MainWindow : Window
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(2);

    private readonly MainViewModel _viewModel;
    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _idleTimer;
    private readonly string[] _startupFiles;

    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private DateTime _lastActivity = DateTime.UtcNow;
    private Point _lastCursor;
    private bool _closed;
    private bool _compactControls;
    private Window? _overlayWindow;

    public MainWindow(MainViewModel viewModel, string[] startupFiles)
    {
        _viewModel = viewModel;
        _startupFiles = startupFiles;
        InitializeComponent();
        DataContext = viewModel;
        VideoOverlay.DataContext = viewModel;

        RestorePlacement(viewModel.Config.Window);

        Timeline.SeekStarted += (_, _) => _viewModel.BeginSeek();
        Timeline.SeekRequested += (_, ms) => _viewModel.SeekTo(ms);
        Timeline.SeekCompleted += (_, _) => _viewModel.EndSeek();

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _tickTimer.Tick += (_, _) => _viewModel.Tick();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _saveTimer.Tick += (_, _) => SaveState();
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _idleTimer.Tick += (_, _) => CheckIdle();

        SourceInitialized += (_, _) => ApplyWindows11Chrome();
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        _tickTimer.Start();
        _saveTimer.Start();

        VlcMediaEngine? engine = null;
        try
        {
            engine = await Task.Run(App.CreateEngine);
        }
        catch (Exception ex)
        {
            _viewModel.ReportEngineFailure(ex);
            return;
        }

        if (_closed)
        {
            engine.Dispose();
            return;
        }

        VideoView.MediaPlayer = engine.Player;
        _viewModel.AttachEngine(engine);
        _viewModel.SetViewSize(VideoView.ActualWidth, VideoView.ActualHeight);

        if (_startupFiles.Length > 0) _viewModel.AddFiles(_startupFiles, playNow: true, allowUnknown: true);
        else _viewModel.RestoreSession();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _closed = true;
        _tickTimer.Stop();
        _saveTimer.Stop();
        _idleTimer.Stop();
        SaveState();

        // Detach the native surface before releasing the player.
        VideoView.MediaPlayer = null;
        _viewModel.Dispose();
    }

    private void SaveState()
    {
        var placement = _viewModel.Config.Window;
        var bounds = RestoreBounds;
        if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0)
        {
            placement.Left = bounds.Left;
            placement.Top = bounds.Top;
            placement.Width = bounds.Width;
            placement.Height = bounds.Height;
        }
        var state = _viewModel.IsFullscreen ? _stateBeforeFullscreen : WindowState;
        placement.Maximized = state == WindowState.Maximized;
        _viewModel.SaveConfig();
    }

    private void RestorePlacement(WindowPlacement placement)
    {
        Width = Math.Max(MinWidth, placement.Width);
        Height = Math.Max(MinHeight, placement.Height);
        if (placement.Left is double left && placement.Top is double top &&
            left >= SystemParameters.VirtualScreenLeft - 50 &&
            top >= SystemParameters.VirtualScreenTop - 50 &&
            left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100 &&
            top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
        if (placement.Maximized) WindowState = WindowState.Maximized;
    }

    // ------------------------------------------------------------ overlay

    private void OnOverlayLoaded(object sender, RoutedEventArgs e)
    {
        var overlayWindow = GetWindow(VideoOverlay);
        if (overlayWindow is null || ReferenceEquals(overlayWindow, this) || ReferenceEquals(overlayWindow, _overlayWindow))
            return;

        _overlayWindow = overlayWindow;
        overlayWindow.AllowDrop = true;
        overlayWindow.PreviewKeyDown += OnPreviewKeyDown;
        overlayWindow.DragOver += OnDragOver;
        overlayWindow.Drop += OnDrop;
        overlayWindow.MouseMove += OnPointerActivity;
        // Keep keyboard focus on the main window when the overlay is clicked.
        var hwnd = new WindowInteropHelper(overlayWindow).EnsureHandle();
        var style = GetWindowLongPtr(hwnd, GwlExStyle).ToInt64();
        SetWindowLongPtr(hwnd, GwlExStyle, new IntPtr(style | WsExNoActivate));
        overlayWindow.Activated += (_, _) => Dispatcher.BeginInvoke(() => { if (!_closed) Activate(); });
    }

    private void OnOverlayPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsActive) Activate();
    }

    private void OnOverlayMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && FindAncestor<Button>(e.OriginalSource as DependencyObject) is null)
        {
            _viewModel.ToggleFullscreenCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnVideoSizeChanged(object sender, SizeChangedEventArgs e) =>
        _viewModel.SetViewSize(e.NewSize.Width, e.NewSize.Height);

    // ------------------------------------------------------------ input

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (SpeedBox.IsDropDownOpen || AspectBox.IsDropDownOpen) return;

        var modifiers = Keyboard.Modifiers;
        var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;

        if (modifiers == ModifierKeys.Control && key == Key.O)
        {
            _viewModel.OpenFileCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
        var seek = modifiers == ModifierKeys.Shift ? 10_000 : 5_000;

        switch (key)
        {
            case Key.Space: _viewModel.TogglePlayCommand.Execute(null); break;
            case Key.M: _viewModel.ToggleMuteCommand.Execute(null); break;
            case Key.F:
            case Key.F11:
            case Key.Enter: _viewModel.ToggleFullscreenCommand.Execute(null); break;
            case Key.Escape when _viewModel.IsFullscreen: _viewModel.IsFullscreen = false; break;
            case Key.Left: _viewModel.SeekRelative(-seek); break;
            case Key.Right: _viewModel.SeekRelative(seek); break;
            case Key.Up: _viewModel.AdjustVolume(5); break;
            case Key.Down: _viewModel.AdjustVolume(-5); break;
            case Key.Delete: _viewModel.RemoveItemCommand.Execute(null); break;
            default: return;
        }
        e.Handled = true;
    }

    private void OnVolumeWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta == 0) return;
        _viewModel.AdjustVolume(e.Delta > 0 ? 5 : -5);
        e.Handled = true;
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            // Defer so the drag source (Explorer) is released immediately.
            Dispatcher.BeginInvoke(() => _viewModel.DropFiles(files));
        }
    }

    private void OnPlaylistItemClick(object sender, MouseButtonEventArgs e)
    {
        if (FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null) return;
        if (sender is FrameworkElement { DataContext: PlaylistItem item })
        {
            _viewModel.PlayPlaylistItemCommand.Execute(item);
            e.Handled = true;
        }
    }

    private void OnSubtitleRightClick(object sender, MouseButtonEventArgs e)
    {
        _viewModel.OpenSubtitleCommand.Execute(null);
        e.Handled = true;
    }

    private void OnOpenRightClick(object sender, MouseButtonEventArgs e)
    {
        _viewModel.OpenFolderCommand.Execute(null);
        e.Handled = true;
    }

    private static T? FindAncestor<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T match) return match;
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    // ------------------------------------------------------------ fullscreen

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsFullscreen)) ApplyFullscreen(_viewModel.IsFullscreen);
    }

    private void ApplyFullscreen(bool fullscreen)
    {
        if (fullscreen)
        {
            _stateBeforeFullscreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            // Toggling through Normal makes Windows cover the taskbar.
            WindowState = WindowState.Normal;
            WindowState = WindowState.Maximized;
            _lastActivity = DateTime.UtcNow;
            _lastCursor = CursorPosition();
            _idleTimer.Start();
        }
        else
        {
            _idleTimer.Stop();
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = _stateBeforeFullscreen;
            SetCursorHidden(false);
        }
    }

    private void OnPointerActivity(object sender, MouseEventArgs e) => NoteActivity();

    private void NoteActivity()
    {
        if (!_viewModel.IsFullscreen) return;
        var position = CursorPosition();
        // Layout changes can raise MouseMove without the pointer actually moving.
        if ((position - _lastCursor).LengthSquared < 4) return;
        _lastCursor = position;
        _lastActivity = DateTime.UtcNow;
        _viewModel.AreControlsVisible = true;
        SetCursorHidden(false);
    }

    private void CheckIdle()
    {
        if (!_viewModel.IsFullscreen) return;
        NoteActivity();

        var busy = Timeline.IsDragging || SpeedBox.IsDropDownOpen || AspectBox.IsDropDownOpen ||
                   (ControlBar.IsVisible && ControlBar.IsMouseOver);
        if (busy)
        {
            _lastActivity = DateTime.UtcNow;
            return;
        }

        if (DateTime.UtcNow - _lastActivity >= IdleTimeout && _viewModel.AreControlsVisible)
        {
            _viewModel.AreControlsVisible = false;
            SetCursorHidden(true);
        }
    }

    private void SetCursorHidden(bool hidden)
    {
        var cursor = hidden ? Cursors.None : null;
        Cursor = cursor;
        VideoOverlay.Cursor = cursor;
    }

    private static Point CursorPosition() =>
        GetCursorPos(out var point) ? new Point(point.X, point.Y) : default;

    // ------------------------------------------------------------ layout

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        PlaylistPanel.Width = e.NewSize.Width < 1000 ? 240 : 290;
    }

    private void OnControlBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        var width = e.NewSize.Width;

        var showTenSecond = width >= 560;
        Back10.Visibility = Forward10.Visibility = showTenSecond ? Visibility.Visible : Visibility.Collapsed;
        VolumeText.Visibility = width >= 700 ? Visibility.Visible : Visibility.Collapsed;
        VolumeSlider.Width = width >= 700 ? 96 : 72;

        var compact = width < 1120;
        if (compact == _compactControls) return;
        _compactControls = compact;

        if (compact)
        {
            Grid.SetRow(OptionsGroup, 1);
            Grid.SetColumn(OptionsGroup, 0);
            Grid.SetColumnSpan(OptionsGroup, 3);
            OptionsGroup.HorizontalAlignment = HorizontalAlignment.Left;
            OptionsGroup.Margin = new Thickness(0, 6, 0, 0);
            Grid.SetColumnSpan(StatusText, 2);
        }
        else
        {
            Grid.SetRow(OptionsGroup, 0);
            Grid.SetColumn(OptionsGroup, 2);
            Grid.SetColumnSpan(OptionsGroup, 1);
            OptionsGroup.HorizontalAlignment = HorizontalAlignment.Right;
            OptionsGroup.Margin = new Thickness(0);
            Grid.SetColumnSpan(StatusText, 1);
        }
    }

    // ------------------------------------------------------------ Win32

    private void ApplyWindows11Chrome()
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var dark = 1;
            DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
            var round = 2;
            DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int));
        }
        catch (Exception)
        {
            // Cosmetic only.
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private const int GwlExStyle = -20;
    private const long WsExNoActivate = 0x08000000;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
