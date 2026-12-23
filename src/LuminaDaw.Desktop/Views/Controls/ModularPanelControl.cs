using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views.Controls;

/// <summary>
/// Modular movable and resizable studio subsection container.
/// Features a GPU-rendered top-right drag icon, title bar drag, and 4-edge + corner resize handles.
/// </summary>
public sealed class ModularPanelControl : UserControl
{
    private enum DragMode { None, Move, ResizeRight, ResizeLeft, ResizeBottom, ResizeTop, ResizeBottomRight }

    /// <summary>Crisp GPU-drawn 6-dot drag handle icon placed in the top-right corner of every subsection.</summary>
    private sealed class DragIconCanvas : GpuCanvasBase
    {
        private readonly ThemePaletteObject _theme;
        private readonly SKColor _accent;
        public bool IsHovered { get; set; }
        public bool IsDragging { get; set; }

        public DragIconCanvas(ThemePaletteObject theme, SKColor accent)
        {
            _theme = theme;
            _accent = accent;
            Width = 22;
            Height = 18;
            Cursor = new Cursor(StandardCursorType.SizeAll);
        }

        protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
        {
            SKColor dotColor = IsDragging ? _theme.AccentYellow : IsHovered ? _accent : _theme.TextMuted;
            using var paint = new SKPaint { IsAntialias = true, Color = dotColor };

            // Precision 3x2 studio grip dots
            float startX = bounds.MidX - 5f;
            float startY = bounds.MidY - 2.5f;
            for (int row = 0; row < 2; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    canvas.DrawCircle(startX + col * 5f, startY + row * 5f, 1.25f, paint);
                }
            }
        }
    }

    /// <summary>Crisp GPU-drawn diagonal corner resize grip in the bottom-right corner.</summary>
    private sealed class ResizeCornerCanvas : GpuCanvasBase
    {
        private readonly ThemePaletteObject _theme;
        public bool IsHovered { get; set; }

        public ResizeCornerCanvas(ThemePaletteObject theme)
        {
            _theme = theme;
            Width = 12;
            Height = 12;
            Cursor = new Cursor(StandardCursorType.BottomRightCorner);
        }

        protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
        {
            using var pen = new SKPaint
            {
                IsAntialias = true,
                StrokeWidth = 1f,
                Color = IsHovered ? _theme.AccentBlue : new SKColor(148, 163, 184, 95)
            };
            canvas.DrawLine(bounds.Right - 9, bounds.Bottom - 2, bounds.Right - 2, bounds.Bottom - 9, pen);
            canvas.DrawLine(bounds.Right - 5, bounds.Bottom - 2, bounds.Right - 2, bounds.Bottom - 5, pen);
        }
    }

    private readonly Border _frameBorder;
    private readonly DragIconCanvas _dragIcon;
    private readonly ResizeCornerCanvas _resizeCorner;
    private readonly TextBlock _titleText;
    private readonly ThemePaletteObject _theme;
    private readonly string _accentHex;

    private DragMode _mode = DragMode.None;
    private Point _startPointerParent;
    private Rect _startBounds;

    public string ModuleId { get; }
    /// <summary>Stores un-gapped logical canvas bounds so dragging/resizing never shrinks the module by the gutter size.</summary>
    public Rect LogicalBounds { get; set; }
    public event Action<string>? Activated;
    public event Action<string, Rect>? BoundsDragged;

    public string Title
    {
        get => _titleText.Text ?? string.Empty;
        set => _titleText.Text = value.ToUpperInvariant();
    }

    public ModularPanelControl(string moduleId, string title, string accentHex, ThemePaletteObject theme, Control bodyContent)
    {
        ModuleId = moduleId;
        _theme = theme;
        _accentHex = accentHex;
        SKColor accentSk = SkiaLightingHelper.ParseHex(accentHex, theme.AccentBlue);

        _titleText = new TextBlock
        {
            Text = title.ToUpperInvariant(),
            FontSize = 10,
            FontWeight = FontWeight.Normal,
            LetterSpacing = 1.8,
            Foreground = Brush.Parse("#CBD5E1"),
            VerticalAlignment = VerticalAlignment.Center
        };

        var titleLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        titleLeft.Children.Add(new Border { Width = 1, Height = 10, Background = Brush.Parse(accentHex), VerticalAlignment = VerticalAlignment.Center });
        titleLeft.Children.Add(_titleText);

        _dragIcon = new DragIconCanvas(theme, accentSk);
        ToolTip.SetTip(_dragIcon, "Drag to move subsection");

        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Height = 22,
            Background = Brush.Parse("#CC0A1124")
        };
        titleLeft.Margin = new Thickness(7, 0, 0, 0);
        _dragIcon.Margin = new Thickness(0, 0, 4, 0);
        _dragIcon.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(titleLeft, 0);
        Grid.SetColumn(_dragIcon, 1);
        headerGrid.Children.Add(titleLeft);
        headerGrid.Children.Add(_dragIcon);

        var headerBorder = new Border
        {
            BorderBrush = Brush.Parse("#2264748B"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerGrid,
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };

        // Wire drag on both the top-right drag icon and the module header bar
        WireDragTarget(_dragIcon, DragMode.Move);
        WireDragTarget(headerBorder, DragMode.Move);

        var contentGrid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(headerBorder, 0);
        Grid.SetRow(bodyContent, 1);
        contentGrid.Children.Add(headerBorder);
        contentGrid.Children.Add(bodyContent);

        // Edge & corner resize hit strips overlaid cleanly on top of the frame edges
        var rightEdge = CreateResizeEdge(StandardCursorType.SizeWestEast, HorizontalAlignment.Right, VerticalAlignment.Stretch, 5, double.NaN, DragMode.ResizeRight);
        var leftEdge = CreateResizeEdge(StandardCursorType.SizeWestEast, HorizontalAlignment.Left, VerticalAlignment.Stretch, 5, double.NaN, DragMode.ResizeLeft);
        var bottomEdge = CreateResizeEdge(StandardCursorType.SizeNorthSouth, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 5, DragMode.ResizeBottom);
        var topEdge = CreateResizeEdge(StandardCursorType.SizeNorthSouth, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 4, DragMode.ResizeTop);

        _resizeCorner = new ResizeCornerCanvas(theme)
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 1, 1)
        };
        ToolTip.SetTip(_resizeCorner, "Drag to resize subsection");
        WireDragTarget(_resizeCorner, DragMode.ResizeBottomRight);

        var overlayPanel = new Panel();
        overlayPanel.Children.Add(contentGrid);
        overlayPanel.Children.Add(rightEdge);
        overlayPanel.Children.Add(leftEdge);
        overlayPanel.Children.Add(bottomEdge);
        overlayPanel.Children.Add(topEdge);
        overlayPanel.Children.Add(_resizeCorner);

        _frameBorder = new Border
        {
            Classes = { "glass-panel" },
            Padding = new Thickness(0),
            Child = overlayPanel
        };

        Content = _frameBorder;
    }

    private Border CreateResizeEdge(StandardCursorType cursor, HorizontalAlignment hAlign, VerticalAlignment vAlign, double width, double height, DragMode mode)
    {
        var edge = new Border
        {
            Background = Brushes.Transparent,
            HorizontalAlignment = hAlign,
            VerticalAlignment = vAlign,
            Cursor = new Cursor(cursor)
        };
        if (!double.IsNaN(width)) edge.Width = width;
        if (!double.IsNaN(height)) edge.Height = height;
        WireDragTarget(edge, mode);
        return edge;
    }

    private void WireDragTarget(Control target, DragMode mode)
    {
        target.PointerEntered += (_, _) =>
        {
            if (mode == DragMode.Move) { _dragIcon.IsHovered = true; _dragIcon.InvalidateVisual(); }
            else if (mode == DragMode.ResizeBottomRight) { _resizeCorner.IsHovered = true; _resizeCorner.InvalidateVisual(); }
        };
        target.PointerExited += (_, _) =>
        {
            if (mode == DragMode.Move && _mode == DragMode.None) { _dragIcon.IsHovered = false; _dragIcon.InvalidateVisual(); }
            else if (mode == DragMode.ResizeBottomRight && _mode == DragMode.None) { _resizeCorner.IsHovered = false; _resizeCorner.InvalidateVisual(); }
        };
        target.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(target).Properties.IsLeftButtonPressed) return;
            Activated?.Invoke(ModuleId);
            if (Parent is not Visual parentVisual) return;

            _mode = mode;
            _startPointerParent = e.GetPosition(parentVisual);
            _startBounds = LogicalBounds.Width > 1 && LogicalBounds.Height > 1
                ? LogicalBounds
                : new Rect(Canvas.GetLeft(this), Canvas.GetTop(this), Width, Height);
            _dragIcon.IsDragging = mode == DragMode.Move;
            _dragIcon.InvalidateVisual();
            _frameBorder.BorderBrush = Brush.Parse(mode == DragMode.Move ? "#CCFFD60A" : "#CC00B4FF");
            e.Pointer.Capture(target);
            e.Handled = true;
        };
        target.PointerMoved += (_, e) =>
        {
            if (_mode == DragMode.None || Parent is not Visual parentVisual) return;
            var curr = e.GetPosition(parentVisual);
            double dx = curr.X - _startPointerParent.X;
            double dy = curr.Y - _startPointerParent.Y;

            double x = _startBounds.X;
            double y = _startBounds.Y;
            double w = _startBounds.Width;
            double h = _startBounds.Height;

            switch (_mode)
            {
                case DragMode.Move:
                    x += dx;
                    y += dy;
                    break;
                case DragMode.ResizeRight:
                    w += dx;
                    break;
                case DragMode.ResizeLeft:
                    x += dx;
                    w -= dx;
                    break;
                case DragMode.ResizeBottom:
                    h += dy;
                    break;
                case DragMode.ResizeTop:
                    y += dy;
                    h -= dy;
                    break;
                case DragMode.ResizeBottomRight:
                    w += dx;
                    h += dy;
                    break;
            }

            BoundsDragged?.Invoke(ModuleId, new Rect(x, y, w, h));
            e.Handled = true;
        };
        target.PointerReleased += (_, e) =>
        {
            if (_mode == DragMode.None) return;
            _mode = DragMode.None;
            _dragIcon.IsDragging = false;
            _dragIcon.IsHovered = false;
            _dragIcon.InvalidateVisual();
            _resizeCorner.IsHovered = false;
            _resizeCorner.InvalidateVisual();
            _frameBorder.BorderBrush = Brush.Parse("#2A38BDF8");
            e.Pointer.Capture(null);
            e.Handled = true;
        };
    }
}
