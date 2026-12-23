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
    private const float HeaderWidth = 192f;
    private const float RulerHeight = 26f;
    private const float TrackHeight = 68f;
    private float _verticalScrollPx;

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

        int trackIdx = (int)((pt.Y + _verticalScrollPx - RulerHeight) / TrackHeight);
        if (trackIdx >= 0 && trackIdx < _ui.Project.Tracks.Count)
        {
            var track = _ui.Project.Tracks[trackIdx];
            _ui.ProjectCtrl.SelectTrack(track);

            if (pt.X < HeaderWidth)
            {
                // Exact 1:1 hit-boxes matching drawn M / S / ARM rects (12..36, 40..64, 68..102)
                float relX = (float)pt.X;
                float relY = (float)(pt.Y + _verticalScrollPx - RulerHeight - trackIdx * TrackHeight);
                if (relY >= 38 && relY <= 56)
                {
                    if (relX >= 12 && relX <= 36) { track.IsMuted = !track.IsMuted; _ui.SetStatus($"{track.Name} Mute: {track.IsMuted}"); }
                    else if (relX >= 40 && relX <= 64) { track.IsSolo = !track.IsSolo; _ui.SetStatus($"{track.Name} Solo: {track.IsSolo}"); }
                    else if (relX >= 68 && relX <= 102) { track.IsArmed = !track.IsArmed; _ui.SetStatus($"{track.Name} Arm: {track.IsArmed}"); }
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
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            _ui.TimelineScrollBeat = Math.Max(0.0, _ui.TimelineScrollBeat - e.Delta.Y * 2.0);
        else
        {
            float maxScroll = Math.Max(0f, _ui.Project.Tracks.Count * TrackHeight - (float)(Bounds.Height - RulerHeight) + 12f);
            _verticalScrollPx = Math.Clamp(_verticalScrollPx - (float)e.Delta.Y * 36f, 0f, maxScroll);
        }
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

        // Loop range thin hairline Electric Blue bracket
        if (_ui.Project.IsLoopEnabled)
        {
            float lx0 = HeaderWidth + (float)((_ui.Project.LoopStartBeat - scrollBeat) * pxPerBeat);
            float lx1 = HeaderWidth + (float)((_ui.Project.LoopEndBeat - scrollBeat) * pxPerBeat);
            var loopRect = new SKRect(Math.Max(HeaderWidth, lx0), 3, Math.Min(bounds.Width - 3, lx1), 5);
            if (loopRect.Width > 2)
            {
                using var loopGrad = new SKPaint
                {
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(loopRect.Left, 0), new SKPoint(loopRect.Right, 0),
                        [SKColor.Parse("#0284C7"), theme.AccentBlue, SKColor.Parse("#7DD3FC")], SKShaderTileMode.Clamp)
                };
                canvas.DrawRect(loopRect, loopGrad);
            }
        }

        // Beat & bar vertical grid lines
        using var majorPen = new SKPaint { Color = theme.GridMajor, StrokeWidth = 1f };
        using var minorPen = new SKPaint { Color = theme.GridMinor, StrokeWidth = 1f };
        using var rulerFont = new SKFont(theme.MonoTypeface, 10f);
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

        // Draw Tracks (with vertical scroll clipping below ruler)
        canvas.Save();
        canvas.ClipRect(new SKRect(2, RulerHeight, bounds.Width - 2, bounds.Height - 2));
        var tracks = _ui.Project.Tracks;
        for (int i = 0; i < tracks.Count; i++)
        {
            var track = tracks[i];
            float y0 = RulerHeight + i * TrackHeight - _verticalScrollPx;
            if (y0 + TrackHeight < RulerHeight) continue;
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

            // Thin 1.5px accent hairline on header left edge
            using var stripe = new SKPaint { Color = accent, IsAntialias = true };
            canvas.DrawRect(new SKRect(hdrRect.Left + 0.5f, hdrRect.Top + 1, hdrRect.Left + 2f, hdrRect.Bottom - 1), stripe);

            string safeTitle = SkiaLightingHelper.TruncateWithEllipsis(track.Name, hdrRect.Width - 40f, 12f, theme.UiTypeface, theme.LetterSpacing);
            SkiaLightingHelper.DrawTrackedText(canvas, safeTitle, hdrRect.Left + 11, hdrRect.Top + 17, 12f, theme.TextPrimary, theme.UiTypeface, theme.LetterSpacing);
            SkiaLightingHelper.DrawTrackedText(canvas, $"{track.TrackKind.ToUpperInvariant()} | {track.VolumeDb:+0.0;-0.0;0.0} dB | {track.Effects.Count} FX", hdrRect.Left + 11, hdrRect.Top + 30, 8.8f, theme.TextMuted, theme.MonoTypeface, 0.35f);

            // Compact M / S / ARM hardware LED buttons
            DrawSmallPill(canvas, new SKRect(12, y0 + 38, 36, y0 + 56), "M", theme.AccentYellow, track.IsMuted, theme.UiTypeface, theme.LetterSpacing);
            DrawSmallPill(canvas, new SKRect(40, y0 + 38, 64, y0 + 56), "S", theme.AccentBlue, track.IsSolo, theme.UiTypeface, theme.LetterSpacing);
            DrawSmallPill(canvas, new SKRect(68, y0 + 38, 102, y0 + 56), "ARM", theme.AccentPink, track.IsArmed, theme.UiTypeface, theme.LetterSpacing);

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
                    DrawAudioClip(canvas, clip, y0 + 2, y1, pxPerBeat, scrollBeat, theme, bloom);
            }
            else if (track is MidiTrackObject mt)
            {
                foreach (var clip in mt.Clips)
                    DrawMidiClip(canvas, clip, y0 + 2, y1, pxPerBeat, scrollBeat, theme, bloom);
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
                    StrokeWidth = 1.1f,
                    Color = theme.AccentYellow.WithAlpha(200)
                };
                canvas.DrawPath(path, autoPen);
            }

            canvas.Restore();
        }
        canvas.Restore(); // End vertical scroll clip

        // Smooth glowing Laser Yellow Playhead
        _playheadSpring.Target = _ui.Transport.CurrentBeat;
        double smoothBeat = _ui.Transport.IsPlaying ? _ui.Transport.CurrentBeat : _playheadSpring.Step(dt, 280, 28);
        float playX = HeaderWidth + (float)((smoothBeat - scrollBeat) * pxPerBeat);
        if (playX >= HeaderWidth && playX <= bounds.Width - 2)
        {
            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(playX, 2), new SKPoint(playX, bounds.Height - 4), theme.AccentYellow, 1.1f, 4f, bloom);
            using var head = new SKPath();
            head.MoveTo(playX - 4.5f, 2);
            head.LineTo(playX + 4.5f, 2);
            head.LineTo(playX, 8.5f);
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

        using var bg = new SKPaint { IsAntialias = true, Color = new SKColor(12, 18, 34, 212) };
        canvas.DrawRoundRect(rect, 2f, 2f, bg);

        using var hdrBar = new SKPaint { Color = new SKColor(18, 26, 48, 232) };
        canvas.DrawRect(new SKRect(rect.Left + 1, rect.Top + 1, rect.Right - 1, rect.Top + 15), hdrBar);

        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f, Color = accent.WithAlpha(140) };
        canvas.DrawRoundRect(rect, 2f, 2f, border);

        // GPU Mipmapped Waveform
        if (clip.Buffer is { FrameCount: > 0 } buf)
        {
            float midY = (rect.Top + 16 + rect.Bottom) * 0.5f;
            float halfH = (rect.Height - 19) * 0.45f;
            int widthPx = Math.Max(1, (int)rect.Width);
            int step = Math.Max(1, widthPx / 260);
            using var wavePen = new SKPaint { IsAntialias = true, StrokeWidth = Math.Max(1.0f, step * 0.75f), Color = accent.WithAlpha(220) };

            for (int px = 0; px < widthPx; px += step)
            {
                int f0 = (int)((double)px / widthPx * buf.FrameCount);
                int f1 = (int)((double)(px + step) / widthPx * buf.FrameCount);
                var (minV, maxV) = buf.GetPeakRange(f0, Math.Max(f0 + 1, f1));
                float wx = rect.Left + px;
                canvas.DrawLine(wx, midY - maxV * halfH, wx, midY - minV * halfH, wavePen);
            }
        }

        string badge = clip.ClipEffects.Count > 0 ? $" [FX:{clip.ClipEffects.Count}]" : "";
        SkiaLightingHelper.DrawTrackedText(canvas, clip.Name + badge, rect.Left + 6, rect.Top + 11.5f, 10f, theme.TextPrimary, theme.UiTypeface, theme.LetterSpacing);
    }

    private static void DrawMidiClip(SKCanvas canvas, MidiClipObject clip, float y0, float y1, float pxPerBeat, double scrollBeat, ThemePaletteObject theme, bool bloom)
    {
        float x0 = HeaderWidth + (float)((clip.StartBeat - scrollBeat) * pxPerBeat);
        float x1 = HeaderWidth + (float)((clip.EndBeat - scrollBeat) * pxPerBeat);
        var rect = new SKRect(x0, y0, x1, y1);
        SKColor accent = SkiaLightingHelper.ParseHex(clip.ColorHex, theme.AccentPink);

        using var bg = new SKPaint { IsAntialias = true, Color = new SKColor(12, 18, 34, 212) };
        canvas.DrawRoundRect(rect, 2f, 2f, bg);

        using var hdrBar = new SKPaint { Color = new SKColor(18, 26, 48, 232) };
        canvas.DrawRect(new SKRect(rect.Left + 1, rect.Top + 1, rect.Right - 1, rect.Top + 15), hdrBar);

        using var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f, Color = accent.WithAlpha(140) };
        canvas.DrawRoundRect(rect, 2f, 2f, border);

        if (clip.Notes.Count > 0)
        {
            int minP = clip.Notes.Min(n => n.Pitch) - 2;
            int maxP = Math.Max(minP + 12, clip.Notes.Max(n => n.Pitch) + 2);
            double loopLen = clip.IsLoopEnabled && clip.LoopLengthBeats > 0.25 ? clip.LoopLengthBeats : clip.LengthBeats;
            int reps = Math.Max(1, (int)Math.Ceiling(clip.LengthBeats / loopLen));

            using var notePaint = new SKPaint { IsAntialias = true, Color = accent.WithAlpha(225) };
            for (int r = 0; r < reps; r++)
            {
                foreach (var n in clip.Notes)
                {
                    double ns = clip.StartBeat + r * loopLen + n.StartBeat;
                    if (ns >= clip.EndBeat) continue;
                    float nx0 = HeaderWidth + (float)((ns - scrollBeat) * pxPerBeat);
                    float nx1 = HeaderWidth + (float)((Math.Min(clip.EndBeat, ns + n.LengthBeats) - scrollBeat) * pxPerBeat);
                    float normY = (float)(n.Pitch - minP) / Math.Max(1, maxP - minP);
                    float ny = (rect.Bottom - 5) - normY * (rect.Height - 23);
                    canvas.DrawRect(new SKRect(nx0, ny - 1.5f, Math.Max(nx0 + 3f, nx1), ny + 1.5f), notePaint);
                }
            }
        }

        SkiaLightingHelper.DrawTrackedText(canvas, $"{clip.Name} ({clip.Notes.Count} notes)", rect.Left + 6, rect.Top + 11.5f, 10f, theme.TextPrimary, theme.UiTypeface, theme.LetterSpacing);
    }

    private static void DrawSmallPill(SKCanvas canvas, SKRect r, string label, SKColor accent, bool lit, SKTypeface tf, float tracking)
    {
        if (lit)
        {
            using var fill = new SKPaint { IsAntialias = true, Color = accent.WithAlpha(28) };
            canvas.DrawRoundRect(r, 1.5f, 1.5f, fill);
            using var rim = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = accent };
            canvas.DrawRoundRect(r, 1.5f, 1.5f, rim);
        }
        SkiaLightingHelper.DrawCenteredText(canvas, label, r.MidX, r.MidY + 3.5f, 9.5f, lit ? accent : SKColor.Parse("#8EA2C2"), tf, tracking);
    }
}
