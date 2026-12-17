using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;

namespace SourceGit.Views
{
    public class TimeLapseSlider : Control
    {
        public static readonly StyledProperty<Models.TimeLapseData> DataProperty =
            AvaloniaProperty.Register<TimeLapseSlider, Models.TimeLapseData>(nameof(Data));

        public static readonly StyledProperty<Models.TimeLapseMode> ModeProperty =
            AvaloniaProperty.Register<TimeLapseSlider, Models.TimeLapseMode>(nameof(Mode));

        public static readonly StyledProperty<Models.TimeLapseScale> ScaleProperty =
            AvaloniaProperty.Register<TimeLapseSlider, Models.TimeLapseScale>(nameof(Scale));

        public static readonly StyledProperty<bool> ShowBranchTrackProperty =
            AvaloniaProperty.Register<TimeLapseSlider, bool>(nameof(ShowBranchTrack), true);

        public static readonly StyledProperty<int> StartRevIndexProperty =
            AvaloniaProperty.Register<TimeLapseSlider, int>(
                nameof(StartRevIndex),
                0,
                defaultBindingMode: BindingMode.TwoWay);

        public static readonly StyledProperty<int> EndRevIndexProperty =
            AvaloniaProperty.Register<TimeLapseSlider, int>(
                nameof(EndRevIndex),
                0,
                defaultBindingMode: BindingMode.TwoWay);

        public static readonly StyledProperty<int> SelectedLineBirthRevProperty =
            AvaloniaProperty.Register<TimeLapseSlider, int>(nameof(SelectedLineBirthRev), -1);

        public static readonly StyledProperty<int> SelectedLineDeathRevProperty =
            AvaloniaProperty.Register<TimeLapseSlider, int>(nameof(SelectedLineDeathRev), int.MaxValue);

        public static readonly StyledProperty<string> AuthorFilterProperty =
            AvaloniaProperty.Register<TimeLapseSlider, string>(nameof(AuthorFilter), string.Empty);

        public Models.TimeLapseData Data
        {
            get => GetValue(DataProperty);
            set => SetValue(DataProperty, value);
        }

        public Models.TimeLapseMode Mode
        {
            get => GetValue(ModeProperty);
            set => SetValue(ModeProperty, value);
        }

        public Models.TimeLapseScale Scale
        {
            get => GetValue(ScaleProperty);
            set => SetValue(ScaleProperty, value);
        }

        public bool ShowBranchTrack
        {
            get => GetValue(ShowBranchTrackProperty);
            set => SetValue(ShowBranchTrackProperty, value);
        }

        public int StartRevIndex
        {
            get => GetValue(StartRevIndexProperty);
            set => SetValue(StartRevIndexProperty, value);
        }

        public int EndRevIndex
        {
            get => GetValue(EndRevIndexProperty);
            set => SetValue(EndRevIndexProperty, value);
        }

        public int SelectedLineBirthRev
        {
            get => GetValue(SelectedLineBirthRevProperty);
            set => SetValue(SelectedLineBirthRevProperty, value);
        }

        public int SelectedLineDeathRev
        {
            get => GetValue(SelectedLineDeathRevProperty);
            set => SetValue(SelectedLineDeathRevProperty, value);
        }

        public string AuthorFilter
        {
            get => GetValue(AuthorFilterProperty);
            set => SetValue(AuthorFilterProperty, value);
        }

        public event Action<int, int> RangeCommitted;

        static TimeLapseSlider()
        {
            AffectsRender<TimeLapseSlider>(
                DataProperty,
                ModeProperty,
                ScaleProperty,
                ShowBranchTrackProperty,
                StartRevIndexProperty,
                EndRevIndexProperty,
                SelectedLineBirthRevProperty,
                SelectedLineDeathRevProperty,
                AuthorFilterProperty);

            AffectsMeasure<TimeLapseSlider>(ShowBranchTrackProperty);
        }

        public TimeLapseSlider()
        {
            Focusable = true;
            ClipToBounds = true;
            Cursor = Cursor.Parse("Hand");
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property.Name == nameof(ActualThemeVariant))
                InvalidateVisual();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var h = ShowBranchTrack ? 68.0 : 52.0;
            var w = double.IsInfinity(availableSize.Width) ? 600.0 : availableSize.Width;
            return new Size(w, h);
        }

