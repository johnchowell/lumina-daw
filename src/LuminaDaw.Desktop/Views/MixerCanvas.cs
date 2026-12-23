using Avalonia.Input;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Illuminated GPU Studio Mixer Console with interactive audio-taper faders (-inf to +6 dB),
/// interactive rotary pan knobs, calibrated dBFS LED peak meters, horizontal scrolling, and Master Control Room.
/// </summary>
public sealed class MixerCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;
    private const float StripWidth = 104f;
    private TrackObject? _draggingFaderTrack;
    private TrackObject? _draggingPanTrack;
    private double _panDragStartY;
    private double _panStartValue;
    private float _scrollOffsetX;

    public MixerCanvas(StudioUiController ui)
    {
        _ui = ui;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        int count = _ui.Project.Tracks.Count + 1;
        float totalW = 8 + count * (StripWidth + 5);
        float maxScroll = Math.Max(0f, totalW - (float)Bounds.Width + 16f);
        _scrollOffsetX = Math.Clamp(_scrollOffsetX - (float)e.Delta.Y * 48f, 0f, maxScroll);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetPosition(this);
        var allChannels = _ui.Project.Tracks.Concat<TrackObject>([_ui.Project.MasterBus]).ToList();
        int idx = (int)((pt.X + _scrollOffsetX - 8) / (StripWidth + 5));
        if (idx < 0 || idx >= allChannels.Count) return;

        var track = allChannels[idx];
        _ui.ProjectCtrl.SelectTrack(track);

        float relX = (float)(pt.X + _scrollOffsetX - 8 - idx * (StripWidth + 5));
        float relY = (float)pt.Y;

        // Interactive Pan Knob hit region (top rotary encoder)
        if (relY >= 30 && relY <= 78 && relX >= 22 && relX <= StripWidth - 22)
        {
            if (e.ClickCount >= 2)
            {
                track.Pan = 0.0;
                _ui.SetStatus($"{track.Name} Pan: Center");
                return;
            }
            _draggingPanTrack = track;
            _panDragStartY = relY;
            _panStartValue = track.Pan;
            e.Pointer.Capture(this);
            return;
        }

        // Mute / Solo or Master Control Room buttons
        if (relY >= 92 && relY <= 114)
        {
            if (track is BusTrackObject bus && bus.IsMaster)
            {
                if (relX < 36) _ui.Engine.ToggleControlRoomMono();
                else if (relX < 68) _ui.Engine.ToggleControlRoomDim();
                else _ui.Engine.ToggleReferenceSolo();
            }
            else
            {
                if (relX < StripWidth * 0.5f) { track.IsMuted = !track.IsMuted; _ui.SetStatus($"{track.Name} Mute: {track.IsMuted}"); }
                else { track.IsSolo = !track.IsSolo; _ui.SetStatus($"{track.Name} Solo: {track.IsSolo}"); }
            }
            return;
        }

        // Audio-taper Fader hit region
        if (relY >= 124 && relY <= Bounds.Height - 28)
        {
            if (e.ClickCount >= 2)
            {
                track.VolumeDb = 0.0;
                _ui.SetStatus($"{track.Name} Fader: 0.0 dB");
                return;
            }
            _draggingFaderTrack = track;
            e.Pointer.Capture(this);
            UpdateFaderFromY(track, relY);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_draggingFaderTrack is not null)
        {
            UpdateFaderFromY(_draggingFaderTrack, (float)e.GetPosition(this).Y);
        }
        else if (_draggingPanTrack is not null)
        {
            double dy = _panDragStartY - e.GetPosition(this).Y;
            _draggingPanTrack.Pan = Math.Round(Math.Clamp(_panStartValue + dy / 75.0, -1.0, 1.0), 2);
            _ui.SetStatus($"{_draggingPanTrack.Name} Pan: {_draggingPanTrack.Pan:+0.00;-0.00;C}");
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_draggingFaderTrack is not null || _draggingPanTrack is not null)
        {
            _ui.ProjectCtrl.RecordUndo($"Adjusted {(_draggingFaderTrack ?? _draggingPanTrack)!.Name} mixer", (_draggingFaderTrack ?? _draggingPanTrack)!.Id);
            _draggingFaderTrack = null;
            _draggingPanTrack = null;
            e.Pointer.Capture(null);
        }
    }

    /// <summary>Audio-taper fader curve: 0% = -inf (-120 dB), 75% = 0 dB unity, 100% = +6 dB.</summary>
    private void UpdateFaderFromY(TrackObject track, float y)
    {
        float top = 128f;
        float bottom = (float)Math.Max(top + 80, Bounds.Height - 36);
        double norm = 1.0 - Math.Clamp((y - top) / (bottom - top), 0.0, 1.0);
        track.VolumeDb = NormToFaderDb(norm);
        string dbStr = track.VolumeDb <= -119.0 ? "-inf dB" : $"{track.VolumeDb:+0.0;-0.0;0.0} dB";
        _ui.SetStatus($"{track.Name} Fader: {dbStr}");
    }

    private static double NormToFaderDb(double norm)
    {
        if (norm <= 0.005) return -120.0;
        if (norm >= 0.75) return Math.Round((norm - 0.75) / 0.25 * 6.0, 1);
        double t = norm / 0.75; // 0..1 maps -60..0 dB quadratically for fine control near 0 dB
        return Math.Round(-60.0 * Math.Pow(1.0 - t, 1.85), 1);
    }

    private static float FaderDbToNorm(double db)
    {
        if (db <= -119.0) return 0f;
        if (db >= 0.0) return (float)Math.Clamp(0.75 + (db / 6.0) * 0.25, 0.75, 1.0);
        double t = 1.0 - Math.Pow(Math.Clamp(-db / 60.0, 0.0, 1.0), 1.0 / 1.85);
        return (float)Math.Clamp(t * 0.75, 0.0, 0.75);
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        var theme = _ui.Theme;
        bool bloom = theme.EffectsTier != VisualEffectsTier.ReducedMotion;

        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(1, 1, bounds.Width - 1, bounds.Height - 1), 2.5f, theme);

        var channels = _ui.Project.Tracks.Concat<TrackObject>([_ui.Project.MasterBus]).ToList();
        for (int i = 0; i < channels.Count; i++)
        {
            var ch = channels[i];
            float x = 8 - _scrollOffsetX + i * (StripWidth + 5);
            if (x + StripWidth < 0 || x > bounds.Width) continue;

            var card = new SKRect(x, 6, x + StripWidth, bounds.Height - 6);
            bool selected = _ui.ProjectCtrl.SelectedTrack?.Id == ch.Id;
            SKColor accent = SkiaLightingHelper.ParseHex(ch.ColorHex, theme.AccentBlue);
            SkiaLightingHelper.DrawGlassCard(canvas, card, 2f, theme, selected ? accent : null);

            using var bar = new SKPaint { IsAntialias = true, Color = accent };
            canvas.DrawLine(card.Left + 1, card.Top + 1, card.Right - 1, card.Top + 1, bar);

            // Properly measured track name with clean ellipsis (never mid-word truncated)
            string displayName = SkiaLightingHelper.TruncateWithEllipsis(ch.Name, StripWidth - 12f, 10.5f, theme.UiTypeface, theme.LetterSpacing);
            SkiaLightingHelper.DrawCenteredText(canvas, displayName, card.MidX, card.Top + 22, 10.5f, theme.TextPrimary, theme.UiTypeface, theme.LetterSpacing);

            // Interactive Rotary Pan / Balance Knob
            float panNorm = (float)((ch.Pan + 1.0) * 0.5);
            string panLbl = ch is BusTrackObject mb && mb.IsMaster
                ? $"BAL {ch.Pan:+0.0;-0.0;C}"
                : $"PAN {ch.Pan:+0.0;-0.0;C}";
            SkiaLightingHelper.DrawRotaryKnob(canvas, new SKPoint(card.MidX, card.Top + 48), 14f, panNorm, accent, panLbl, bloom, theme.MonoTypeface, 0.35f);

            // Frameless M/S or Master Control Room controls
            if (ch is BusTrackObject bus && bus.IsMaster)
            {
                DrawPill(canvas, new SKRect(card.Left + 5, 92, card.Left + 35, 112), "MNO", theme.AccentYellow, bus.MonoCheck, theme.UiTypeface);
                DrawPill(canvas, new SKRect(card.Left + 37, 92, card.Left + 67, 112), "DIM", theme.AccentPink, bus.DimActive, theme.UiTypeface);
                DrawPill(canvas, new SKRect(card.Left + 69, 92, card.Right - 5, 112), "REF", theme.AccentBlue, bus.ReferenceSolo, theme.UiTypeface);
            }
            else
            {
                DrawPill(canvas, new SKRect(card.Left + 7, 92, card.MidX - 2, 112), "MUTE", theme.AccentYellow, ch.IsMuted, theme.UiTypeface);
                DrawPill(canvas, new SKRect(card.MidX + 2, 92, card.Right - 7, 112), "SOLO", theme.AccentBlue, ch.IsSolo, theme.UiTypeface);
            }

            // Audio-Taper Fader Track + Unity 0 dB tick + Dual dBFS LED Peak Meters
            float faderTop = 128f;
            float faderBottom = Math.Max(faderTop + 90f, card.Bottom - 34f);
            float faderX = card.Left + 27f;

            // Unity 0 dB reference tick (at 75% height)
            float unityY = faderBottom - 0.75f * (faderBottom - faderTop);
            using var tickPen = new SKPaint { Color = new SKColor(148, 163, 184, 75), StrokeWidth = 0.9f };
            canvas.DrawLine(faderX - 16, unityY, faderX - 6, unityY, tickPen);
            canvas.DrawLine(faderX + 6, unityY, faderX + 16, unityY, tickPen);

            var groove = new SKRect(faderX - 1.5f, faderTop, faderX + 1.5f, faderBottom);
            using var groovePaint = new SKPaint { Color = new SKColor(4, 7, 15, 240), IsAntialias = true };
            canvas.DrawRect(groove, groovePaint);

            float volNorm = FaderDbToNorm(ch.VolumeDb);
            float capY = faderBottom - volNorm * (faderBottom - faderTop);

            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(faderX, faderBottom), new SKPoint(faderX, capY), accent, 1.3f, 2.5f, bloom);

            var capRect = new SKRect(faderX - 13, capY - 7, faderX + 13, capY + 7);
            using var capGrad = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(capRect.Left, capRect.Top), new SKPoint(capRect.Left, capRect.Bottom),
                    [SKColor.Parse("#E2E8F0"), SKColor.Parse("#475569"), SKColor.Parse("#1E293B")], SKShaderTileMode.Clamp)
            };
            canvas.DrawRoundRect(capRect, 1.5f, 1.5f, capGrad);
            using var capRim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = accent.WithAlpha(165) };
            canvas.DrawRoundRect(capRect, 1.5f, 1.5f, capRim);
            using var capLine = new SKPaint { Color = theme.AccentYellow, StrokeWidth = 1f };
            canvas.DrawLine(capRect.Left + 3, capY, capRect.Right - 3, capY, capLine);

            // Dual calibrated dBFS LED Meters beside fader
            double pkL = ch is BusTrackObject m && m.IsMaster ? _ui.Engine.Telemetry.MasterPeakL : ch.PeakLeft;
            double pkR = ch is BusTrackObject m2 && m2.IsMaster ? _ui.Engine.Telemetry.MasterPeakR : ch.PeakRight;
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(card.Right - 30, faderTop, card.Right - 20, faderBottom), (float)pkL, (float)ch.RmsLeft, bloom);
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(card.Right - 17, faderTop, card.Right - 7, faderBottom), (float)pkR, (float)ch.RmsRight, bloom);

            string dbFooter = ch.VolumeDb <= -119.0 ? "-inf dB" : $"{ch.VolumeDb:+0.0;-0.0;0.0} dB";
            SkiaLightingHelper.DrawCenteredText(canvas, dbFooter, card.MidX, card.Bottom - 12, 9f, theme.TextMuted, theme.MonoTypeface, 0.3f);
        }
    }

    private static void DrawPill(SKCanvas canvas, SKRect r, string text, SKColor accent, bool lit, SKTypeface tf)
    {
        if (lit)
        {
            using var fill = new SKPaint { IsAntialias = true, Color = accent.WithAlpha(28) };
            canvas.DrawRoundRect(r, 1.5f, 1.5f, fill);
            using var rim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = accent };
            canvas.DrawRoundRect(r, 1.5f, 1.5f, rim);
        }
        SkiaLightingHelper.DrawCenteredText(canvas, text, r.MidX, r.MidY + 3f, 8.6f, lit ? accent : SKColor.Parse("#8EA2C2"), tf, 0.4f);
    }
}
