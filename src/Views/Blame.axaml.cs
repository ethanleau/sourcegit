using System;
using System.ComponentModel;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace SourceGit.Views
{
    public partial class Blame : ChromelessWindow
    {
        public Blame()
        {
            InitializeComponent();

            TimelineSlider.RangeCommitted += OnTimelineRangeCommitted;
            Editor.LineSelected += OnEditorLineSelected;
            Editor.JumpToRevisionRequested += OnEditorJumpToRevisionRequested;
            Editor.NavigateToCommitInRepoRequested += OnEditorNavigateToCommitRequested;
            Editor.FilterByAuthorRequested += OnEditorFilterByAuthorRequested;
            Editor.ViewportChanged += OnEditorViewportChanged;
            OverviewBar.JumpToDocLineRequested += OnOverviewJumpToDocLineRequested;
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);

            if (_boundVm != null)
                _boundVm.PropertyChanged -= OnViewModelPropertyChanged;

            _boundVm = DataContext as ViewModels.Blame;
            if (_boundVm != null)
            {
                _boundVm.PropertyChanged += OnViewModelPropertyChanged;
                ApplyDetailPaneLayout(_boundVm.ShowDetailPane);
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);

            if (_boundVm != null)
            {
                _boundVm.PropertyChanged -= OnViewModelPropertyChanged;
                _boundVm.Cleanup();
                _boundVm = null;
            }

            TimelineSlider.RangeCommitted -= OnTimelineRangeCommitted;
            Editor.LineSelected -= OnEditorLineSelected;
            Editor.JumpToRevisionRequested -= OnEditorJumpToRevisionRequested;
            Editor.NavigateToCommitInRepoRequested -= OnEditorNavigateToCommitRequested;
            Editor.FilterByAuthorRequested -= OnEditorFilterByAuthorRequested;
            Editor.ViewportChanged -= OnEditorViewportChanged;
            OverviewBar.JumpToDocLineRequested -= OnOverviewJumpToDocLineRequested;

            GC.Collect();
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);

            if (!e.Handled && DataContext is ViewModels.Blame blame)
            {
                if (e.InitialPressMouseButton == MouseButton.XButton1)
                {
                    blame.Back();
                    e.Handled = true;
                }
                else if (e.InitialPressMouseButton == MouseButton.XButton2)
                {
                    blame.Forward();
                    e.Handled = true;
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.Handled || DataContext is not ViewModels.Blame blame)
                return;

            var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

            if (e.Key == Key.G && e.KeyModifiers == modifier && blame.Snapshot is { IsEmpty: false } snap)
            {
                if (GotoLineBar.IsVisible)
                    GotoLineBar.Close();
                else
                    GotoLineBar.Open(snap.Lines.Count);

                e.Handled = true;
                return;
            }

            if (e.Key == Key.F && e.KeyModifiers == modifier)
            {
                Editor.OpenSearch();
                e.Handled = true;
                return;
            }

            if (e.KeyModifiers == KeyModifiers.Alt)
            {
                if (e.Key == Key.Up)
                {
                    Editor.JumpToNextChange(false);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Down)
                {
                    Editor.JumpToNextChange(true);
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Left)
                {
                    blame.Back();
                    e.Handled = true;
                    return;
                }

                if (e.Key == Key.Right)
                {
                    blame.Forward();
                    e.Handled = true;
                    return;
                }
            }

            if (e.KeyModifiers == KeyModifiers.None && FocusManager?.GetFocusedElement() is not TextBox)
            {
                if (e.Key == Key.OemOpenBrackets)
                {
                    blame.GotoPrevRevision();
                    e.Handled = true;
                }
                else if (e.Key == Key.OemCloseBrackets)
                {
                    blame.GotoNextRevision();
                    e.Handled = true;
                }
            }
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ViewModels.Blame.ShowDetailPane) && _boundVm != null)
                ApplyDetailPaneLayout(_boundVm.ShowDetailPane);
        }

        private void ApplyDetailPaneLayout(bool show)
        {
            if (BodySplitGrid == null || BodySplitGrid.RowDefinitions.Count < 3)
                return;

            if (show)
            {
                BodySplitGrid.RowDefinitions[1].Height = new GridLength(4, GridUnitType.Pixel);
                BodySplitGrid.RowDefinitions[2].MinHeight = 120;
                BodySplitGrid.RowDefinitions[2].Height = new GridLength(Math.Max(140, _savedDetailHeight), GridUnitType.Pixel);
            }
            else
            {
                if (BodySplitGrid.RowDefinitions[2].ActualHeight >= 120)
                    _savedDetailHeight = BodySplitGrid.RowDefinitions[2].ActualHeight;

                BodySplitGrid.RowDefinitions[1].Height = new GridLength(0, GridUnitType.Pixel);
                BodySplitGrid.RowDefinitions[2].MinHeight = 0;
                BodySplitGrid.RowDefinitions[2].Height = new GridLength(0, GridUnitType.Pixel);
            }
        }

        private void OnTimelineRangeCommitted(int startIdx, int endIdx)
        {
            _boundVm?.RecordNavigationPoint();
        }

        private void OnEditorLineSelected(Models.TimeLapseViewLine line)
        {
            _boundVm?.SelectLine(line);
        }

        private void OnEditorJumpToRevisionRequested(int revIndex)
        {
            _boundVm?.JumpToRevision(revIndex, recordNav: true);
        }

        private void OnEditorNavigateToCommitRequested(string sha)
        {
            _boundVm?.NavigateToCommitInRepo(sha);
        }

        private void OnEditorFilterByAuthorRequested(string author)
        {
            if (_boundVm != null)
                _boundVm.AuthorFilter = author;
        }

        private void OnEditorViewportChanged(double topRatio, double heightRatio)
        {
            OverviewBar.ViewportTopRatio = topRatio;
            OverviewBar.ViewportHeightRatio = heightRatio;
        }

        private void OnOverviewJumpToDocLineRequested(int docLine)
        {
            Editor.ScrollToDocLinePreserveSelection(docLine);
        }

        private void OnPrevChangeClicked(object sender, RoutedEventArgs e)
        {
            Editor.JumpToNextChange(false);
        }

        private void OnNextChangeClicked(object sender, RoutedEventArgs e)
        {
            Editor.JumpToNextChange(true);
        }

        private void OnFindClicked(object sender, RoutedEventArgs e)
        {
            Editor.OpenSearch();
        }

        private void OnGotoLineClicked(object sender, RoutedEventArgs e)
        {
            if (_boundVm?.Snapshot is { IsEmpty: false } snap)
            {
                if (GotoLineBar.IsVisible)
                    GotoLineBar.Close();
                else
                    GotoLineBar.Open(snap.Lines.Count);
            }
        }

        private void OnGotoLinePreview(object sender, int line)
        {
            Editor.JumpToDocLine(line, flash: true);
        }

        private void OnGotoLineClosed(object sender, EventArgs e)
        {
            GotoLineBar.Close();
            Editor.TextArea.Focus();
        }

        private void OnInspectedShaPressed(object sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _boundVm?.NavigateToInspectedCommitInRepo();
                e.Handled = true;
            }
        }

        private async void OnCopyInspectedShaClicked(object sender, RoutedEventArgs e)
        {
            if (_boundVm?.InspectedRevision is { SHA.Length: > 0 } rev)
                await this.CopyTextAsync(rev.SHA);
        }

        private void OnRevisionListTapped(object sender, TappedEventArgs e)
        {
            if (RevisionsListBox.SelectedItem is Models.TimeLapseRevision rev)
                _boundVm?.JumpToRevision(rev.Index, recordNav: true);
        }

        private ViewModels.Blame _boundVm;
        private double _savedDetailHeight = 215;
    }
}
