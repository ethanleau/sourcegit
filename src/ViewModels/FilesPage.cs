using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Collections;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public enum FilesPageRefType
    {
        Head = 0,
        LocalBranch,
        RemoteBranch,
        Tag,
    }

    public class FilesPageRef : ObservableObject
    {
        public FilesPageRefType Type { get; init; }
        public string Key { get; init; } = string.Empty;
        public string Revision { get; init; } = string.Empty;
        public string TargetSHA { get; set; } = string.Empty;

        public string DisplayName
        {
            get => _displayName;
            set => SetProperty(ref _displayName, value);
        }

        public string Subtitle
        {
            get => _subtitle;
            set => SetProperty(ref _subtitle, value);
        }

        public bool IsHead => Type == FilesPageRefType.Head;
        public bool IsLocalBranch => Type == FilesPageRefType.LocalBranch;
        public bool IsRemoteBranch => Type == FilesPageRefType.RemoteBranch;
        public bool IsTag => Type == FilesPageRefType.Tag;

        private string _displayName = string.Empty;
        private string _subtitle = string.Empty;
    }

    public class RepoFileTreeNode : ObservableObject
    {
        public Models.Object Backend { get; set; } = null;
        public int Depth { get; set; } = 0;
        public List<RepoFileTreeNode> Children { get; set; } = [];
        public bool IsChildrenLoaded { get; set; } = false;
        public bool IsLocalOnly { get; set; } = false;

        public string Path => Backend?.Path ?? string.Empty;
        public string Name => Backend == null ? string.Empty : System.IO.Path.GetFileName(Backend.Path);
        public bool IsFolder => Backend?.Type == Models.ObjectType.Tree;
        public bool IsSubmodule => Backend?.Type == Models.ObjectType.Commit;

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        public Models.Change LocalChange
        {
            get => _localChange;
            set
            {
                if (SetProperty(ref _localChange, value))
                {
                    OnPropertyChanged(nameof(HasStagedChange));
                    OnPropertyChanged(nameof(HasUnstagedChange));
                    OnPropertyChanged(nameof(IsLocallyDeleted));
                    OnPropertyChanged(nameof(LocalChangeTooltip));
                }
            }
        }

        public int LocalChangesCount
        {
            get => _localChangesCount;
            set
            {
                if (SetProperty(ref _localChangesCount, value))
                {
                    OnPropertyChanged(nameof(HasFolderChanges));
                    OnPropertyChanged(nameof(LocalChangeTooltip));
                }
            }
        }

        public bool HasStagedChange =>
            !IsFolder &&
            _localChange != null &&
            !_localChange.IsConflicted &&
            _localChange.Index != Models.ChangeState.None &&
            _localChange.Index != Models.ChangeState.Untracked;

        public bool HasUnstagedChange =>
            !IsFolder &&
            _localChange != null &&
            _localChange.WorkTree != Models.ChangeState.None;

        public bool IsLocallyDeleted =>
            !IsFolder &&
            _localChange != null &&
            (_localChange.WorkTree == Models.ChangeState.Deleted ||
             (_localChange.Index == Models.ChangeState.Deleted && _localChange.WorkTree == Models.ChangeState.None));

        public bool HasFolderChanges => IsFolder && _localChangesCount > 0;

        public string LocalChangeTooltip
        {
            get
            {
                if (IsFolder)
                    return _localChangesCount > 0 ? App.Text("Files.FolderLocalChanges", _localChangesCount) : null;

                if (_localChange == null)
                    return null;

                if (_localChange.IsConflicted)
                    return _localChange.ConflictDesc;

                var hasStaged = HasStagedChange;
                var hasUnstaged = HasUnstagedChange;
                if (hasStaged && hasUnstaged)
                    return $"{App.Text("WorkingCopy.Staged")}: {_localChange.IndexDesc} / {App.Text("WorkingCopy.Unstaged")}: {_localChange.WorkTreeDesc}";
                if (hasStaged)
                    return $"{App.Text("WorkingCopy.Staged")}: {_localChange.IndexDesc}";
                if (hasUnstaged)
                    return _localChange.WorkTreeDesc;

                return null;
            }
        }

        private bool _isExpanded = false;
        private Models.Change _localChange = null;
        private int _localChangesCount = 0;
    }

    public class FilesPageFileHistoryItem
    {
        public bool IsWorkingCopy { get; init; }
        public Models.Change LocalChange { get; init; }
        public Models.FileVersion Version { get; init; }
        public string CurrentPath { get; init; } = string.Empty;

        public Models.Change DisplayChange => IsWorkingCopy ? LocalChange : Version?.Change;

        public bool HasStagedBadge =>
            IsWorkingCopy &&
            LocalChange != null &&
            !LocalChange.IsConflicted &&
            LocalChange.Index != Models.ChangeState.None &&
            LocalChange.Index != Models.ChangeState.Untracked;

        public bool HasUnstagedBadge =>
            IsWorkingCopy &&
            LocalChange != null &&
            LocalChange.WorkTree != Models.ChangeState.None;

        public bool HasCommitBadge => !IsWorkingCopy && Version?.Change != null;

        public string Subject => IsWorkingCopy ? App.Text("Files.LocalChangesEntry") : (Version?.Subject ?? string.Empty);

        public string PathNote
        {
            get
            {
                if (IsWorkingCopy || Version == null)
                    return string.Empty;

                if (!string.IsNullOrEmpty(Version.Path) && !Version.Path.Equals(CurrentPath, StringComparison.Ordinal))
                    return Version.Path;

                return string.Empty;
            }
        }

        public bool HasPathNote => !string.IsNullOrEmpty(PathNote);
        public Models.User Author => Version?.Author ?? Models.User.Invalid;
        public ulong Timestamp => Version?.AuthorTime ?? 0;
        public string SHA => Version?.SHA ?? string.Empty;

        public string WorkingCopyStatusDesc
        {
            get
            {
                if (!IsWorkingCopy || LocalChange == null)
                    return string.Empty;

                if (LocalChange.IsConflicted)
                    return LocalChange.ConflictDesc;

                if (HasStagedBadge && HasUnstagedBadge)
                    return $"{App.Text("WorkingCopy.Staged")} & {App.Text("WorkingCopy.Unstaged")}";

                if (HasStagedBadge)
                    return $"{App.Text("WorkingCopy.Staged")} ({LocalChange.IndexDesc})";

                return LocalChange.WorkTreeDesc;
            }
        }
    }

    public class FilesPageWorkingCopyDiff : ObservableObject
    {
        public Models.Change Change { get; }

        public bool HasStaged =>
            !Change.IsConflicted &&
            Change.Index != Models.ChangeState.None &&
            Change.Index != Models.ChangeState.Untracked;

        public bool HasUnstaged => Change.WorkTree != Models.ChangeState.None;
        public bool HasBoth => HasStaged && HasUnstaged;

        public bool ShowUnstaged
        {
            get => _showUnstaged;
            set
            {
                if (SetProperty(ref _showUnstaged, value))
                    RefreshDiff();
            }
        }

        public string StatusLabel
        {
            get
            {
                if (Change.IsConflicted)
                    return Change.ConflictDesc;

                if (HasStaged && !HasUnstaged)
                    return $"{App.Text("WorkingCopy.Staged")} · {Change.IndexDesc}";

                return $"{App.Text("WorkingCopy.Unstaged")} · {Change.WorkTreeDesc}";
            }
        }

        public DiffContext DiffContext
        {
            get => _diffContext;
            private set => SetProperty(ref _diffContext, value);
        }

        public FilesPageWorkingCopyDiff(Repository repo, Models.Change change)
        {
            _repo = repo;
            Change = change;
            _showUnstaged = HasUnstaged || !HasStaged;
            RefreshDiff();
        }

        public void OpenInWorkingCopy()
        {
            _repo.SelectedViewIndex = 1;
        }

        private void RefreshDiff()
        {
            var isUnstaged = _showUnstaged && HasUnstaged;
            DiffContext = new DiffContext(_repo.FullPath, new Models.DiffOption(Change, isUnstaged), _diffContext);
        }

        private readonly Repository _repo;
        private bool _showUnstaged;
        private DiffContext _diffContext = null;
    }

    public class FilesPageCompareWithWorkingCopy : ObservableObject
    {
        public Models.FileVersion BaseVersion { get; }
        public DiffContext ViewContent { get; }

        public FilesPageCompareWithWorkingCopy(string repo, Models.FileVersion baseVersion, string currentPath)
        {
            BaseVersion = baseVersion;
            var change = new Models.Change() { Path = currentPath };
            ViewContent = new DiffContext(repo, new Models.DiffOption(baseVersion.SHA, string.Empty, change));
        }
    }

    public class FilesPageFileHistoryContext : ObservableObject
    {
        public string FilePath { get; }
        public bool IsBare => _repo.IsBare;

        public bool IsLoading
        {
            get => _isLoading;
            set => SetProperty(ref _isLoading, value);
        }

        public List<FilesPageFileHistoryItem> Items
        {
            get => _items;
            set => SetProperty(ref _items, value);
        }

        public List<FilesPageFileHistoryItem> SelectedItems
        {
            get => _selectedItems;
            set
            {
                if (SetProperty(ref _selectedItems, value))
                    RefreshViewContent();
            }
        }

        public object ViewContent
        {
            get => _viewContent;
            private set => SetProperty(ref _viewContent, value);
        }

        public bool IsEmpty => !IsLoading && (_items == null || _items.Count == 0);

        public FilesPageFileHistoryContext(Repository repo, string filePath, FileHistoriesSingleRevisionViewMode viewMode)
        {
            _repo = repo;
            FilePath = filePath;
            _viewMode = viewMode;
        }

        public void SetData(Models.Change localChange, List<Models.FileVersion> revisions)
        {
            _localChange = localChange;
            _revisions = revisions ?? [];
            RebuildItems();
        }

        public void UpdateLocalChange(Models.Change localChange)
        {
            if (_localChange == null && localChange == null)
                return;

            var sameStatus = _localChange != null &&
                             localChange != null &&
                             _localChange.Index == localChange.Index &&
                             _localChange.WorkTree == localChange.WorkTree &&
                             _localChange.ConflictReason == localChange.ConflictReason;

            _localChange = localChange;

            if (sameStatus)
            {
                if (_viewContent is FilesPageWorkingCopyDiff wcDiff)
                    ViewContent = new FilesPageWorkingCopyDiff(_repo, localChange);
                else if (_viewContent is FilesPageCompareWithWorkingCopy cmpWc)
                    ViewContent = new FilesPageCompareWithWorkingCopy(_repo.FullPath, cmpWc.BaseVersion, FilePath);

                return;
            }

            RebuildItems();
        }

        public void NavigateToCommit(string sha)
        {
            if (!string.IsNullOrEmpty(sha))
                _repo.NavigateToCommit(sha);
        }

        public string GetCommitFullMessage(string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return string.Empty;

            if (_fullCommitMessages.TryGetValue(sha, out var msg))
                return msg;

            msg = new Commands.QueryCommitFullMessage(_repo.FullPath, sha).GetResult();
            _fullCommitMessages[sha] = msg;
            return msg;
        }

        public async Task ResetToRevisionAsync(FileHistoriesSingleRevision single)
        {
            var succ = await single.ResetToSelectedRevisionAsync();
            if (succ)
                _repo.SendNotification(App.Text("Files.ResetToRevisionSuccess"));
        }

        private void RebuildItems()
        {
            var list = new List<FilesPageFileHistoryItem>();
            if (_localChange != null)
            {
                list.Add(new FilesPageFileHistoryItem
                {
                    IsWorkingCopy = true,
                    LocalChange = _localChange,
                    CurrentPath = FilePath,
                });
            }

            if (_revisions != null)
            {
                foreach (var rev in _revisions)
                {
                    list.Add(new FilesPageFileHistoryItem
                    {
                        IsWorkingCopy = false,
                        Version = rev,
                        CurrentPath = FilePath,
                    });
                }
            }

            IsLoading = false;
            Items = list;
            OnPropertyChanged(nameof(IsEmpty));
        }

        private void RefreshViewContent()
        {
            var count = _selectedItems?.Count ?? 0;
            if (count == 0)
            {
                ViewContent = null;
            }
            else if (count == 1)
            {
                var item = _selectedItems[0];
                if (item.IsWorkingCopy)
                {
                    ViewContent = new FilesPageWorkingCopyDiff(_repo, item.LocalChange);
                }
                else if (_viewContent is FileHistoriesSingleRevision single)
                {
                    single.SetRevision(item.Version);
                }
                else
                {
                    ViewContent = new FileHistoriesSingleRevision(_repo.FullPath, item.Version, _viewMode);
                }
            }
            else if (count == 2)
            {
                var first = _selectedItems[0];
                var second = _selectedItems[1];
                if (first.IsWorkingCopy && !second.IsWorkingCopy)
                {
                    ViewContent = new FilesPageCompareWithWorkingCopy(_repo.FullPath, second.Version, FilePath);
                }
                else if (!first.IsWorkingCopy && second.IsWorkingCopy)
                {
                    ViewContent = new FilesPageCompareWithWorkingCopy(_repo.FullPath, first.Version, FilePath);
                }
                else if (!first.IsWorkingCopy && !second.IsWorkingCopy)
                {
                    ViewContent = new FileHistoriesCompareRevisions(_repo.FullPath, first.Version, second.Version);
                }
                else
                {
                    ViewContent = count;
                }
            }
            else
            {
                ViewContent = count;
            }
        }

        private readonly Repository _repo;
        private readonly FileHistoriesSingleRevisionViewMode _viewMode;
        private bool _isLoading = true;
        private Models.Change _localChange = null;
        private List<Models.FileVersion> _revisions = [];
        private List<FilesPageFileHistoryItem> _items = [];
        private List<FilesPageFileHistoryItem> _selectedItems = [];
        private object _viewContent = null;
        private readonly Dictionary<string, string> _fullCommitMessages = new();
    }

    public class FilesPageDirHistoryContext : ObservableObject
    {
        public string DirPath { get; }

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (SetProperty(ref _isLoading, value))
                    OnPropertyChanged(nameof(IsEmpty));
            }
        }

        public List<Models.Commit> Commits
        {
            get => _commits;
            set
            {
                if (SetProperty(ref _commits, value))
                    OnPropertyChanged(nameof(IsEmpty));
            }
        }

        public Models.Commit SelectedCommit
        {
            get => _selectedCommit;
            set
            {
                if (SetProperty(ref _selectedCommit, value))
                    Detail.Commit = value;
            }
        }

        public CommitDetail Detail { get; }

        public bool IsEmpty => !IsLoading && (_commits == null || _commits.Count == 0);

        public FilesPageDirHistoryContext(Repository repo, string dirPath, CommitDetailSharedData sharedData)
        {
            _repo = repo;
            DirPath = dirPath;
            Detail = new CommitDetail(repo, sharedData)
            {
                SearchChangeFilter = dirPath.EndsWith('/') ? dirPath : $"{dirPath}/",
            };
        }

        public void SetCommits(List<Models.Commit> commits)
        {
            Commits = commits ?? [];
            IsLoading = false;
            SelectedCommit = Commits.Count > 0 ? Commits[0] : null;
        }

        public void NavigateToCommit(Models.Commit commit)
        {
            if (commit != null)
                _repo.NavigateToCommit(commit.SHA);
        }

        public string GetCommitFullMessage(Models.Commit commit)
        {
            if (commit == null)
                return string.Empty;

            var sha = commit.SHA;
            if (_fullCommitMessages.TryGetValue(sha, out var msg))
                return msg;

            msg = new Commands.QueryCommitFullMessage(_repo.FullPath, sha).GetResult();
            _fullCommitMessages[sha] = msg;
            return msg;
        }

        private readonly Repository _repo;
        private bool _isLoading = true;
        private List<Models.Commit> _commits = [];
        private Models.Commit _selectedCommit = null;
        private readonly Dictionary<string, string> _fullCommitMessages = new();
    }

    public class FilesPage : ObservableObject
    {
        public Repository Repository => _repo;
        public bool IsBare => _repo.IsBare;

        public AvaloniaList<RepoFileTreeNode> Rows { get; } = [];

        public List<FilesPageRef> VisibleRefs
        {
            get => _visibleRefs;
            private set => SetProperty(ref _visibleRefs, value);
        }

        public FilesPageRef SelectedRef
        {
            get => _selectedRef;
            set
            {
                if (value == null || value == _selectedRef)
                    return;

                var changed = _selectedRef == null || !_selectedRef.Key.Equals(value.Key, StringComparison.Ordinal);
                if (SetProperty(ref _selectedRef, value))
                {
                    OnPropertyChanged(nameof(IsViewingHead));
                    OnPropertyChanged(nameof(CurrentRefDisplay));

                    if (changed && _isInitialized)
                    {
                        InvalidateSearchFilesCache();
                        ClearSearchFilter();
                        _ = ReloadTreeAsync(true);
                    }
                }
            }
        }

        public bool IsViewingHead => _selectedRef?.IsHead ?? true;

        public string CurrentRefDisplay
        {
            get
            {
                if (_selectedRef == null)
                    return "HEAD";

                if (_selectedRef.IsHead && !string.IsNullOrEmpty(_selectedRef.Subtitle))
                    return $"HEAD ({_selectedRef.Subtitle})";

                return _selectedRef.DisplayName;
            }
        }

        public string RefSearchFilter
        {
            get => _refSearchFilter;
            set
            {
                if (SetProperty(ref _refSearchFilter, value))
                    RebuildVisibleRefs();
            }
        }

        public string SearchFilter
        {
            get => _searchFilter;
            set
            {
                if (SetProperty(ref _searchFilter, value))
                    RefreshSearchSuggestions();
            }
        }

        public List<string> SearchSuggestions
        {
            get => _searchSuggestions;
            private set => SetProperty(ref _searchSuggestions, value);
        }

        public bool IsTreeLoading
        {
            get => _isTreeLoading;
            private set => SetProperty(ref _isTreeLoading, value);
        }

        public RepoFileTreeNode SelectedNode
        {
            get => _selectedNode;
            set
            {
                if (_isUpdatingRows)
                    return;

                if (SetProperty(ref _selectedNode, value))
                {
                    NotifySelectedNodeChanged();
                    LoadHistoryForSelectedNode();
                }
            }
        }

        public bool HasSelectedNode => _selectedNode != null;
        public string SelectedPath => _selectedNode?.Path ?? string.Empty;
        public bool IsSelectedFile => _selectedNode is { IsFolder: false };
        public bool IsSelectedFolder => _selectedNode is { IsFolder: true };
        public bool CanBlameSelected => _selectedNode is { Backend.Type: Models.ObjectType.Blob, IsLocalOnly: false };
        public bool CanOpenSelected => _selectedNode is { Backend.Type: Models.ObjectType.Blob };
        public bool CanRevealSelected => !_repo.IsBare && _selectedNode != null && ExistsLocally(_selectedNode.Path);
        public bool CanPopOutSelected => _selectedNode is { IsLocalOnly: false };

        public object RightPanelContent
        {
            get => _rightPanelContent;
            private set => SetProperty(ref _rightPanelContent, value);
        }

        public event Action<RepoFileTreeNode> RevealNodeRequested;

        public FilesPage(Repository repo)
        {
            _repo = repo;
            _headRef = new FilesPageRef
            {
                Type = FilesPageRefType.Head,
                Key = "HEAD",
                Revision = "HEAD",
                DisplayName = "HEAD",
                Subtitle = string.Empty,
            };
            _allRefs = [_headRef];
            _visibleRefs = [_headRef];
            _selectedRef = _headRef;
        }

        public void OnActivated()
        {
            if (!_isInitialized)
            {
                _isInitialized = true;
                _needsTreeReload = false;
                _needsWorkingCopySync = false;
                _ = ReloadTreeAsync(false);
            }
            else if (_needsTreeReload)
            {
                _needsTreeReload = false;
                _needsWorkingCopySync = false;
                _ = ReloadTreeAsync(true);
            }
            else if (_needsWorkingCopySync)
            {
                _needsWorkingCopySync = false;
                ApplyWorkingCopyOverlayToLoadedTree();
            }
        }

        public void Close()
        {
            CancelTokenSource(ref _treeCts);
            CancelTokenSource(ref _historyCts);
            CancelTokenSource(ref _searchFilesCts);
        }

        public void Refresh()
        {
            InvalidateSearchFilesCache();
            if (_isInitialized)
                _ = ReloadTreeAsync(true);
        }

        public void ClearRefSearchFilter()
        {
            RefSearchFilter = string.Empty;
        }

        public void ClearSearchFilter()
        {
            SearchFilter = string.Empty;
            SearchSuggestions = null;
        }

        public void CancelSearchSuggestions()
        {
            SearchSuggestions = null;
        }

        public void OnRefsUpdated(List<Models.Branch> branches, Models.Branch currentBranch, List<Models.Tag> tags)
        {
            var prevSelectedKey = _selectedRef?.Key ?? "HEAD";
            var prevTargetSHA = _selectedRef?.TargetSHA ?? string.Empty;

            var headSubtitle = string.Empty;
            if (currentBranch != null)
            {
                headSubtitle = currentBranch.IsDetachedHead && currentBranch.Head is { Length: >= 10 }
                    ? currentBranch.Head.Substring(0, 10)
                    : currentBranch.Name;
            }

            _headRef.Subtitle = headSubtitle;
            _headRef.TargetSHA = currentBranch?.Head ?? string.Empty;

            var refs = new List<FilesPageRef> { _headRef };
            if (branches != null)
            {
                foreach (var b in branches)
                {
                    if (!b.IsLocal || b.IsDetachedHead)
                        continue;

                    refs.Add(new FilesPageRef
                    {
                        Type = FilesPageRefType.LocalBranch,
                        Key = b.FullName,
                        Revision = b.FullName,
                        DisplayName = b.Name,
                        Subtitle = b.Head is { Length: >= 7 } ? b.Head.Substring(0, 7) : b.Head,
                        TargetSHA = b.Head ?? string.Empty,
                    });
                }

                foreach (var b in branches)
                {
                    if (b.IsLocal)
                        continue;

                    refs.Add(new FilesPageRef
                    {
                        Type = FilesPageRefType.RemoteBranch,
                        Key = b.FullName,
                        Revision = b.FullName,
                        DisplayName = b.FriendlyName,
                        Subtitle = b.Head is { Length: >= 7 } ? b.Head.Substring(0, 7) : b.Head,
                        TargetSHA = b.Head ?? string.Empty,
                    });
                }
            }

            if (tags != null)
            {
                foreach (var t in tags)
                {
                    refs.Add(new FilesPageRef
                    {
                        Type = FilesPageRefType.Tag,
                        Key = $"refs/tags/{t.Name}",
                        Revision = $"refs/tags/{t.Name}",
                        DisplayName = t.Name,
                        Subtitle = t.SHA is { Length: >= 7 } ? t.SHA.Substring(0, 7) : t.SHA,
                        TargetSHA = t.SHA ?? string.Empty,
                    });
                }
            }

            _allRefs = refs;
            RebuildVisibleRefs();

            var matched = refs.Find(x => x.Key.Equals(prevSelectedKey, StringComparison.Ordinal)) ?? _headRef;
            var targetChanged = !matched.Key.Equals(prevSelectedKey, StringComparison.Ordinal) ||
                                !string.Equals(matched.TargetSHA, prevTargetSHA, StringComparison.Ordinal);

            _selectedRef = matched;
            OnPropertyChanged(nameof(SelectedRef));
            OnPropertyChanged(nameof(IsViewingHead));
            OnPropertyChanged(nameof(CurrentRefDisplay));

            if (targetChanged && _isInitialized)
            {
                InvalidateSearchFilesCache();
                if (_repo.IsFilesVisible)
                    _ = ReloadTreeAsync(true);
                else
                    _needsTreeReload = true;
            }
        }

        public void OnWorkingCopyChangesUpdated(List<Models.Change> changes)
        {
            _localChanges = changes ?? [];
            _localChangesMap.Clear();
            _dirtyFolderCounts.Clear();

            foreach (var c in _localChanges)
            {
                _localChangesMap[c.Path] = c;

                var idx = c.Path.IndexOf('/');
                while (idx > 0)
                {
                    var folder = c.Path.Substring(0, idx);
                    _dirtyFolderCounts[folder] = _dirtyFolderCounts.TryGetValue(folder, out var count) ? count + 1 : 1;
                    idx = c.Path.IndexOf('/', idx + 1);
                }
            }

            if (IsViewingHead && !_repo.IsBare)
            {
                InvalidateSearchFilesCache();

                if (_isInitialized)
                {
                    if (_repo.IsFilesVisible)
                        ApplyWorkingCopyOverlayToLoadedTree();
                    else
                        _needsWorkingCopySync = true;
                }
            }
        }

        public async Task ToggleNodeExpandedAsync(RepoFileTreeNode node)
        {
            if (node == null || !node.IsFolder)
                return;

            var idx = Rows.IndexOf(node);
            if (idx == -1)
                return;

            if (!node.IsExpanded)
            {
                node.IsExpanded = true;

                if (!node.IsChildrenLoaded)
                {
                    var token = _treeCts?.Token ?? CancellationToken.None;
                    var children = await LoadFolderChildrenAsync(node.Path + "/", token);
                    if (token.IsCancellationRequested)
                        return;

                    node.Children = children;
                    node.IsChildrenLoaded = true;
                }

                // Re-check index and expanded state after await
                idx = Rows.IndexOf(node);
                if (idx != -1 && node.IsExpanded && node.Children.Count > 0)
                {
                    var subrows = new List<RepoFileTreeNode>();
                    MakeRows(subrows, node.Children, node.Depth + 1);
                    _isUpdatingRows = true;
                    Rows.InsertRange(idx + 1, subrows);
                    _isUpdatingRows = false;
                }
            }
            else
            {
                node.IsExpanded = false;

                var removeCount = 0;
                var selectedRemoved = false;
                for (var i = idx + 1; i < Rows.Count; i++)
                {
                    if (Rows[i].Depth <= node.Depth)
                        break;

                    if (Rows[i] == _selectedNode)
                        selectedRemoved = true;

                    removeCount++;
                }

                if (removeCount > 0)
                {
                    _isUpdatingRows = true;
                    Rows.RemoveRange(idx + 1, removeCount);
                    _isUpdatingRows = false;

                    if (selectedRemoved)
                        SelectedNode = node;
                }
            }
        }

        public async Task RevealAndSelectPathAsync(string targetPath)
        {
            if (string.IsNullOrEmpty(targetPath))
                return;

            var normalized = targetPath.Replace('\\', '/').Trim('/');
            if (string.IsNullOrEmpty(normalized))
                return;

            CancelSearchSuggestions();

            var token = _treeCts?.Token ?? CancellationToken.None;
            var segments = normalized.Split('/');
            var currentNodes = _roots;
            RepoFileTreeNode target = null;

            for (var i = 0; i < segments.Length; i++)
            {
                var expectedPath = string.Join('/', segments, 0, i + 1);
                var match = currentNodes.Find(x => x.Path.Equals(expectedPath, StringComparison.Ordinal));
                if (match == null)
                    break;

                if (i < segments.Length - 1)
                {
                    if (!match.IsFolder)
                        break;

                    if (!match.IsChildrenLoaded)
                    {
                        var children = await LoadFolderChildrenAsync(match.Path + "/", token);
                        if (token.IsCancellationRequested)
                            return;

                        match.Children = children;
                        match.IsChildrenLoaded = true;
                    }

                    match.IsExpanded = true;
                    currentNodes = match.Children;
                }
                else
                {
                    target = match;
                }
            }

            if (target != null)
            {
                var flat = new List<RepoFileTreeNode>();
                MakeRows(flat, _roots, 0);

                _isUpdatingRows = true;
                Rows.Clear();
                Rows.AddRange(flat);
                _isUpdatingRows = false;

                if (_selectedNode == target)
                    OnPropertyChanged(nameof(SelectedNode));
                else
                    SelectedNode = target;

                RevealNodeRequested?.Invoke(target);
            }
        }

        public string GetAbsPath(string relativePath)
        {
            return Native.OS.GetAbsPath(_repo.FullPath, relativePath);
        }

        public bool ExistsLocally(string relativePath)
        {
            if (_repo.IsBare || string.IsNullOrEmpty(relativePath))
                return false;

            var fullPath = GetAbsPath(relativePath);
            return File.Exists(fullPath) || Directory.Exists(fullPath);
        }

        public async Task OpenFileAsync(RepoFileTreeNode node, Models.ExternalTool tool)
        {
            if (node == null || node.Backend?.Type != Models.ObjectType.Blob)
                return;

            var fullPath = GetAbsPath(node.Path);
            if (IsViewingHead && !_repo.IsBare && File.Exists(fullPath))
            {
                if (tool == null)
                    Native.OS.OpenWithDefaultEditor(fullPath);
                else
                    tool.Launch(fullPath.Quoted());
                return;
            }

            if (node.IsLocalOnly)
                return;

            var revision = _selectedRef?.Revision ?? "HEAD";
            var safeTag = string.IsNullOrEmpty(_selectedRef?.TargetSHA)
                ? "HEAD"
                : (_selectedRef.TargetSHA.Length >= 10 ? _selectedRef.TargetSHA.Substring(0, 10) : _selectedRef.TargetSHA);

            var fileName = Path.GetFileNameWithoutExtension(fullPath) ?? "";
            var fileExt = Path.GetExtension(fullPath) ?? "";
            var tmpFile = Path.Combine(Path.GetTempPath(), $"{fileName}~{safeTag}{fileExt}");

            await Commands.SaveRevisionFile
                .RunAsync(_repo.FullPath, revision, node.Path, tmpFile)
                .ConfigureAwait(false);

            if (tool == null)
                Native.OS.OpenWithDefaultEditor(tmpFile);
            else
                tool.Launch(tmpFile.Quoted());
        }

        public async Task SaveRevisionFileAsync(RepoFileTreeNode node, string saveTo)
        {
            if (node == null || node.IsLocalOnly)
                return;

            var revision = _selectedRef?.Revision ?? "HEAD";
            await Commands.SaveRevisionFile
                .RunAsync(_repo.FullPath, revision, node.Path, saveTo)
                .ConfigureAwait(false);
        }

        public async Task ResetFileToCurrentRefAsync(RepoFileTreeNode node)
        {
            if (_repo.IsBare || node == null || node.IsLocalOnly)
                return;

            var revision = _selectedRef?.Revision ?? "HEAD";
            var log = _repo.CreateLog($"Reset File to '{revision}'");
            await new Commands.Checkout(_repo.FullPath).Use(log).FileWithRevisionAsync(node.Path, revision);
            log.Complete();
        }

        public async Task<Blame> CreateBlameViewModelAsync(RepoFileTreeNode node)
        {
            if (node == null || node.Backend?.Type != Models.ObjectType.Blob || node.IsLocalOnly)
                return null;

            var revision = _selectedRef?.Revision ?? "HEAD";
            var commit = await new Commands.QuerySingleCommit(_repo.FullPath, revision).GetResultAsync();
            if (commit == null)
                return null;

            return new Blame(_repo.FullPath, node.Path, commit);
        }

        public FileHistories CreateStandaloneFileHistories(RepoFileTreeNode node)
        {
            if (node == null || node.IsFolder || node.IsLocalOnly)
                return null;

            var commit = IsViewingHead ? null : _selectedRef?.Revision;
            return new FileHistories(_repo.FullPath, node.Path, commit);
        }

        public DirHistories CreateStandaloneDirHistories(RepoFileTreeNode node)
        {
            if (node == null || !node.IsFolder || node.IsLocalOnly)
                return null;

            var commit = IsViewingHead ? null : _selectedRef?.Revision;
            return new DirHistories(_repo, node.Path, commit);
        }

        public async Task<Models.Commit> GetCurrentRefCommitAsync()
        {
            var revision = _selectedRef?.Revision ?? "HEAD";
            return await new Commands.QuerySingleCommit(_repo.FullPath, revision).GetResultAsync();
        }

        private async Task ReloadTreeAsync(bool preserveState)
        {
            CancelTokenSource(ref _treeCts);
            _treeCts = new CancellationTokenSource();
            var token = _treeCts.Token;

            var expandedPaths = new HashSet<string>(StringComparer.Ordinal);
            var previousSelectedPath = preserveState ? _selectedNode?.Path : null;

            if (preserveState)
                CollectExpandedPaths(_roots, expandedPaths);

            IsTreeLoading = true;

            try
            {
                var rootChildren = await LoadFolderChildrenAsync(string.Empty, token);
                if (token.IsCancellationRequested)
                    return;

                if (expandedPaths.Count > 0)
                    await RestoreExpandedFoldersAsync(rootChildren, expandedPaths, token);

                if (token.IsCancellationRequested)
                    return;

                _roots = rootChildren;

                var flat = new List<RepoFileTreeNode>();
                MakeRows(flat, _roots, 0);

                _isUpdatingRows = true;
                Rows.Clear();
                Rows.AddRange(flat);
                _isUpdatingRows = false;

                RepoFileTreeNode reselected = null;
                if (!string.IsNullOrEmpty(previousSelectedPath))
                    reselected = flat.Find(x => x.Path.Equals(previousSelectedPath, StringComparison.Ordinal));

                if (reselected != null)
                {
                    _selectedNode = reselected;
                    OnPropertyChanged(nameof(SelectedNode));
                    NotifySelectedNodeChanged();
                    LoadHistoryForSelectedNode();
                }
                else
                {
                    _selectedNode = null;
                    OnPropertyChanged(nameof(SelectedNode));
                    NotifySelectedNodeChanged();
                    RightPanelContent = null;
                }
            }
            finally
            {
                if (!token.IsCancellationRequested)
                    IsTreeLoading = false;
            }
        }

        private async Task RestoreExpandedFoldersAsync(List<RepoFileTreeNode> nodes, HashSet<string> expandedPaths, CancellationToken token)
        {
            foreach (var node in nodes)
            {
                if (token.IsCancellationRequested)
                    return;

                if (node.IsFolder && expandedPaths.Contains(node.Path))
                {
                    var children = await LoadFolderChildrenAsync(node.Path + "/", token);
                    if (token.IsCancellationRequested)
                        return;

                    node.Children = children;
                    node.IsChildrenLoaded = true;
                    node.IsExpanded = true;

                    await RestoreExpandedFoldersAsync(children, expandedPaths, token);
                }
            }
        }

        private async Task<List<RepoFileTreeNode>> LoadFolderChildrenAsync(string parentFolder, CancellationToken token)
        {
            var revision = _selectedRef?.Revision ?? "HEAD";
            var objects = await new Commands.QueryRevisionObjects(_repo.FullPath, revision, parentFolder)
                .WithCancellation(token)
                .GetResultAsync();

            var map = new Dictionary<string, RepoFileTreeNode>(StringComparer.Ordinal);
            var nodes = new List<RepoFileTreeNode>();
            var applyOverlay = IsViewingHead && !_repo.IsBare;

            foreach (var obj in objects)
            {
                var node = new RepoFileTreeNode { Backend = obj };
                if (applyOverlay)
                {
                    if (node.IsFolder)
                    {
                        if (_dirtyFolderCounts.TryGetValue(node.Path, out var count))
                            node.LocalChangesCount = count;
                    }
                    else if (_localChangesMap.TryGetValue(node.Path, out var change))
                    {
                        node.LocalChange = change;
                    }
                }

                map[node.Path] = node;
                nodes.Add(node);
            }

            if (applyOverlay && _localChanges.Count > 0)
            {
                foreach (var change in _localChanges)
                {
                    var path = change.Path;
                    if (!string.IsNullOrEmpty(parentFolder) && !path.StartsWith(parentFolder, StringComparison.Ordinal))
                        continue;

                    var relative = string.IsNullOrEmpty(parentFolder) ? path : path.Substring(parentFolder.Length);
                    if (string.IsNullOrEmpty(relative))
                        continue;

                    var slashIdx = relative.IndexOf('/');
                    if (slashIdx < 0)
                    {
                        if (!map.ContainsKey(path))
                        {
                            var node = new RepoFileTreeNode
                            {
                                Backend = new Models.Object
                                {
                                    Type = Models.ObjectType.Blob,
                                    Path = path,
                                    SHA = string.Empty,
                                },
                                LocalChange = change,
                                IsLocalOnly = true,
                            };
                            map[path] = node;
                            nodes.Add(node);
                        }
                    }
                    else
                    {
                        var subFolderName = relative.Substring(0, slashIdx);
                        var subFolderPath = string.IsNullOrEmpty(parentFolder) ? subFolderName : $"{parentFolder}{subFolderName}";
                        if (!map.ContainsKey(subFolderPath))
                        {
                            var node = new RepoFileTreeNode
                            {
                                Backend = new Models.Object
                                {
                                    Type = Models.ObjectType.Tree,
                                    Path = subFolderPath,
                                    SHA = string.Empty,
                                },
                                IsLocalOnly = true,
                                LocalChangesCount = _dirtyFolderCounts.TryGetValue(subFolderPath, out var cnt) ? cnt : 0,
                            };
                            map[subFolderPath] = node;
                            nodes.Add(node);
                        }
                    }
                }
            }

            SortNodes(nodes);
            return nodes;
        }

        private void ApplyWorkingCopyOverlayToLoadedTree()
        {
            if (!IsViewingHead || _repo.IsBare)
                return;

            var structuralChanged = ReconcileFolderWorkingCopyOverlay(string.Empty, _roots);
            if (structuralChanged)
            {
                var selectedPath = _selectedNode?.Path;
                var flat = new List<RepoFileTreeNode>();
                MakeRows(flat, _roots, 0);

                _isUpdatingRows = true;
                Rows.Clear();
                Rows.AddRange(flat);
                _isUpdatingRows = false;

                if (!string.IsNullOrEmpty(selectedPath))
                {
                    var found = flat.Find(x => x.Path.Equals(selectedPath, StringComparison.Ordinal));
                    if (found == _selectedNode)
                    {
                        OnPropertyChanged(nameof(SelectedNode));
                    }
                    else if (found != null)
                    {
                        _selectedNode = found;
                        OnPropertyChanged(nameof(SelectedNode));
                        NotifySelectedNodeChanged();
                    }
                    else
                    {
                        SelectedNode = null;
                    }
                }
            }

            OnPropertyChanged(nameof(CanRevealSelected));

            if (_selectedNode is { IsFolder: false } selectedFile && RightPanelContent is FilesPageFileHistoryContext fileCtx)
            {
                _localChangesMap.TryGetValue(selectedFile.Path, out var latestChange);
                fileCtx.UpdateLocalChange(latestChange);
            }
        }

        private bool ReconcileFolderWorkingCopyOverlay(string parentFolder, List<RepoFileTreeNode> nodes)
        {
            var structuralChanged = false;
            var existingByPath = new Dictionary<string, RepoFileTreeNode>(StringComparer.Ordinal);

            // First pass: update existing nodes & remove stale local-only nodes
            for (var i = nodes.Count - 1; i >= 0; i--)
            {
                var node = nodes[i];
                if (node.IsFolder)
                {
                    var count = _dirtyFolderCounts.TryGetValue(node.Path, out var cnt) ? cnt : 0;
                    node.LocalChangesCount = count;

                    if (node.IsLocalOnly && count == 0)
                    {
                        nodes.RemoveAt(i);
                        structuralChanged = true;
                        continue;
                    }

                    existingByPath[node.Path] = node;

                    if (node.IsChildrenLoaded)
                    {
                        if (ReconcileFolderWorkingCopyOverlay(node.Path + "/", node.Children))
                            structuralChanged = true;
                    }
                }
                else
                {
                    _localChangesMap.TryGetValue(node.Path, out var change);
                    node.LocalChange = change;

                    if (node.IsLocalOnly && change == null)
                    {
                        nodes.RemoveAt(i);
                        structuralChanged = true;
                        continue;
                    }

                    existingByPath[node.Path] = node;
                }
            }

            // Second pass: add newly appeared local-only files/folders
            var added = false;
            foreach (var change in _localChanges)
            {
                var path = change.Path;
                if (!string.IsNullOrEmpty(parentFolder) && !path.StartsWith(parentFolder, StringComparison.Ordinal))
                    continue;

                var relative = string.IsNullOrEmpty(parentFolder) ? path : path.Substring(parentFolder.Length);
                if (string.IsNullOrEmpty(relative))
                    continue;

                var slashIdx = relative.IndexOf('/');
                if (slashIdx < 0)
                {
                    if (!existingByPath.ContainsKey(path))
                    {
                        var node = new RepoFileTreeNode
                        {
                            Backend = new Models.Object
                            {
                                Type = Models.ObjectType.Blob,
                                Path = path,
                                SHA = string.Empty,
                            },
                            LocalChange = change,
                            IsLocalOnly = true,
                        };
                        existingByPath[path] = node;
                        nodes.Add(node);
                        added = true;
                    }
                }
                else
                {
                    var subFolderName = relative.Substring(0, slashIdx);
                    var subFolderPath = string.IsNullOrEmpty(parentFolder) ? subFolderName : $"{parentFolder}{subFolderName}";
                    if (!existingByPath.ContainsKey(subFolderPath))
                    {
                        var node = new RepoFileTreeNode
                        {
                            Backend = new Models.Object
                            {
                                Type = Models.ObjectType.Tree,
                                Path = subFolderPath,
                                SHA = string.Empty,
                            },
                            IsLocalOnly = true,
                            LocalChangesCount = _dirtyFolderCounts.TryGetValue(subFolderPath, out var cnt) ? cnt : 0,
                        };
                        existingByPath[subFolderPath] = node;
                        nodes.Add(node);
                        added = true;
                    }
                }
            }

            if (added)
            {
                SortNodes(nodes);
                structuralChanged = true;
            }

            return structuralChanged;
        }

        private void LoadHistoryForSelectedNode()
        {
            CancelTokenSource(ref _historyCts);

            var node = _selectedNode;
            if (node == null)
            {
                RightPanelContent = null;
                return;
            }

            _historyCts = new CancellationTokenSource();
            var token = _historyCts.Token;
            var revision = _selectedRef?.Revision ?? "HEAD";
            var isHead = IsViewingHead;

            if (node.IsFolder)
            {
                var dirCtx = new FilesPageDirHistoryContext(_repo, node.Path, _dirDetailSharedData);
                RightPanelContent = dirCtx;

                if (node.IsLocalOnly)
                {
                    dirCtx.SetCommits([]);
                    return;
                }

                Task.Run(async () =>
                {
                    var argsBuilder = new StringBuilder();
                    argsBuilder
                        .Append("--date-order -n 10000 ")
                        .Append(revision.Quoted())
                        .Append(" -- ")
                        .Append(node.Path.Quoted());

                    var commits = await new Commands.QueryCommits(_repo.FullPath, argsBuilder.ToString(), false)
                        .WithCancellation(token)
                        .GetResultAsync()
                        .ConfigureAwait(false);

                    if (token.IsCancellationRequested)
                        return;

                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!token.IsCancellationRequested && RightPanelContent == dirCtx)
                            dirCtx.SetCommits(commits);
                    });
                }, token);
            }
            else
            {
                var fileCtx = new FilesPageFileHistoryContext(_repo, node.Path, _fileHistoryViewMode);
                RightPanelContent = fileCtx;

                var localChange = (isHead && !_repo.IsBare) ? node.LocalChange : null;

                if (node.IsLocalOnly && localChange is { Index: not Models.ChangeState.Renamed })
                {
                    fileCtx.SetData(localChange, []);
                    return;
                }

                Task.Run(async () =>
                {
                    var queryPath = (node.IsLocalOnly && localChange is { Index: Models.ChangeState.Renamed, OriginalPath.Length: > 0 })
                        ? localChange.OriginalPath
                        : node.Path;

                    var revisions = await new Commands.QueryFileHistory(_repo.FullPath, queryPath, isHead ? null : revision)
                        .WithCancellation(token)
                        .GetResultAsync()
                        .ConfigureAwait(false);

                    if (token.IsCancellationRequested)
                        return;

                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!token.IsCancellationRequested && RightPanelContent == fileCtx)
                            fileCtx.SetData(localChange, revisions);
                    });
                }, token);
            }
        }

        private void RebuildVisibleRefs()
        {
            if (string.IsNullOrWhiteSpace(_refSearchFilter))
            {
                VisibleRefs = _allRefs;
                return;
            }

            var filtered = new List<FilesPageRef>();
            foreach (var r in _allRefs)
            {
                if (r.DisplayName.Contains(_refSearchFilter, StringComparison.OrdinalIgnoreCase) ||
                    r.Subtitle.Contains(_refSearchFilter, StringComparison.OrdinalIgnoreCase))
                    filtered.Add(r);
            }

            VisibleRefs = filtered;
        }

        private void InvalidateSearchFilesCache()
        {
            CancelTokenSource(ref _searchFilesCts);
            _allRefFiles = null;
            _isLoadingSearchFiles = false;
        }

        private void RefreshSearchSuggestions()
        {
            if (string.IsNullOrWhiteSpace(_searchFilter))
            {
                SearchSuggestions = null;
                return;
            }

            if (_allRefFiles != null)
            {
                ComputeSearchSuggestions();
                return;
            }

            if (_isLoadingSearchFiles)
                return;

            CancelTokenSource(ref _searchFilesCts);
            _searchFilesCts = new CancellationTokenSource();
            var token = _searchFilesCts.Token;
            var revision = _selectedRef?.Revision ?? "HEAD";
            var includeLocal = IsViewingHead && !_repo.IsBare;
            var localPaths = includeLocal ? new List<string>(_localChangesMap.Keys) : null;
            _isLoadingSearchFiles = true;

            Task.Run(async () =>
            {
                var files = await new Commands.QueryRevisionFileNames(_repo.FullPath, revision)
                    .WithCancellation(token)
                    .GetResultAsync()
                    .ConfigureAwait(false);

                if (token.IsCancellationRequested)
                    return;

                if (localPaths is { Count: > 0 })
                {
                    var set = new HashSet<string>(files, StringComparer.Ordinal);
                    foreach (var p in localPaths)
                    {
                        if (set.Add(p))
                            files.Add(p);
                    }
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested)
                        return;

                    _allRefFiles = files;
                    _isLoadingSearchFiles = false;

                    if (!string.IsNullOrWhiteSpace(_searchFilter))
                        ComputeSearchSuggestions();
                });
            }, token);
        }

        private void ComputeSearchSuggestions()
        {
            if (_allRefFiles == null || string.IsNullOrWhiteSpace(_searchFilter))
            {
                SearchSuggestions = null;
                return;
            }

            var matches = new List<string>();
            foreach (var file in _allRefFiles)
            {
                if (file.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase))
                    matches.Add(file);

                if (matches.Count >= 100)
                    break;
            }

            SearchSuggestions = matches;
        }

        private static void CollectExpandedPaths(List<RepoFileTreeNode> nodes, HashSet<string> result)
        {
            foreach (var node in nodes)
            {
                if (node.IsFolder && node.IsExpanded)
                {
                    result.Add(node.Path);
                    CollectExpandedPaths(node.Children, result);
                }
            }
        }

        private static void MakeRows(List<RepoFileTreeNode> rows, List<RepoFileTreeNode> nodes, int depth)
        {
            foreach (var node in nodes)
            {
                node.Depth = depth;
                rows.Add(node);

                if (node.IsFolder && node.IsExpanded)
                    MakeRows(rows, node.Children, depth + 1);
            }
        }

        private static void SortNodes(List<RepoFileTreeNode> nodes)
        {
            nodes.Sort((l, r) =>
            {
                if (l.IsFolder == r.IsFolder)
                    return Models.NumericSort.Compare(l.Name, r.Name);
                return l.IsFolder ? -1 : 1;
            });
        }

        private void NotifySelectedNodeChanged()
        {
            OnPropertyChanged(nameof(HasSelectedNode));
            OnPropertyChanged(nameof(SelectedPath));
            OnPropertyChanged(nameof(IsSelectedFile));
            OnPropertyChanged(nameof(IsSelectedFolder));
            OnPropertyChanged(nameof(CanBlameSelected));
            OnPropertyChanged(nameof(CanOpenSelected));
            OnPropertyChanged(nameof(CanRevealSelected));
            OnPropertyChanged(nameof(CanPopOutSelected));
        }

        private static void CancelTokenSource(ref CancellationTokenSource cts)
        {
            if (cts != null)
            {
                if (!cts.IsCancellationRequested)
                    cts.Cancel();
                cts.Dispose();
                cts = null;
            }
        }

        private readonly Repository _repo;
        private readonly FilesPageRef _headRef;
        private readonly FileHistoriesSingleRevisionViewMode _fileHistoryViewMode = new();
        private readonly CommitDetailSharedData _dirDetailSharedData = new() { ActiveTabIndex = 1 };

        private bool _isInitialized = false;
        private bool _needsTreeReload = false;
        private bool _needsWorkingCopySync = false;
        private bool _isUpdatingRows = false;

        private List<FilesPageRef> _allRefs = [];
        private List<FilesPageRef> _visibleRefs = [];
        private FilesPageRef _selectedRef = null;
        private string _refSearchFilter = string.Empty;

        private List<RepoFileTreeNode> _roots = [];
        private RepoFileTreeNode _selectedNode = null;
        private bool _isTreeLoading = false;
        private object _rightPanelContent = null;

        private List<Models.Change> _localChanges = [];
        private readonly Dictionary<string, Models.Change> _localChangesMap = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _dirtyFolderCounts = new(StringComparer.Ordinal);

        private string _searchFilter = string.Empty;
        private List<string> _searchSuggestions = null;
        private List<string> _allRefFiles = null;
        private bool _isLoadingSearchFiles = false;

        private CancellationTokenSource _treeCts = null;
        private CancellationTokenSource _historyCts = null;
        private CancellationTokenSource _searchFilesCts = null;
    }
}
