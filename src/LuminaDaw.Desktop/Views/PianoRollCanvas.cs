using Avalonia.Input;
using LuminaDaw.Core.Helpers;
using LuminaDaw.Core.Objects;
using LuminaDaw.Desktop.Controllers;
using LuminaDaw.Desktop.Helpers;
using LuminaDaw.Desktop.Objects;
using SkiaSharp;

namespace LuminaDaw.Desktop.Views;

/// <summary>
/// Fast single-click Piano Roll with right-click paint-delete, scale highlighting,
/// inline MPE per-note pitch curves, and velocity/probability bar lane.
/// </summary>
public sealed class PianoRollCanvas : GpuCanvasBase
{
    private readonly StudioUiController _ui;
    private const float KeyWidth = 64f;
    private const float TopHeader = 28f;
    private const float VelocityLaneH = 68f;
    private const float RowH = 16f;
    private const float PxPerBeat = 88f;
    private int _topPitch = 84; // Auto-framed per active clip
    private string? _lastClipId;
    private bool _rightErasing;
    private double _lastNoteLength = 0.5;

    public PianoRollCanvas(StudioUiController ui)
    {
        _ui = ui;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var clip = _ui.MidiCtrl.GetActiveMidiClip();
        if (clip is null) return;

        var pt = e.GetPosition(this);
        var props = e.GetCurrentPoint(this).Properties;
        int pitch = _topPitch - (int)((pt.Y - TopHeader) / RowH);
        if (pitch < 24 || pitch > 108) return;

        if (pt.X < KeyWidth)
        {
            _ui.MidiCtrl.TriggerPreviewNote(pitch, true, 110);
            return;
        }

        double beat = Math.Max(0, (pt.X - KeyWidth) / PxPerBeat);
        double snappedBeat = Math.Floor(beat * 4.0) / 4.0;

        if (props.IsRightButtonPressed)
        {
            _rightErasing = true;
            EraseNoteAt(clip, pitch, beat);
            return;
        }

        // Single-click draw (matches last note length!)
        var existing = clip.Notes.FirstOrDefault(n => n.Pitch == pitch && beat >= n.StartBeat && beat <= n.EndBeat);
        if (existing is null)
        {
            var added = clip.AddNote(pitch, snappedBeat, _lastNoteLength, 108);
            _ui.MidiCtrl.TriggerPreviewNote(pitch, true, 108);
            _ui.SetStatus($"Added {added.NoteLabel} at beat {snappedBeat:F2}");
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_rightErasing) return;
        var clip = _ui.MidiCtrl.GetActiveMidiClip();
        if (clip is null) return;
        var pt = e.GetPosition(this);
        int pitch = _topPitch - (int)((pt.Y - TopHeader) / RowH);
        double beat = Math.Max(0, (pt.X - KeyWidth) / PxPerBeat);
        EraseNoteAt(clip, pitch, beat);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _rightErasing = false;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _topPitch = Math.Clamp(_topPitch + (e.Delta.Y > 0 ? 2 : -2), 48, 108);
    }

    private void EraseNoteAt(MidiClipObject clip, int pitch, double beat)
    {
        int removed = clip.Notes.RemoveAll(n => n.Pitch == pitch && beat >= n.StartBeat - 0.05 && beat <= n.EndBeat + 0.05);
        if (removed > 0) _ui.SetStatus($"Erased {removed} note(s)");
    }

