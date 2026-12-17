using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Search;
using AvaloniaEdit.TextMate;
using AvaloniaEdit.Utils;

namespace SourceGit.Views
{
    public static class TimeLapseColors
    {
        private static readonly Color[] s_authorPaletteLight =
        [
            Color.FromRgb(37, 99, 235),   // Blue
            Color.FromRgb(5, 150, 105),   // Emerald
            Color.FromRgb(217, 119, 6),   // Amber
            Color.FromRgb(124, 58, 237),  // Violet
            Color.FromRgb(219, 39, 119),  // Pink
            Color.FromRgb(8, 145, 178),   // Cyan
            Color.FromRgb(234, 88, 12),   // Orange
            Color.FromRgb(79, 70, 229),   // Indigo
            Color.FromRgb(13, 148, 136),  // Teal
            Color.FromRgb(192, 38, 211),  // Fuchsia
            Color.FromRgb(101, 163, 13),  // Lime
            Color.FromRgb(220, 38, 38),   // Red
        ];

        private static readonly Color[] s_authorPaletteDark =
        [
            Color.FromRgb(96, 165, 250),  // Blue
            Color.FromRgb(52, 211, 153),  // Emerald
            Color.FromRgb(251, 191, 36),  // Amber
            Color.FromRgb(167, 139, 250), // Violet
            Color.FromRgb(244, 114, 182), // Pink
            Color.FromRgb(34, 211, 238),  // Cyan
            Color.FromRgb(251, 146, 60),  // Orange
            Color.FromRgb(129, 140, 248), // Indigo
            Color.FromRgb(45, 212, 191),  // Teal
            Color.FromRgb(232, 121, 249), // Fuchsia
            Color.FromRgb(163, 230, 53),  // Lime
            Color.FromRgb(248, 113, 113), // Red
        ];

        public static double ComputeAgingRatio(
            Models.TimeLapseViewSnapshot snapshot,
            Models.TimeLapseViewLine line,
            Models.TimeLapseScale scale)
        {
            if (snapshot?.Source == null || snapshot.Source.Revisions.Count <= 1)
                return 1.0;

            var endRev = Math.Max(0, snapshot.EndRevIndex);
            if (endRev == 0)
                return 1.0;

            var birthRev = Math.Clamp(line.BirthRev, 0, endRev);
            if (scale == Models.TimeLapseScale.Date)
            {
                var minTs = snapshot.Source.MinTimestamp;
                var endTs = snapshot.Source.Revisions[endRev].AuthorTime;
                if (endTs > minTs)
                {
                    var birthTs = snapshot.Source.Revisions[birthRev].AuthorTime;
                    var linear = (double)(birthTs - minTs) / (endTs - minTs);
                    return Math.Clamp(linear, 0.0, 1.0);
                }
            }

            return Math.Clamp((double)birthRev / endRev, 0.0, 1.0);
        }

        public static Color GetAuthorColor(Models.TimeLapseData data, Models.TimeLapseRevision rev, bool isDark)
        {
            var palette = isDark ? s_authorPaletteDark : s_authorPaletteLight;
            if (data == null || rev == null)
                return palette[0];

            var name = string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name;
            if (data.AuthorColorIndices.TryGetValue(name, out var idx))
                return palette[idx % palette.Length];

            return palette[0];
        }

        public static Color GetAgingBaseColor(bool isDark)
        {
            // Classic Perforce Time-Lapse cool-blue aging ramp (harmonizes cleanly with green added, red deleted, amber selected)
            return isDark
                ? Color.FromRgb(64, 152, 246)
                : Color.FromRgb(32, 112, 218);
        }

        public static Color GetLineBackgroundColor(
            Models.TimeLapseViewSnapshot snapshot,
            Models.TimeLapseViewLine line,
            Models.TimeLapseColorMode colorMode,
            Models.TimeLapseScale scale,
            bool isDark,
            bool forGutter)
        {
            if (line.State == Models.TimeLapseLineState.Added)
            {
                return isDark
                    ? Color.FromArgb((byte)(forGutter ? 86 : 58), 46, 160, 67)
                    : Color.FromArgb((byte)(forGutter ? 84 : 58), 46, 168, 72);
            }

            if (line.State == Models.TimeLapseLineState.Deleted)
            {
                return isDark
                    ? Color.FromArgb((byte)(forGutter ? 88 : 60), 218, 54, 51)
                    : Color.FromArgb((byte)(forGutter ? 80 : 54), 225, 58, 65);
            }

            if (line.State == Models.TimeLapseLineState.Transient)
            {
                return isDark
                    ? Color.FromArgb((byte)(forGutter ? 82 : 54), 192, 72, 146)
                    : Color.FromArgb((byte)(forGutter ? 72 : 48), 196, 66, 146);
            }

            if (colorMode == Models.TimeLapseColorMode.None)
                return Colors.Transparent;

            if (colorMode == Models.TimeLapseColorMode.Author)
            {
                var rev = snapshot.Source.GetRevision(line.BirthRev);
                var ac = GetAuthorColor(snapshot.Source, rev, isDark);
                var alpha = (byte)(forGutter ? (isDark ? 52 : 44) : (isDark ? 28 : 22));
                return Color.FromArgb(alpha, ac.R, ac.G, ac.B);
            }

            // Aging mode
            var t = ComputeAgingRatio(snapshot, line, scale);
            var curve = Math.Pow(t, 1.55);
            var isCurrentRev = snapshot.Mode == Models.TimeLapseMode.SingleRevision && line.TimelineBirthRev == snapshot.EndRevIndex;

            var baseCol = GetAgingBaseColor(isDark);
            double minAlpha = forGutter ? (isDark ? 6 : 5) : 0;
            double maxAlpha = forGutter ? (isDark ? 76 : 64) : (isDark ? 50 : 42);
            if (isCurrentRev)
                maxAlpha = forGutter ? (isDark ? 98 : 84) : (isDark ? 68 : 56);

            var a = (byte)Math.Clamp(minAlpha + curve * (maxAlpha - minAlpha), 0, 255);
            return Color.FromArgb(a, baseCol.R, baseCol.G, baseCol.B);
        }

        public static Color GetAccentStripeColor(
            Models.TimeLapseViewSnapshot snapshot,
            Models.TimeLapseViewLine line,
            Models.TimeLapseColorMode colorMode,
            Models.TimeLapseScale scale,
            bool isDark,
            bool isSelectedCommit)
        {
            if (isSelectedCommit)
                return isDark ? Color.FromRgb(255, 192, 56) : Color.FromRgb(234, 128, 0);

            if (line.State == Models.TimeLapseLineState.Added)
                return isDark ? Color.FromRgb(63, 185, 80) : Color.FromRgb(26, 147, 56);

            if (line.State == Models.TimeLapseLineState.Deleted)
                return isDark ? Color.FromRgb(248, 81, 73) : Color.FromRgb(215, 58, 73);

            if (line.State == Models.TimeLapseLineState.Transient)
                return isDark ? Color.FromRgb(219, 108, 178) : Color.FromRgb(186, 58, 140);

            if (colorMode == Models.TimeLapseColorMode.Author)
            {
                var rev = snapshot.Source.GetRevision(line.BirthRev);
                var ac = GetAuthorColor(snapshot.Source, rev, isDark);
                return Color.FromArgb(220, ac.R, ac.G, ac.B);
            }

            if (colorMode == Models.TimeLapseColorMode.Aging)
            {
                var t = ComputeAgingRatio(snapshot, line, scale);
                var curve = Math.Pow(t, 1.35);
                var baseCol = GetAgingBaseColor(isDark);
                var alpha = (byte)Math.Clamp(30 + curve * 215, 30, 245);
                return Color.FromArgb(alpha, baseCol.R, baseCol.G, baseCol.B);
            }

            return isDark ? Color.FromArgb(65, 200, 200, 200) : Color.FromArgb(55, 80, 80, 80);
        }

