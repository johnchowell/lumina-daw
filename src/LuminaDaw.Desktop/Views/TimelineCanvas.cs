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

        // Main timeline glass container
        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(2, 2, bounds.Width - 2, bounds.Height - 2), 10f, theme);

        // Ruler bar
        var rulerRect = new SKRect(HeaderWidth, 2, bounds.Width - 2, RulerHeight);
        using var rulerBg = new SKPaint { Color = new SKColor(12, 17, 34, 215) };
        canvas.DrawRect(rulerRect, rulerBg);

        // Loop range glowing bracket
        if (_ui.Project.IsLoopEnabled)
        {
            float lx0 = HeaderWidth + (float)((_ui.Project.LoopStartBeat - scrollBeat) * pxPerBeat);
            float lx1 = HeaderWidth + (float)((_ui.Project.LoopEndBeat - scrollBeat) * pxPerBeat);
            var loopRect = new SKRect(Math.Max(HeaderWidth, lx0), 4, Math.Min(bounds.Width - 4, lx1), 12);
            if (loopRect.Width > 2)
            {
                using var loopGrad = new SKPaint
                {
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(loopRect.Left, 0), new SKPoint(loopRect.Right, 0),
                        [theme.AccentCyan, theme.AccentViolet, theme.AccentMagenta], SKShaderTileMode.Clamp)
                };
                canvas.DrawRoundRect(loopRect, 3f, 3f, loopGrad);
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
            SKColor accent = SkiaLightingHelper.ParseHex(track.ColorHex, theme.AccentCyan);

            // Track lane subtle tint
            var laneRect = new SKRect(HeaderWidth, y0 + 2, bounds.Width - 4, y1);
            using var laneFill = new SKPaint { Color = selected ? accent.WithAlpha(24) : new SKColor(11, 16, 30, 120) };
            canvas.DrawRect(laneRect, laneFill);

            // Track Header glass card
            var hdrRect = new SKRect(8, y0 + 3, HeaderWidth - 6, y1);
            SkiaLightingHelper.DrawGlassCard(canvas, hdrRect, 7f, theme, selected ? accent : null);

            // Neon color stripe on header left edge
            using var stripe = new SKPaint { Color = accent, IsAntialias = true };
            canvas.DrawRoundRect(new SKRect(hdrRect.Left + 2, hdrRect.Top + 6, hdrRect.Left + 6, hdrRect.Bottom - 6), 2f, 2f, stripe);

            using var titleFont = new SKFont(SKTypeface.Default, 12.5f);
            using var titlePaint = new SKPaint { IsAntialias = true, Color = theme.TextPrimary };
            canvas.DrawText(track.Name, hdrRect.Left + 14, hdrRect.Top + 21, titleFont, titlePaint);

            using var subFont = new SKFont(SKTypeface.Default, 9.5f);
            using var subPaint = new SKPaint { IsAntialias = true, Color = theme.TextMuted };
            canvas.DrawText($"{track.TrackKind} | {track.VolumeDb:+0.0;-0.0;0.0} dB | {track.Effects.Count} FX", hdrRect.Left + 14, hdrRect.Top + 36, subFont, subPaint);

            // M / S / ARM buttons
            DrawSmallPill(canvas, new SKRect(14, y0 + 46, 40, y0 + 66), "M", track.IsMuted ? theme.AccentAmber : new SKColor(30, 41, 59, 200), track.IsMuted);
            DrawSmallPill(canvas, new SKRect(46, y0 + 46, 72, y0 + 66), "S", track.IsSolo ? theme.AccentCyan : new SKColor(30, 41, 59, 200), track.IsSolo);
            DrawSmallPill(canvas, new SKRect(78, y0 + 46, 114, y0 + 66), "ARM", track.IsArmed ? theme.AccentCrimson : new SKColor(30, 41, 59, 200), track.IsArmed);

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

        // Smooth spring-interpolated glowing cyan Playhead Laser
        _playheadSpring.Target = _ui.Transport.CurrentBeat;
        double smoothBeat = _ui.Transport.IsPlaying ? _ui.Transport.CurrentBeat : _playheadSpring.Step(dt, 280, 28);
        float playX = HeaderWidth + (float)((smoothBeat - scrollBeat) * pxPerBeat);
        if (playX >= HeaderWidth && playX <= bounds.Width - 2)
        {
            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(playX, 2), new SKPoint(playX, bounds.Height - 4), theme.AccentCyan, 2.0f, 8f, bloom);
            using var head = new SKPath();
            head.MoveTo(playX - 6, 2);
            head.LineTo(playX + 6, 2);
            head.LineTo(playX, 12);
            head.Close();
            using var headPaint = new SKPaint { IsAntialias = true, Color = theme.AccentCyan };
            canvas.DrawPath(head, headPaint);
        }
    }

    private static void DrawAudioClip(SKCanvas canvas, AudioClipObject clip, float y0, float y1, float pxPerBeat, double scrollBeat, ThemePaletteObject theme, bool bloom)
    {
        float x0 = HeaderWidth + (float)((clip.StartBeat - scrollBeat) * pxPerBeat);
        float x1 = HeaderWidth + (float)((clip.EndBeat - scrollBeat) * pxPerBeat);
        if (x1 < HeaderWidth || x0 > 4000) return;

        var rect = new SKRect(x0, y0, x1, y1);
        SKColor accent = SkiaLightingHelper.ParseHex(clip.ColorHex, theme.AccentEmerald);

        using var bg = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Left, rect.Bottom),
                [accent.WithAlpha(88), accent.WithAlpha(28)], SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rect, 6f, 6f, bg);

        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, Color = accent.WithAlpha(190) };
        canvas.DrawRoundRect(rect, 6f, 6f, border);

        // GPU Mipmapped Waveform
        if (clip.Buffer is { FrameCount: > 0 } buf)
        {
            float midY = (rect.Top + 16 + rect.Bottom) * 0.5f;
            float halfH = (rect.Height - 20) * 0.46f;
            int widthPx = Math.Max(1, (int)rect.Width);
            int step = Math.Max(1, widthPx / 260);
            using var wavePen = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1.2f, step * 0.85f), Color = accent.WithAlpha(235) };

            for (int px = 0; px < widthPx; px += step)
            {
                int f0 = (int)((double)px / widthPx * buf.FrameCount);
                int f1 = (int)((double)(px + step) / widthPx * buf.FrameCount);
                var (minV, maxV) = buf.GetPeakRange(f0, Math.Max(f0 + 1, f1));
                float wx = rect.Left + px;
                canvas.DrawLine(wx, midY - maxV * halfH, wx, midY - minV * halfH, wavePen);
            }
        }

        // Clip header label + Object FX badge
        using var font = new SKFont(SKTypeface.Default, 10.5f);
        using var txt = new SKPaint { IsAntialias = true, Color = theme.TextPrimary };
        string badge = clip.ClipEffects.Count > 0 ? $" [FX:{clip.ClipEffects.Count}]" : "";
        canvas.DrawText(clip.Name + badge, rect.Left + 7, rect.Top + 13, font, txt);
    }

    private static void DrawMidiClip(SKCanvas canvas, MidiClipObject clip, float y0, float y1, float pxPerBeat, double scrollBeat, ThemePaletteObject theme, bool bloom)
    {
        float x0 = HeaderWidth + (float)((clip.StartBeat - scrollBeat) * pxPerBeat);
        float x1 = HeaderWidth + (float)((clip.EndBeat - scrollBeat) * pxPerBeat);
        var rect = new SKRect(x0, y0, x1, y1);
        SKColor accent = SkiaLightingHelper.ParseHex(clip.ColorHex, theme.AccentViolet);

        using var bg = new SKPaint
        {
            IsAntialias = true,
            Shader = SKShader.CreateLinearGradient(
                new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Left, rect.Bottom),
                [accent.WithAlpha(82), accent.WithAlpha(24)], SKShaderTileMode.Clamp)
        };
        canvas.DrawRoundRect(rect, 6f, 6f, bg);

        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.2f, Color = accent.WithAlpha(185) };
        canvas.DrawRoundRect(rect, 6f, 6f, border);

        if (clip.Notes.Count > 0)
        {
            int minP = clip.Notes.Min(n => n.Pitch) - 2;
            int maxP = Math.Max(minP + 12, clip.Notes.Max(n => n.Pitch) + 2);
            double loopLen = clip.IsLoopEnabled && clip.LoopLengthBeats > 0.25 ? clip.LoopLengthBeats : clip.LengthBeats;
            int reps = Math.Max(1, (int)Math.Ceiling(clip.LengthBeats / loopLen));

            using var notePaint = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(215) };
            for (int r = 0; r < reps; r++)
            {
                foreach (var n in clip.Notes)
                {
                    double ns = clip.StartBeat + r * loopLen + n.StartBeat;
                    if (ns >= clip.EndBeat) continue;
                    float nx0 = HeaderWidth + (float)((ns - scrollBeat) * pxPerBeat);
                    float nx1 = HeaderWidth + (float)((Math.Min(clip.EndBeat, ns + n.LengthBeats) - scrollBeat) * pxPerBeat);
                    float normY = (float)(n.Pitch - minP) / Math.Max(1, maxP - minP);
                    float ny = (rect.Bottom - 6) - normY * (rect.Height - 24);
                    canvas.DrawRoundRect(new SKRect(nx0, ny - 2.5f, Math.Max(nx0 + 3f, nx1), ny + 2.5f), 1.5f, 1.5f, notePaint);
                }
            }
        }

        using var font = new SKFont(SKTypeface.Default, 10.5f);
        using var txt = new SKPaint { IsAntialias = true, Color = theme.TextPrimary };
        canvas.DrawText($"{clip.Name} ({clip.Notes.Count} notes)", rect.Left + 7, rect.Top + 13, font, txt);
    }

    private static void DrawSmallPill(SKCanvas canvas, SKRect r, string label, SKColor bg, bool lit)
    {
        using var fill = new SKPaint { IsAntialias = true, Color = bg };
        canvas.DrawRoundRect(r, 4f, 4f, fill);
        SkiaLightingHelper.DrawCenteredText(canvas, label, r.MidX, r.MidY + 3.5f, 9.5f, lit ? SKColor.Parse("#060812") : SKColor.Parse("#CBD5E1"));
    }
}
