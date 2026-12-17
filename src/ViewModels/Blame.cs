using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class TimeLapseAuthorOption(string value, string display)
    {
        public string Value { get; } = value;
        public string Display { get; } = display;
    }

    public class Blame : ObservableObject
    {
        public string RepoPath => _repo;

        public string File
        {
            get => _file;
            private set => SetProperty(ref _file, value);
        }

        public bool IsLoading
        {
            get => _isLoading;
            private set => SetProperty(ref _isLoading, value);
        }

        public bool IsBinary => _data?.IsBinary ?? false;
        public bool IsTruncated => _data?.IsTruncated ?? false;
        public int TotalRevisions => _data?.Revisions.Count ?? 0;
        public bool HasRevisions => TotalRevisions > 0;

        public Models.TimeLapseData Data
        {
            get => _data;
            private set
            {
                if (SetProperty(ref _data, value))
                {
                    OnPropertyChanged(nameof(IsBinary));
                    OnPropertyChanged(nameof(IsTruncated));
                    OnPropertyChanged(nameof(TotalRevisions));
                    OnPropertyChanged(nameof(HasRevisions));
                }
            }
        }

        public Models.TimeLapseViewSnapshot Snapshot
        {
            get => _snapshot;
            private set
            {
                if (SetProperty(ref _snapshot, value))
                {
                    OnPropertyChanged(nameof(SliderSummary));
                    OnPropertyChanged(nameof(HasChangesInSnapshot));
                }
            }
        }

        public bool HasChangesInSnapshot => _snapshot is { ChangeBlockStartLines.Count: > 0 };

        public Models.TimeLapseMode Mode
        {
            get => _mode;
            set
            {
                if (SetProperty(ref _mode, value))
                {
                    OnPropertyChanged(nameof(IsSingleMode));
                    OnPropertyChanged(nameof(IsIncrementalMode));
                    OnPropertyChanged(nameof(IsMultipleMode));

                    if (_mode == Models.TimeLapseMode.MultipleRevisions && _data is { Revisions.Count: > 1 })
                    {
                        if (_startRevIndex >= _endRevIndex)
                        {
                            var defaultSpan = Math.Min(5, _endRevIndex);
                            if (defaultSpan == 0 && _endRevIndex < _data.Revisions.Count - 1)
                            {
                                _startRevIndex = _endRevIndex;
                                _endRevIndex = Math.Min(_data.Revisions.Count - 1, _endRevIndex + 1);
                                OnPropertyChanged(nameof(EndRevIndex));
                            }
                            else
                            {
                                _startRevIndex = Math.Max(0, _endRevIndex - defaultSpan);
                            }
                            OnPropertyChanged(nameof(StartRevIndex));
                        }
                    }

                    RebuildSnapshot();
                }
            }
        }

        public bool IsSingleMode
        {
            get => _mode == Models.TimeLapseMode.SingleRevision;
            set
            {
                if (value)
                    Mode = Models.TimeLapseMode.SingleRevision;
            }
        }

        public bool IsIncrementalMode
        {
            get => _mode == Models.TimeLapseMode.IncrementalDiffs;
            set
            {
                if (value)
                    Mode = Models.TimeLapseMode.IncrementalDiffs;
            }
        }

        public bool IsMultipleMode
        {
            get => _mode == Models.TimeLapseMode.MultipleRevisions;
            set
            {
                if (value)
                    Mode = Models.TimeLapseMode.MultipleRevisions;
            }
        }

        public Models.TimeLapseScale Scale
        {
            get => _scale;
            set
            {
                if (SetProperty(ref _scale, value))
                    OnPropertyChanged(nameof(SelectedScaleIndex));
            }
        }

        public int SelectedScaleIndex
        {
            get => (int)_scale;
            set
            {
                var clamped = (Models.TimeLapseScale)Math.Clamp(value, 0, 2);
                Scale = clamped;
            }
        }

        public bool ShowBranchHistory
        {
            get => _showBranchHistory;
            set
            {
                if (SetProperty(ref _showBranchHistory, value))
                    ReloadHistory(preserveCurrentSha: CurrentRevision?.SHA);
            }
        }

        public bool IgnoreWhitespace
        {
            get => _ignoreWhitespace;
            set
            {
                if (SetProperty(ref _ignoreWhitespace, value))
                    ReloadHistory(preserveCurrentSha: CurrentRevision?.SHA);
            }
        }

        public Models.TimeLapseColorMode ColorMode
        {
            get => _colorMode;
            private set => SetProperty(ref _colorMode, value);
        }

        public bool ShowAging
        {
            get => _showAging;
            set
            {
                if (SetProperty(ref _showAging, value))
                {
                    if (value && _colorByAuthor)
                    {
                        _colorByAuthor = false;
                        OnPropertyChanged(nameof(ColorByAuthor));
                    }
                    UpdateColorMode();
                }
            }
        }

        public bool ColorByAuthor
        {
            get => _colorByAuthor;
            set
            {
                if (SetProperty(ref _colorByAuthor, value))
                {
                    if (value && _showAging)
                    {
                        _showAging = false;
                        OnPropertyChanged(nameof(ShowAging));
                    }
                    UpdateColorMode();
                }
            }
        }

        public bool ShowLifetimes
        {
            get => _showLifetimes;
            set => SetProperty(ref _showLifetimes, value);
        }

        public bool ShowRevisions
        {
            get => _showRevisions;
            set => SetProperty(ref _showRevisions, value);
        }

        public bool ShowAuthors
        {
            get => _showAuthors;
            set => SetProperty(ref _showAuthors, value);
        }

        public bool ShowDates
        {
            get => _showDates;
            set => SetProperty(ref _showDates, value);
        }

        public bool ShowLineNumbers
        {
            get => _showLineNumbers;
            set => SetProperty(ref _showLineNumbers, value);
        }

        public bool ShowDetailPane
        {
            get => _showDetailPane;
            set => SetProperty(ref _showDetailPane, value);
        }

        public int StartRevIndex
        {
            get => _startRevIndex;
            set
            {
                var clamped = _data is { Revisions.Count: > 0 }
                    ? Math.Clamp(value, 0, Math.Min(_endRevIndex, _data.Revisions.Count - 1))
                    : 0;

                if (SetProperty(ref _startRevIndex, clamped))
                {
                    OnPropertyChanged(nameof(StartRevision));
                    OnPropertyChanged(nameof(CanGotoPrev));
                    OnPropertyChanged(nameof(CanGotoNext));
                    RebuildSnapshot();
                }
            }
        }

        public int EndRevIndex
        {
            get => _endRevIndex;
            set
            {
                var max = _data is { Revisions.Count: > 0 } ? _data.Revisions.Count - 1 : 0;
                var clamped = Math.Clamp(value, 0, max);

                if (SetProperty(ref _endRevIndex, clamped))
                {
                    if (_mode == Models.TimeLapseMode.MultipleRevisions && _startRevIndex > clamped)
                    {
                        _startRevIndex = clamped;
                        OnPropertyChanged(nameof(StartRevIndex));
                        OnPropertyChanged(nameof(StartRevision));
                    }

                    OnPropertyChanged(nameof(CurrentRevision));
                    OnPropertyChanged(nameof(CanGotoPrev));
                    OnPropertyChanged(nameof(CanGotoNext));

                    var rev = CurrentRevision;
                    if (rev != null && !string.IsNullOrEmpty(rev.Path))
                        File = rev.Path;

                    RebuildSnapshot();
                    InspectSliderRevision();
                }
            }
        }

        public Models.TimeLapseRevision CurrentRevision => _data?.GetRevision(_endRevIndex);
        public Models.TimeLapseRevision StartRevision => _data?.GetRevision(_startRevIndex);

        public bool CanGotoPrev => _data is { Revisions.Count: > 1 } &&
                                   (_mode == Models.TimeLapseMode.MultipleRevisions ? _startRevIndex > 0 : _endRevIndex > 0);

        public bool CanGotoNext => _data is { Revisions.Count: > 1 } && _endRevIndex < _data.Revisions.Count - 1;

        public bool CanBack => _navIndex > 0;
        public bool CanForward => _navIndex >= 0 && _navIndex < _navHistory.Count - 1;

        public string SliderSummary
        {
            get
            {
                if (_data == null || _data.Revisions.Count == 0)
                    return string.Empty;

                var total = _data.Revisions.Count;
                var endNum = _endRevIndex + 1;
                var snap = _snapshot;

                if (_mode == Models.TimeLapseMode.MultipleRevisions)
                {
                    var startNum = _startRevIndex + 1;
                    var span = endNum - startNum + 1;
                    return snap != null
                        ? $"#{startNum} .. #{endNum} / {total} ({App.Text("Blame.Summary.Revs", span)}, +{snap.AddedCount} / -{snap.DeletedCount})"
                        : $"#{startNum} .. #{endNum} / {total}";
                }

                if (_mode == Models.TimeLapseMode.IncrementalDiffs)
                {
                    var prevNum = Math.Max(1, endNum - 1);
                    return snap != null
                        ? (endNum == 1
                            ? $"#1 / {total} (+{snap.AddedCount})"
                            : $"#{prevNum} → #{endNum} / {total} (+{snap.AddedCount} / -{snap.DeletedCount})")
                        : $"#{endNum} / {total}";
                }

                return snap != null
                    ? $"#{endNum} / {total} ({App.Text("Blame.Summary.Lines", snap.Lines.Count)})"
                    : $"#{endNum} / {total}";
            }
        }

        public List<TimeLapseAuthorOption> AuthorOptions
        {
            get => _authorOptions;
            private set => SetProperty(ref _authorOptions, value);
        }

        public TimeLapseAuthorOption SelectedAuthorOption
        {
            get => _selectedAuthorOption;
            set
            {
                if (SetProperty(ref _selectedAuthorOption, value))
                {
                    AuthorFilter = value?.Value ?? string.Empty;
                }
            }
        }

        public string AuthorFilter
        {
            get => _authorFilter;
            set
            {
                var norm = value ?? string.Empty;
                if (SetProperty(ref _authorFilter, norm))
                {
                    OnPropertyChanged(nameof(HasAuthorFilter));
                    SyncSelectedAuthorOption();
                    UpdateFilteredRevisions();
                }
            }
        }

        public bool HasAuthorFilter => !string.IsNullOrEmpty(_authorFilter);

        public Models.TimeLapseRevision InspectedRevision
        {
            get => _inspectedRevision;
            private set
            {
                if (SetProperty(ref _inspectedRevision, value))
                {
                    OnPropertyChanged(nameof(SelectedCommitSHA));
                    OnPropertyChanged(nameof(CanJumpSliderToInspected));
                    OnPropertyChanged(nameof(CanJumpBeforeInspected));
                    LoadInspectedCommitDetails();
                }
            }
        }

        public string SelectedCommitSHA => _inspectedRevision?.SHA ?? string.Empty;

        public bool IsInspectingClickedLine
        {
            get => _isInspectingClickedLine;
            private set
            {
                if (SetProperty(ref _isInspectingClickedLine, value))
                    OnPropertyChanged(nameof(CanJumpSliderToInspected));
            }
        }

        public bool CanJumpSliderToInspected => _inspectedRevision != null && _inspectedRevision.Index != _endRevIndex;
        public bool CanJumpBeforeInspected => _inspectedRevision != null && _inspectedRevision.Index > 0;

        public int SelectedLineBirthRev
        {
            get => _selectedLineBirthRev;
            private set => SetProperty(ref _selectedLineBirthRev, value);
        }

        public int SelectedLineDeathRev
        {
            get => _selectedLineDeathRev;
            private set => SetProperty(ref _selectedLineDeathRev, value);
        }

        public string SelectedLineLifetimeText
        {
            get => _selectedLineLifetimeText;
            private set => SetProperty(ref _selectedLineLifetimeText, value);
        }

        public string InspectedCommitMessage
        {
            get => _inspectedCommitMessage;
            private set => SetProperty(ref _inspectedCommitMessage, value);
        }

        public int SelectedDetailTabIndex
        {
            get => _selectedDetailTabIndex;
            set
            {
                if (SetProperty(ref _selectedDetailTabIndex, value) && value == 1)
                    RefreshInspectedDiff();
            }
        }

        public DiffContext InspectedDiff
        {
            get => _inspectedDiff;
            private set => SetProperty(ref _inspectedDiff, value);
        }

        public string RevisionFilter
        {
            get => _revisionFilter;
            set
            {
                if (SetProperty(ref _revisionFilter, value))
                    UpdateFilteredRevisions();
            }
        }

        public List<Models.TimeLapseRevision> FilteredRevisions
        {
            get => _filteredRevisions;
            private set => SetProperty(ref _filteredRevisions, value);
        }

        public Blame(string repo, string file, Models.Commit commit)
        {
            _repo = repo;
            _initialFile = file;
            _file = file;
            _targetSha = commit?.SHA ?? "HEAD";
            _authorOptions = [new TimeLapseAuthorOption(string.Empty, App.Text("Blame.AllAuthors"))];
            _selectedAuthorOption = _authorOptions[0];

            ReloadHistory(preserveCurrentSha: null);
        }

        public void Cleanup()
        {
            CancelLoad();
            CancelMessageLoad();
            _diffDebounceTimer?.Stop();
            _diffDebounceTimer = null;
        }

        public void ClearAuthorFilter()
        {
            AuthorFilter = string.Empty;
        }

        public void ClearRevisionFilter()
        {
            RevisionFilter = string.Empty;
        }

        public void SelectLine(Models.TimeLapseViewLine line)
        {
            if (line == null || _data == null)
                return;

            var rev = _data.GetRevision(line.BirthRev);
            if (rev == null)
                return;

            _selectedMasterLine = line.Master;
            SelectedLineBirthRev = line.BirthRev;
            SelectedLineDeathRev = line.DeathRev;

            if (!line.IsAliveAtLatest && _data.GetRevision(line.DeathRev) is { } deathRev)
                SelectedLineLifetimeText = $"{rev.NumberLabel} .. {deathRev.NumberLabel} ({App.Text("Blame.LineDeletedIn", deathRev.NumberLabel)})";
            else
                SelectedLineLifetimeText = $"{rev.NumberLabel} .. #{_data.Revisions.Count} ({App.Text("Blame.LineAlive")})";

            IsInspectingClickedLine = true;
            InspectedRevision = rev;
        }

        public void InspectSliderRevision()
        {
            var rev = CurrentRevision;
            _selectedMasterLine = null;
            IsInspectingClickedLine = false;
            SelectedLineBirthRev = -1;
            SelectedLineDeathRev = int.MaxValue;
            SelectedLineLifetimeText = string.Empty;
            InspectedRevision = rev;
        }

        public void JumpToRevision(int revIndex, bool recordNav = true)
        {
            if (_data == null || _data.Revisions.Count == 0)
                return;

            var clamped = Math.Clamp(revIndex, 0, _data.Revisions.Count - 1);
            if (_mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var span = Math.Max(0, _endRevIndex - _startRevIndex);
                var newEnd = clamped;
                var newStart = Math.Max(0, newEnd - span);
                _startRevIndex = newStart;
                OnPropertyChanged(nameof(StartRevIndex));
                OnPropertyChanged(nameof(StartRevision));
                EndRevIndex = newEnd;
            }
            else
            {
                EndRevIndex = clamped;
            }

            if (recordNav)
                RecordNavigationPoint();
        }

        public void JumpSliderToInspected()
        {
            if (_inspectedRevision != null)
                JumpToRevision(_inspectedRevision.Index, recordNav: true);
        }

        public void JumpSliderBeforeInspected()
        {
            if (_inspectedRevision != null && _inspectedRevision.Index > 0)
                JumpToRevision(_inspectedRevision.Index - 1, recordNav: true);
        }

        public void GotoFirstRevision()
        {
            if (_data == null || _data.Revisions.Count == 0)
                return;

            if (_mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var span = Math.Max(0, _endRevIndex - _startRevIndex);
                _startRevIndex = 0;
                OnPropertyChanged(nameof(StartRevIndex));
                OnPropertyChanged(nameof(StartRevision));
                EndRevIndex = Math.Min(_data.Revisions.Count - 1, span);
            }
            else
            {
                EndRevIndex = 0;
            }
            RecordNavigationPoint();
        }

        public void GotoPrevRevision()
        {
            if (!CanGotoPrev)
                return;

            if (_mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var span = Math.Max(0, _endRevIndex - _startRevIndex);
                var newStart = Math.Max(0, _startRevIndex - 1);
                _startRevIndex = newStart;
                OnPropertyChanged(nameof(StartRevIndex));
                OnPropertyChanged(nameof(StartRevision));
                EndRevIndex = newStart + span;
            }
            else
            {
                EndRevIndex = Math.Max(0, _endRevIndex - 1);
            }
            RecordNavigationPoint();
        }

        public void GotoNextRevision()
        {
            if (!CanGotoNext)
                return;

            var last = _data.Revisions.Count - 1;
            if (_mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var span = Math.Max(0, _endRevIndex - _startRevIndex);
                var newEnd = Math.Min(last, _endRevIndex + 1);
                _startRevIndex = Math.Max(0, newEnd - span);
                OnPropertyChanged(nameof(StartRevIndex));
                OnPropertyChanged(nameof(StartRevision));
                EndRevIndex = newEnd;
            }
            else
            {
                EndRevIndex = Math.Min(last, _endRevIndex + 1);
            }
            RecordNavigationPoint();
        }

        public void GotoLatestRevision()
        {
            if (_data == null || _data.Revisions.Count == 0)
                return;

            var last = _data.Revisions.Count - 1;
            if (_mode == Models.TimeLapseMode.MultipleRevisions)
            {
                var span = Math.Max(0, _endRevIndex - _startRevIndex);
                _startRevIndex = Math.Max(0, last - span);
                OnPropertyChanged(nameof(StartRevIndex));
                OnPropertyChanged(nameof(StartRevision));
                EndRevIndex = last;
            }
            else
            {
                EndRevIndex = last;
            }
            RecordNavigationPoint();
        }

        public void RecordNavigationPoint()
        {
            if (_data == null || _data.Revisions.Count == 0)
                return;

            var point = new NavPoint(_startRevIndex, _endRevIndex);
            if (_navIndex >= 0 && _navIndex < _navHistory.Count && _navHistory[_navIndex] == point)
                return;

            if (_navIndex < _navHistory.Count - 1)
                _navHistory.RemoveRange(_navIndex + 1, _navHistory.Count - _navIndex - 1);

            _navHistory.Add(point);
            if (_navHistory.Count > 100)
                _navHistory.RemoveAt(0);

            _navIndex = _navHistory.Count - 1;
            OnPropertyChanged(nameof(CanBack));
            OnPropertyChanged(nameof(CanForward));
        }

        public void Back()
        {
            if (!CanBack)
                return;

            _navIndex--;
            ApplyNavPoint(_navHistory[_navIndex]);
            OnPropertyChanged(nameof(CanBack));
            OnPropertyChanged(nameof(CanForward));
        }

        public void Forward()
        {
            if (!CanForward)
                return;

            _navIndex++;
            ApplyNavPoint(_navHistory[_navIndex]);
            OnPropertyChanged(nameof(CanBack));
            OnPropertyChanged(nameof(CanForward));
        }

        public void NavigateToCommitInRepo(string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return;

            if (App.GetLauncher() is { Pages: { } pages })
            {
                foreach (var page in pages)
                {
                    if (page.Data is Repository repo && repo.FullPath.Equals(_repo, StringComparison.Ordinal))
                    {
                        repo.NavigateToCommit(sha);
                        break;
                    }
                }
            }
        }

        public void NavigateToInspectedCommitInRepo()
        {
            if (_inspectedRevision != null)
                NavigateToCommitInRepo(_inspectedRevision.SHA);
        }

        private void ApplyNavPoint(NavPoint pt)
        {
            if (_data == null || _data.Revisions.Count == 0)
                return;

            var max = _data.Revisions.Count - 1;
            var newEnd = Math.Clamp(pt.EndRev, 0, max);
            var newStart = Math.Clamp(pt.StartRev, 0, newEnd);

            _startRevIndex = newStart;
            OnPropertyChanged(nameof(StartRevIndex));
            OnPropertyChanged(nameof(StartRevision));
            EndRevIndex = newEnd;
        }

        private void UpdateColorMode()
        {
            if (_showAging)
                ColorMode = Models.TimeLapseColorMode.Aging;
            else if (_colorByAuthor)
                ColorMode = Models.TimeLapseColorMode.Author;
            else
                ColorMode = Models.TimeLapseColorMode.None;
        }

        private void ReloadHistory(string preserveCurrentSha)
        {
            CancelLoad();

            _loadCts = new CancellationTokenSource();
            var token = _loadCts.Token;

            IsLoading = true;

            var branchHistory = _showBranchHistory;
            var ignoreWs = _ignoreWhitespace;

            Task.Run(async () =>
            {
                var cmd = new Commands.QueryTimeLapse(_repo, _initialFile, _targetSha, branchHistory, ignoreWs)
                {
                    CancellationToken = token,
                };

                var result = await cmd.ReadAsync().ConfigureAwait(false);

                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    Data = result;
                    IsLoading = false;

                    if (result.IsBinary || result.Revisions.Count == 0)
                    {
                        Snapshot = null;
                        InspectedRevision = null;
                        FilteredRevisions = [];
                        return;
                    }

                    // Populate author options
                    var opts = new List<TimeLapseAuthorOption>(result.UniqueAuthors.Count + 1)
                    {
                        new(string.Empty, App.Text("Blame.AllAuthors")),
                    };
                    foreach (var a in result.UniqueAuthors)
                        opts.Add(new TimeLapseAuthorOption(a, a));
                    AuthorOptions = opts;
                    SyncSelectedAuthorOption();

                    // Determine target slider index
                    var targetIdx = result.Revisions.Count - 1;
                    if (!string.IsNullOrEmpty(preserveCurrentSha) &&
                        result.ShaToRevisionIndex.TryGetValue(preserveCurrentSha, out var foundIdx))
                    {
                        targetIdx = foundIdx;
                    }

                    _navHistory.Clear();
                    _navIndex = -1;

                    _startRevIndex = _mode == Models.TimeLapseMode.MultipleRevisions
                        ? Math.Max(0, targetIdx - Math.Min(5, targetIdx))
                        : targetIdx;
                    _endRevIndex = targetIdx;

                    OnPropertyChanged(nameof(StartRevIndex));
                    OnPropertyChanged(nameof(EndRevIndex));
                    OnPropertyChanged(nameof(StartRevision));
                    OnPropertyChanged(nameof(CurrentRevision));
                    OnPropertyChanged(nameof(CanGotoPrev));
                    OnPropertyChanged(nameof(CanGotoNext));

                    var curRev = CurrentRevision;
                    if (curRev != null && !string.IsNullOrEmpty(curRev.Path))
                        File = curRev.Path;

                    UpdateFilteredRevisions();
                    RebuildSnapshot();
                    InspectSliderRevision();
                    RecordNavigationPoint();
                });
            }, token);
        }

        private void RebuildSnapshot()
        {
            if (_data == null || _data.IsBinary || _data.Revisions.Count == 0)
            {
                Snapshot = null;
                return;
            }

            var nextSnap = _data.BuildView(_mode, _startRevIndex, _endRevIndex);
            Snapshot = nextSnap;

            // If inspecting a previously clicked line that is no longer present in the new mode/view, fall back to slider revision
            if (_isInspectingClickedLine && _selectedMasterLine != null)
            {
                var stillPresent = false;
                foreach (var l in nextSnap.Lines)
                {
                    if (ReferenceEquals(l.Master, _selectedMasterLine))
                    {
                        stillPresent = true;
                        break;
                    }
                }

                if (!stillPresent)
                    InspectSliderRevision();
            }
        }

        private void SyncSelectedAuthorOption()
        {
            if (_authorOptions == null || _authorOptions.Count == 0)
                return;

            foreach (var opt in _authorOptions)
            {
                if (string.Equals(opt.Value, _authorFilter, StringComparison.OrdinalIgnoreCase))
                {
                    if (!ReferenceEquals(_selectedAuthorOption, opt))
                    {
                        _selectedAuthorOption = opt;
                        OnPropertyChanged(nameof(SelectedAuthorOption));
                    }
                    return;
                }
            }

            _selectedAuthorOption = _authorOptions[0];
            OnPropertyChanged(nameof(SelectedAuthorOption));
        }

        private void UpdateFilteredRevisions()
        {
            if (_data == null || _data.Revisions.Count == 0)
            {
                FilteredRevisions = [];
                return;
            }

            var filter = _revisionFilter?.Trim() ?? string.Empty;
            var authorFilter = _authorFilter;
            var hasFilter = filter.Length > 0;
            var hasAuthor = !string.IsNullOrEmpty(authorFilter);

            var list = new List<Models.TimeLapseRevision>(_data.Revisions.Count);
            for (var i = _data.Revisions.Count - 1; i >= 0; i--)
            {
                var rev = _data.Revisions[i];
                var revAuthor = string.IsNullOrEmpty(rev.Author.Name) ? rev.Author.Email : rev.Author.Name;

                if (hasAuthor && !string.Equals(revAuthor, authorFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (hasFilter)
                {
                    var match = rev.NumberLabel.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                rev.SHA.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                revAuthor.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                rev.Subject.Contains(filter, StringComparison.OrdinalIgnoreCase);
                    if (!match)
                        continue;
                }

                list.Add(rev);
            }

            FilteredRevisions = list;
        }

        private void LoadInspectedCommitDetails()
        {
            CancelMessageLoad();

            var rev = _inspectedRevision;
            if (rev == null)
            {
                InspectedCommitMessage = string.Empty;
                InspectedDiff = null;
                return;
            }

            if (_commitMessages.TryGetValue(rev.SHA, out var cached))
            {
                InspectedCommitMessage = cached;
            }
            else
            {
                InspectedCommitMessage = rev.Subject;
                _messageCts = new CancellationTokenSource();
                var token = _messageCts.Token;
                var sha = rev.SHA;

                Task.Run(async () =>
                {
                    var cmd = new Commands.QueryCommitFullMessage(_repo, sha)
                    {
                        CancellationToken = token,
                    };
                    var fullMsg = await cmd.GetResultAsync().ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                        return;

                    Dispatcher.UIThread.Post(() =>
                    {
                        if (token.IsCancellationRequested)
                            return;

                        _commitMessages[sha] = fullMsg;
                        if (_inspectedRevision?.SHA == sha)
                            InspectedCommitMessage = fullMsg;
                    });
                }, token);
            }

            if (_selectedDetailTabIndex == 1)
                ScheduleInspectedDiffRefresh();
        }

        private void ScheduleInspectedDiffRefresh()
        {
            if (_diffDebounceTimer == null)
            {
                _diffDebounceTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(140),
                };
                _diffDebounceTimer.Tick += (_, _) =>
                {
                    _diffDebounceTimer.Stop();
                    RefreshInspectedDiff();
                };
            }

            _diffDebounceTimer.Stop();
            _diffDebounceTimer.Start();
        }

        private void RefreshInspectedDiff()
        {
            var rev = _inspectedRevision;
            if (rev == null)
            {
                InspectedDiff = null;
                return;
            }

            if (_lastDiffSha == rev.SHA && _inspectedDiff != null)
                return;

            _lastDiffSha = rev.SHA;
            var fv = rev.ToFileVersion();
            InspectedDiff = new DiffContext(_repo, new Models.DiffOption(fv), _inspectedDiff);
        }

        private void CancelLoad()
        {
            if (_loadCts is { IsCancellationRequested: false })
                _loadCts.Cancel();
            _loadCts?.Dispose();
            _loadCts = null;
        }

        private void CancelMessageLoad()
        {
            if (_messageCts is { IsCancellationRequested: false })
                _messageCts.Cancel();
            _messageCts?.Dispose();
            _messageCts = null;
        }

        private readonly record struct NavPoint(int StartRev, int EndRev);

        private readonly string _repo;
        private readonly string _initialFile;
        private readonly string _targetSha;

        private string _file;
        private bool _isLoading = true;
        private Models.TimeLapseData _data;
        private Models.TimeLapseViewSnapshot _snapshot;

        private Models.TimeLapseMode _mode = Models.TimeLapseMode.SingleRevision;
        private Models.TimeLapseScale _scale = Models.TimeLapseScale.Revision;
        private Models.TimeLapseColorMode _colorMode = Models.TimeLapseColorMode.Aging;

        private bool _showBranchHistory = true;
        private bool _ignoreWhitespace = false;
        private bool _showAging = true;
        private bool _colorByAuthor = false;
        private bool _showLifetimes = true;
        private bool _showRevisions = true;
        private bool _showAuthors = true;
        private bool _showDates = true;
        private bool _showLineNumbers = true;
        private bool _showDetailPane = true;

        private int _startRevIndex = 0;
        private int _endRevIndex = 0;

        private List<TimeLapseAuthorOption> _authorOptions;
        private TimeLapseAuthorOption _selectedAuthorOption;
        private string _authorFilter = string.Empty;

        private Models.TimeLapseRevision _inspectedRevision;
        private Models.TimeLapseMasterLine _selectedMasterLine;
        private bool _isInspectingClickedLine = false;
        private int _selectedLineBirthRev = -1;
        private int _selectedLineDeathRev = int.MaxValue;
        private string _selectedLineLifetimeText = string.Empty;
        private string _inspectedCommitMessage = string.Empty;
        private int _selectedDetailTabIndex = 0;
        private DiffContext _inspectedDiff;
        private string _lastDiffSha = string.Empty;
        private DispatcherTimer _diffDebounceTimer;

        private string _revisionFilter = string.Empty;
        private List<Models.TimeLapseRevision> _filteredRevisions = [];

        private readonly List<NavPoint> _navHistory = [];
        private int _navIndex = -1;

        private readonly Dictionary<string, string> _commitMessages = new(StringComparer.Ordinal);
        private CancellationTokenSource _loadCts;
        private CancellationTokenSource _messageCts;
    }
}