        public static Color GetLifetimeBarColor(
            Models.TimeLapseViewSnapshot snapshot,
            Models.TimeLapseViewLine line,
            Models.TimeLapseColorMode colorMode,
            Models.TimeLapseScale scale,
            bool isDark,
            bool isSelectedCommit)
        {
            if (isSelectedCommit)
                return isDark ? Color.FromArgb(220, 255, 192, 56) : Color.FromArgb(215, 234, 128, 0);

            if (line.State == Models.TimeLapseLineState.Added)
                return isDark ? Color.FromArgb(190, 56, 178, 76) : Color.FromArgb(185, 34, 155, 68);

            if (line.State == Models.TimeLapseLineState.Deleted)
                return isDark ? Color.FromArgb(190, 230, 74, 70) : Color.FromArgb(180, 215, 58, 73);

            if (line.State == Models.TimeLapseLineState.Transient)
                return isDark ? Color.FromArgb(185, 205, 92, 162) : Color.FromArgb(175, 185, 62, 142);

            if (colorMode == Models.TimeLapseColorMode.Author)
            {
                var rev = snapshot.Source.GetRevision(line.BirthRev);
                var ac = GetAuthorColor(snapshot.Source, rev, isDark);
                return Color.FromArgb(175, ac.R, ac.G, ac.B);
            }

            var t = ComputeAgingRatio(snapshot, line, scale);
            var baseCol = GetAgingBaseColor(isDark);
            var alpha = (byte)Math.Clamp(65 + Math.Pow(t, 1.2) * 165, 65, 230);
            return Color.FromArgb(alpha, baseCol.R, baseCol.G, baseCol.B);
        }
    }

    public class TimeLapseEditor : TextEditor
    {
        public static readonly DirectProperty<TimeLapseEditor, string> FileProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, string>(
                nameof(File),
                static o => o.File,
                static (o, v) => o.File = v);

        public static readonly DirectProperty<TimeLapseEditor, Models.TimeLapseViewSnapshot> SnapshotProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, Models.TimeLapseViewSnapshot>(
                nameof(Snapshot),
                static o => o.Snapshot,
                static (o, v) => o.Snapshot = v);

        public static readonly DirectProperty<TimeLapseEditor, Models.TimeLapseColorMode> ColorModeProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, Models.TimeLapseColorMode>(
                nameof(ColorMode),
                static o => o.ColorMode,
                static (o, v) => o.ColorMode = v);

        public static readonly DirectProperty<TimeLapseEditor, Models.TimeLapseScale> ScaleProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, Models.TimeLapseScale>(
                nameof(Scale),
                static o => o.Scale,
                static (o, v) => o.Scale = v);

        public static readonly DirectProperty<TimeLapseEditor, bool> ShowRevisionsProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, bool>(
                nameof(ShowRevisions),
                static o => o.ShowRevisions,
                static (o, v) => o.ShowRevisions = v);

        public static readonly DirectProperty<TimeLapseEditor, bool> ShowLifetimesProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, bool>(
                nameof(ShowLifetimes),
                static o => o.ShowLifetimes,
                static (o, v) => o.ShowLifetimes = v);

        public static readonly DirectProperty<TimeLapseEditor, bool> ShowAuthorsProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, bool>(
                nameof(ShowAuthors),
                static o => o.ShowAuthors,
                static (o, v) => o.ShowAuthors = v);

        public static readonly DirectProperty<TimeLapseEditor, bool> ShowDatesProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, bool>(
                nameof(ShowDates),
                static o => o.ShowDates,
                static (o, v) => o.ShowDates = v);

        public static readonly DirectProperty<TimeLapseEditor, bool> ShowLineNumbersColumnProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, bool>(
                nameof(ShowLineNumbersColumn),
                static o => o.ShowLineNumbersColumn,
                static (o, v) => o.ShowLineNumbersColumn = v);

        public static readonly DirectProperty<TimeLapseEditor, string> SelectedCommitSHAProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, string>(
                nameof(SelectedCommitSHA),
                static o => o.SelectedCommitSHA,
                static (o, v) => o.SelectedCommitSHA = v);

        public static readonly DirectProperty<TimeLapseEditor, string> AuthorFilterProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, string>(
                nameof(AuthorFilter),
                static o => o.AuthorFilter,
                static (o, v) => o.AuthorFilter = v);

        public static readonly DirectProperty<TimeLapseEditor, int> TabWidthProperty =
            AvaloniaProperty.RegisterDirect<TimeLapseEditor, int>(
                nameof(TabWidth),
                static o => o.TabWidth,
                static (o, v) => o.TabWidth = v);

        public string File
        {
            get => _file;
            set => SetAndRaise(FileProperty, ref _file, value);
        }

        public Models.TimeLapseViewSnapshot Snapshot
        {
            get => _snapshot;
            set => SetAndRaise(SnapshotProperty, ref _snapshot, value);
        }

        public Models.TimeLapseColorMode ColorMode
        {
            get => _colorMode;
            set => SetAndRaise(ColorModeProperty, ref _colorMode, value);
        }

        public Models.TimeLapseScale Scale
        {
            get => _scale;
            set => SetAndRaise(ScaleProperty, ref _scale, value);
        }

        public bool ShowRevisions
        {
            get => _showRevisions;
            set => SetAndRaise(ShowRevisionsProperty, ref _showRevisions, value);
        }

        public bool ShowLifetimes
        {
            get => _showLifetimes;
            set => SetAndRaise(ShowLifetimesProperty, ref _showLifetimes, value);
        }

        public bool ShowAuthors
        {
            get => _showAuthors;
            set => SetAndRaise(ShowAuthorsProperty, ref _showAuthors, value);
        }

        public bool ShowDates
        {
            get => _showDates;
            set => SetAndRaise(ShowDatesProperty, ref _showDates, value);
        }

        public bool ShowLineNumbersColumn
        {
            get => _showLineNumbersColumn;
            set => SetAndRaise(ShowLineNumbersColumnProperty, ref _showLineNumbersColumn, value);
        }

        public string SelectedCommitSHA
        {
            get => _selectedCommitSHA;
            set => SetAndRaise(SelectedCommitSHAProperty, ref _selectedCommitSHA, value);
        }

        public string AuthorFilter
        {
            get => _authorFilter;
            set => SetAndRaise(AuthorFilterProperty, ref _authorFilter, value);
        }

        public int TabWidth
        {
            get => _tabWidth;
            set => SetAndRaise(TabWidthProperty, ref _tabWidth, value);
        }

        public event Action<Models.TimeLapseViewLine> LineSelected;
        public event Action<int> JumpToRevisionRequested;
        public event Action<string> NavigateToCommitInRepoRequested;
        public event Action<string> FilterByAuthorRequested;
        public event Action<double, double> ViewportChanged;

        protected override Type StyleKeyOverride => typeof(TextEditor);

        public TimeLapseEditor() : base(new TextArea(), new TextDocument())
        {
            IsReadOnly = true;
            ShowLineNumbers = false;
            WordWrap = false;

            Options.IndentationSize = _tabWidth;
            Options.EnableHyperlinks = false;
            Options.EnableEmailHyperlinks = false;

            _textMate = Models.TextMateHelper.CreateForEditor(this);
            _searchPanel = SearchPanel.Install(this);

            _gutterMargin = new TimeLapseGutterMargin(this);
            _sep1 = new VerticalSeparatorMargin(this);
            _lineNumberMargin = new TimeLapseLineNumberMargin(this);
            _sep2 = new VerticalSeparatorMargin(this);

            TextArea.LeftMargins.Add(_gutterMargin);
            TextArea.LeftMargins.Add(_sep1);
            TextArea.LeftMargins.Add(_lineNumberMargin);
            TextArea.LeftMargins.Add(_sep2);

            TextArea.Caret.PositionChanged += OnTextAreaCaretPositionChanged;
            TextArea.TextView.BackgroundRenderers.Add(new TimeLapseBackgroundRenderer(this));
            TextArea.TextView.BackgroundRenderers.Add(new LineFlashRenderer(this, () => _flashLine));
            TextArea.TextView.LineTransformers.Add(new TimeLapseLineTransformer(this));
            TextArea.TextView.ContextRequested += OnTextViewContextRequested;
            TextArea.TextView.VisualLinesChanged += OnTextViewVisualLinesChanged;
            TextArea.TextView.ScrollOffsetChanged += OnTextViewScrollOffsetChanged;
            TextArea.TextView.Margin = new Thickness(4, 0);
        }

        public void OpenSearch()
        {
            _searchPanel?.Open();
        }