    protected override void RenderSkia(SKCanvas canvas, SKRect bounds, double timeSec, double dt)
    {
        var theme = _ui.Theme;
        bool bloom = theme.EffectsTier != VisualEffectsTier.ReducedMotion;
        var clip = _ui.MidiCtrl.GetActiveMidiClip();

        if (clip is not null && clip.Id != _lastClipId)
        {
            _lastClipId = clip.Id;
            if (clip.Notes.Count > 0)
            {
                int midPitch = (clip.Notes.Min(n => n.Pitch) + clip.Notes.Max(n => n.Pitch)) / 2;
                _topPitch = Math.Clamp(midPitch + 14, 48, 108);
            }
        }

        SkiaLightingHelper.DrawGlassCard(canvas, new SKRect(2, 2, bounds.Width - 2, bounds.Height - 2), 10f, theme);

        float gridBottom = bounds.Height - VelocityLaneH - 4;
        int visibleRows = (int)((gridBottom - TopHeader) / RowH);

        // Header instruction strip
        using var hdrFont = new SKFont(SKTypeface.Default, 11f);
        using var hdrTxt = new SKPaint { IsAntialias = true, Color = theme.TextPrimary };
        string clipTitle = clip is not null ? $"Piano Roll: {clip.Name} | Scale: A {clip.ScaleName} | Left-Click: Draw | Right-Drag: Paint-Delete" : "Select a MIDI Track";
        canvas.DrawText(clipTitle, 14, 19, hdrFont, hdrTxt);

        // Piano keys & scale-highlighted horizontal lanes
        using var keyFont = new SKFont(SKTypeface.Default, 9.5f);
        for (int r = 0; r < visibleRows; r++)
        {
            int pitch = _topPitch - r;
            if (pitch < 0) break;
            float y = TopHeader + r * RowH;
            int pc = pitch % 12;
            bool isBlack = pc is 1 or 3 or 6 or 8 or 10;
            bool inScale = MidiFileHelper.IsPitchInScale(pitch, 9, clip?.ScaleName ?? "Minor"); // A Minor

            var rowRect = new SKRect(KeyWidth, y, bounds.Width - 4, y + RowH);
            using var rowFill = new SKPaint
            {
                Color = inScale ? new SKColor(28, 38, 68, 110) : new SKColor(9, 13, 24, 175)
            };
            canvas.DrawRect(rowRect, rowFill);

            using var sep = new SKPaint { Color = theme.GridMinor, StrokeWidth = 0.8f };
            canvas.DrawLine(KeyWidth, y + RowH, bounds.Width - 4, y + RowH, sep);

            // Piano Key
            var keyRect = new SKRect(6, y, KeyWidth - 2, y + RowH - 1);
            using var keyFill = new SKPaint { Color = isBlack ? SKColor.Parse("#0F172A") : SKColor.Parse("#CBD5E1") };
            canvas.DrawRoundRect(keyRect, 2f, 2f, keyFill);

            if (pc == 0 || pc == 9)
            {
                using var kTxt = new SKPaint { IsAntialias = true, Color = isBlack ? theme.TextPrimary : SKColor.Parse("#0F172A") };
                canvas.DrawText(pc == 0 ? $"C{(pitch / 12) - 1}" : $"A{(pitch / 12) - 1}", 12, y + 11.5f, keyFont, kTxt);
            }
        }

        // Beat vertical lines
        using var majorPen = new SKPaint { Color = theme.GridMajor, StrokeWidth = 1f };
        using var minorPen = new SKPaint { Color = theme.GridMinor, StrokeWidth = 0.8f };
        for (int s = 0; s <= 64; s++)
        {
            float x = KeyWidth + s * (PxPerBeat * 0.25f);
            if (x > bounds.Width - 4) break;
            canvas.DrawLine(x, TopHeader, x, gridBottom, (s % 4 == 0) ? majorPen : minorPen);
        }

        // Draw MIDI Notes + Inline MPE Pitch Curves + Velocity Bars
        if (clip is not null)
        {
            SKColor accent = SkiaLightingHelper.ParseHex(clip.ColorHex, theme.AccentViolet);
            foreach (var note in clip.Notes)
            {
                int row = _topPitch - note.Pitch;
                if (row < 0 || row >= visibleRows) continue;

                float x0 = KeyWidth + (float)(note.StartBeat * PxPerBeat);
                float x1 = KeyWidth + (float)(note.EndBeat * PxPerBeat);
                float y0 = TopHeader + row * RowH + 1.5f;
                var nRect = new SKRect(x0, y0, Math.Max(x0 + 8f, x1 - 1f), y0 + RowH - 3f);

                using var nGrad = new SKPaint
                {
                    IsAntialias = true,
                    Shader = SKShader.CreateLinearGradient(
                        new SKPoint(nRect.Left, nRect.Top), new SKPoint(nRect.Right, nRect.Bottom),
                        [accent, theme.AccentCyan], SKShaderTileMode.Clamp)
                };
                canvas.DrawRoundRect(nRect, 4f, 4f, nGrad);

                using var rim = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1f, Color = SKColors.White.WithAlpha(160) };
                canvas.DrawRoundRect(nRect, 4f, 4f, rim);

                // Inline MPE Pitch Curve drawn directly across note bar!
                if (note.MpePitchCurve.Count >= 2)
                {
                    using var mpePath = new SKPath();
                    for (int k = 0; k < note.MpePitchCurve.Count; k++)
                    {
                        var ptMpe = note.MpePitchCurve[k];
                        float mx = nRect.Left + (float)ptMpe.NormTime * nRect.Width;
                        float my = nRect.MidY - (float)ptMpe.Semitones * 10f;
                        if (k == 0) mpePath.MoveTo(mx, my);
                        else mpePath.LineTo(mx, my);
                    }
                    using var mpePen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2f, Color = SKColor.Parse("#FDE047") };
                    canvas.DrawPath(mpePath, mpePen);
                }

                // Velocity stalk in bottom lane
                float velH = (note.Velocity / 127f) * (VelocityLaneH - 16f);
                var velRect = new SKRect(x0, bounds.Height - 8 - velH, x0 + 6f, bounds.Height - 8);
                using var velPaint = new SKPaint { IsAntialias = true, Color = accent.WithAlpha(220) };
                canvas.DrawRoundRect(velRect, 2f, 2f, velPaint);
            }
        }

        // Playhead inside Piano Roll
        double localPlay = _ui.Transport.CurrentBeat % Math.Max(1.0, clip?.LoopLengthBeats ?? 8.0);
        float px = KeyWidth + (float)(localPlay * PxPerBeat);
        if (px >= KeyWidth && px <= bounds.Width - 4)
            SkiaLightingHelper.DrawEmissiveLine(canvas, new SKPoint(px, TopHeader), new SKPoint(px, bounds.Height - 6), theme.AccentCyan, 2f, 7f, bloom);
    }
}