        public override void Render(DrawingContext context)
        {
            var bounds = Bounds;
            if (bounds.Width <= 40 || bounds.Height <= 20)
                return;

            var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
            var accent = TryFindColor("SystemAccentColor", Color.FromRgb(0, 120, 215));
            var fg1 = TryFindColor("Color.FG1", isDark ? Color.FromRgb(223, 223, 223) : Color.FromRgb(31, 31, 31));
            var fg2 = TryFindColor("Color.FG2", isDark ? Color.FromRgb(159, 159, 159) : Color.FromRgb(111, 111, 111));
            var borderColor = TryFindColor("Color.Border2", isDark ? Color.FromRgb(64, 64, 64) : Color.FromRgb(207, 207, 207));

            // Transparent hit surface
            context.FillRectangle(Brushes.Transparent, new Rect(0, 0, bounds.Width, bounds.Height));

            var data = Data;
            if (data == null || data.Revisions.Count == 0)
                return;

            var revs = data.Revisions;
            var count = revs.Count;
            var leftPad = 24.0;
            var rightPad = bounds.Width - 24.0;
            var trackWidth = Math.Max(1.0, rightPad - leftPad);

            var branchY = 10.0;
            var trackY = ShowBranchTrack ? 38.0 : 24.0;
            var labelY = trackY + 13.0;

            var typeface = new Typeface(FontFamily.Default);
            var monoTypeface = TryFindFont("Fonts.Monospace", FontFamily.Default);
            var labelTypeface = Scale == Models.TimeLapseScale.Commit ? new Typeface(monoTypeface) : typeface;

            // 1. Optional Branch / Merge / Ref Track above timeline
            if (ShowBranchTrack)
            {
                var branchLinePen = new Pen(new SolidColorBrush(borderColor, 0.7), 1);
                context.DrawLine(branchLinePen, new Point(leftPad, branchY), new Point(rightPad, branchY));

                var mergeBrush = new SolidColorBrush(isDark ? Color.FromRgb(178, 128, 255) : Color.FromRgb(124, 58, 237));
                var tagBrush = new SolidColorBrush(isDark ? Color.FromRgb(245, 180, 60) : Color.FromRgb(202, 138, 4));
                var branchBrush = new SolidColorBrush(isDark ? Color.FromRgb(68, 198, 130) : Color.FromRgb(22, 163, 74));
                var renameBrush = new SolidColorBrush(isDark ? Color.FromRgb(78, 184, 240) : Color.FromRgb(2, 132, 199));

                var lastLabelRight = double.NegativeInfinity;
                for (var i = 0; i < count; i++)
                {
                    var rev = revs[i];
                    if (!rev.HasBranchMarker)
                        continue;

                    var x = GetRevX(i, leftPad, trackWidth);

                    // Drop connector from branch track down to rail
                    var markerBrush = rev.HasDecorators
                        ? (rev.Decorators[0].IsTag ? tagBrush : branchBrush)
                        : (rev.IsMerge ? mergeBrush : renameBrush);

                    context.DrawLine(
                        new Pen(new SolidColorBrush(((SolidColorBrush)markerBrush).Color, 0.45), 1),
                        new Point(x, branchY + 3),
                        new Point(x, trackY - 3));

                    if (rev.IsMerge)
                    {
                        // Diamond marker for merge/integration event
                        var diamond = new StreamGeometry();
                        using (var gc = diamond.Open())
                        {
                            gc.BeginFigure(new Point(x, branchY - 4), true);
                            gc.LineTo(new Point(x + 4, branchY));
                            gc.LineTo(new Point(x, branchY + 4));
                            gc.LineTo(new Point(x - 4, branchY));
                            gc.EndFigure(true);
                        }
                        context.DrawGeometry(markerBrush, null, diamond);
                    }
                    else
                    {
                        context.DrawEllipse(markerBrush, null, new Point(x, branchY), 3.2, 3.2);
                    }

                    // Show decorator badge text if non-overlapping
                    if (rev.HasDecorators)
                    {
                        var text = rev.PrimaryDecorator;
                        if (text.Length > 18)
                            text = text.Substring(0, 17) + "…";

                        var ft = new FormattedText(
                            text,
                            CultureInfo.CurrentCulture,
                            FlowDirection.LeftToRight,
                            typeface,
                            10,
                            markerBrush);

                        var lx = x + 6;
                        if (lx + ft.Width > rightPad)
                            lx = x - ft.Width - 6;

                        if (lx >= lastLabelRight + 6 && lx >= leftPad)
                        {
                            context.DrawText(ft, new Point(lx, branchY - ft.Height * 0.5));
                            lastLabelRight = lx + ft.Width;
                        }
                    }
                }
            }

            // 2. Per-revision activity histogram bars & tick marks
            var authorFilter = AuthorFilter;
            var hasAuthorFilter = !string.IsNullOrEmpty(authorFilter);
            var maxLogMag = Math.Log(1.0 + Math.Max(1, data.MaxChangeMagnitude));
            var barColor = isDark ? Color.FromRgb(120, 145, 175) : Color.FromRgb(100, 125, 155);
            var authorMatchColor = isDark ? Color.FromRgb(255, 180, 50) : Color.FromRgb(217, 119, 6);
            var tickBrush = new SolidColorBrush(fg2, 0.55);
            var tickPen = new Pen(tickBrush, 1);

            var barWidth = count > 200 ? 1.5 : (count > 80 ? 2.0 : 3.0);

            for (var i = 0; i < count; i++)
            {
                var rev = revs[i];
                var x = GetRevX(i, leftPad, trackWidth);

                var revAuthor = string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name;
                var matchesAuthor = hasAuthorFilter && string.Equals(revAuthor, authorFilter, StringComparison.OrdinalIgnoreCase);

                var ratio = maxLogMag > 0 ? Math.Log(1.0 + rev.ChangeMagnitude) / maxLogMag : 0.2;
                var barH = Math.Max(2.5, ratio * 11.0);

                var bColor = matchesAuthor
                    ? authorMatchColor
                    : (hasAuthorFilter ? Color.FromArgb(65, barColor.R, barColor.G, barColor.B) : Color.FromArgb(145, barColor.R, barColor.G, barColor.B));

                context.FillRectangle(
                    new SolidColorBrush(bColor),
                    new Rect(x - barWidth * 0.5, trackY - 3 - barH, barWidth, barH));

                // Small tick mark below rail (skip dense ticks when count > 180 unless matching author or hovered)
                if (count <= 180 || i % Math.Max(1, count / 120) == 0 || i == count - 1 || matchesAuthor)
                {
                    context.DrawLine(tickPen, new Point(x, trackY + 3), new Point(x, trackY + 7));
                }
            }

            // 3. Base rail
            var railBrush = new SolidColorBrush(borderColor, isDark ? 0.9 : 0.95);
            context.DrawRectangle(railBrush, null, new RoundedRect(new Rect(leftPad, trackY - 2.5, trackWidth, 5.0), 2.5));

            // 4. Active range / progress highlight on rail
            var endIdx = Math.Clamp(EndRevIndex, 0, count - 1);
            var startIdx = Mode == Models.TimeLapseMode.MultipleRevisions
                ? Math.Clamp(StartRevIndex, 0, endIdx)
                : endIdx;

            var endX = GetRevX(endIdx, leftPad, trackWidth);
            var startX = GetRevX(startIdx, leftPad, trackWidth);

            if (Mode == Models.TimeLapseMode.SingleRevision)
            {
                var fillW = Math.Max(0, endX - leftPad);
                if (fillW > 0)
                {
                    context.DrawRectangle(
                        new SolidColorBrush(accent, 0.55),
                        null,
                        new RoundedRect(new Rect(leftPad, trackY - 2.5, fillW, 5.0), 2.5));
                }
            }
            else if (Mode == Models.TimeLapseMode.IncrementalDiffs)
            {
                var prevIdx = Math.Max(0, endIdx - 1);
                var prevX = GetRevX(prevIdx, leftPad, trackWidth);
                var segW = Math.Max(4.0, endX - prevX);
                var segX = Math.Min(prevX, endX - segW);

                if (prevX > leftPad)
                {
                    context.DrawRectangle(
                        new SolidColorBrush(accent, 0.25),
                        null,
                        new RoundedRect(new Rect(leftPad, trackY - 2.5, prevX - leftPad, 5.0), 2.5));
                }

                context.DrawRectangle(
                    new SolidColorBrush(accent, 0.85),
                    null,
                    new RoundedRect(new Rect(segX, trackY - 3.5, segW, 7.0), 3.0));
            }
            else // MultipleRevisions
            {
                var rangeW = Math.Max(4.0, endX - startX);
                var rangeBrush = new SolidColorBrush(accent, _dragTarget == DragTarget.Range ? 0.85 : 0.65);
                context.DrawRectangle(
                    rangeBrush,
                    new Pen(new SolidColorBrush(accent), 1),
                    new RoundedRect(new Rect(startX, trackY - 4.0, rangeW, 8.0), 3.0));
            }

            // 5. Selected Line's Lifetime Span Indicator (connects clicked code line back to timeline!)
            var lineBirth = SelectedLineBirthRev;
            if (lineBirth >= 0 && lineBirth < count)
            {
                var lineDeath = SelectedLineDeathRev >= count ? count - 1 : Math.Max(lineBirth, SelectedLineDeathRev);
                var bx = GetRevX(lineBirth, leftPad, trackWidth);
                var dx = GetRevX(lineDeath, leftPad, trackWidth);
                var lifeColor = isDark ? Color.FromRgb(255, 196, 61) : Color.FromRgb(234, 128, 0);
                var lifeBrush = new SolidColorBrush(lifeColor);

                // Lifetime span underline bar
                context.FillRectangle(
                    new SolidColorBrush(lifeColor, 0.85),
                    new Rect(bx, trackY + 3.0, Math.Max(2.0, dx - bx), 3.0));

                // Birth diamond marker
                var birthDiamond = new StreamGeometry();
                using (var gc = birthDiamond.Open())
                {
                    gc.BeginFigure(new Point(bx, trackY - 5.5), true);
                    gc.LineTo(new Point(bx + 4.5, trackY));
                    gc.LineTo(new Point(bx, trackY + 5.5));
                    gc.LineTo(new Point(bx - 4.5, trackY));
                    gc.EndFigure(true);
                }
                context.DrawGeometry(lifeBrush, new Pen(isDark ? Brushes.Black : Brushes.White, 1), birthDiamond);

                // Death cap if the line was deleted before the latest revision
                if (SelectedLineDeathRev < count)
                {
                    var deathBrush = new SolidColorBrush(isDark ? Color.FromRgb(248, 113, 113) : Color.FromRgb(220, 38, 38));
                    context.DrawLine(new Pen(deathBrush, 2.0), new Point(dx, trackY - 5.0), new Point(dx, trackY + 6.0));
                }
            }

            // 6. Hover indicator
            if (_hoverRevIndex >= 0 && _hoverRevIndex < count)
            {
                var hx = GetRevX(_hoverRevIndex, leftPad, trackWidth);
                context.DrawLine(
                    new Pen(new SolidColorBrush(fg1, 0.35), 1),
                    new Point(hx, ShowBranchTrack ? 2 : 4),
                    new Point(hx, trackY + 10));
                context.DrawEllipse(
                    new SolidColorBrush(fg1, 0.85),
                    null,
                    new Point(hx, trackY),
                    3.0,
                    3.0);
            }

            // 7. Scale labels (non-overlapping)
            DrawScaleLabels(context, revs, leftPad, trackWidth, labelY, labelTypeface, fg2, accent, startIdx, endIdx);

            // 8. Draggable Thumbs
            if (Mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var samePos = startIdx == endIdx;
                DrawRangeThumb(context, startX, trackY, isLeft: true, isSplit: samePos,
                    isActive: _dragTarget == DragTarget.Start || _hoverTarget == DragTarget.Start, accent, isDark);
                DrawRangeThumb(context, endX, trackY, isLeft: false, isSplit: samePos,
                    isActive: _dragTarget == DragTarget.End || _hoverTarget == DragTarget.End, accent, isDark);
            }
            else
            {
                DrawSingleThumb(context, endX, trackY,
                    isActive: _dragTarget == DragTarget.End || _hoverTarget == DragTarget.End, accent, isDark);
            }
        }

