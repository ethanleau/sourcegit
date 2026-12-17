using System;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;

namespace SourceGit.Views
{
    public class TimeLapseOverviewBar : Control
    {
        public static readonly StyledProperty<Models.TimeLapseViewSnapshot> SnapshotProperty =
            AvaloniaProperty.Register<TimeLapseOverviewBar, Models.TimeLapseViewSnapshot>(nameof(Snapshot));

        public static readonly StyledProperty<string> SelectedCommitSHAProperty =
            AvaloniaProperty.Register<TimeLapseOverviewBar, string>(nameof(SelectedCommitSHA), string.Empty);

        public static readonly StyledProperty<string> AuthorFilterProperty =
            AvaloniaProperty.Register<TimeLapseOverviewBar, string>(nameof(AuthorFilter), string.Empty);

        public static readonly StyledProperty<double> ViewportTopRatioProperty =
            AvaloniaProperty.Register<TimeLapseOverviewBar, double>(nameof(ViewportTopRatio), 0.0);

        public static readonly StyledProperty<double> ViewportHeightRatioProperty =
            AvaloniaProperty.Register<TimeLapseOverviewBar, double>(nameof(ViewportHeightRatio), 1.0);

        public Models.TimeLapseViewSnapshot Snapshot
        {
            get => GetValue(SnapshotProperty);
            set => SetValue(SnapshotProperty, value);
        }

        public string SelectedCommitSHA
        {
            get => GetValue(SelectedCommitSHAProperty);
            set => SetValue(SelectedCommitSHAProperty, value);
        }

        public string AuthorFilter
        {
            get => GetValue(AuthorFilterProperty);
            set => SetValue(AuthorFilterProperty, value);
        }

        public double ViewportTopRatio
        {
            get => GetValue(ViewportTopRatioProperty);
            set => SetValue(ViewportTopRatioProperty, value);
        }

        public double ViewportHeightRatio
        {
            get => GetValue(ViewportHeightRatioProperty);
            set => SetValue(ViewportHeightRatioProperty, value);
        }

        public event Action<int> JumpToDocLineRequested;

        static TimeLapseOverviewBar()
        {
            AffectsRender<TimeLapseOverviewBar>(
                SnapshotProperty,
                SelectedCommitSHAProperty,
                AuthorFilterProperty,
                ViewportTopRatioProperty,
                ViewportHeightRatioProperty);
        }

        public TimeLapseOverviewBar()
        {
            Width = 14;
            ClipToBounds = true;
            Cursor = Cursor.Parse("Hand");
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property.Name == nameof(ActualThemeVariant))
                InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var bounds = Bounds;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
            var bg = isDark ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(14, 0, 0, 0);
            context.FillRectangle(new SolidColorBrush(bg), new Rect(0, 0, bounds.Width, bounds.Height));

            var snap = Snapshot;
            if (snap == null || snap.Lines.Count == 0)
                return;

            var total = snap.Lines.Count;
            var h = bounds.Height;
            var w = bounds.Width;
            var scale = h / total;

            var addedBrush = new SolidColorBrush(isDark ? Color.FromRgb(64, 185, 96) : Color.FromRgb(34, 155, 68));
            var deletedBrush = new SolidColorBrush(isDark ? Color.FromRgb(225, 86, 86) : Color.FromRgb(215, 58, 73));
            var transientBrush = new SolidColorBrush(isDark ? Color.FromRgb(210, 108, 175) : Color.FromRgb(185, 68, 145));
            var selectedBrush = new SolidColorBrush(isDark ? Color.FromRgb(255, 192, 56) : Color.FromRgb(234, 132, 0));
            var recentBrush = new SolidColorBrush(isDark ? Color.FromArgb(165, 66, 153, 245) : Color.FromArgb(150, 37, 118, 220));
            var authorBrush = new SolidColorBrush(isDark ? Color.FromArgb(180, 180, 128, 255) : Color.FromArgb(165, 124, 58, 237));

