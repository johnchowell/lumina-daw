using Avalonia.Input;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Illuminated GPU Studio Mixer Console with glowing faders, specular caps, dual LED peak meters,
/// SDF rotary pan knobs, and dedicated Master + Control Room Reference A/B section.
/// </summary>
public sealed class MixerCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;
    private const float StripWidth = 98f;
    private TrackObject? _draggingFaderTrack;

    public MixerCanvas(StudioUiController ui)
    {
        _ui = ui;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetPosition(this);
        var allChannels = _ui.Project.Tracks.Concat<TrackObject>([_ui.Project.MasterBus]).ToList();
        int idx = (int)((pt.X - 8) / (StripWidth + 5));
        if (idx < 0 || idx >= allChannels.Count) return;

        var track = allChannels[idx];
        _ui.ProjectCtrl.SelectTrack(track);

        float relX = (float)(pt.X - 8 - idx * (StripWidth + 5));
        float relY = (float)pt.Y;

        if (relY >= 92 && relY <= 114)
        {
            if (track is BusTrackObject bus && bus.IsMaster)
            {
                if (relX < 34) _ui.Engine.ToggleControlRoomMono();
                else if (relX < 64) _ui.Engine.ToggleControlRoomDim();
                else _ui.Engine.ToggleReferenceSolo();
            }
            else
            {
                if (relX < 49) { track.IsMuted = !track.IsMuted; _ui.SetStatus($"{track.Name} Mute: {track.IsMuted}"); }
                else { track.IsSolo = !track.IsSolo; _ui.SetStatus($"{track.Name} Solo: {track.IsSolo}"); }
            }
            return;
        }

        if (relY >= 126 && relY <= Bounds.Height - 36)
        {
            _draggingFaderTrack = track;
            UpdateFaderFromY(track, relY);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_draggingFaderTrack is not null)
            UpdateFaderFromY(_draggingFaderTrack, (float)e.GetPosition(this).Y);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _draggingFaderTrack = null;
    }

    private void UpdateFaderFromY(TrackObject track, float y)
    {
        float top = 140f;
        float bottom = (float)Math.Max(top + 80, Bounds.Height - 54);
        float norm = 1f - Math.Clamp((y - top) / (bottom - top), 0f, 1f);
        track.VolumeDb = Math.Round(-48.0 + norm * 54.0, 1); // -48 dB to +6 dB
        _ui.SetStatus($"{track.Name} Fader: {track.VolumeDb:+0.0;-0.0;0.0} dB");
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        var theme = _ui.Theme;
        bool bloom = theme.EffectsTier != VisualEffectsTier.ReducedMotion;

        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(1, 1, bounds.Width - 1, bounds.Height - 1), 2.5f, theme);

        var channels = _ui.Project.Tracks.Concat<TrackObject>([_ui.Project.MasterBus]).ToList();
        using var nameFont = new SKFont(SKTypeface.Default, 11.5f);
        using var subFont = new SKFont(SKTypeface.Default, 9.5f);

        for (int i = 0; i < channels.Count; i++)
        {
            var ch = channels[i];
            float x = 8 + i * (StripWidth + 5);
            if (x + StripWidth > bounds.Width) break;

            var card = new SKRect(x, 6, x + StripWidth, bounds.Height - 6);
            bool selected = _ui.ProjectCtrl.SelectedTrack?.Id == ch.Id;
            SKColor accent = SkiaLightingHelper.ParseHex(ch.ColorHex, theme.AccentBlue);
            SkiaLightingHelper.DrawGlassCard(canvas, card, 2f, theme, selected ? accent : null);

            // Thin 1px top accent hairline
            using var bar = new SKPaint { IsAntialias = true, Color = accent };
            canvas.DrawLine(card.Left + 1, card.Top + 1, card.Right - 1, card.Top + 1, bar);

            // Track name
            string shortName = ch.Name.Length > 12 ? ch.Name[..12] : ch.Name;
            SkiaLightingHelper.DrawCenteredText(canvas, shortName, card.MidX, card.Top + 22, 10.5f, theme.TextPrimary, theme.UiTypeface);

            // Rotary Pan Knob
            float panNorm = (float)((ch.Pan + 1.0) * 0.5);
            SkiaLightingHelper.DrawRotaryKnob(canvas, new SKPoint(card.MidX, card.Top + 48), 14f, panNorm, accent, $"PAN {ch.Pan:+0.0;-0.0;C}", bloom, theme.MonoTypeface);

            // M/S or Master Control Room (MONO / DIM / REF) buttons
            if (ch is BusTrackObject bus && bus.IsMaster)
            {
                DrawPill(canvas, new SKRect(card.Left + 5, 92, card.Left + 34, 112), "MNO", bus.MonoCheck ? theme.AccentYellow : new SKColor(18, 26, 48, 230), bus.MonoCheck, theme.UiTypeface);
                DrawPill(canvas, new SKRect(card.Left + 36, 92, card.Left + 64, 112), "DIM", bus.DimActive ? theme.AccentPink : new SKColor(18, 26, 48, 230), bus.DimActive, theme.UiTypeface);
                DrawPill(canvas, new SKRect(card.Left + 66, 92, card.Right - 5, 112), "REF", bus.ReferenceSolo ? theme.AccentBlue : new SKColor(18, 26, 48, 230), bus.ReferenceSolo, theme.UiTypeface);
            }
            else
            {
                DrawPill(canvas, new SKRect(card.Left + 7, 92, card.MidX - 2, 112), "MUTE", ch.IsMuted ? theme.AccentYellow : new SKColor(18, 26, 48, 230), ch.IsMuted, theme.UiTypeface);
                DrawPill(canvas, new SKRect(card.MidX + 2, 92, card.Right - 7, 112), "SOLO", ch.IsSolo ? theme.AccentBlue : new SKColor(18, 26, 48, 230), ch.IsSolo, theme.UiTypeface);
            }

            // Fader Track + Dual LED Peak Meters
            float faderTop = 128f;
            float faderBottom = Math.Max(faderTop + 90f, card.Bottom - 34f);
            float faderX = card.Left + 26f;

            var groove = new SKRect(faderX - 1.5f, faderTop, faderX + 1.5f, faderBottom);
            using var groovePaint = new SKPaint { Color = new SKColor(4, 7, 15, 240), IsAntialias = true };
            canvas.DrawRect(groove, groovePaint);

            float volNorm = (float)Math.Clamp((ch.VolumeDb + 48.0) / 54.0, 0.0, 1.0);
            float capY = faderBottom - volNorm * (faderBottom - faderTop);

            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(faderX, faderBottom), new SKPoint(faderX, capY), accent, 1.3f, 2.5f, bloom);

            // Sharp machined metallic fader cap with thin 1px centerline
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

            // Dual LED Meters beside fader
            double pkL = ch is BusTrackObject m && m.IsMaster ? _ui.Engine.Telemetry.MasterPeakL : ch.PeakLeft;
            double pkR = ch is BusTrackObject m2 && m2.IsMaster ? _ui.Engine.Telemetry.MasterPeakR : ch.PeakRight;
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(card.Right - 30, faderTop, card.Right - 20, faderBottom), (float)pkL, (float)ch.RmsLeft, bloom);
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(card.Right - 17, faderTop, card.Right - 7, faderBottom), (float)pkR, (float)ch.RmsRight, bloom);

            // dB readout footer
            SkiaLightingHelper.DrawCenteredText(canvas, $"{ch.VolumeDb:+0.0;-0.0;0.0} dB", card.MidX, card.Bottom - 12, 9f, theme.TextMuted, theme.MonoTypeface);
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
        SkiaLightingHelper.DrawCenteredText(canvas, text, r.MidX, r.MidY + 3f, 8.6f, lit ? accent : SKColor.Parse("#8EA2C2"), tf);
    }
}
