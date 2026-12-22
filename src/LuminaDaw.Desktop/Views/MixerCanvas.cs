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
    private const float StripWidth = 114f;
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
        int idx = (int)((pt.X - 12) / (StripWidth + 8));
        if (idx < 0 || idx >= allChannels.Count) return;

        var track = allChannels[idx];
        _ui.ProjectCtrl.SelectTrack(track);

        float relX = (float)(pt.X - 12 - idx * (StripWidth + 8));
        float relY = (float)pt.Y;

        if (relY >= 99 && relY <= 122)
        {
            if (track is BusTrackObject bus && bus.IsMaster)
            {
                if (relX < 38) _ui.Engine.ToggleControlRoomMono();
                else if (relX < 74) _ui.Engine.ToggleControlRoomDim();
                else _ui.Engine.ToggleReferenceSolo();
            }
            else
            {
                if (relX < 55) { track.IsMuted = !track.IsMuted; _ui.SetStatus($"{track.Name} Mute: {track.IsMuted}"); }
                else { track.IsSolo = !track.IsSolo; _ui.SetStatus($"{track.Name} Solo: {track.IsSolo}"); }
            }
            return;
        }

        if (relY >= 136 && relY <= Bounds.Height - 40)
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
            float x = 10 + i * (StripWidth + 6);
            if (x + StripWidth > bounds.Width) break;

            var card = new SKRect(x, 8, x + StripWidth, bounds.Height - 8);
            bool selected = _ui.ProjectCtrl.SelectedTrack?.Id == ch.Id;
            SKColor accent = SkiaLightingHelper.ParseHex(ch.ColorHex, theme.AccentBlue);
            SkiaLightingHelper.DrawGlassCard(canvas, card, 2f, theme, selected ? accent : null);

            // Sharp top neon header bar
            using var bar = new SKPaint { IsAntialias = true, Color = accent };
            canvas.DrawRect(new SKRect(card.Left + 1, card.Top + 1, card.Right - 1, card.Top + 5), bar);

            // Track name
            string shortName = ch.Name.Length > 13 ? ch.Name[..13] : ch.Name;
            SkiaLightingHelper.DrawCenteredText(canvas, shortName, card.MidX, card.Top + 25, 11f, theme.TextPrimary);

            // Rotary Pan Knob
            float panNorm = (float)((ch.Pan + 1.0) * 0.5);
            SkiaLightingHelper.DrawRotaryKnob(canvas, new SKPoint(card.MidX, card.Top + 53), 15f, panNorm, accent, $"PAN {ch.Pan:+0.0;-0.0;C}", bloom);

            // M/S or Master Control Room (MONO / DIM / REF) sharp LED buttons
            if (ch is BusTrackObject bus && bus.IsMaster)
            {
                DrawPill(canvas, new SKRect(card.Left + 6, 99, card.Left + 38, 121), "MONO", bus.MonoCheck ? theme.AccentYellow : new SKColor(20, 30, 54, 225), bus.MonoCheck);
                DrawPill(canvas, new SKRect(card.Left + 41, 99, card.Left + 73, 121), "DIM", bus.DimActive ? theme.AccentPink : new SKColor(20, 30, 54, 225), bus.DimActive);
                DrawPill(canvas, new SKRect(card.Left + 76, 99, card.Right - 6, 121), "REF", bus.ReferenceSolo ? theme.AccentBlue : new SKColor(20, 30, 54, 225), bus.ReferenceSolo);
            }
            else
            {
                DrawPill(canvas, new SKRect(card.Left + 10, 99, card.MidX - 3, 121), "MUTE", ch.IsMuted ? theme.AccentYellow : new SKColor(20, 30, 54, 225), ch.IsMuted);
                DrawPill(canvas, new SKRect(card.MidX + 3, 99, card.Right - 10, 121), "SOLO", ch.IsSolo ? theme.AccentBlue : new SKColor(20, 30, 54, 225), ch.IsSolo);
            }

            // Fader Track + Dual LED Peak Meters
            float faderTop = 142f;
            float faderBottom = Math.Max(faderTop + 90f, card.Bottom - 40f);
            float faderX = card.Left + 32f;

            var groove = new SKRect(faderX - 3, faderTop, faderX + 3, faderBottom);
            using var groovePaint = new SKPaint { Color = new SKColor(4, 7, 15, 240), IsAntialias = true };
            canvas.DrawRect(groove, groovePaint);

            float volNorm = (float)Math.Clamp((ch.VolumeDb + 48.0) / 54.0, 0.0, 1.0);
            float capY = faderBottom - volNorm * (faderBottom - faderTop);

            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(faderX, faderBottom), new SKPoint(faderX, capY), accent, 3.2f, 5f, bloom);

            // Sharp machined metallic fader cap
            var capRect = new SKRect(faderX - 16, capY - 9, faderX + 16, capY + 9);
            using var capGrad = new SKPaint
            {
                IsAntialias = true,
                Shader = SKShader.CreateLinearGradient(
                    new SKPoint(capRect.Left, capRect.Top), new SKPoint(capRect.Left, capRect.Bottom),
                    [SKColor.Parse("#F1F5F9"), SKColor.Parse("#475569"), SKColor.Parse("#1E293B")], SKShaderTileMode.Clamp)
            };
            canvas.DrawRoundRect(capRect, 1.5f, 1.5f, capGrad);
            using var capRim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = accent.WithAlpha(180) };
            canvas.DrawRoundRect(capRect, 1.5f, 1.5f, capRim);
            using var capLine = new SKPaint { Color = theme.AccentYellow, StrokeWidth = 2f };
            canvas.DrawLine(capRect.Left + 3, capY, capRect.Right - 3, capY, capLine);

            // Dual LED Meters beside fader
            double pkL = ch is BusTrackObject m && m.IsMaster ? _ui.Engine.Telemetry.MasterPeakL : ch.PeakLeft;
            double pkR = ch is BusTrackObject m2 && m2.IsMaster ? _ui.Engine.Telemetry.MasterPeakR : ch.PeakRight;
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(card.Right - 36, faderTop, card.Right - 24, faderBottom), (float)pkL, (float)ch.RmsLeft, bloom);
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(card.Right - 21, faderTop, card.Right - 9, faderBottom), (float)pkR, (float)ch.RmsRight, bloom);

            // dB readout footer
            SkiaLightingHelper.DrawCenteredText(canvas, $"{ch.VolumeDb:+0.0;-0.0;0.0} dB", card.MidX, card.Bottom - 15, 9.5f, theme.TextMuted);
        }
    }

    private static void DrawPill(SKCanvas canvas, SKRect r, string text, SKColor bg, bool lit)
    {
        using var fill = new SKPaint { IsAntialias = true, Color = bg };
        canvas.DrawRoundRect(r, 1.5f, 1.5f, fill);
        using var rim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = lit ? SKColors.White.WithAlpha(160) : new SKColor(148, 163, 184, 65) };
        canvas.DrawRoundRect(r, 1.5f, 1.5f, rim);
        SkiaLightingHelper.DrawCenteredText(canvas, text, r.MidX, r.MidY + 3f, 8.6f, lit ? SKColor.Parse("#040712") : SKColor.Parse("#CBD5E1"));
    }
}
