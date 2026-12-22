using Avalonia.Input;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Hardware-accelerated Arrangement Timeline displaying GPU mipmapped waveforms, MIDI clips,
/// Bezier automation overlays, track headers with live LED meters, and a glowing laser playhead.
/// </summary>
public sealed class TimelineCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;
    private readonly SpringStateObject _playheadSpring = new(0.0);
    private const float HeaderWidth = 216f;
    private const float RulerHeight = 34f;
    private const float TrackHeight = 84f;

    public TimelineCanvas(StudioUiController ui)
    {
        _ui = ui;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetPosition(this);
        double pxPerBeat = _ui.TimelineZoomPixelsPerBeat;

        if (pt.Y <= RulerHeight && pt.X >= HeaderWidth)
        {
            double beat = Math.Max(0, (pt.X - HeaderWidth) / pxPerBeat + _ui.TimelineScrollBeat);
            _ui.Transport.SeekBeat(beat);
            return;
        }

        int trackIdx = (int)((pt.Y - RulerHeight) / TrackHeight);
        if (trackIdx >= 0 && trackIdx < _ui.Project.Tracks.Count)
        {
            var track = _ui.Project.Tracks[trackIdx];
            _ui.ProjectCtrl.SelectTrack(track);

            if (pt.X < HeaderWidth)
            {
                // Quick M / S buttons inside track header
                float relX = (float)pt.X;
                float relY = (float)(pt.Y - RulerHeight - trackIdx * TrackHeight);
                if (relY >= 46 && relY <= 68)
                {
                    if (relX >= 14 && relX <= 42) { track.IsMuted = !track.IsMuted; _ui.SetStatus($"{track.Name} Mute: {track.IsMuted}"); }
                    else if (relX >= 48 && relX <= 76) { track.IsSolo = !track.IsSolo; _ui.SetStatus($"{track.Name} Solo: {track.IsSolo}"); }
                    else if (relX >= 82 && relX <= 116) { track.IsArmed = !track.IsArmed; _ui.SetStatus($"{track.Name} Arm: {track.IsArmed}"); }
                }
            }
            else if (e.ClickCount >= 2 && track is MidiTrackObject)
            {
                _ui.SwitchTab(StudioTabKind.PianoRoll);
            }
            else if (pt.X >= HeaderWidth)
            {
                double beat = Math.Max(0, (pt.X - HeaderWidth) / pxPerBeat + _ui.TimelineScrollBeat);
                _ui.Transport.SeekBeat(beat);
            }
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
            _ui.TimelineZoomPixelsPerBeat = Math.Clamp(_ui.TimelineZoomPixelsPerBeat * (e.Delta.Y > 0 ? 1.15 : 0.87), 22.0, 220.0);
        else
            _ui.TimelineScrollBeat = Math.Max(0.0, _ui.TimelineScrollBeat - e.Delta.Y * 2.0);
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        var theme = _ui.Theme;
        bool bloom = theme.EffectsTier != VisualEffectsTier.ReducedMotion;
        float pxPerBeat = (float)_ui.TimelineZoomPixelsPerBeat;
        double scrollBeat = _ui.TimelineScrollBeat;

        // Main timeline sharp chassis container
        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(1, 1, bounds.Width - 1, bounds.Height - 1), 2.5f, theme);

        // Ruler bar
        var rulerRect = new SKRect(HeaderWidth, 1, bounds.Width - 1, RulerHeight);
        using var rulerBg = new SKPaint { Color = new SKColor(8, 12, 26, 232) };
        canvas.DrawRect(rulerRect, rulerBg);

        // Loop range glowing Blue -> Pink -> Yellow bracket
        if (_ui.Project.IsLoopEnabled)
        {
            float lx0 = HeaderWidth + (float)((_ui.Project.LoopStartBeat - scrollBeat) * pxPerBeat);
            float lx1 = HeaderWidth + (float)((_ui.Project.LoopEndBeat - scrollBeat) * pxPerBeat);
            var loopRect = new SKRect(Math.Max(HeaderWidth, lx0), 3, Math.Min(bounds.Width - 3, lx1), 9);
            if (loopRect.Width > 2)
            {
                using var loopGrad = new SKPaint
                {
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(loopRect.Left, 0), new SKPoint(loopRect.Right, 0),
                        [theme.AccentBlue, theme.AccentPink, theme.AccentYellow], SKShaderTileMode.Clamp)
                };
                canvas.DrawRect(loopRect, loopGrad);
            }
        }

        // Beat & bar vertical grid lines
        using var majorPen = new SKPaint { Color = theme.GridMajor, StrokeWidth = 1f };
        using var minorPen = new SKPaint { Color = theme.GridMinor, StrokeWidth = 1f };
        using var rulerFont = new SKFont(SKTypeface.Default, 10.5f);
        using var rulerText = new SKPaint { IsAntialias = true, Color = theme.TextMuted };

        int totalBeats = (int)_ui.Project.TotalBeats;
        for (int b = 0; b <= totalBeats; b++)
        {
            float x = HeaderWidth + (float)((b - scrollBeat) * pxPerBeat);
            if (x < HeaderWidth || x > bounds.Width) continue;
            bool isBar = (b % Math.Max(1, _ui.Project.TimeSigNumerator)) == 0;
            canvas.DrawLine(x, RulerHeight, x, bounds.Height - 4, isBar ? majorPen : minorPen);
            if (isBar)
                canvas.DrawText($"{(b / Math.Max(1, _ui.Project.TimeSigNumerator)) + 1}", x + 4, RulerHeight - 8, rulerFont, rulerText);
        }

        // Draw Tracks
        var tracks = _ui.Project.Tracks;
        for (int i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            float y0 = RulerHeight + i * TrackHeight;
            if (y0 > bounds.Height) break;
            float y1 = y0 + TrackHeight - 4;
            bool selected = _ui.ProjectCtrl.SelectedTrack?.Id == track.Id;
            SKColor accent = SkiaLightingHelper.ParseHex(track.ColorHex, theme.AccentBlue);

            // Track lane subtle tint
            var laneRect = new SKRect(HeaderWidth, y0 + 2, bounds.Width - 4, y1);
            using var laneFill = new SKPaint { Color = selected ? accent.WithAlpha(24) : new SKColor(8, 13, 28, 138) };
            canvas.DrawRect(laneRect, laneFill);

            // Sharp Track Header card
            var hdrRect = new SKRect(6, y0 + 2, HeaderWidth - 5, y1);
            SkiaLightingHelper.DrawGlassCard(canvas, hdrRect, 2f, theme, selected ? accent : null);

            // Crisp neon bar on header left edge
            using var stripe = new SKPaint { Color = accent, IsAntialias = true };
            canvas.DrawRect(new SKRect(hdrRect.Left + 1, hdrRect.Top + 1, hdrRect.Left + 5, hdrRect.Bottom - 1), stripe);

            using var titleFont = new SKFont(SKTypeface.Default, 12f);
            using var titlePaint = new SKPaint { IsAntialias = true, Color = theme.TextPrimary };
            canvas.DrawText(track.Name, hdrRect.Left + 13, hdrRect.Top + 20, titleFont, titlePaint);

            using var subFont = new SKFont(SKTypeface.Default, 9.5f);
            using var subPaint = new SKPaint { IsAntialias = true, Color = theme.TextMuted };
            canvas.DrawText($"{track.TrackKind.ToUpperInvariant()} | {track.VolumeDb:+0.0;-0.0;0.0} dB | {track.Effects.Count} FX", hdrRect.Left + 13, hdrRect.Top + 35, subFont, subPaint);

            // Sharp M / S / ARM hardware LED buttons
            DrawSmallPill(canvas, new SKRect(14, y0 + 46, 40, y0 + 66), "M", track.IsMuted ? theme.AccentYellow : new SKColor(22, 32, 56, 220), track.IsMuted);
            DrawSmallPill(canvas, new SKRect(45, y0 + 46, 71, y0 + 66), "S", track.IsSolo ? theme.AccentBlue : new SKColor(22, 32, 56, 220), track.IsSolo);
            DrawSmallPill(canvas, new SKRect(76, y0 + 46, 114, y0 + 66), "ARM", track.IsArmed ? theme.AccentPink : new SKColor(22, 32, 56, 220), track.IsArmed);

            // Mini Dual LED Meter inside header right
            float mL = (float)Math.Clamp(track.PeakLeft, 0.0, 1.0);
            float mR = (float)Math.Clamp(track.PeakRight, 0.0, 1.0);
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(hdrRect.Right - 22, hdrRect.Top + 8, hdrRect.Right - 14, hdrRect.Bottom - 8), mL, (float)track.RmsLeft, bloom);
            SkiaLightingHelper.DrawLedMeter(canvas, new SKRect(hdrRect.Right - 12, hdrRect.Top + 8, hdrRect.Right - 4, hdrRect.Bottom - 8), mR, (float)track.RmsRight, bloom);

            // Render Audio or MIDI Clips
            canvas.Save();
            canvas.ClipRect(laneRect);

            if (track is AudioTrackObject at)
            {
                foreach (var clip in at.Clips)
                    DrawAudioClip(canvas, clip, y0 + 6, y1 - 4, pxPerBeat, scrollBeat, theme, bloom);
            }
            else if (track is MidiTrackObject mt)
            {
                foreach (var clip in mt.Clips)
                    DrawMidiClip(canvas, clip, y0 + 6, y1 - 4, pxPerBeat, scrollBeat, theme, bloom);
            }

            // Automation curve overlay
            foreach (var lane in track.AutomationLanes.Where(a => a.IsEnabled && a.Points.Count >= 2))
            {
                using var path = new SKPath();
                for (int p = 0; p < lane.Points.Count; p++)
                {
                    float px = HeaderWidth + (float)((lane.Points[p].Beat - scrollBeat) * pxPerBeat);
                    float normY = (float)Math.Clamp((lane.Points[p].Value + 24.0) / 30.0, 0.05, 0.95);
                    float py = y1 - 6 - normY * (TrackHeight - 24);
                    if (p == 0) path.MoveTo(px, py);
                    else path.LineTo(px, py);
                }
                using var autoPen = new SKPaint
                {
                    IsAntialias = true,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 2f,
                    Color = SKColor.Parse("#FDE047").WithAlpha(210)
                };
                canvas.DrawPath(path, autoPen);
            }

            canvas.Restore();
        }

        // Smooth glowing Laser Yellow Playhead
        _playheadSpring.Target = _ui.Transport.CurrentBeat;
        double smoothBeat = _ui.Transport.IsPlaying ? _ui.Transport.CurrentBeat : _playheadSpring.Step(dt, 280, 28);
        float playX = HeaderWidth + (float)((smoothBeat - scrollBeat) * pxPerBeat);
        if (playX >= HeaderWidth && playX <= bounds.Width - 2)
        {
            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(playX, 2), new SKPoint(playX, bounds.Height - 4), theme.AccentYellow, 1.8f, 7f, bloom);
            using var head = new SKPath();
            head.MoveTo(playX - 6, 2);
            head.LineTo(playX + 6, 2);
            head.LineTo(playX, 11);
            head.Close();
            using var headPaint = new SKPaint { IsAntialias = true, Color = theme.AccentYellow };
            canvas.DrawPath(head, headPaint);
        }
    }

    private static void DrawAudioClip(SKCanvas canvas, AudioClipObject clip, float y0, float y1, float pxPerBeat, double scrollBeat, ThemePaletteObject theme, bool bloom)
    {
        float x0 = HeaderWidth + (float)((clip.StartBeat - scrollBeat) * pxPerBeat);
        float x1 = HeaderWidth + (float)((clip.EndBeat - scrollBeat) * pxPerBeat);
        if (x1 < HeaderWidth || x0 > 4000) return;

        var rect = new SKRect(x0, y0, x1, y1);
        SKColor accent = SkiaLightingHelper.ParseHex(clip.ColorHex, theme.AccentBlue);

        using var bg = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Left, rect.Bottom),
                [accent.WithAlpha(78), accent.WithAlpha(20)], SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rect, 2f, 2f, bg);

        // Crisp 16px clip header strip
        using var hdrBar = new SKPaint { Color = accent.WithAlpha(115) };
        canvas.DrawRect(new SKRect(rect.Left, rect.Top, rect.Right, rect.Top + 16), hdrBar);

        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f, Color = accent.WithAlpha(210) };
        canvas.DrawRoundRect(rect, 2f, 2f, border);

        // GPU Mipmapped Waveform
        if (clip.Buffer is { FrameCount: > 0 } buf)
        {
            float midY = (rect.Top + 17 + rect.Bottom) * 0.5f;
            float halfH = (rect.Height - 20) * 0.46f;
            int widthPx = Math.Max(1, (int)rect.Width);
            int step = Math.Max(1, widthPx / 260);
            using var wavePen = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1.2f, step * 0.85f), Color = accent.WithAlpha(240) };

            for (int px = 0; px < widthPx; px += step)
            {
                int f0 = (int)((double)px / widthPx * buf.FrameCount);
                int f1 = (int)((double)(px + step) / widthPx * buf.FrameCount);
                var (minV, maxV) = buf.GetPeakRange(f0, Math.Max(f0 + 1, f1));
                float wx = rect.Left + px;
                canvas.DrawLine(wx, midY - maxV * halfH, wx, midY - minV * halfH, wavePen);
            }
        }

        using var font = new SKFont(SKTypeface.Default, 10f);
        using var txt = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#050814") };
        string badge = clip.ClipEffects.Count > 0 ? $" [FX:{clip.ClipEffects.Count}]" : "";
        canvas.DrawText(clip.Name + badge, rect.Left + 6, rect.Top + 12, font, txt);
    }

    private static void DrawMidiClip(SKCanvas canvas, MidiClipObject clip, float y0, float y1, float pxPerBeat, double scrollBeat, ThemePaletteObject theme, bool bloom)
    {
        float x0 = HeaderWidth + (float)((clip.StartBeat - scrollBeat) * pxPerBeat);
        float x1 = HeaderWidth + (float)((clip.EndBeat - scrollBeat) * pxPerBeat);
        var rect = new SKRect(x0, y0, x1, y1);
        SKColor accent = SkiaLightingHelper.ParseHex(clip.ColorHex, theme.AccentPink);

        using var bg = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Left, rect.Bottom),
                [accent.WithAlpha(72), accent.WithAlpha(18)], SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rect, 2f, 2f, bg);

        using var hdrBar = new SKPaint { Color = accent.WithAlpha(115) };
        canvas.DrawRect(new SKRect(rect.Left, rect.Top, rect.Right, rect.Top + 16), hdrBar);

        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.1f, Color = accent.WithAlpha(205) };
        canvas.DrawRoundRect(rect, 2f, 2f, border);

        if (clip.Notes.Count > 0)
        {
            int minP = clip.Notes.Min(n => n.Pitch) - 2;
            int maxP = Math.Max(minP + 12, clip.Notes.Max(n => n.Pitch) + 2);
            double loopLen = clip.IsLoopEnabled && clip.LoopLengthBeats > 0.25 ? clip.LoopLengthBeats : clip.LengthBeats;
            int reps = Math.Max(1, (int)Math.Ceiling(clip.LengthBeats / loopLen));

            using var notePaint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(225) };
            for (int r = 0; r < reps; r++)
            {
                foreach (var n in clip.Notes)
                {
                    double ns = clip.StartBeat + r * loopLen + n.StartBeat;
                    if (ns >= clip.EndBeat) continue;
                    float nx0 = HeaderWidth + (float)((ns - scrollBeat) * pxPerBeat);
                    float nx1 = HeaderWidth + (float)((Math.Min(clip.EndBeat, ns + n.LengthBeats) - scrollBeat) * pxPerBeat);
                    float normY = (float)(n.Pitch - minP) / Math.Max(1, maxP - minP);
                    float ny = (rect.Bottom - 6) - normY * (rect.Height - 25);
                    canvas.DrawRect(new SKRect(nx0, ny - 2.2f, Math.Max(nx0 + 3f, nx1), ny + 2.2f), notePaint);
                }
            }
        }

        using var font = new SKFont(SKTypeface.Default, 10f);
        using var txt = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#050814") };
        canvas.DrawText($"{clip.Name} ({clip.Notes.Count} notes)", rect.Left + 6, rect.Top + 12, font, txt);
    }

    private static void DrawSmallPill(SKCanvas canvas, SKRect r, string label, SKColor bg, bool lit)
    {
        using var fill = new SKPaint { IsAntialias = true, Color = bg };
        canvas.DrawRoundRect(r, 1.5f, 1.5f, fill);
        using var rim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f, Color = lit ? SKColors.White.WithAlpha(160) : new SKColor(148, 163, 184, 65) };
        canvas.DrawRoundRect(r, 1.5f, 1.5f, rim);
        SkiaLightingHelper.DrawCenteredText(canvas, label, r.MidX, r.MidY + 3.5f, 9f, lit ? SKColor.Parse("#040712") : SKColor.Parse("#CBD5E1"));
    }
}