        private void DrawScaleLabels(
            DrawingContext context,
            List<Models.TimeLapseRevision> revs,
            double leftPad,
            double trackWidth,
            double labelY,
            Typeface typeface,
            Color fg2,
            Color accent,
            int startIdx,
            int endIdx)
        {
            var count = revs.Count;
            var normalBrush = new SolidColorBrush(fg2);
            var activeBrush = new SolidColorBrush(accent);
            var spanSec = Data.MaxTimestamp > Data.MinTimestamp ? Data.MaxTimestamp - Data.MinTimestamp : 0;

            // Choose candidate tick indices spaced nicely across the width
            var minGap = Scale == Models.TimeLapseScale.Commit ? 66.0 : (Scale == Models.TimeLapseScale.Date ? 78.0 : 48.0);
            var maxLabels = Math.Max(2, (int)(trackWidth / minGap));
            var step = Math.Max(1, (int)Math.Ceiling((double)(count - 1) / Math.Max(1, maxLabels - 1)));

            var labelIndices = new List<int>();
            for (var i = 0; i < count; i += step)
                labelIndices.Add(i);

            if (labelIndices.Count == 0 || labelIndices[^1] != count - 1)
                labelIndices.Add(count - 1);

            var drawnRects = new List<(double left, double right)>();

            // Always draw active thumb revision label(s) with priority
            var priorityIndices = new List<int> { endIdx };
            if (Mode == Models.TimeLapseMode.MultipleRevisions && startIdx != endIdx)
                priorityIndices.Add(startIdx);

            foreach (var idx in priorityIndices)
            {
                var x = GetRevX(idx, leftPad, trackWidth);
                var text = FormatScaleLabel(revs[idx], spanSec);
                var ft = new FormattedText(
                    text,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    new Typeface(typeface.FontFamily, FontStyle.Normal, FontWeight.Bold),
                    10.5,
                    activeBrush);

                var lx = Math.Clamp(x - ft.Width * 0.5, 4, Bounds.Width - ft.Width - 4);
                if (!OverlapsAny(drawnRects, lx, lx + ft.Width, 6))
                {
                    context.DrawText(ft, new Point(lx, labelY));
                    drawnRects.Add((lx, lx + ft.Width));
                }
            }

            foreach (var idx in labelIndices)
            {
                if (idx == endIdx || (Mode == Models.TimeLapseMode.MultipleRevisions && idx == startIdx))
                    continue;

                var x = GetRevX(idx, leftPad, trackWidth);
                var text = FormatScaleLabel(revs[idx], spanSec);
                var ft = new FormattedText(
                    text,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    10,
                    normalBrush);

                var lx = Math.Clamp(x - ft.Width * 0.5, 4, Bounds.Width - ft.Width - 4);
                if (!OverlapsAny(drawnRects, lx, lx + ft.Width, 8))
                {
                    context.DrawText(ft, new Point(lx, labelY));
                    drawnRects.Add((lx, lx + ft.Width));
                }
            }
        }