        public void FlashLine(int docLine)
        {
            _flashLine = docLine;
            _flashUntil = Environment.TickCount64 + 800;
            TextArea.TextView.InvalidateLayer(KnownLayer.Background);

            DispatcherTimer.RunOnce(() =>
            {
                if (Environment.TickCount64 >= _flashUntil)
                {
                    _flashLine = -1;
                    TextArea.TextView.InvalidateLayer(KnownLayer.Background);
                }
            }, TimeSpan.FromMilliseconds(800));
        }

        public void JumpToDocLine(int docLine, bool flash = true)
        {
            if (_snapshot == null || _snapshot.Lines.Count == 0)
                return;

            var clamped = Math.Clamp(docLine, 1, _snapshot.Lines.Count);
            _suppressCaretSync = true;
            try
            {
                TextArea.Caret.Line = clamped;
                ScrollToLine(clamped);
            }
            finally
            {
                _suppressCaretSync = false;
            }

            if (flash)
                FlashLine(clamped);

            var viewLine = _snapshot.Lines[clamped - 1];
            LineSelected?.Invoke(viewLine);
        }

        public void ScrollToDocLinePreserveSelection(int docLine)
        {
            if (_snapshot == null || _snapshot.Lines.Count == 0)
                return;

            var clamped = Math.Clamp(docLine, 1, _snapshot.Lines.Count);
            ScrollToLine(clamped);
        }

        public void JumpToNextChange(bool forward)
        {
            if (_snapshot == null || _snapshot.ChangeBlockStartLines.Count == 0)
                return;

            var blocks = _snapshot.ChangeBlockStartLines;
            var curLine = TextArea.Caret.Line;

            int target;
            if (forward)
            {
                target = blocks[0];
                foreach (var b in blocks)
                {
                    if (b > curLine)
                    {
                        target = b;
                        break;
                    }
                }
            }
            else
            {
                target = blocks[^1];
                for (var i = blocks.Count - 1; i >= 0; i--)
                {
                    if (blocks[i] < curLine)
                    {
                        target = blocks[i];
                        break;
                    }
                }
            }

            JumpToDocLine(target, flash: true);
        }

        protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
        {
            base.OnApplyTemplate(e);
            _scrollViewer = e.NameScope.Find<ScrollViewer>("PART_ScrollViewer");
        }

        protected override void OnUnloaded(RoutedEventArgs e)
        {
            base.OnUnloaded(e);

            _searchPanel?.Uninstall();
            _searchPanel = null;

            TextArea.LeftMargins.Clear();
            TextArea.Caret.PositionChanged -= OnTextAreaCaretPositionChanged;
            TextArea.TextView.ContextRequested -= OnTextViewContextRequested;
            TextArea.TextView.VisualLinesChanged -= OnTextViewVisualLinesChanged;
            TextArea.TextView.ScrollOffsetChanged -= OnTextViewScrollOffsetChanged;

            if (_textMate != null)
            {
                _textMate.Dispose();
                _textMate = null;
            }
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == FileProperty)
            {
                if (_file is { Length: > 0 })
                    Models.TextMateHelper.SetGrammarByFileName(_textMate, _file);
            }
            else if (change.Property == SnapshotProperty)
            {
                ApplySnapshotWithScrollAnchor(change.OldValue as Models.TimeLapseViewSnapshot, _snapshot);
            }
            else if (change.Property == ColorModeProperty || change.Property == ScaleProperty)
            {
                RefreshVisuals(redrawText: false);
            }
            else if (change.Property == ShowRevisionsProperty ||
                     change.Property == ShowLifetimesProperty ||
                     change.Property == ShowAuthorsProperty ||
                     change.Property == ShowDatesProperty ||
                     change.Property == ShowLineNumbersColumnProperty)
            {
                UpdateMarginVisibility();
                _gutterMargin.InvalidateMeasure();
                _lineNumberMargin.InvalidateMeasure();
                RefreshVisuals(redrawText: false);
            }
            else if (change.Property == SelectedCommitSHAProperty)
            {
                RefreshVisuals(redrawText: false);
            }
            else if (change.Property == AuthorFilterProperty)
            {
                RefreshVisuals(redrawText: true);
            }
            else if (change.Property == TabWidthProperty)
            {
                Options.IndentationSize = _tabWidth;
            }
            else if (change.Property.Name == nameof(ActualThemeVariant) && change.NewValue != null)
            {
                Models.TextMateHelper.SetThemeByApp(_textMate);
                RefreshVisuals(redrawText: true);
            }
        }

        private void UpdateMarginVisibility()
        {
            var anyGutter = _showRevisions || _showLifetimes || _showAuthors || _showDates ||
                            (_snapshot is { Mode: not Models.TimeLapseMode.SingleRevision });
            _gutterMargin.IsVisible = anyGutter;
            _sep1.IsVisible = anyGutter;
            _lineNumberMargin.IsVisible = _showLineNumbersColumn;
            _sep2.IsVisible = _showLineNumbersColumn;
        }

        private void ApplySnapshotWithScrollAnchor(Models.TimeLapseViewSnapshot oldSnap, Models.TimeLapseViewSnapshot newSnap)
        {
            Models.TimeLapseMasterLine anchorMaster = null;
            var oldTopIndex = -1;
            var subLineDeltaY = 0.0;
            var prevHorizontalOffset = TextArea.TextView.ScrollOffset.X;

            if (oldSnap is { Lines.Count: > 0 } &&
                newSnap is { Lines.Count: > 0 } &&
                ReferenceEquals(oldSnap.Source, newSnap.Source) &&
                TextArea.TextView.VisualLinesValid &&
                TextArea.TextView.VisualLines.Count > 0)
            {
                var firstVl = TextArea.TextView.VisualLines[0];
                if (!firstVl.IsDisposed && firstVl.FirstDocumentLine != null && !firstVl.FirstDocumentLine.IsDeleted)
                {
                    oldTopIndex = firstVl.FirstDocumentLine.LineNumber - 1;
                    if (oldTopIndex >= 0 && oldTopIndex < oldSnap.Lines.Count)
                    {
                        anchorMaster = oldSnap.Lines[oldTopIndex].Master;
                        subLineDeltaY = TextArea.TextView.VerticalOffset -
                                        firstVl.GetTextLineVisualYPosition(firstVl.TextLines[0], VisualYPosition.LineTop);
                    }
                }
            }

            _suppressCaretSync = true;
            try
            {
                _hoverChunkId = -1;
                Text = newSnap?.Content ?? string.Empty;
            }
            finally
            {
                _suppressCaretSync = false;
            }

            UpdateMarginVisibility();
            _gutterMargin.InvalidateMeasure();
            _lineNumberMargin.InvalidateMeasure();

            if (anchorMaster != null && newSnap is { Lines.Count: > 0 })
            {
                var newTopIndex = FindAnchoredLineIndex(oldSnap, oldTopIndex, anchorMaster, newSnap);
                if (newTopIndex >= 0)
                {
                    var lineHeight = TextArea.TextView.DefaultLineHeight;
                    var targetY = Math.Max(0, newTopIndex * lineHeight + subLineDeltaY);
                    var sv = _scrollViewer;
                    if (sv != null)
                        sv.Offset = new Vector(prevHorizontalOffset, targetY);
                }
            }

            RefreshVisuals(redrawText: true);
            NotifyViewportChanged();
        }

        private static int FindAnchoredLineIndex(
            Models.TimeLapseViewSnapshot oldSnap,
            int oldTopIndex,
            Models.TimeLapseMasterLine anchorMaster,
            Models.TimeLapseViewSnapshot newSnap)
        {
            // Direct hit for the exact top master line
            var newLines = newSnap.Lines;
            for (var i = 0; i < newLines.Count; i++)
            {
                if (ReferenceEquals(newLines[i].Master, anchorMaster))
                    return i;
            }

            // If that line was added/deleted across the transition, locate the nearest surviving neighbor
            var oldLines = oldSnap.Lines;
            var maxSearch = Math.Min(80, oldLines.Count);
            for (var dist = 1; dist < maxSearch; dist++)
            {
                var down = oldTopIndex + dist;
                if (down < oldLines.Count)
                {
                    var m = oldLines[down].Master;
                    for (var i = 0; i < newLines.Count; i++)
                    {
                        if (ReferenceEquals(newLines[i].Master, m))
                            return Math.Max(0, i - dist);
                    }
                }

                var up = oldTopIndex - dist;
                if (up >= 0)
                {
                    var m = oldLines[up].Master;
                    for (var i = 0; i < newLines.Count; i++)
                    {
                        if (ReferenceEquals(newLines[i].Master, m))
                            return Math.Min(newLines.Count - 1, i + dist);
                    }
                }
            }

            return Math.Clamp(oldTopIndex, 0, newLines.Count - 1);
        }

