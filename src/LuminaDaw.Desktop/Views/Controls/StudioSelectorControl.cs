using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views.Controls;

/// <summary>
/// Custom hardware rack LCD selector replacing stock ComboBox dropdowns.
/// Features left/right step buttons for instant cycling plus a sharp custom hardware popup menu.
/// </summary>
public sealed class StudioSelectorControl : UserControl
{
    private sealed class SelectorGpuSurface : GpuCanvasBase
    {
        private readonly StudioSelectorControl _owner;
        private bool _hovered;

        public SelectorGpuSurface(StudioSelectorControl owner)
        {
            _owner = owner;
            Height = 26;
            Cursor = new Cursor(StandardCursorType.Hand);
        }

        protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); _hovered = true; InvalidateVisual(); }
        protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hovered = false; InvalidateVisual(); }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var pt = e.GetPosition(this);
            if (_owner._showStepButtons && pt.X <= 24)
                _owner.StepSelection(-1);
            else if (_owner._showStepButtons && pt.X >= Bounds.Width - 24)
                _owner.StepSelection(+1);
            else
                _owner.TogglePopup();
        }

        protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
        {
            var theme = _owner._theme;
            var rect = new SKRect(0.5f, 0.5f, bounds.Width - 0.5f, bounds.Height - 0.5f);

            // Recessed hardware LCD screen
            using var bg = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, bounds.Height),
                    [new SKColor(12, 19, 38, 240), new SKColor(5, 8, 18, 248)], SKShaderTileMode.Clamp)
            };
            canvas.DrawRoundRect(rect, 2f, 2f, bg);

            // Accent top hairline + border
            SKColor rimCol = _owner._popup.IsOpen ? theme.AccentPink : _hovered ? theme.AccentBlue : new SKColor(56, 189, 248, 82);
            using var rim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = rimCol };
            canvas.DrawRoundRect(rect, 2f, 2f, rim);

            if (_owner._showStepButtons)
            {
                // Left / Right step arrow bays
                var leftBay = new SKRect(1, 1, 24, bounds.Height - 1);
                var rightBay = new SKRect(bounds.Width - 24, 1, bounds.Width - 1, bounds.Height - 1);
                using var bayBg = new SKPaint { Color = new SKColor(18, 28, 54, 210) };
                canvas.DrawRect(leftBay, bayBg);
                canvas.DrawRect(rightBay, bayBg);

                using var div = new SKPaint { Color = new SKColor(56, 189, 248, 55), StrokeWidth = 1f };
                canvas.DrawLine(24, 2, 24, bounds.Height - 2, div);
                canvas.DrawLine(bounds.Width - 24, 2, bounds.Width - 24, bounds.Height - 2, div);

                DrawChevron(canvas, leftBay.MidX, leftBay.MidY, -1, theme.AccentBlue);
                DrawChevron(canvas, rightBay.MidX, rightBay.MidY, +1, theme.AccentBlue);
            }
            else
            {
                // Popup-only down chevron on right edge
                float cx = bounds.Width - 12f;
                float cy = bounds.MidY;
                using var downPath = new SKPath();
                downPath.MoveTo(cx - 3.5f, cy - 2f);
                downPath.LineTo(cx, cy + 2f);
                downPath.LineTo(cx + 3.5f, cy - 2f);
                using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f, Color = theme.AccentBlue };
                canvas.DrawPath(downPath, pen);
            }

            // Center label + tracked slim value
            string display = _owner.DisplayText;
            if (!string.IsNullOrEmpty(_owner.PrefixLabel))
            {
                SkiaLightingHelper.DrawTrackedText(canvas, _owner.PrefixLabel.ToUpperInvariant(), 29, 10f, 8f, theme.AccentBlue, theme.UiTypeface, theme.LetterSpacing + 0.3f);
                SkiaLightingHelper.DrawTrackedText(canvas, display, 29, 21.5f, 11f, theme.TextPrimary, theme.UiTypeface, theme.LetterSpacing);
            }
            else
            {
                SkiaLightingHelper.DrawCenteredText(canvas, display, bounds.MidX, bounds.MidY + 3.5f, 10.8f, theme.TextPrimary, theme.UiTypeface, theme.LetterSpacing);
            }
        }

        private static void DrawChevron(SKCanvas canvas, float cx, float cy, int dir, SKColor color)
        {
            using var path = new SKPath();
            path.MoveTo(cx - dir * 2.5f, cy - 4f);
            path.LineTo(cx + dir * 2.5f, cy);
            path.LineTo(cx - dir * 2.5f, cy + 4f);
            using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f, Color = color };
            canvas.DrawPath(path, pen);
        }
    }

    private readonly ThemePaletteObject _theme;
    private readonly List<string> _items;
    private readonly SelectorGpuSurface _surface;
    private readonly Popup _popup;
    private readonly StackPanel _menuStack;
    private int _selectedIndex;
    private readonly string? _placeholder;
    private readonly bool _showStepButtons;

    public string PrefixLabel { get; set; }
    public event Action<string, int>? SelectionChanged;

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (value < -1 || value >= _items.Count) return;
            _selectedIndex = value;
            _surface.InvalidateVisual();
            if (_selectedIndex >= 0)
                SelectionChanged?.Invoke(_items[_selectedIndex], _selectedIndex);
        }
    }

    public string? SelectedItem => _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;
    public string DisplayText => SelectedItem ?? _placeholder ?? "Select...";

    public void SetItems(IEnumerable<string> items, int selectedIndex)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedIndex = _items.Count == 0 ? -1 : Math.Clamp(selectedIndex, -1, _items.Count - 1);
        _surface.InvalidateVisual();
    }

    public StudioSelectorControl(
        ThemePaletteObject theme,
        IEnumerable<string> items,
        int initialIndex = 0,
        string prefixLabel = "",
        string? placeholder = null,
        bool showStepButtons = true)
    {
        _theme = theme;
        _items = items.ToList();
        PrefixLabel = prefixLabel;
        _placeholder = placeholder;
        _showStepButtons = showStepButtons;
        _selectedIndex = _items.Count == 0 ? -1 : Math.Clamp(initialIndex, -1, _items.Count - 1);

        _surface = new SelectorGpuSurface(this);
        _menuStack = new StackPanel { Spacing = 1 };

        var popupBorder = new Border
        {
            Background = Brush.Parse("#F5070C1B"),
            BorderBrush = Brush.Parse("#CCFF2E97"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(3),
            MinWidth = 190,
            Child = new ScrollViewer { MaxHeight = 260, Content = _menuStack }
        };

        _popup = new Popup
        {
            PlacementTarget = _surface,
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            IsLightDismissEnabled = true,
            Child = popupBorder
        };
        _popup.Closed += (_, _) => _surface.InvalidateVisual();

        var host = new Panel();
        host.Children.Add(_surface);
        host.Children.Add(_popup);
        Content = host;
    }

    private void StepSelection(int delta)
    {
        if (_items.Count == 0) return;
        int next = _selectedIndex < 0 ? 0 : (_selectedIndex + delta + _items.Count) % _items.Count;
        SelectedIndex = next;
    }

    private void TogglePopup()
    {
        if (_popup.IsOpen)
        {
            _popup.IsOpen = false;
            return;
        }

        _menuStack.Children.Clear();
        for (int i = 0; i < _items.Count; i++)
        {
            int idx = i;
            bool isActive = idx == _selectedIndex;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("6,*") };
            var indicator = new Border
            {
                Width = 3,
                Background = isActive ? Brush.Parse("#FFD60A") : Brushes.Transparent,
                Margin = new Thickness(0, 2, 4, 2)
            };
            var lbl = new TextBlock
            {
                Text = _items[idx],
                Foreground = isActive ? Brush.Parse("#FFD60A") : Brush.Parse("#E2E8F0"),
                FontWeight = isActive ? FontWeight.SemiBold : FontWeight.Normal,
                FontSize = 11.5
            };
            Grid.SetColumn(indicator, 0);
            Grid.SetColumn(lbl, 1);
            row.Children.Add(indicator);
            row.Children.Add(lbl);

            var btn = new Button { Classes = { "popup-option" }, Content = row };
            btn.Click += (_, _) =>
            {
                _popup.IsOpen = false;
                SelectedIndex = idx;
            };
            _menuStack.Children.Add(btn);
        }

        _popup.IsOpen = true;
        _surface.InvalidateVisual();
    }
}