        private string FormatScaleLabel(Models.TimeLapseRevision rev, ulong spanSec)
        {
            return Scale switch
            {
                Models.TimeLapseScale.Commit => rev.MiniSHA,
                Models.TimeLapseScale.Date => FormatCompactDate(rev.AuthorTime, spanSec),
                _ => rev.NumberLabel,
            };
        }

        private static string FormatCompactDate(ulong timestamp, ulong spanSec)
        {
            var local = DateTime.UnixEpoch.AddSeconds(timestamp).ToLocalTime();
            if (spanSec < 172800) // < 2 days
                return local.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
            if (spanSec < 31536000) // < 1 year
                return local.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
            return local.ToString("yyyy/MM", CultureInfo.InvariantCulture);
        }

        private static bool OverlapsAny(List<(double left, double right)> rects, double left, double right, double margin)
        {
            foreach (var r in rects)
            {
                if (left - margin < r.right && right + margin > r.left)
                    return true;
            }
            return false;
        }

        private static void DrawSingleThumb(DrawingContext context, double x, double y, bool isActive, Color accent, bool isDark)
        {
            // Perforce-style downward-pointing pentagon thumb centered on trackY
            var fill = isActive
                ? new SolidColorBrush(accent)
                : new SolidColorBrush(isDark ? Color.FromRgb(235, 235, 235) : Color.FromRgb(255, 255, 255));
            var stroke = new Pen(new SolidColorBrush(accent), isActive ? 2.0 : 1.5);

            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                gc.BeginFigure(new Point(x - 7, y - 9), true);
                gc.LineTo(new Point(x + 7, y - 9));
                gc.LineTo(new Point(x + 7, y + 2));
                gc.LineTo(new Point(x, y + 9));
                gc.LineTo(new Point(x - 7, y + 2));
                gc.EndFigure(true);
            }