        private void RefreshVisuals(bool redrawText)
        {
            TextArea.TextView.InvalidateLayer(KnownLayer.Background);
            _gutterMargin.InvalidateVisual();
            _lineNumberMargin.InvalidateVisual();
            if (redrawText)
                TextArea.TextView.Redraw();
        }

        private void OnTextAreaCaretPositionChanged(object sender, EventArgs e)
        {
            if (_suppressCaretSync || _snapshot == null || _snapshot.Lines.Count == 0)
                return;

            var line = TextArea.Caret?.Line ?? 0;
            if (line < 1 || line > _snapshot.Lines.Count)
                return;

            LineSelected?.Invoke(_snapshot.Lines[line - 1]);
        }

        private void OnTextViewVisualLinesChanged(object sender, EventArgs e)
        {
            _gutterMargin.InvalidateVisual();
            _lineNumberMargin.InvalidateVisual();
            NotifyViewportChanged();
        }

        private void OnTextViewScrollOffsetChanged(object sender, EventArgs e)
        {
            _gutterMargin.InvalidateVisual();
            _lineNumberMargin.InvalidateVisual();
            NotifyViewportChanged();
        }

        private void NotifyViewportChanged()
        {
            var view = TextArea.TextView;
            if (view == null || _snapshot == null || _snapshot.Lines.Count == 0)
            {
                ViewportChanged?.Invoke(0, 1);
                return;
            }

            var docH = Math.Max(1.0, view.DocumentHeight);
            var vpH = Math.Max(1.0, view.Bounds.Height);
            var topRatio = Math.Clamp(view.VerticalOffset / docH, 0.0, 1.0);
            var heightRatio = Math.Clamp(vpH / docH, 0.02, 1.0);
            ViewportChanged?.Invoke(topRatio, heightRatio);
        }

        private void OnTextViewContextRequested(object sender, ContextRequestedEventArgs e)
        {
            var lineIdx = Math.Clamp(TextArea.Caret.Line - 1, 0, Math.Max(0, (_snapshot?.Lines.Count ?? 1) - 1));
            var viewLine = _snapshot != null && lineIdx < _snapshot.Lines.Count ? _snapshot.Lines[lineIdx] : null;
            OpenContextMenuForLine(TextArea.TextView, viewLine, SelectedText);
            e.Handled = true;
        }

        internal void OpenContextMenuForLine(Control target, Models.TimeLapseViewLine viewLine, string selectedText)
        {
            var menu = new ContextMenu();

            if (viewLine != null && _snapshot?.Source != null)
            {
                var birthRev = _snapshot.Source.GetRevision(viewLine.BirthRev);
                if (birthRev != null)
                {
                    var jumpToBirth = new MenuItem
                    {
                        Header = App.Text("Blame.JumpToRevision", birthRev.NumberLabel, birthRev.MiniSHA),
                        Icon = this.CreateMenuIcon("Icons.Histories"),
                    };
                    jumpToBirth.Click += (_, ev) =>
                    {
                        JumpToRevisionRequested?.Invoke(birthRev.Index);
                        ev.Handled = true;
                    };
                    menu.Items.Add(jumpToBirth);

                    if (birthRev.Index > 0)
                    {
                        var prevRev = _snapshot.Source.GetRevision(birthRev.Index - 1);
                        var jumpBefore = new MenuItem
                        {
                            Header = App.Text("Blame.JumpBeforeRevision", prevRev.NumberLabel, prevRev.MiniSHA),
                            Icon = this.CreateMenuIcon("Icons.GotoParent"),
                        };
                        jumpBefore.Click += (_, ev) =>
                        {
                            JumpToRevisionRequested?.Invoke(prevRev.Index);
                            ev.Handled = true;
                        };
                        menu.Items.Add(jumpBefore);
                    }

                    if (!viewLine.IsAliveAtLatest)
                    {
                        var deathRev = _snapshot.Source.GetRevision(viewLine.DeathRev);
                        if (deathRev != null)
                        {
                            var jumpToDeath = new MenuItem
                            {
                                Header = App.Text("Blame.JumpToDeletion", deathRev.NumberLabel, deathRev.MiniSHA),
                                Icon = this.CreateMenuIcon("Icons.File.Remove"),
                            };
                            jumpToDeath.Click += (_, ev) =>
                            {
                                JumpToRevisionRequested?.Invoke(deathRev.Index);
                                ev.Handled = true;
                            };
                            menu.Items.Add(jumpToDeath);
                        }
                    }

                    menu.Items.Add(new MenuItem { Header = "-" });

                    var authorName = string.IsNullOrEmpty(birthRev.Author.Name) ? birthRev.Author.Email : birthRev.Author.Name;
                    var isSameAuthor = string.Equals(_authorFilter, authorName, StringComparison.OrdinalIgnoreCase);
                    var filterAuthor = new MenuItem
                    {
                        Header = isSameAuthor
                            ? App.Text("Blame.ClearAuthorFilter")
                            : App.Text("Blame.FilterByAuthor", authorName),
                        Icon = this.CreateMenuIcon("Icons.Filter"),
                    };
                    filterAuthor.Click += (_, ev) =>
                    {
                        FilterByAuthorRequested?.Invoke(isSameAuthor ? string.Empty : authorName);
                        ev.Handled = true;
                    };
                    menu.Items.Add(filterAuthor);

                    var showInGraph = new MenuItem
                    {
                        Header = App.Text("Blame.ShowCommitInGraph", birthRev.MiniSHA),
                        Icon = this.CreateMenuIcon("Icons.Commit"),
                    };
                    showInGraph.Click += (_, ev) =>
                    {
                        NavigateToCommitInRepoRequested?.Invoke(birthRev.SHA);
                        ev.Handled = true;
                    };
                    menu.Items.Add(showInGraph);

                    var copySha = new MenuItem
                    {
                        Header = App.Text("Blame.CopySHA"),
                        Icon = this.CreateMenuIcon("Icons.Copy"),
                    };
                    copySha.Click += async (_, ev) =>
                    {
                        await this.CopyTextAsync(birthRev.SHA);
                        ev.Handled = true;
                    };
                    menu.Items.Add(copySha);
                }
            }

            if (!string.IsNullOrEmpty(selectedText))
            {
                if (menu.Items.Count > 0)
                    menu.Items.Add(new MenuItem { Header = "-" });

                var copy = new MenuItem
                {
                    Header = App.Text("Copy"),
                    Icon = this.CreateMenuIcon("Icons.Copy"),
                };
                copy.Click += async (_, ev) =>
                {
                    await this.CopyTextAsync(selectedText);
                    ev.Handled = true;
                };
                menu.Items.Add(copy);
            }
            else if (viewLine != null)
            {
                if (menu.Items.Count > 0)
                    menu.Items.Add(new MenuItem { Header = "-" });

                var copyLine = new MenuItem
                {
                    Header = App.Text("Copy"),
                    Icon = this.CreateMenuIcon("Icons.Copy"),
                };
                copyLine.Click += async (_, ev) =>
                {
                    await this.CopyTextAsync(viewLine.Master.Text);
                    ev.Handled = true;
                };
                menu.Items.Add(copyLine);
            }

            if (menu.Items.Count > 0)
                menu.Open(target);
        }

        internal void SelectLineFromGutter(int docLine, Models.TimeLapseViewLine viewLine)
        {
            _suppressCaretSync = true;
            try
            {
                if (docLine >= 1 && docLine <= Document.LineCount)
                    TextArea.Caret.Line = docLine;
            }
            finally
            {
                _suppressCaretSync = false;
            }

            LineSelected?.Invoke(viewLine);
        }

        internal void SetHoverChunkId(int chunkId)
        {
            if (_hoverChunkId != chunkId)
            {
                _hoverChunkId = chunkId;
                _gutterMargin.InvalidateVisual();
                TextArea.TextView.InvalidateLayer(KnownLayer.Background);
            }
        }

        internal void RequestJumpToRevision(int revIdx)
        {
            JumpToRevisionRequested?.Invoke(revIdx);
        }

        internal void RequestNavigateInRepo(string sha)
        {
            NavigateToCommitInRepoRequested?.Invoke(sha);
        }

