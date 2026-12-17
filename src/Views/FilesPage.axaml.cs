using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public static class FilesPageConverters
    {
        public static readonly FuncValueConverter<bool, TextDecorationCollection> IsDeletedToTextDecorations =
            new(x => x ? TextDecorations.Strikethrough : null);

        public static readonly FuncValueConverter<bool, double> IsDeletedToOpacity =
            new(x => x ? 0.65 : 1.0);
    }

    public class RepoFileTreeNodeToggleButton : ToggleButton
    {
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override async void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
                DataContext is ViewModels.RepoFileTreeNode { IsFolder: true } node)
            {
                var page = this.FindAncestorOfType<FilesPage>();
                if (page?.DataContext is ViewModels.FilesPage vm)
                    await vm.ToggleNodeExpandedAsync(node);
            }

            e.Handled = true;
        }
    }

    public class RepoFileTreeNodeIcon : UserControl
    {
        public static readonly DirectProperty<RepoFileTreeNodeIcon, ViewModels.RepoFileTreeNode> NodeProperty =
            AvaloniaProperty.RegisterDirect<RepoFileTreeNodeIcon, ViewModels.RepoFileTreeNode>(
                nameof(Node),
                static o => o.Node,
                static (o, v) => o.Node = v);

        public ViewModels.RepoFileTreeNode Node
        {
            get => _node;
            set => SetAndRaise(NodeProperty, ref _node, value);
        }

        public static readonly DirectProperty<RepoFileTreeNodeIcon, bool> IsExpandedProperty =
            AvaloniaProperty.RegisterDirect<RepoFileTreeNodeIcon, bool>(
                nameof(IsExpanded),
                static o => o.IsExpanded,
                static (o, v) => o.IsExpanded = v);

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetAndRaise(IsExpandedProperty, ref _isExpanded, value);
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == NodeProperty || change.Property == IsExpandedProperty)
                UpdateContent();
        }

        private void UpdateContent()
        {
            var node = Node;
            if (node?.Backend == null)
            {
                Content = null;
                return;
            }

            switch (node.Backend.Type)
            {
                case Models.ObjectType.Blob:
                    CreateContent("Icons.File", new Thickness(0));
                    break;
                case Models.ObjectType.Commit:
                    CreateContent("Icons.Submodule", new Thickness(0));
                    break;
                default:
                    CreateContent(node.IsExpanded ? "Icons.Folder.Open" : "Icons.Folder", new Thickness(0, 2, 0, 0), Brushes.Goldenrod);
                    break;
            }
        }

        private void CreateContent(string iconKey, Thickness margin, IBrush fill = null)
        {
            if (this.FindResource(iconKey) is not StreamGeometry geo)
                return;

            var icon = new Avalonia.Controls.Shapes.Path()
            {
                Width = 14,
                Height = 14,
                Margin = margin,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Data = geo,
            };

            if (fill != null)
                icon.Fill = fill;

            Content = icon;
        }

        private ViewModels.RepoFileTreeNode _node = null;
        private bool _isExpanded = false;
    }

    public class RepoFileRowsListBox : ListBoxEx
    {
        protected override Type StyleKeyOverride => typeof(ListBox);

        protected override async void OnKeyDown(KeyEventArgs e)
        {
            var page = this.FindAncestorOfType<FilesPage>();
            var vm = page?.DataContext as ViewModels.FilesPage;

            if (e.Key == Key.F && e.KeyModifiers == (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
            {
                page?.FocusSearchBox();
                e.Handled = true;
                return;
            }

            if (vm != null && SelectedItem is ViewModels.RepoFileTreeNode node)
            {
                if (e is { Key: Key.Left, KeyModifiers: KeyModifiers.None })
                {
                    if (node.IsFolder && node.IsExpanded)
                    {
                        await vm.ToggleNodeExpandedAsync(node);
                        e.Handled = true;
                    }
                    else if (FindParent(node) is { } parent)
                    {
                        Select(parent);
                        e.Handled = true;
                    }
                }
                else if (e is { Key: Key.Right, KeyModifiers: KeyModifiers.None })
                {
                    if (node.IsFolder && !node.IsExpanded)
                    {
                        await vm.ToggleNodeExpandedAsync(node);
                        e.Handled = true;
                    }
                    else if (node.IsFolder && node.Children.Count > 0)
                    {
                        Select(node.Children[0]);
                        e.Handled = true;
                    }
                }
                else if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None } && node.IsFolder)
                {
                    await vm.ToggleNodeExpandedAsync(node);
                    e.Handled = true;
                }
                else if (e.Key == Key.C &&
                    e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control))
                {
                    var path = node.Path;
                    if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                        path = vm.GetAbsPath(path);

                    await this.CopyTextAsync(path);
                    e.Handled = true;
                }
            }

            if (!e.Handled)
                base.OnKeyDown(e);
        }

        private ViewModels.RepoFileTreeNode FindParent(ViewModels.RepoFileTreeNode item)
        {
            if (item.Depth == 0)
                return null;

            var idx = Items.IndexOf(item);
            if (idx < 1)
                return null;

            for (var i = idx - 1; i >= 0; i--)
            {
                if (Items[i] is ViewModels.RepoFileTreeNode node && node.Depth < item.Depth)
                    return node;
            }

            return null;
        }
    }

    public partial class FilesPage : UserControl
    {
        public static readonly DirectProperty<FilesPage, bool> IsNotBareProperty =
            AvaloniaProperty.RegisterDirect<FilesPage, bool>(
                nameof(IsNotBare),
                static o => o.IsNotBare,
                static (o, v) => o.IsNotBare = v);

        public bool IsNotBare
        {
            get => _isNotBare;
            private set => SetAndRaise(IsNotBareProperty, ref _isNotBare, value);
        }

        public FilesPage()
        {
            InitializeComponent();
        }

        public void FocusSearchBox()
        {
            TxtSearchFiles.Focus();
            TxtSearchFiles.SelectAll();
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);

            if (_boundVm != null)
            {
                _boundVm.RevealNodeRequested -= OnRevealNodeRequested;
                _boundVm = null;
            }

            if (DataContext is ViewModels.FilesPage vm)
            {
                _boundVm = vm;
                _boundVm.RevealNodeRequested += OnRevealNodeRequested;
                IsNotBare = !vm.IsBare;
            }
        }

        private void OnRevealNodeRequested(ViewModels.RepoFileTreeNode node)
        {
            if (node == null)
                return;

            Dispatcher.UIThread.Post(() =>
            {
                TreeList.ScrollIntoView(node);
            }, DispatcherPriority.Loaded);
        }

        private void OnMainLayoutSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is not Grid grid)
                return;

            var layout = ViewModels.Preferences.Instance.Layout;
            var width = grid.Bounds.Width;
            var maxLeft = Math.Max(width - 404, 240);

            if (layout.FilesLeftWidth.Value - maxLeft > 1.0)
                layout.FilesLeftWidth = new GridLength(maxLeft, GridUnitType.Pixel);
        }

        private void OnRightSplitSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is not Grid grid)
                return;

            var layout = ViewModels.Preferences.Instance.Layout;
            var height = grid.Bounds.Height;
            var maxTop = Math.Max(height - 164, 110);

            if (layout.FilesHistoryHeight.Value - maxTop > 1.0)
                layout.FilesHistoryHeight = new GridLength(maxTop, GridUnitType.Pixel);
        }

        private void OnOpenRefPicker(object sender, RoutedEventArgs e)
        {
            RefPickerPopup.IsOpen = !RefPickerPopup.IsOpen;
            e.Handled = true;
        }

        private void OnRefPickerOpened(object sender, EventArgs e)
        {
            if (DataContext is ViewModels.FilesPage vm)
            {
                vm.ClearRefSearchFilter();
                RefListBox.SelectedItem = vm.SelectedRef;
                if (vm.SelectedRef != null)
                    RefListBox.ScrollIntoView(vm.SelectedRef);
            }

            Dispatcher.UIThread.Post(() => TxtRefSearch.Focus(), DispatcherPriority.Input);
        }

        private void OnRefPickerClosed(object sender, EventArgs e)
        {
            if (DataContext is ViewModels.FilesPage vm)
                vm.ClearRefSearchFilter();
        }

        private void OnRefSearchKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not ViewModels.FilesPage vm)
                return;

            if (e.Key == Key.Escape)
            {
                RefPickerPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Down || e.Key == Key.Up)
            {
                if (vm.VisibleRefs is { Count: > 0 })
                {
                    RefListBox.Focus(NavigationMethod.Directional);
                    if (RefListBox.SelectedIndex < 0)
                        RefListBox.SelectedIndex = 0;
                }

                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                if (vm.VisibleRefs is { Count: > 0 })
                {
                    vm.SelectedRef = vm.VisibleRefs[0];
                    RefPickerPopup.IsOpen = false;
                }

                e.Handled = true;
            }
        }

        private void OnRefListKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not ViewModels.FilesPage vm)
                return;

            if (e.Key == Key.Escape)
            {
                RefPickerPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && RefListBox.SelectedItem is ViewModels.FilesPageRef selected)
            {
                vm.SelectedRef = selected;
                RefPickerPopup.IsOpen = false;
                e.Handled = true;
            }
        }

        private void OnRefItemTapped(object sender, TappedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage vm &&
                sender is Control { DataContext: ViewModels.FilesPageRef selected })
            {
                vm.SelectedRef = selected;
                RefPickerPopup.IsOpen = false;
                e.Handled = true;
            }
        }

        private async void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not ViewModels.FilesPage vm)
                return;

            if (e.Key == Key.Enter)
            {
                var target = vm.SearchFilter;
                if (vm.SearchSuggestions is { Count: > 0 } suggestions &&
                    !suggestions.Exists(x => x.Equals(target, StringComparison.OrdinalIgnoreCase)))
                {
                    target = suggestions[0];
                }

                await vm.RevealAndSelectPathAsync(target);
                e.Handled = true;
            }
            else if (e.Key == Key.Down || e.Key == Key.Up)
            {
                if (vm.SearchSuggestions is { Count: > 0 })
                {
                    SearchSuggestionBox.Focus(NavigationMethod.Directional);
                    SearchSuggestionBox.SelectedIndex = 0;
                }

                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                vm.CancelSearchSuggestions();
                e.Handled = true;
            }
        }

        private void OnSearchBoxLayoutUpdated(object sender, EventArgs e)
        {
            if (DataContext is not ViewModels.FilesPage vm)
                return;

            if (sender is TextBox { IsEffectivelyVisible: false })
                vm.CancelSearchSuggestions();
        }

        private async void OnSearchSuggestionBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (DataContext is not ViewModels.FilesPage vm)
                return;

            if (e.Key == Key.Escape)
            {
                vm.CancelSearchSuggestions();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && SearchSuggestionBox.SelectedItem is string content)
            {
                vm.SearchFilter = content;
                TxtSearchFiles.CaretIndex = content.Length;
                await vm.RevealAndSelectPathAsync(content);
                e.Handled = true;
            }
        }

        private async void OnSearchSuggestionTapped(object sender, TappedEventArgs e)
        {
            if (DataContext is not ViewModels.FilesPage vm)
                return;

            if ((sender as Control)?.DataContext is string content && !string.IsNullOrEmpty(content))
            {
                vm.SearchFilter = content;
                TxtSearchFiles.CaretIndex = content.Length;
                await vm.RevealAndSelectPathAsync(content);
            }

            e.Handled = true;
        }

        private async void OnTreeNodeDoubleTapped(object sender, TappedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage vm &&
                sender is Grid { DataContext: ViewModels.RepoFileTreeNode { IsFolder: true } node } grid)
            {
                var posX = e.GetPosition(grid).X;
                if (posX < node.Depth * 16 + 16)
                    return;

                await vm.ToggleNodeExpandedAsync(node);
                e.Handled = true;
            }
        }

        private void OnTreeNodeContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage vm &&
                sender is Grid { DataContext: ViewModels.RepoFileTreeNode node } grid)
            {
                var menu = node.IsFolder
                    ? CreateFolderContextMenu(vm, node)
                    : CreateFileContextMenu(vm, node);
                menu.Open(grid);
            }

            e.Handled = true;
        }

        private async void OnOpenSelectedFile(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage { SelectedNode: { } node } vm)
                await vm.OpenFileAsync(node, null);

            e.Handled = true;
        }

        private void OnRevealSelected(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage { SelectedNode: { } node } vm)
                Native.OS.OpenInFileManager(vm.GetAbsPath(node.Path));

            e.Handled = true;
        }

        private async void OnBlameSelectedFile(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage { SelectedNode: { } node } vm)
            {
                var blameVm = await vm.CreateBlameViewModelAsync(node);
                if (blameVm != null)
                    this.ShowWindow(blameVm);
            }

            e.Handled = true;
        }

        private void OnPopOutHistoryWindow(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage { SelectedNode: { } node } vm)
            {
                if (node.IsFolder)
                {
                    var dirVm = vm.CreateStandaloneDirHistories(node);
                    if (dirVm != null)
                        this.ShowWindow(dirVm);
                }
                else
                {
                    var fileVm = vm.CreateStandaloneFileHistories(node);
                    if (fileVm != null)
                        this.ShowWindow(fileVm);
                }
            }

            e.Handled = true;
        }

        private void OnFileHistoryListLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is ListBox { Items.Count: > 0 } listBox &&
                (listBox.SelectedItems == null || listBox.SelectedItems.Count == 0))
            {
                listBox.SelectedIndex = 0;
            }
        }

        private void OnFileHistoryPropertyChanged(object sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == ItemsControl.ItemsSourceProperty && sender is ListBox listBox)
            {
                if (listBox.Items.Count > 0)
                {
                    listBox.SelectedItems?.Clear();
                    listBox.SelectedIndex = 0;
                }
                else if (listBox.DataContext is ViewModels.FilesPageFileHistoryContext ctx)
                {
                    ctx.SelectedItems = [];
                }
            }
        }

        private void OnFileHistorySelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox listBox && listBox.DataContext is ViewModels.FilesPageFileHistoryContext ctx)
            {
                if (listBox.SelectedItems is { Count: > 0 })
                {
                    var selected = new List<ViewModels.FilesPageFileHistoryItem>();
                    foreach (var item in listBox.SelectedItems)
                    {
                        if (item is ViewModels.FilesPageFileHistoryItem entry)
                            selected.Add(entry);
                    }
                    ctx.SelectedItems = selected;
                }
                else
                {
                    ctx.SelectedItems = [];
                }
            }
        }

        private void OnFileHistoryContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is ListBox { SelectedItems: { Count: > 0 } selected } listBox)
            {
                var shas = new List<string>();
                foreach (var item in selected)
                {
                    if (item is ViewModels.FilesPageFileHistoryItem { IsWorkingCopy: false } entry &&
                        !string.IsNullOrEmpty(entry.SHA))
                        shas.Add(entry.SHA);
                }

                if (shas.Count == 0)
                    return;

                var copySHA = new MenuItem();
                copySHA.Header = App.Text("SHALinkCM.CopySHA");
                copySHA.Icon = this.CreateMenuIcon("Icons.Copy");
                copySHA.Click += async (_, ev) =>
                {
                    await this.CopyTextAsync(string.Join("\n", shas));
                    ev.Handled = true;
                };

                var menu = new ContextMenu();
                menu.Items.Add(copySHA);
                menu.Open(listBox);
                e.Handled = true;
            }
        }

        private void OnDirHistoryContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is ListBox { SelectedItem: Models.Commit commit } listBox)
            {
                var copySHA = new MenuItem();
                copySHA.Header = App.Text("SHALinkCM.CopySHA");
                copySHA.Icon = this.CreateMenuIcon("Icons.Copy");
                copySHA.Click += async (_, ev) =>
                {
                    await this.CopyTextAsync(commit.SHA);
                    ev.Handled = true;
                };

                var menu = new ContextMenu();
                menu.Items.Add(copySHA);
                menu.Open(listBox);
                e.Handled = true;
            }
        }

        private void OnPressFileVersionSHA(object sender, PointerPressedEventArgs e)
        {
            if (sender is TextBlock { DataContext: ViewModels.FilesPageFileHistoryItem { IsWorkingCopy: false } item } &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageFileHistoryContext ctx })
            {
                ctx.NavigateToCommit(item.SHA);
                e.Handled = true;
            }
        }

        private void OnPressCompareVersionSHA(object sender, PointerPressedEventArgs e)
        {
            if (sender is TextBlock { DataContext: Models.FileVersion ver } &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageFileHistoryContext ctx })
            {
                ctx.NavigateToCommit(ver.SHA);
                e.Handled = true;
            }
        }

        private void OnPressCompareBaseVersionSHA(object sender, PointerPressedEventArgs e)
        {
            if (sender is TextBlock { DataContext: ViewModels.FilesPageCompareWithWorkingCopy cmp } &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageFileHistoryContext ctx })
            {
                ctx.NavigateToCommit(cmp.BaseVersion.SHA);
                e.Handled = true;
            }
        }

        private void OnPressDirCommitSHA(object sender, PointerPressedEventArgs e)
        {
            if (sender is TextBlock { DataContext: Models.Commit commit } &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageDirHistoryContext ctx })
            {
                ctx.NavigateToCommit(commit);
                e.Handled = true;
            }
        }

        private void OnCommitSubjectDataContextChanged(object sender, EventArgs e)
        {
            if (sender is Border border)
                ToolTip.SetTip(border, null);
        }

        private void OnFileVersionSubjectPointerMoved(object sender, PointerEventArgs e)
        {
            if (sender is Border { DataContext: ViewModels.FilesPageFileHistoryItem { IsWorkingCopy: false } item } border &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageFileHistoryContext ctx })
            {
                var tooltip = ToolTip.GetTip(border);
                if (tooltip == null)
                    ToolTip.SetTip(border, ctx.GetCommitFullMessage(item.SHA));
            }
        }

        private void OnDirCommitSubjectPointerMoved(object sender, PointerEventArgs e)
        {
            if (sender is Border { DataContext: Models.Commit commit } border &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageDirHistoryContext ctx })
            {
                var tooltip = ToolTip.GetTip(border);
                if (tooltip == null)
                    ToolTip.SetTip(border, ctx.GetCommitFullMessage(commit));
            }
        }

        private async void OnResetToSelectedRevision(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: ViewModels.FileHistoriesSingleRevision single } &&
                DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageFileHistoryContext ctx })
            {
                await ctx.ResetToRevisionAsync(single);
            }

            e.Handled = true;
        }

        private async void OnOpenRevisionFileWithDefaultEditor(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.FilesPage { RightPanelContent: ViewModels.FilesPageFileHistoryContext { ViewContent: ViewModels.FileHistoriesSingleRevision single } })
                await single.OpenWithDefaultEditorAsync();

            e.Handled = true;
        }

        private async void OnSaveCompareAsPatch(object sender, RoutedEventArgs e)
        {
            if (sender is Button { DataContext: ViewModels.FileHistoriesCompareRevisions compare } &&
                DataContext is ViewModels.FilesPage vm)
            {
                var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storageProvider == null)
                    return;

                var options = new FilePickerSaveOptions
                {
                    Title = App.Text("FileCM.SaveAsPatch"),
                    DefaultExtension = ".patch",
                    FileTypeChoices = [new FilePickerFileType("Patch File") { Patterns = ["*.patch"] }],
                };

                try
                {
                    var storageFile = await storageProvider.SaveFilePickerAsync(options);
                    if (storageFile == null)
                        return;

                    var succ = await compare.SaveAsPatch(storageFile.Path.LocalPath);
                    if (succ)
                        vm.Repository.SendNotification(App.Text("SaveAsPatchSuccess"));
                }
                catch (Exception exception)
                {
                    vm.Repository.SendNotification($"Failed to save as patch: {exception.Message}", true);
                }

                e.Handled = true;
            }
        }

        private ContextMenu CreateFolderContextMenu(ViewModels.FilesPage vm, ViewModels.RepoFileTreeNode node)
        {
            var repo = vm.Repository;
            var fullPath = vm.GetAbsPath(node.Path);
            var menu = new ContextMenu();

            var explore = new MenuItem();
            explore.Header = App.Text("RevealFile");
            explore.Icon = this.CreateMenuIcon("Icons.Explore");
            explore.IsEnabled = !repo.IsBare && Directory.Exists(fullPath);
            explore.Click += (_, ev) =>
            {
                Native.OS.OpenInFileManager(fullPath);
                ev.Handled = true;
            };
            menu.Items.Add(explore);

            if (!node.IsLocalOnly)
            {
                menu.Items.Add(new MenuItem { Header = "-" });

                var history = new MenuItem();
                history.Header = App.Text("DirHistories");
                history.Icon = this.CreateMenuIcon("Icons.Histories");
                history.Click += (_, ev) =>
                {
                    var dirVm = vm.CreateStandaloneDirHistories(node);
                    if (dirVm != null)
                        this.ShowWindow(dirVm);
                    ev.Handled = true;
                };
                menu.Items.Add(history);
            }

            menu.Items.Add(new MenuItem { Header = "-" });

            var copyPath = new MenuItem();
            copyPath.Header = App.Text("CopyPath");
            copyPath.Icon = this.CreateMenuIcon("Icons.Copy");
            copyPath.Tag = OperatingSystem.IsMacOS() ? "⌘+C" : "Ctrl+C";
            copyPath.Click += async (_, ev) =>
            {
                await this.CopyTextAsync(node.Path);
                ev.Handled = true;
            };

            var copyFullPath = new MenuItem();
            copyFullPath.Header = App.Text("CopyFullPath");
            copyFullPath.Icon = this.CreateMenuIcon("Icons.Copy");
            copyFullPath.Tag = OperatingSystem.IsMacOS() ? "⌘+⇧+C" : "Ctrl+Shift+C";
            copyFullPath.Click += async (_, ev) =>
            {
                await this.CopyTextAsync(fullPath);
                ev.Handled = true;
            };

            menu.Items.Add(copyPath);
            menu.Items.Add(copyFullPath);
            return menu;
        }

        private ContextMenu CreateFileContextMenu(ViewModels.FilesPage vm, ViewModels.RepoFileTreeNode node)
        {
            var repo = vm.Repository;
            var fullPath = vm.GetAbsPath(node.Path);
            var isBlob = node.Backend?.Type == Models.ObjectType.Blob;
            var menu = new ContextMenu();

            var openWith = new MenuItem();
            openWith.Header = App.Text("Open");
            openWith.Icon = this.CreateMenuIcon("Icons.OpenWith");
            openWith.IsEnabled = isBlob && (!node.IsLocalOnly || File.Exists(fullPath));
            if (openWith.IsEnabled)
            {
                var defaultEditor = new MenuItem();
                defaultEditor.Header = App.Text("Open.SystemDefaultEditor");
                defaultEditor.Click += async (_, ev) =>
                {
                    await vm.OpenFileAsync(node, null);
                    ev.Handled = true;
                };
                openWith.Items.Add(defaultEditor);

                var tools = Native.OS.ExternalTools;
                if (tools.Count > 0)
                {
                    openWith.Items.Add(new MenuItem { Header = "-" });
                    foreach (var tool in tools)
                    {
                        var capturedTool = tool;
                        var item = new MenuItem();
                        item.Header = capturedTool.Name;
                        item.Icon = new Image { Width = 16, Height = 16, Source = capturedTool.IconImage };
                        item.Click += async (_, ev) =>
                        {
                            await vm.OpenFileAsync(node, capturedTool);
                            ev.Handled = true;
                        };
                        openWith.Items.Add(item);
                    }
                }
            }

            var saveAs = new MenuItem();
            saveAs.Header = App.Text("SaveAs");
            saveAs.Icon = this.CreateMenuIcon("Icons.Save");
            saveAs.IsEnabled = isBlob && !node.IsLocalOnly;
            saveAs.Click += async (_, ev) =>
            {
                var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider;
                if (storageProvider == null)
                    return;

                var options = new FolderPickerOpenOptions { AllowMultiple = false };
                try
                {
                    var selected = await storageProvider.OpenFolderPickerAsync(options);
                    if (selected.Count == 1)
                    {
                        var folder = selected[0];
                        var folderPath = folder is { Path: { IsAbsoluteUri: true } path } ? path.LocalPath : folder.Path.ToString();
                        var saveTo = Path.Combine(folderPath, Path.GetFileName(node.Path)!);
                        await vm.SaveRevisionFileAsync(node, saveTo);
                    }
                }
                catch (Exception ex)
                {
                    repo.SendNotification($"Failed to save file: {ex.Message}", true);
                }

                ev.Handled = true;
            };

            var explore = new MenuItem();
            explore.Header = App.Text("RevealFile");
            explore.Icon = this.CreateMenuIcon("Icons.Explore");
            explore.IsEnabled = !repo.IsBare && (File.Exists(fullPath) || Directory.Exists(fullPath));
            explore.Click += (_, ev) =>
            {
                Native.OS.OpenInFileManager(fullPath);
                ev.Handled = true;
            };

            menu.Items.Add(openWith);
            menu.Items.Add(saveAs);
            menu.Items.Add(explore);
            menu.Items.Add(new MenuItem { Header = "-" });

            var history = new MenuItem();
            history.Header = App.Text("FileHistory");
            history.Icon = this.CreateMenuIcon("Icons.Histories");
            history.IsEnabled = !node.IsLocalOnly;
            history.Click += (_, ev) =>
            {
                var fileVm = vm.CreateStandaloneFileHistories(node);
                if (fileVm != null)
                    this.ShowWindow(fileVm);
                ev.Handled = true;
            };

            var blame = new MenuItem();
            blame.Header = App.Text("Blame");
            blame.Icon = this.CreateMenuIcon("Icons.Blame");
            blame.IsEnabled = isBlob && !node.IsLocalOnly;
            blame.Click += async (_, ev) =>
            {
                var blameVm = await vm.CreateBlameViewModelAsync(node);
                if (blameVm != null)
                    this.ShowWindow(blameVm);
                ev.Handled = true;
            };

            menu.Items.Add(history);
            menu.Items.Add(blame);
            menu.Items.Add(new MenuItem { Header = "-" });

            if (!repo.IsBare)
            {
                if (!node.IsLocalOnly)
                {
                    var resetToThisRef = new MenuItem();
                    resetToThisRef.Header = App.Text("ChangeCM.CheckoutThisRevision");
                    resetToThisRef.Icon = this.CreateMenuIcon("Icons.File.Checkout");
                    resetToThisRef.Click += async (_, ev) =>
                    {
                        await vm.ResetFileToCurrentRefAsync(node);
                        ev.Handled = true;
                    };
                    menu.Items.Add(resetToThisRef);
                }

                if (vm.IsViewingHead && node.LocalChange != null)
                {
                    var gotoWorkingCopy = new MenuItem();
                    gotoWorkingCopy.Header = App.Text("Files.OpenInWorkingCopy");
                    gotoWorkingCopy.Icon = this.CreateMenuIcon("Icons.Changes");
                    gotoWorkingCopy.Click += (_, ev) =>
                    {
                        repo.SelectedViewIndex = 1;
                        ev.Handled = true;
                    };
                    menu.Items.Add(gotoWorkingCopy);
                }

                if (!node.IsLocalOnly || (vm.IsViewingHead && node.LocalChange != null))
                    menu.Items.Add(new MenuItem { Header = "-" });

                if (repo.Remotes.Count > 0 && File.Exists(fullPath) && repo.IsLFSEnabled())
                {
                    var lfs = new MenuItem();
                    lfs.Header = App.Text("GitLFS");
                    lfs.Icon = this.CreateMenuIcon("Icons.LFS");

                    var lfsLock = new MenuItem();
                    lfsLock.Header = App.Text("GitLFS.Locks.Lock");
                    lfsLock.Icon = this.CreateMenuIcon("Icons.Lock");
                    if (repo.Remotes.Count == 1)
                    {
                        lfsLock.Click += async (_, ev) =>
                        {
                            await repo.LockLFSFileAsync(repo.Remotes[0].Name, node.Path);
                            ev.Handled = true;
                        };
                    }
                    else
                    {
                        foreach (var remote in repo.Remotes)
                        {
                            var remoteName = remote.Name;
                            var lockRemote = new MenuItem { Header = remoteName };
                            lockRemote.Click += async (_, ev) =>
                            {
                                await repo.LockLFSFileAsync(remoteName, node.Path);
                                ev.Handled = true;
                            };
                            lfsLock.Items.Add(lockRemote);
                        }
                    }
                    lfs.Items.Add(lfsLock);

                    var lfsUnlock = new MenuItem();
                    lfsUnlock.Header = App.Text("GitLFS.Locks.Unlock");
                    lfsUnlock.Icon = this.CreateMenuIcon("Icons.Unlock");
                    if (repo.Remotes.Count == 1)
                    {
                        lfsUnlock.Click += async (_, ev) =>
                        {
                            await repo.UnlockLFSFileAsync(repo.Remotes[0].Name, node.Path, false, true);
                            ev.Handled = true;
                        };
                    }
                    else
                    {
                        foreach (var remote in repo.Remotes)
                        {
                            var remoteName = remote.Name;
                            var unlockRemote = new MenuItem { Header = remoteName };
                            unlockRemote.Click += async (_, ev) =>
                            {
                                await repo.UnlockLFSFileAsync(remoteName, node.Path, false, true);
                                ev.Handled = true;
                            };
                            lfsUnlock.Items.Add(unlockRemote);
                        }
                    }
                    lfs.Items.Add(lfsUnlock);

                    menu.Items.Add(lfs);
                    menu.Items.Add(new MenuItem { Header = "-" });
                }
            }

            var actions = repo.GetCustomActions(Models.CustomActionScope.File);
            if (actions.Count > 0 && !node.IsLocalOnly)
            {
                var custom = new MenuItem();
                custom.Header = App.Text("FileCM.CustomAction");
                custom.Icon = this.CreateMenuIcon("Icons.Action");

                foreach (var action in actions)
                {
                    var (dup, label) = action;
                    var item = new MenuItem
                    {
                        Icon = this.CreateMenuIcon("Icons.Action"),
                        Header = label,
                    };
                    item.Click += async (_, ev) =>
                    {
                        var commit = await vm.GetCurrentRefCommitAsync();
                        var target = new Models.CustomActionTargetFile(node.Path, commit);
                        await repo.ExecCustomActionAsync(dup, target);
                        ev.Handled = true;
                    };
                    custom.Items.Add(item);
                }

                menu.Items.Add(custom);
                menu.Items.Add(new MenuItem { Header = "-" });
            }

            var copyPath = new MenuItem();
            copyPath.Header = App.Text("CopyPath");
            copyPath.Icon = this.CreateMenuIcon("Icons.Copy");
            copyPath.Tag = OperatingSystem.IsMacOS() ? "⌘+C" : "Ctrl+C";
            copyPath.Click += async (_, ev) =>
            {
                await this.CopyTextAsync(node.Path);
                ev.Handled = true;
            };

            var copyFullPath = new MenuItem();
            copyFullPath.Header = App.Text("CopyFullPath");
            copyFullPath.Icon = this.CreateMenuIcon("Icons.Copy");
            copyFullPath.Tag = OperatingSystem.IsMacOS() ? "⌘+⇧+C" : "Ctrl+Shift+C";
            copyFullPath.Click += async (_, ev) =>
            {
                await this.CopyTextAsync(fullPath);
                ev.Handled = true;
            };

            menu.Items.Add(copyPath);
            menu.Items.Add(copyFullPath);
            return menu;
        }

        private bool _isNotBare = true;
        private ViewModels.FilesPage _boundVm = null;
    }
}