            var selSha = SelectedCommitSHA;
            var hasSelSha = !string.IsNullOrEmpty(selSha);
            var authorFilter = AuthorFilter;
            var hasAuthorFilter = !string.IsNullOrEmpty(authorFilter);

            var data = snap.Source;

            // Draw markers in coalesced pixel rows for fast rendering even on 50k-line files
            var i = 0;
            while (i < total)
            {
                var line = snap.Lines[i];
                var rev = data.GetRevision(line.BirthRev);
                var isSelected = hasSelSha && rev != null && string.Equals(rev.SHA, selSha, StringComparison.Ordinal);
                var isAuthorMatch = hasAuthorFilter && rev != null &&
                                    string.Equals(string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name,
                                        authorFilter, StringComparison.OrdinalIgnoreCase);

                var isCurrentRev = snap.Mode == Models.TimeLapseMode.SingleRevision && line.TimelineBirthRev == snap.EndRevIndex;

                // Determine primary change marker on left half of overview bar
                IBrush changeBrush = null;
                if (line.State == Models.TimeLapseLineState.Added)
                    changeBrush = addedBrush;
                else if (line.State == Models.TimeLapseLineState.Deleted)
                    changeBrush = deletedBrush;
                else if (line.State == Models.TimeLapseLineState.Transient)
                    changeBrush = transientBrush;
                else if (isCurrentRev)
                    changeBrush = recentBrush;

                // Advance contiguous run with identical visual signature
                var startIdx = i;
                var y1 = startIdx * scale;
                var endIdx = i + 1;
                while (endIdx < total)
                {
                    var next = snap.Lines[endIdx];
                    if (next.ChunkId != line.ChunkId)
                        break;
                    endIdx++;
                }

                var y2 = endIdx * scale;
                var rectH = Math.Max(2.0, y2 - y1);

                if (changeBrush != null)
                    context.FillRectangle(changeBrush, new Rect(1, y1, 5, rectH));

                if (isAuthorMatch && !isSelected)
                    context.FillRectangle(authorBrush, new Rect(7, y1, 3, rectH));

                if (isSelected)
                    context.FillRectangle(selectedBrush, new Rect(7, y1, w - 8, Math.Max(2.5, rectH)));

                i = endIdx;
            }

            // Draw translucent viewport box
            var vpTop = Math.Clamp(ViewportTopRatio, 0.0, 1.0) * h;
            var vpH = Math.Clamp(ViewportHeightRatio * h, 14.0, h);
            if (vpTop + vpH > h)
                vpTop = Math.Max(0, h - vpH);

            var vpFill = isDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(36, 0, 0, 0);
            var vpStroke = isDark ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(95, 0, 0, 0);
            context.DrawRectangle(
                new SolidColorBrush(vpFill),
                new Pen(new SolidColorBrush(vpStroke), 1),
                new Rect(0.5, vpTop + 0.5, w - 1, Math.Max(2, vpH - 1)));
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);

            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                return;

            _isDragging = true;
            e.Pointer.Capture(this);
            EmitJumpForY(e.GetPosition(this).Y);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);

            if (_isDragging)
            {
                EmitJumpForY(e.GetPosition(this).Y);
                e.Handled = true;
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);

            if (_isDragging)
            {
                _isDragging = false;
                e.Pointer.Capture(null);
                e.Handled = true;
            }
        }

        private void EmitJumpForY(double y)
        {
            var snap = Snapshot;
            if (snap == null || snap.Lines.Count == 0 || Bounds.Height <= 0)
                return;

            var ratio = Math.Clamp(y / Bounds.Height, 0.0, 1.0);
            var docLine = Math.Clamp((int)Math.Round(ratio * (snap.Lines.Count - 1)) + 1, 1, snap.Lines.Count);
            JumpToDocLineRequested?.Invoke(docLine);
        }

        private bool _isDragging = false;
    }
}