        private sealed class VerticalSeparatorMargin : AbstractMargin
        {
            public VerticalSeparatorMargin(TimeLapseEditor editor)
            {
                _editor = editor;
            }

            public override void Render(DrawingContext context)
            {
                var pen = new Pen(_editor.BorderBrush, 1);
                context.DrawLine(pen, new Point(0.5, 0), new Point(0.5, Bounds.Height));
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                return IsVisible ? new Size(1, 0) : new Size(0, 0);
            }

            private readonly TimeLapseEditor _editor;
        }

        private sealed class TimeLapseLineNumberMargin : AbstractMargin
        {
            public TimeLapseLineNumberMargin(TimeLapseEditor editor)
            {
                _editor = editor;
                ClipToBounds = true;
            }

            public override void Render(DrawingContext context)
            {
                var snap = _editor._snapshot;
                var view = TextView;
                if (!IsVisible || snap == null || view is not { VisualLinesValid: true })
                    return;

                var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
                var typeface = view.CreateTypeface();
                var fgNormal = new SolidColorBrush(isDark ? Color.FromRgb(135, 135, 135) : Color.FromRgb(115, 115, 115));
                var fgDeleted = new SolidColorBrush(isDark ? Color.FromRgb(230, 105, 105) : Color.FromRgb(195, 55, 65));
                var fgAdded = new SolidColorBrush(isDark ? Color.FromRgb(92, 200, 110) : Color.FromRgb(28, 138, 56));

                foreach (var line in view.VisualLines)
                {
                    if (line.IsDisposed || line.FirstDocumentLine == null || line.FirstDocumentLine.IsDeleted)
                        continue;

                    var docLine = line.FirstDocumentLine.LineNumber;
                    if (docLine < 1 || docLine > snap.Lines.Count)
                        break;

                    var info = snap.Lines[docLine - 1];
                    string text;
                    IBrush brush;

                    if (info.State == Models.TimeLapseLineState.Deleted)
                    {
                        text = info.OldLineNumber > 0 ? $"-{info.OldLineNumber}" : "-";
                        brush = fgDeleted;
                    }
                    else if (info.State == Models.TimeLapseLineState.Transient)
                    {
                        text = "×";
                        brush = fgDeleted;
                    }
                    else
                    {
                        text = info.DisplayLineNumber.ToString(CultureInfo.InvariantCulture);
                        brush = info.State == Models.TimeLapseLineState.Added ? fgAdded : fgNormal;
                    }

                    var y = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.LineMiddle) - view.VerticalOffset;
                    var ft = new FormattedText(
                        text,
                        CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        _editor.FontSize * 0.92,
                        brush);

                    context.DrawText(ft, new Point(Bounds.Width - ft.Width - 6, y - ft.Height * 0.5));
                }
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                if (!IsVisible)
                    return new Size(0, 0);

                var maxLine = _editor._snapshot?.MaxLineNumber ?? 999;
                var digits = Math.Max(3, maxLine.ToString(CultureInfo.InvariantCulture).Length + 1);
                var sample = new string('8', digits);
                var typeface = new Typeface(_editor.FontFamily);
                var ft = new FormattedText(
                    sample,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    _editor.FontSize * 0.92,
                    Brushes.White);

                return new Size(Math.Ceiling(ft.Width) + 12, 0);
            }