            context.DrawGeometry(fill, stroke, geo);

            // Inner vertical hairline grip
            var gripPen = new Pen(isActive ? Brushes.White : new SolidColorBrush(accent, 0.8), 1.2);
            context.DrawLine(gripPen, new Point(x, y - 5), new Point(x, y + 2));
        }

        private static void DrawRangeThumb(DrawingContext context, double x, double y, bool isLeft, bool isSplit, bool isActive, Color accent, bool isDark)
        {
            var fill = isActive
                ? new SolidColorBrush(accent)
                : new SolidColorBrush(isDark ? Color.FromRgb(235, 235, 235) : Color.FromRgb(255, 255, 255));
            var stroke = new Pen(new SolidColorBrush(accent), isActive ? 2.0 : 1.5);

            var geo = new StreamGeometry();
            using (var gc = geo.Open())
            {
                if (isLeft)
                {
                    var ox = isSplit ? -1.0 : 0.0;
                    gc.BeginFigure(new Point(x + ox - 9, y - 8), true);
                    gc.LineTo(new Point(x + ox, y - 8));
                    gc.LineTo(new Point(x + ox, y + 8));
                    gc.LineTo(new Point(x + ox - 9, y + 3));
                    gc.EndFigure(true);
                }
                else
                {
                    var ox = isSplit ? 1.0 : 0.0;
                    gc.BeginFigure(new Point(x + ox, y - 8), true);
                    gc.LineTo(new Point(x + ox + 9, y - 8));
                    gc.LineTo(new Point(x + ox + 9, y + 3));
                    gc.LineTo(new Point(x + ox, y + 8));
                    gc.EndFigure(true);
                }
            }

            context.DrawGeometry(fill, stroke, geo);
        }

        private void SetRangeValues(int newStart, int newEnd)
        {
            if (newEnd > EndRevIndex)
            {
                if (newEnd != EndRevIndex)
                    SetCurrentValue(EndRevIndexProperty, newEnd);
                if (newStart != StartRevIndex)
                    SetCurrentValue(StartRevIndexProperty, newStart);
            }
            else
            {
                if (newStart != StartRevIndex)
                    SetCurrentValue(StartRevIndexProperty, newStart);
                if (newEnd != EndRevIndex)
                    SetCurrentValue(EndRevIndexProperty, newEnd);
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);

            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;

            var data = Data;
            if (data == null || data.Revisions.Count == 0)
                return;

            Focus();
            var pos = e.GetPosition(this);
            var leftPad = 24.0;
            var trackWidth = Math.Max(1.0, Bounds.Width - 48.0);
            var count = data.Revisions.Count;
            var endIdx = Math.Clamp(EndRevIndex, 0, count - 1);
            var startIdx = Mode == Models.TimeLapseMode.MultipleRevisions
                ? Math.Clamp(StartRevIndex, 0, endIdx)
                : endIdx;

            _dragTarget = HitTestTarget(pos.X, startIdx, endIdx, leftPad, trackWidth);

            if (_dragTarget == DragTarget.Range)
            {
                _dragOriginRev = FindNearestRev(pos.X, leftPad, trackWidth);
                _dragOriginStart = startIdx;
                _dragOriginEnd = endIdx;
            }
            else if (_dragTarget == DragTarget.Start)
            {
                var nearest = FindNearestRev(pos.X, leftPad, trackWidth);
                var newStart = Math.Clamp(nearest, 0, endIdx);
                if (newStart != StartRevIndex)
                    SetCurrentValue(StartRevIndexProperty, newStart);
            }
            else if (_dragTarget == DragTarget.End)
            {
                var nearest = FindNearestRev(pos.X, leftPad, trackWidth);
                if (Mode == Models.TimeLapseMode.MultipleRevisions)
                {
                    var newEnd = Math.Clamp(nearest, startIdx, count - 1);
                    if (newEnd != EndRevIndex)
                        SetCurrentValue(EndRevIndexProperty, newEnd);
                }
                else
                {
                    if (nearest != EndRevIndex)
                        SetCurrentValue(EndRevIndexProperty, nearest);
                }
            }

            e.Pointer.Capture(this);
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);

            var data = Data;
            if (data == null || data.Revisions.Count == 0)
                return;

            var pos = e.GetPosition(this);
            var leftPad = 24.0;
            var trackWidth = Math.Max(1.0, Bounds.Width - 48.0);
            var count = data.Revisions.Count;

            var nearest = FindNearestRev(pos.X, leftPad, trackWidth);

            if (_dragTarget != DragTarget.None)
            {
                if (_dragTarget == DragTarget.End)
                {
                    var min = Mode == Models.TimeLapseMode.MultipleRevisions ? StartRevIndex : 0;
                    var clamped = Math.Clamp(nearest, min, count - 1);
                    if (clamped != EndRevIndex)
                        SetCurrentValue(EndRevIndexProperty, clamped);
                }
                else if (_dragTarget == DragTarget.Start)
                {
                    var clamped = Math.Clamp(nearest, 0, EndRevIndex);
                    if (clamped != StartRevIndex)
                        SetCurrentValue(StartRevIndexProperty, clamped);
                }
                else if (_dragTarget == DragTarget.Range)
                {
                    var delta = nearest - _dragOriginRev;
                    var span = _dragOriginEnd - _dragOriginStart;
                    var newStart = Math.Clamp(_dragOriginStart + delta, 0, count - 1 - span);
                    var newEnd = newStart + span;
                    SetRangeValues(newStart, newEnd);
                }

                UpdateHoverState(nearest);
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            var endIdx = Math.Clamp(EndRevIndex, 0, count - 1);
            var startIdx = Mode == Models.TimeLapseMode.MultipleRevisions
                ? Math.Clamp(StartRevIndex, 0, endIdx)
                : endIdx;

            var newHoverTarget = HitTestTarget(pos.X, startIdx, endIdx, leftPad, trackWidth);
            var changed = newHoverTarget != _hoverTarget || nearest != _hoverRevIndex;
            _hoverTarget = newHoverTarget;
            UpdateHoverState(nearest);

            if (changed)
                InvalidateVisual();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);

            if (_dragTarget != DragTarget.None)
            {
                _dragTarget = DragTarget.None;
                e.Pointer.Capture(null);
                RangeCommitted?.Invoke(StartRevIndex, EndRevIndex);
                InvalidateVisual();
                e.Handled = true;
            }
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);

            if (_dragTarget == DragTarget.None)
            {
                _hoverRevIndex = -1;
                _hoverTarget = DragTarget.None;
                ToolTip.SetTip(this, null);
                InvalidateVisual();
            }
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);

            var data = Data;
            if (data == null || data.Revisions.Count <= 1)
                return;

            var step = e.Delta.Y > 0 ? 1 : -1;
            StepBy(step);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            var data = Data;
            if (data == null || data.Revisions.Count == 0)
                return;

            if (e.Key == Key.Left)
            {
                StepBy(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                StepBy(1);
                e.Handled = true;
            }
            else if (e.Key == Key.Home)
            {
                if (Mode == Models.TimeLapseMode.MultipleRevisions)
                {
                    var span = EndRevIndex - StartRevIndex;
                    SetRangeValues(0, Math.Min(data.Revisions.Count - 1, span));
                }
                else
                {
                    SetCurrentValue(EndRevIndexProperty, 0);
                }
                RangeCommitted?.Invoke(StartRevIndex, EndRevIndex);
                e.Handled = true;
            }
            else if (e.Key == Key.End)
            {
                var last = data.Revisions.Count - 1;
                if (Mode == Models.TimeLapseMode.MultipleRevisions)
                {
                    var span = EndRevIndex - StartRevIndex;
                    SetRangeValues(Math.Max(0, last - span), last);
                }
                else
                {
                    SetCurrentValue(EndRevIndexProperty, last);
                }
                RangeCommitted?.Invoke(StartRevIndex, EndRevIndex);
                e.Handled = true;
            }
        }

        private void StepBy(int delta)
        {
            var data = Data;
            if (data == null || data.Revisions.Count == 0)
                return;

            var last = data.Revisions.Count - 1;
            if (Mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var span = Math.Max(0, EndRevIndex - StartRevIndex);
                var newStart = Math.Clamp(StartRevIndex + delta, 0, last - span);
                var newEnd = newStart + span;
                if (newStart != StartRevIndex || newEnd != EndRevIndex)
                {
                    SetRangeValues(newStart, newEnd);
                    RangeCommitted?.Invoke(StartRevIndex, EndRevIndex);
                }
            }
            else
            {
                var next = Math.Clamp(EndRevIndex + delta, 0, last);
                if (next != EndRevIndex)
                {
                    SetCurrentValue(EndRevIndexProperty, next);
                    RangeCommitted?.Invoke(StartRevIndex, EndRevIndex);
                }
            }
        }

        private void UpdateHoverState(int revIdx)
        {
            if (revIdx == _hoverRevIndex)
                return;

            _hoverRevIndex = revIdx;

            var rev = Data?.GetRevision(revIdx);
            if (rev == null)
            {
                ToolTip.SetTip(this, null);
                return;
            }

            var sb = new StringBuilder();
            sb.Append(rev.NumberLabel).Append("  ").Append(rev.ShortSHA)
              .Append("  •  ").Append(rev.Author.Name)
              .Append("  •  ").Append(Models.DateTimeFormat.Format(rev.AuthorTime));

            sb.Append('\n').Append(rev.Subject);
            sb.Append('\n').Append(rev.ChangeSummary);

            if (rev.IsRenamed && !string.IsNullOrEmpty(rev.OriginalPath))
                sb.Append("  |  ").Append(rev.OriginalPath).Append(" → ").Append(rev.Path);
            if (rev.IsMerge)
                sb.Append("  |  Merge");
            if (rev.HasDecorators)
                sb.Append("  |  ").Append(string.Join(", ", rev.Decorators.ConvertAll(d => d.Name)));

            ToolTip.SetTip(this, sb.ToString());
        }

        private DragTarget HitTestTarget(double x, int startIdx, int endIdx, double leftPad, double trackWidth)
        {
            if (Mode != Models.TimeLapseMode.MultipleRevisions)
                return DragTarget.End;

            var startX = GetRevX(startIdx, leftPad, trackWidth);
            var endX = GetRevX(endIdx, leftPad, trackWidth);

            if (startIdx == endIdx)
                return x < startX ? DragTarget.Start : DragTarget.End;

            var hitStart = x >= startX - 14 && x <= startX + 4;
            var hitEnd = x >= endX - 4 && x <= endX + 14;

            if (hitStart && !hitEnd)
                return DragTarget.Start;
            if (hitEnd && !hitStart)
                return DragTarget.End;
            if (x > startX + 4 && x < endX - 4)
                return DragTarget.Range;

            return Math.Abs(x - startX) <= Math.Abs(x - endX) ? DragTarget.Start : DragTarget.End;
        }

        private double GetRevX(int index, double leftPad, double trackWidth)
        {
            var data = Data;
            if (data == null || data.Revisions.Count <= 1)
                return leftPad + trackWidth * 0.5;

            var count = data.Revisions.Count;
            if (Scale == Models.TimeLapseScale.Date && data.MaxTimestamp > data.MinTimestamp)
            {
                var ts = data.Revisions[index].AuthorTime;
                var frac = (double)(ts - data.MinTimestamp) / (data.MaxTimestamp - data.MinTimestamp);
                return leftPad + Math.Clamp(frac, 0.0, 1.0) * trackWidth;
            }

            return leftPad + (double)index / (count - 1) * trackWidth;
        }

        private int FindNearestRev(double x, double leftPad, double trackWidth)
        {
            var data = Data;
            if (data == null || data.Revisions.Count <= 1)
                return 0;

            var count = data.Revisions.Count;
            if (Scale != Models.TimeLapseScale.Date || data.MaxTimestamp <= data.MinTimestamp)
            {
                var frac = Math.Clamp((x - leftPad) / trackWidth, 0.0, 1.0);
                return (int)Math.Round(frac * (count - 1));
            }

            // Linear scan for Date scale (closest tick by X)
            var bestIdx = 0;
            var bestDist = double.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var rx = GetRevX(i, leftPad, trackWidth);
                var d = Math.Abs(rx - x);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        private Color TryFindColor(string key, Color fallback)
        {
            if (this.TryFindResource(key, ActualThemeVariant, out var res) && res is Color c)
                return c;
            return fallback;
        }

        private FontFamily TryFindFont(string key, FontFamily fallback)
        {
            if (this.TryFindResource(key, ActualThemeVariant, out var res) && res is FontFamily f)
                return f;
            return fallback;
        }

        private enum DragTarget
        {
            None,
            Start,
            End,
            Range,
        }

        private DragTarget _dragTarget = DragTarget.None;
        private DragTarget _hoverTarget = DragTarget.None;
        private int _hoverRevIndex = -1;
        private int _dragOriginRev = 0;
        private int _dragOriginStart = 0;
        private int _dragOriginEnd = 0;
    }
}
