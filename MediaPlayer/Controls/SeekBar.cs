using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DunnaePlayer.Controls;

/// <summary>Timeline that seeks immediately on click and while dragging.</summary>
public sealed class SeekBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush TrackBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
    private static readonly Brush FillBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF)));
    private static readonly Brush ThumbBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5)));

    private const double Inset = 8;
    private bool _dragging;

    public SeekBar()
    {
        Height = 20;
        Cursor = Cursors.Hand;
        Focusable = false;
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public bool IsDragging => _dragging;

    public event EventHandler? SeekStarted;
    public event EventHandler<double>? SeekRequested;
    public event EventHandler? SeekCompleted;

    protected override void OnRender(DrawingContext dc)
    {
        var width = Math.Max(0, ActualWidth - Inset * 2);
        var mid = ActualHeight / 2;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        var thickness = IsMouseOver || _dragging ? 6.0 : 4.0;
        dc.DrawRoundedRectangle(TrackBrush, null, new Rect(Inset, mid - thickness / 2, width, thickness), 3, 3);

        if (Maximum <= 0) return;
        var ratio = Math.Clamp(Value / Maximum, 0, 1);
        var x = Inset + width * ratio;
        dc.DrawRoundedRectangle(FillBrush, null, new Rect(Inset, mid - thickness / 2, x - Inset, thickness), 3, 3);
        var radius = IsMouseOver || _dragging ? 7.0 : 5.5;
        dc.DrawEllipse(ThumbBrush, null, new Point(x, mid), radius, radius);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Maximum <= 0) return;
        _dragging = true;
        CaptureMouse();
        SeekStarted?.Invoke(this, EventArgs.Empty);
        Request(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging) Request(e.GetPosition(this).X);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        Request(e.GetPosition(this).X);
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging) return;
        _dragging = false;
        SeekCompleted?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); InvalidateVisual(); }

    private void Request(double x)
    {
        var width = Math.Max(1, ActualWidth - Inset * 2);
        var ratio = Math.Clamp((x - Inset) / width, 0, 1);
        SeekRequested?.Invoke(this, ratio * Maximum);
    }

    private static Brush Freeze(Brush brush) { brush.Freeze(); return brush; }
}