            private readonly TimeLapseEditor _editor;
        }

        private sealed class TimeLapseGutterMargin : AbstractMargin
        {
            private const double STRIPE_WIDTH = 4.0;
            private const double DIFF_COL_WIDTH = 14.0;
            private const double LIFETIME_BAR_WIDTH = 64.0;
            private const double LIFETIME_COL_WIDTH = 74.0;
            private const double AUTHOR_MAX_WIDTH = 112.0;

            public TimeLapseGutterMargin(TimeLapseEditor editor)
            {
                _editor = editor;
                ClipToBounds = true;
            }

            public override void Render(DrawingContext context)
            {
                _rowHitBoxes.Clear();
                _shaHitBoxes.Clear();

                var snap = _editor._snapshot;
                var view = TextView;
                if (!IsVisible || snap == null || snap.Lines.Count == 0 || view is not { VisualLinesValid: true })
                    return;

                var data = snap.Source;
                var totalRevs = data.Revisions.Count;
                if (totalRevs == 0)
                    return;

                var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
                var typeface = view.CreateTypeface();
                var boldTypeface = new Typeface(typeface.FontFamily, FontStyle.Normal, FontWeight.Bold);
                var fontSize = _editor.FontSize * 0.92;
                var width = Bounds.Width;
                var height = Bounds.Height;

                var selSha = _editor._selectedCommitSHA;
                var hasSelSha = !string.IsNullOrEmpty(selSha);
                var authorFilter = _editor._authorFilter;
                var hasAuthorFilter = !string.IsNullOrEmpty(authorFilter);

                var showDiff = snap.Mode != Models.TimeLapseMode.SingleRevision;
                var showRev = _editor._showRevisions;
                var showLife = _editor._showLifetimes;
                var showAuthor = _editor._showAuthors;
                var showDate = _editor._showDates;

                // Compute column X offsets
                var xDiff = STRIPE_WIDTH + 2;
                var xRev = showDiff ? xDiff + DIFF_COL_WIDTH : STRIPE_WIDTH + 6;
                var xLife = showRev ? xRev + _revColWidth + 8 : xRev;
                var xAuthor = showLife ? xLife + LIFETIME_COL_WIDTH + 6 : xLife;
                var xDate = showAuthor ? xAuthor + _authorColWidth + 8 : xAuthor;

                var separatorColor = isDark ? Color.FromArgb(72, 255, 255, 255) : Color.FromArgb(55, 0, 0, 0);
                var separatorPen = new Pen(new SolidColorBrush(separatorColor), 1);
                var fgPrimary = _editor.Foreground;
                var fgMuted = new SolidColorBrush(isDark ? Color.FromRgb(152, 152, 152) : Color.FromRgb(108, 108, 108));
                var shaBrush = new SolidColorBrush(isDark ? Color.FromRgb(255, 168, 60) : Color.FromRgb(210, 108, 0));
                var revNumBrush = new SolidColorBrush(isDark ? Color.FromRgb(130, 192, 255) : Color.FromRgb(24, 100, 198));
                var addedMarkBrush = new SolidColorBrush(isDark ? Color.FromRgb(74, 210, 96) : Color.FromRgb(22, 148, 56));
                var deletedMarkBrush = new SolidColorBrush(isDark ? Color.FromRgb(248, 92, 92) : Color.FromRgb(215, 58, 73));
                var transientMarkBrush = new SolidColorBrush(isDark ? Color.FromRgb(224, 114, 184) : Color.FromRgb(186, 56, 138));
                var selectedOverlay = new SolidColorBrush(isDark ? Color.FromArgb(62, 255, 188, 52) : Color.FromArgb(56, 245, 158, 11));
                var hoverOverlay = new SolidColorBrush(isDark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0));
                var lifetimeTrackBrush = new SolidColorBrush(isDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(18, 0, 0, 0));

                // Precompute Lifetime column background track
                if (showLife)
                    context.FillRectangle(lifetimeTrackBrush, new Rect(xLife + 4, 0, LIFETIME_BAR_WIDTH, height));

                var drawnChunkHeaders = new HashSet<int>();
                var isFirstVisibleVisualLine = true;

                foreach (var vl in view.VisualLines)
                {
                    if (vl.IsDisposed || vl.FirstDocumentLine == null || vl.FirstDocumentLine.IsDeleted)
                        continue;

                    var docLine = vl.FirstDocumentLine.LineNumber;
                    if (docLine < 1 || docLine > snap.Lines.Count)
                        break;

                    var info = snap.Lines[docLine - 1];
                    var rev = data.GetRevision(info.BirthRev);
                    if (rev == null)
                        continue;

                    var lineTop = vl.GetTextLineVisualYPosition(vl.TextLines[0], VisualYPosition.LineTop) - view.VerticalOffset;
                    var lineBottom = vl.GetTextLineVisualYPosition(vl.TextLines[^1], VisualYPosition.LineBottom) - view.VerticalOffset;
                    var lineHeight = Math.Max(1.0, lineBottom - lineTop);
                    var midY = lineTop + lineHeight * 0.5;

                    var isSelectedCommit = hasSelSha && string.Equals(rev.SHA, selSha, StringComparison.Ordinal);
                    var isHoveredChunk = _editor._hoverChunkId == info.ChunkId;
                    var revAuthor = string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name;
                    var dimmedByFilter = hasAuthorFilter && !string.Equals(revAuthor, authorFilter, StringComparison.OrdinalIgnoreCase);

                    // 1. Row background tint (aging / author / diff state)
                    var bgCol = TimeLapseColors.GetLineBackgroundColor(snap, info, _editor._colorMode, _editor._scale, isDark, forGutter: true);
                    if (bgCol.A > 0)
                        context.FillRectangle(new SolidColorBrush(bgCol), new Rect(0, lineTop, width, lineHeight));

                    if (isSelectedCommit)
                        context.FillRectangle(selectedOverlay, new Rect(0, lineTop, width, lineHeight));
                    else if (isHoveredChunk)
                        context.FillRectangle(hoverOverlay, new Rect(0, lineTop, width, lineHeight));

                    // 2. Left 4px accent bar
                    var stripeCol = TimeLapseColors.GetAccentStripeColor(snap, info, _editor._colorMode, _editor._scale, isDark, isSelectedCommit);
                    context.FillRectangle(new SolidColorBrush(stripeCol), new Rect(0, lineTop, STRIPE_WIDTH, lineHeight));

                    // 3. Diff marker (+ / - / ×) in Incremental / Multiple modes
                    if (showDiff && info.State != Models.TimeLapseLineState.Normal)
                    {
                        var (sym, symBrush) = info.State switch
                        {
                            Models.TimeLapseLineState.Added => ("+", addedMarkBrush),
                            Models.TimeLapseLineState.Deleted => ("-", deletedMarkBrush),
                            _ => ("×", transientMarkBrush),
                        };

                        var ft = new FormattedText(sym, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, boldTypeface, fontSize, symBrush);
                        context.DrawText(ft, new Point(xDiff + (DIFF_COL_WIDTH - ft.Width) * 0.5, midY - ft.Height * 0.5));
                    }

                    // 4. P4V Signature Waterfall Lifetimes Bar (continuous across chunk vertical height!)
                    if (showLife)
                    {
                        var (bFrac, dFrac) = ComputeLifetimeFractions(data, info, _editor._scale);
                        var barStart = xLife + 4 + bFrac * LIFETIME_BAR_WIDTH;
                        var barEnd = xLife + 4 + dFrac * LIFETIME_BAR_WIDTH;
                        if (barEnd - barStart < 3.5)
                        {
                            barStart = Math.Min(barStart, xLife + 4 + LIFETIME_BAR_WIDTH - 3.5);
                            barEnd = Math.Min(xLife + 4 + LIFETIME_BAR_WIDTH, barStart + 3.5);
                        }

                        var barTop = info.IsFirstInChunk ? lineTop + 1.0 : lineTop;
                        var barBottom = info.IsLastInChunk ? lineBottom - 1.0 : lineBottom;
                        if (barBottom > barTop)
                        {
                            var barCol = TimeLapseColors.GetLifetimeBarColor(snap, info, _editor._colorMode, _editor._scale, isDark, isSelectedCommit);
                            if (dimmedByFilter)
                                barCol = Color.FromArgb((byte)(barCol.A * 0.35), barCol.R, barCol.G, barCol.B);

                            context.FillRectangle(new SolidColorBrush(barCol), new Rect(barStart, barTop, barEnd - barStart, barBottom - barTop));

                            // Crisp birth edge & deletion cap
                            context.FillRectangle(new SolidColorBrush(Color.FromArgb(220, barCol.R, barCol.G, barCol.B)),
                                new Rect(barStart, barTop, 1.5, barBottom - barTop));

                            if (!info.IsAliveAtLatest)
                            {
                                var capBrush = isDark ? Color.FromRgb(248, 92, 92) : Color.FromRgb(215, 58, 73);
                                context.FillRectangle(new SolidColorBrush(capBrush), new Rect(barEnd - 1.5, barTop, 1.5, barBottom - barTop));
                            }
                        }
                    }

                    // 5. Chunk header text (Revision # + SHA, Author, Date) — drawn on chunk first line OR sticky on first visible line of a tall scrolled chunk
                    var shouldDrawHeader = info.IsFirstInChunk || (isFirstVisibleVisualLine && !drawnChunkHeaders.Contains(info.ChunkId));
                    if (shouldDrawHeader && drawnChunkHeaders.Add(info.ChunkId))
                    {
                        var textY = midY;
                        if (isFirstVisibleVisualLine && lineTop < 0 && docLine < snap.Lines.Count && snap.Lines[docLine].ChunkId == info.ChunkId)
                        {
                            // Keep sticky label comfortably visible inside top of viewport if next line is same chunk
                            textY = view.DefaultLineHeight * 0.5;
                        }

                        var textOpacity = dimmedByFilter ? 0.38 : 1.0;

                        if (showRev)
                        {
                            var revLabel = FormatRevRangeLabel(info, totalRevs);
                            var revFt = new FormattedText(
                                revLabel,
                                CultureInfo.CurrentCulture,
                                FlowDirection.LeftToRight,
                                boldTypeface,
                                fontSize,
                                ApplyOpacity(revNumBrush, textOpacity));
                            context.DrawText(revFt, new Point(xRev, textY - revFt.Height * 0.5));

                            var shaX = xRev + _revNumColWidth + 5;
                            var shaFt = new FormattedText(
                                rev.MiniSHA,
                                CultureInfo.CurrentCulture,
                                FlowDirection.LeftToRight,
                                typeface,
                                fontSize,
                                ApplyOpacity(shaBrush, textOpacity));
                            context.DrawText(shaFt, new Point(shaX, textY - shaFt.Height * 0.5));
                            _shaHitBoxes.Add(new ShaHitBox(new Rect(shaX - 2, lineTop, shaFt.Width + 4, lineHeight), docLine, info, rev));
                        }

                        if (showAuthor)
                        {
                            var ax = xAuthor;
                            if (_editor._colorMode == Models.TimeLapseColorMode.Author)
                            {
                                var dotCol = TimeLapseColors.GetAuthorColor(data, rev, isDark);
                                context.DrawEllipse(new SolidColorBrush(dotCol, textOpacity), null, new Point(ax + 3.5, textY), 3.0, 3.0);
                                ax += 10;
                            }

                            var availAuthorW = Math.Max(20.0, _authorColWidth - (ax - xAuthor));
                            var authorFt = new FormattedText(
                                revAuthor,
                                CultureInfo.CurrentCulture,
                                FlowDirection.LeftToRight,
                                typeface,
                                fontSize,
                                ApplyOpacity(fgPrimary, textOpacity))
                            {
                                MaxTextWidth = availAuthorW,
                                MaxLineCount = 1,
                                Trimming = TextTrimming.CharacterEllipsis,
                            };
                            context.DrawText(authorFt, new Point(ax, textY - authorFt.Height * 0.5));
                        }

                        if (showDate)
                        {
                            var dateStr = Models.DateTimeFormat.Format(rev.AuthorTime, true);
                            var dateFt = new FormattedText(
                                dateStr,
                                CultureInfo.CurrentCulture,
                                FlowDirection.LeftToRight,
                                typeface,
                                fontSize,
                                ApplyOpacity(fgMuted, textOpacity));
                            context.DrawText(dateFt, new Point(width - dateFt.Width - 6, textY - dateFt.Height * 0.5));
                        }
                    }

                    // 6. Crisp chunk top boundary divider
                    if (info.IsFirstInChunk && docLine > 1)
                        context.DrawLine(separatorPen, new Point(0, lineTop + 0.5), new Point(width, lineTop + 0.5));

                    _rowHitBoxes.Add(new RowHitBox(new Rect(0, lineTop, width, lineHeight), docLine, info, rev));
                    isFirstVisibleVisualLine = false;
                }

                // 7. Overlay current slider position hairline (and range band in Multiple mode) on top of Lifetimes column
                if (showLife)
                {
                    var accent = TryFindAccentColor();
                    var endFrac = ComputeRevFraction(data, snap.EndRevIndex, _editor._scale);
                    var endLineX = xLife + 4 + endFrac * LIFETIME_BAR_WIDTH;

                    if (snap.Mode == Models.TimeLapseMode.MultipleRevisions && snap.StartRevIndex < snap.EndRevIndex)
                    {
                        var startFrac = ComputeRevFraction(data, snap.StartRevIndex, _editor._scale);
                        var startLineX = xLife + 4 + startFrac * LIFETIME_BAR_WIDTH;
                        context.FillRectangle(
                            new SolidColorBrush(accent, isDark ? 0.16 : 0.12),
                            new Rect(startLineX, 0, Math.Max(1.0, endLineX - startLineX), height));
                        context.DrawLine(new Pen(new SolidColorBrush(accent, 0.7), 1), new Point(startLineX, 0), new Point(startLineX, height));
                    }

                    context.DrawLine(new Pen(new SolidColorBrush(accent, 0.85), 1.2), new Point(endLineX, 0), new Point(endLineX, height));
                }
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                if (!IsVisible)
                    return new Size(0, 0);

                var snap = _editor._snapshot;
                var data = snap?.Source;
                var showDiff = snap is { Mode: not Models.TimeLapseMode.SingleRevision };
                var showRev = _editor._showRevisions;
                var showLife = _editor._showLifetimes;
                var showAuthor = _editor._showAuthors;
                var showDate = _editor._showDates;

                var typeface = new Typeface(_editor.FontFamily);
                var boldTypeface = new Typeface(_editor.FontFamily, FontStyle.Normal, FontWeight.Bold);
                var fontSize = _editor.FontSize * 0.92;

                var totalW = STRIPE_WIDTH + 6.0;
                if (showDiff)
                    totalW += DIFF_COL_WIDTH;

                _revNumColWidth = 0;
                _revColWidth = 0;
                if (showRev)
                {
                    var maxNum = Math.Max(9, data?.Revisions.Count ?? 9);
                    var sampleNum = showDiff ? $"#{maxNum}-#{maxNum}" : $"#{maxNum}";
                    var numFt = new FormattedText(sampleNum, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, boldTypeface, fontSize, Brushes.White);
                    var shaFt = new FormattedText("0000000", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.White);
                    _revNumColWidth = Math.Ceiling(numFt.Width);
                    _revColWidth = _revNumColWidth + 5 + Math.Ceiling(shaFt.Width);
                    totalW += _revColWidth + 8;
                }

                if (showLife)
                    totalW += LIFETIME_COL_WIDTH + 6;

                _authorColWidth = 0;
                if (showAuthor)
                {
                    var maxAuthor = 56.0;
                    if (data != null)
                    {
                        foreach (var a in data.UniqueAuthors)
                        {
                            var ft = new FormattedText(a, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.White);
                            var w = Math.Ceiling(ft.Width) + (_editor._colorMode == Models.TimeLapseColorMode.Author ? 12 : 2);
                            if (w > maxAuthor)
                                maxAuthor = w;
                            if (maxAuthor >= AUTHOR_MAX_WIDTH)
                            {
                                maxAuthor = AUTHOR_MAX_WIDTH;
                                break;
                            }
                        }
                    }

                    _authorColWidth = maxAuthor;
                    totalW += _authorColWidth + 8;
                }

                if (showDate)
                {
                    var sampleDate = Models.DateTimeFormat.Format(1735689600UL, true);
                    var dateFt = new FormattedText(sampleDate, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.White);
                    totalW += Math.Ceiling(dateFt.Width) + 10;
                }

                return new Size(Math.Ceiling(totalW), 0);
            }

            protected override void OnPointerMoved(PointerEventArgs e)
            {
                base.OnPointerMoved(e);

                var pos = e.GetPosition(this);

                foreach (var shaBox in _shaHitBoxes)
                {
                    if (shaBox.Rect.Contains(pos))
                    {
                        Cursor = Cursor.Parse("Hand");
                        _editor.SetHoverChunkId(shaBox.Line.ChunkId);
                        UpdateTooltip(shaBox.Line, shaBox.Rev);
                        return;
                    }
                }

                foreach (var row in _rowHitBoxes)
                {
                    if (row.Rect.Contains(pos))
                    {
                        Cursor = Cursor.Parse("Hand");
                        _editor.SetHoverChunkId(row.Line.ChunkId);
                        UpdateTooltip(row.Line, row.Rev);
                        return;
                    }
                }

                Cursor = Cursor.Default;
                _editor.SetHoverChunkId(-1);
                _lastTooltipKey = string.Empty;
                ToolTip.SetTip(this, null);
            }

            protected override void OnPointerExited(PointerEventArgs e)
            {
                base.OnPointerExited(e);

                Cursor = Cursor.Default;
                _editor.SetHoverChunkId(-1);
                _lastTooltipKey = string.Empty;
                ToolTip.SetTip(this, null);
            }

            protected override void OnPointerPressed(PointerPressedEventArgs e)
            {
                base.OnPointerPressed(e);

                var point = e.GetCurrentPoint(this);
                var pos = e.GetPosition(this);

                RowHitBox hitRow = null;
                foreach (var row in _rowHitBoxes)
                {
                    if (row.Rect.Contains(pos))
                    {
                        hitRow = row;
                        break;
                    }
                }

                if (hitRow == null)
                    return;

                if (point.Properties.IsRightButtonPressed)
                {
                    _editor.SelectLineFromGutter(hitRow.DocLine, hitRow.Line);
                    _editor.OpenContextMenuForLine(this, hitRow.Line, _editor.SelectedText);
                    e.Handled = true;
                    return;
                }

                if (!point.Properties.IsLeftButtonPressed)
                    return;

                // Double-click jumps slider straight to this line's introducing revision!
                if (e.ClickCount >= 2)
                {
                    _editor.SelectLineFromGutter(hitRow.DocLine, hitRow.Line);
                    _editor.RequestJumpToRevision(hitRow.Rev.Index);
                    e.Handled = true;
                    return;
                }

                var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
                foreach (var shaBox in _shaHitBoxes)
                {
                    if (shaBox.Rect.Contains(pos))
                    {
                        _editor.SelectLineFromGutter(shaBox.DocLine, shaBox.Line);
                        if (e.KeyModifiers == modifier)
                            _editor.RequestJumpToRevision(shaBox.Rev.Index);
                        e.Handled = true;
                        return;
                    }
                }

                _editor.SelectLineFromGutter(hitRow.DocLine, hitRow.Line);
                e.Handled = true;
            }

            private void UpdateTooltip(Models.TimeLapseViewLine line, Models.TimeLapseRevision rev)
            {
                var key = $"{rev.SHA}:{line.DeathRev}:{line.State}";
                if (key == _lastTooltipKey)
                    return;
                _lastTooltipKey = key;

                var data = _editor._snapshot?.Source;
                var totalRevs = data?.Revisions.Count ?? 0;

                var sb = new StringBuilder();
                sb.Append(rev.NumberLabel).Append("  ").Append(rev.ShortSHA)
                  .Append("  •  ").Append(rev.Author.Name)
                  .Append("  •  ").Append(Models.DateTimeFormat.Format(rev.AuthorTime));

                if (!line.IsAliveAtLatest && data?.GetRevision(line.DeathRev) is { } deathRev)
                {
                    sb.Append('\n').Append(App.Text("Blame.Tooltip.LifetimeRange", rev.NumberLabel, deathRev.NumberLabel, deathRev.MiniSHA));
                }
                else
                {
                    sb.Append('\n').Append(App.Text("Blame.Tooltip.LifetimeAlive", rev.NumberLabel, $"#{totalRevs}"));
                }

                sb.Append('\n').Append(rev.Subject);
                sb.Append('\n').Append(App.Text("Blame.Tooltip.Hint"));

                ToolTip.SetTip(this, sb.ToString());
            }

            private static string FormatRevRangeLabel(Models.TimeLapseViewLine info, int totalRevs)
            {
                var birthNum = info.BirthRev + 1;
                if (info.IsDeletedLike && info.DeathRev < totalRevs)
                    return $"#{birthNum}-#{info.DeathRev + 1}";

                return $"#{birthNum}";
            }

            private static (double birthFrac, double deathFrac) ComputeLifetimeFractions(
                Models.TimeLapseData data,
                Models.TimeLapseViewLine info,
                Models.TimeLapseScale scale)
            {
                var count = data.Revisions.Count;
                if (count <= 1)
                    return (0.0, 1.0);

                var b = ComputeRevFraction(data, info.BirthRev, scale);
                var d = info.DeathRev >= count
                    ? 1.0
                    : ComputeRevFraction(data, info.DeathRev, scale);
                return (b, Math.Max(b, d));
            }

            private static double ComputeRevFraction(Models.TimeLapseData data, int revIdx, Models.TimeLapseScale scale)
            {
                var count = data.Revisions.Count;
                if (count <= 1)
                    return 0.0;

                revIdx = Math.Clamp(revIdx, 0, count - 1);
                if (scale == Models.TimeLapseScale.Date && data.MaxTimestamp > data.MinTimestamp)
                {
                    var ts = data.Revisions[revIdx].AuthorTime;
                    return Math.Clamp((double)(ts - data.MinTimestamp) / (data.MaxTimestamp - data.MinTimestamp), 0.0, 1.0);
                }

                return (double)revIdx / (count - 1);
            }

            private static IBrush ApplyOpacity(IBrush brush, double opacity)
            {
                if (opacity >= 0.99)
                    return brush;

                if (brush is ISolidColorBrush scb)
                    return new SolidColorBrush(scb.Color, scb.Opacity * opacity);

                return brush;
            }

            private Color TryFindAccentColor()
            {
                if (_editor.TryFindResource("SystemAccentColor", _editor.ActualThemeVariant, out var res) && res is Color c)
                    return c;
                return Color.FromRgb(0, 120, 215);
            }

            private sealed record RowHitBox(Rect Rect, int DocLine, Models.TimeLapseViewLine Line, Models.TimeLapseRevision Rev);
            private sealed record ShaHitBox(Rect Rect, int DocLine, Models.TimeLapseViewLine Line, Models.TimeLapseRevision Rev);

            private readonly TimeLapseEditor _editor;
            private readonly List<RowHitBox> _rowHitBoxes = [];
            private readonly List<ShaHitBox> _shaHitBoxes = [];
            private double _revNumColWidth = 0;
            private double _revColWidth = 0;
            private double _authorColWidth = 0;
            private string _lastTooltipKey = string.Empty;
        }

        private sealed class TimeLapseBackgroundRenderer : IBackgroundRenderer
        {
            public KnownLayer Layer => KnownLayer.Background;

            public TimeLapseBackgroundRenderer(TimeLapseEditor owner)
            {
                _owner = owner;
            }

            public void Draw(TextView textView, DrawingContext drawingContext)
            {
                var snap = _owner._snapshot;
                if (snap == null || snap.Lines.Count == 0 || !textView.VisualLinesValid)
                    return;

                var w = textView.Bounds.Width;
                if (double.IsNaN(w) || double.IsInfinity(w) || w <= 0)
                    return;

                var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
                var data = snap.Source;
                var selSha = _owner._selectedCommitSHA;
                var hasSelSha = !string.IsNullOrEmpty(selSha);

                var selFillBrush = new SolidColorBrush(isDark ? Color.FromArgb(46, 255, 190, 50) : Color.FromArgb(44, 245, 158, 11));
                var selBorderPen = new Pen(new SolidColorBrush(isDark ? Color.FromArgb(145, 255, 190, 50) : Color.FromArgb(150, 234, 128, 0)), 1);
                var hoverFillBrush = new SolidColorBrush(isDark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(14, 0, 0, 0));
                var chunkDividerPen = new Pen(new SolidColorBrush(isDark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(22, 0, 0, 0)), 1);

                foreach (var vl in textView.VisualLines)
                {
                    if (vl.IsDisposed || vl.FirstDocumentLine == null || vl.FirstDocumentLine.IsDeleted)
                        continue;

                    var docLine = vl.FirstDocumentLine.LineNumber;
                    if (docLine < 1 || docLine > snap.Lines.Count)
                        break;

                    var info = snap.Lines[docLine - 1];
                    var rev = data.GetRevision(info.BirthRev);

                    var startY = vl.GetTextLineVisualYPosition(vl.TextLines[0], VisualYPosition.LineTop) - textView.VerticalOffset;
                    var endY = vl.GetTextLineVisualYPosition(vl.TextLines[^1], VisualYPosition.LineBottom) - textView.VerticalOffset;
                    var h = Math.Max(1.0, endY - startY);

                    var bgCol = TimeLapseColors.GetLineBackgroundColor(snap, info, _owner._colorMode, _owner._scale, isDark, forGutter: false);
                    if (bgCol.A > 0)
                        drawingContext.FillRectangle(new SolidColorBrush(bgCol), new Rect(0, startY, w, h));

                    var isSelected = hasSelSha && rev != null && string.Equals(rev.SHA, selSha, StringComparison.Ordinal);
                    if (isSelected)
                    {
                        drawingContext.FillRectangle(selFillBrush, new Rect(0, startY, w, h));
                        if (info.IsFirstInChunk)
                            drawingContext.DrawLine(selBorderPen, new Point(0, startY + 0.5), new Point(w, startY + 0.5));
                        if (info.IsLastInChunk)
                            drawingContext.DrawLine(selBorderPen, new Point(0, endY - 0.5), new Point(w, endY - 0.5));
                    }
                    else
                    {
                        if (_owner._hoverChunkId == info.ChunkId)
                            drawingContext.FillRectangle(hoverFillBrush, new Rect(0, startY, w, h));

                        if (info.IsFirstInChunk && docLine > 1)
                            drawingContext.DrawLine(chunkDividerPen, new Point(0, startY + 0.5), new Point(w, startY + 0.5));
                    }
                }
            }

            private readonly TimeLapseEditor _owner;
        }

        private sealed class TimeLapseLineTransformer : DocumentColorizingTransformer
        {
            public TimeLapseLineTransformer(TimeLapseEditor owner)
            {
                _owner = owner;
            }

            protected override void ColorizeLine(DocumentLine line)
            {
                var snap = _owner._snapshot;
                if (snap == null || line.LineNumber < 1 || line.LineNumber > snap.Lines.Count)
                    return;

                var info = snap.Lines[line.LineNumber - 1];
                var isDeleted = info.IsDeletedLike;

                var authorFilter = _owner._authorFilter;
                var isDimmedByFilter = false;
                if (!string.IsNullOrEmpty(authorFilter))
                {
                    var rev = snap.Source.GetRevision(info.BirthRev);
                    if (rev != null)
                    {
                        var revAuthor = string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name;
                        isDimmedByFilter = !string.Equals(revAuthor, authorFilter, StringComparison.OrdinalIgnoreCase);
                    }
                }

                if (!isDeleted && !isDimmedByFilter)
                    return;

                var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
                IBrush dimBrush = null;
                if (isDeleted)
                    dimBrush = new SolidColorBrush(isDark ? Color.FromArgb(165, 240, 175, 175) : Color.FromArgb(175, 155, 45, 55));
                else if (isDimmedByFilter)
                    dimBrush = new SolidColorBrush(isDark ? Color.FromArgb(100, 210, 210, 210) : Color.FromArgb(105, 80, 80, 80));

                ChangeLinePart(line.Offset, line.EndOffset, element =>
                {
                    if (isDeleted)
                        element.TextRunProperties.SetTextDecorations(TextDecorations.Strikethrough);
                    if (dimBrush != null)
                        element.TextRunProperties.SetForegroundBrush(dimBrush);
                });
            }

            private readonly TimeLapseEditor _owner;
        }

        private readonly TimeLapseGutterMargin _gutterMargin;
        private readonly VerticalSeparatorMargin _sep1;
        private readonly TimeLapseLineNumberMargin _lineNumberMargin;
        private readonly VerticalSeparatorMargin _sep2;

        private string _file = null;
        private Models.TimeLapseViewSnapshot _snapshot = null;
        private Models.TimeLapseColorMode _colorMode = Models.TimeLapseColorMode.Aging;
        private Models.TimeLapseScale _scale = Models.TimeLapseScale.Revision;
        private bool _showRevisions = true;
        private bool _showLifetimes = true;
        private bool _showAuthors = true;
        private bool _showDates = true;
        private bool _showLineNumbersColumn = true;
        private string _selectedCommitSHA = string.Empty;
        private string _authorFilter = string.Empty;
        private int _tabWidth = 4;
        private TextMate.Installation _textMate = null;
        private SearchPanel _searchPanel = null;
        private ScrollViewer _scrollViewer = null;
        private int _hoverChunkId = -1;
        private int _flashLine = -1;
        private long _flashUntil;
        private bool _suppressCaretSync = false;
    }
}
