using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Locus.Application.FileSystem;
using Locus.Application.Workspaces;
using Locus.Domain;

namespace Locus.Shell.Wpf;

public partial class MainWindow : Window
{
    private const double CardW = 150;
    private const double CardH = 170;
    private const double IconSize = 120;
    private const int MaxCards = 500;

    private static readonly string ErrorLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Locus", "render-error.log");

    private static void LogError(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ErrorLogPath)!);
            File.WriteAllText(ErrorLogPath, DateTime.Now.ToString("O") + "\n" + ex);
        }
        catch
        {
        }
    }

    private static FrameworkElement BadCardPlaceholder() =>
        new Border
        {
            Width = CardW,
            Height = CardH,
            Background = CardBrush,
            CornerRadius = new CornerRadius(18),
            Margin = new Thickness(6),
            Child = new TextBlock
            {
                Text = "无法显示",
                Foreground = TextMuted,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            }
        };

    private static readonly Brush CardBrush = MakeBrush(0.5);
    private static readonly Brush TextMuted = new SolidColorBrush(Color.FromRgb(0x9A, 0xA2, 0x9A));

    private readonly WorkspaceSession _session;
    private readonly Stack<string> _realStack = new();
    private TrayIcon? _tray;
    private GlobalHotKey? _hotKey;
    private Guid? _pendingRenameNodeId;

    // —— 多选与框选状态 ——
    private readonly HashSet<Guid> _selectedEntryIds = new();
    private readonly HashSet<string> _selectedRealPaths = new();
    private bool _isLassoDragging;
    private Point _lassoStartPoint;

    // —— 深度全局查找状态 ——
    private readonly List<FrameworkElement> _searchResultRows = new();
    private int _searchHighlightedIndex = -1;

    // —— 动画状态 ——
    private bool _isAnimatingNavigation;
    private bool _isRealExit;

    public MainWindow(WorkspaceSession session)
    {
        InitializeComponent();
        _session = session;

        Loaded += (_, _) =>
        {
            Render();
            // 首次加载时播放窗口唤醒 + 级联入场
            CardAnimations.RevealWindow(RootBorder);
            CardAnimations.StaggerCards(CardsHost.Children);
        };

        KeyDown += (_, e) =>
        {
            // 1. 快速聚焦查找栏快捷键 (默认 Ctrl+F)
            if (HotKeyUtils.Matches(e, App.Settings.SearchHotKey))
            {
                e.Handled = true;
                SearchBox.Focus();
                SearchBox.SelectAll();
                return;
            }

            // 2. 返回上级 / 取消多选快捷键 (默认 Escape)
            if (HotKeyUtils.Matches(e, App.Settings.BackHotKey) || e.Key == Key.Escape)
            {
                if (_selectedEntryIds.Count > 0 || _selectedRealPaths.Count > 0)
                {
                    OnClearSelection(null, null);
                    e.Handled = true;
                    return;
                }
                if (SearchPopup.IsOpen)
                {
                    SearchPopup.IsOpen = false;
                    e.Handled = true;
                    return;
                }
                GoBack();
                return;
            }

            // 3. 全选卡片快捷键 (默认 Ctrl+A)
            if (HotKeyUtils.Matches(e, App.Settings.SelectAllHotKey))
            {
                if (!SearchBox.IsFocused)
                {
                    e.Handled = true;
                    SelectAllCards();
                    return;
                }
            }

            // 4. 批量删除快捷键 (默认 Delete)
            if (HotKeyUtils.Matches(e, App.Settings.DeleteHotKey))
            {
                if (!SearchBox.IsFocused && (_selectedEntryIds.Count > 0 || _selectedRealPaths.Count > 0))
                {
                    e.Handled = true;
                    OnBatchDelete(this, new RoutedEventArgs());
                    return;
                }
            }
        };

        CardsScroll.AllowDrop = true;
        CardsScroll.DragOver += OnSurfaceDragOver;
        CardsScroll.Drop += OnSurfaceDrop;

        CardsScroll.ContextMenu = BuildAddMenu();
        _tray = new TrayIcon(OnTrayShow, OnTrayExit, OpenConfig, App.Settings.HotKey);
        SourceInitialized += OnSourceInitialized;

        // 拦截窗口关闭事件：主界面右上角关闭或 Alt+F4 均为平滑隐藏至托盘
        Closing += (s, e) =>
        {
            if (!_isRealExit)
            {
                e.Cancel = true;
                FadeOutAndHide();
                return;
            }
            _tray?.Dispose();
            _hotKey?.Dispose();
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        _hotKey = new GlobalHotKey(hwnd, ToggleWindow);
        _hotKey.Register(App.Settings.HotKey);
        _tray?.UpdateHotKeyHint(_hotKey.CurrentHotKey);
    }

    private bool _isHiding;

    private void FadeOutAndHide()
    {
        if (_isHiding || !IsVisible) return;
        _isHiding = true;

        if (_configWindow is not null && _configWindow.IsLoaded)
        {
            _configWindow.Close();
        }

        CardAnimations.HideWindow(RootBorder, () =>
        {
            Dispatcher.Invoke(() =>
            {
                Hide();
                _isHiding = false;
            });
        });
    }

    /// <summary>全局热键:可见则平滑隐藏,隐藏则零闪烁优雅唤醒。</summary>
    private void ToggleWindow()
    {
        if (_isHiding) return;

        if (IsVisible && WindowState != WindowState.Minimized && RootBorder.Opacity > 0.1)
        {
            FadeOutAndHide();
        }
        else
        {
            RootBorder.Opacity = 0;
            var (scale, _, _) = CardAnimations.GetTransforms(RootBorder);
            scale.ScaleX = 0.94;
            scale.ScaleY = 0.94;

            Show();
            WindowState = WindowState.Normal;
            Activate();
            CardAnimations.RevealWindow(RootBorder);
        }
    }

    // —— 背景: 支持自定义背景壁纸 + 深色磨砂压暗蒙层 (突出仓库主体并严格保留16px圆角) ——
    public void SetBackgroundImage(string? path)
    {
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();

                BackgroundImageBorder.Background = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                BackgroundImageBorder.Visibility = Visibility.Visible;
                BackgroundTintLayer.Visibility = Visibility.Visible;
                RootBorder.Background = new SolidColorBrush(Color.FromArgb(0x15, 0, 0, 0));
                return;
            }
            catch (Exception ex)
            {
                LogError(ex);
            }
        }

        BackgroundImageBorder.Background = null;
        BackgroundImageBorder.Visibility = Visibility.Collapsed;
        BackgroundTintLayer.Visibility = Visibility.Collapsed;
        RootBorder.Background = new SolidColorBrush(Color.FromArgb(0xCC, 0, 0, 0));
    }

    private ConfigWindow? _configWindow;

    private void OpenConfig()
    {
        if (_configWindow is not null && _configWindow.IsLoaded)
        {
            _configWindow.Activate();
            return;
        }

        // 如果主窗口处于隐藏或最小化状态，先呼出主窗口
        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            ShowAndActivate();
        }

        var hotKeyStr = _hotKey?.CurrentHotKey ?? App.Settings.HotKey;
        _configWindow = new ConfigWindow(App.Settings.BackgroundImage, OnBackgroundChanged, hotKeyStr, OnHotKeyChanged)
        {
            Owner = this
        };
        _configWindow.Closed += (_, _) => _configWindow = null;
        _configWindow.ShowDialog();
    }

    private void OnBackgroundChanged(string? path)
    {
        App.Settings.BackgroundImage = path;
        App.Settings.Save();
        SetBackgroundImage(path);
    }

    private bool OnHotKeyChanged(string hotKeyStr)
    {
        if (_hotKey is null) return false;
        var success = _hotKey.Register(hotKeyStr);
        if (success)
        {
            App.Settings.HotKey = _hotKey.CurrentHotKey;
            App.Settings.Save();
            _tray?.UpdateHotKeyHint(_hotKey.CurrentHotKey);
        }
        return success;
    }

    private void OnTitleBarDown(object sender, MouseButtonEventArgs e) => DragMove();
    private void OnMinimize(object sender, RoutedEventArgs e) => FadeOutAndHide();
    private void OnMainWindowClose(object sender, RoutedEventArgs e) => FadeOutAndHide();
    private void OnBack(object sender, RoutedEventArgs e) => GoBack();

    public void ShowAndActivate() => OnTrayShow();

    private void OnTrayShow()
    {
        if (_isHiding) return;
        RootBorder.Opacity = 0;
        var (scale, _, _) = CardAnimations.GetTransforms(RootBorder);
        scale.ScaleX = 0.94;
        scale.ScaleY = 0.94;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        CardAnimations.RevealWindow(RootBorder);
    }
    private void OnTrayExit() { _isRealExit = true; _tray?.Dispose(); _tray = null; System.Windows.Application.Current.Shutdown(); }

    // —— 查找框聚焦效果与深度全局查找 Spotlight 下拉浮层 ——
    private void OnSearchGotFocus(object sender, RoutedEventArgs e)
    {
        SearchContainer.BorderBrush = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
        SearchContainer.Background = new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0x00, 0x00));
        if (!string.IsNullOrWhiteSpace(SearchBox.Text) && _searchResultRows.Count > 0)
        {
            SearchPopup.IsOpen = true;
        }
    }

    private void OnSearchLostFocus(object sender, RoutedEventArgs e)
    {
        SearchContainer.BorderBrush = new SolidColorBrush(Color.FromArgb(0x25, 0xFF, 0xFF, 0xFF));
        SearchContainer.Background = new SolidColorBrush(Color.FromArgb(0x35, 0x00, 0x00, 0x00));
    }

    private void OnSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!SearchPopup.IsOpen || _searchResultRows.Count == 0) return;

        if (e.Key == Key.Down)
        {
            e.Handled = true;
            _searchHighlightedIndex = (_searchHighlightedIndex + 1) % _searchResultRows.Count;
            HighlightSearchRow(_searchHighlightedIndex);
        }
        else if (e.Key == Key.Up)
        {
            e.Handled = true;
            _searchHighlightedIndex = (_searchHighlightedIndex - 1 + _searchResultRows.Count) % _searchResultRows.Count;
            HighlightSearchRow(_searchHighlightedIndex);
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (_searchHighlightedIndex >= 0 && _searchHighlightedIndex < _searchResultRows.Count)
            {
                if (_searchResultRows[_searchHighlightedIndex].Tag is GlobalSearchResult res)
                {
                    ActivateSearchResult(res);
                }
            }
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            SearchPopup.IsOpen = false;
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchBox.Text?.Trim();
        SearchPlaceholder.Visibility = string.IsNullOrEmpty(query) ? Visibility.Visible : Visibility.Collapsed;

        if (string.IsNullOrEmpty(query))
        {
            SearchPopup.IsOpen = false;
            CardAnimations.ResetFilter(CardsHost.Children);
            return;
        }

        // 1. 本页面聚光灯过滤
        CardAnimations.SpotlightFilter(CardsHost.Children, el =>
        {
            if (el is Border b && b.Tag is NodeItem item)
                return item.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
            return false;
        });

        // 2. 全局穿透深度递归搜索
        var results = _session.SearchGlobal(query);
        SearchRepoHost.Children.Clear();
        SearchFileHost.Children.Clear();
        _searchResultRows.Clear();
        _searchHighlightedIndex = -1;

        if (results.Count == 0)
        {
            SearchRepoGroup.Visibility = Visibility.Collapsed;
            SearchFileGroup.Visibility = Visibility.Collapsed;
            SearchEmptyText.Visibility = Visibility.Visible;
        }
        else
        {
            SearchEmptyText.Visibility = Visibility.Collapsed;
            var repos = results.Where(r => r.IsContainer).ToList();
            var files = results.Where(r => !r.IsContainer).ToList();

            if (repos.Count > 0)
            {
                SearchRepoGroup.Visibility = Visibility.Visible;
                foreach (var r in repos)
                {
                    var row = CreateSearchResultRow(r, query);
                    SearchRepoHost.Children.Add(row);
                    _searchResultRows.Add(row);
                }
            }
            else
            {
                SearchRepoGroup.Visibility = Visibility.Collapsed;
            }

            if (files.Count > 0)
            {
                SearchFileGroup.Visibility = Visibility.Visible;
                foreach (var f in files)
                {
                    var row = CreateSearchResultRow(f, query);
                    SearchFileHost.Children.Add(row);
                    _searchResultRows.Add(row);
                }
            }
            else
            {
                SearchFileGroup.Visibility = Visibility.Collapsed;
            }

            if (_searchResultRows.Count > 0)
            {
                _searchHighlightedIndex = 0;
                HighlightSearchRow(0);
            }
        }

        SearchPopup.IsOpen = true;
    }

    private FrameworkElement CreateSearchResultRow(GlobalSearchResult res, string query)
    {
        var iconImg = new Image
        {
            Source = res.IsContainer ? ShellIcons.Folder : (res.RealPath != null ? ShellIcons.ForPath(res.RealPath) : ShellIcons.Folder),
            Width = 18,
            Height = 18,
            VerticalAlignment = VerticalAlignment.Center,
            Stretch = Stretch.Uniform
        };
        RenderOptions.SetBitmapScalingMode(iconImg, BitmapScalingMode.HighQuality);

        var nameBlock = new TextBlock
        {
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xF6, 0xFC)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };

        var idx = res.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            if (idx > 0)
                nameBlock.Inlines.Add(new System.Windows.Documents.Run(res.Name.Substring(0, idx)));
            nameBlock.Inlines.Add(new System.Windows.Documents.Run(res.Name.Substring(idx, query.Length))
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF)),
                FontWeight = FontWeights.Bold
            });
            if (idx + query.Length < res.Name.Length)
                nameBlock.Inlines.Add(new System.Windows.Documents.Run(res.Name.Substring(idx + query.Length)));
        }
        else
        {
            nameBlock.Text = res.Name;
        }

        var pathBlock = new TextBlock
        {
            Text = res.BreadcrumbPath,
            FontSize = 10.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 1, 0, 0)
        };

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(nameBlock);
        textStack.Children.Add(pathBlock);

        var badge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(5, 1, 5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new TextBlock
            {
                Text = res.IsContainer ? "仓库" : "文件",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0x9E))
            }
        };

        var grid = new Grid { Margin = new Thickness(4, 0, 4, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        Grid.SetColumn(iconImg, 0);
        Grid.SetColumn(textStack, 1);
        Grid.SetColumn(badge, 2);

        grid.Children.Add(iconImg);
        grid.Children.Add(textStack);
        grid.Children.Add(badge);

        var rowBorder = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(6, 1, 6, 1),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = grid,
            Tag = res
        };

        rowBorder.MouseEnter += (_, _) =>
        {
            var rIndex = _searchResultRows.IndexOf(rowBorder);
            if (rIndex >= 0)
            {
                _searchHighlightedIndex = rIndex;
                HighlightSearchRow(_searchHighlightedIndex);
            }
        };

        rowBorder.MouseLeftButtonUp += (_, _) => ActivateSearchResult(res);

        return rowBorder;
    }

    private void HighlightSearchRow(int index)
    {
        for (var i = 0; i < _searchResultRows.Count; i++)
        {
            if (_searchResultRows[i] is Border b)
            {
                if (i == index)
                {
                    b.Background = new SolidColorBrush(Color.FromArgb(0x30, 0x58, 0xA6, 0xFF));
                    b.BringIntoView();
                }
                else
                {
                    b.Background = Brushes.Transparent;
                }
            }
        }
    }

    private void ActivateSearchResult(GlobalSearchResult res)
    {
        SearchPopup.IsOpen = false;
        SearchBox.Text = string.Empty;

        if (res.IsContainer)
        {
            _realStack.Clear();
            _session.NavigateInto(res.EntryId);
            RenderWithStagger();
        }
        else if (res.RealPath is not null)
        {
            _session.OpenRealFile(res.RealPath);
        }
    }

    // —— 添加菜单(右键空白) ——
    private ContextMenu BuildAddMenu()
    {
        var menu = new ContextMenu();
        var addRepo = new MenuItem { Header = "新建仓库" };
        addRepo.Click += async (_, _) => await AddRepoAsync();
        var addFolder = new MenuItem { Header = "添加文件夹" };
        addFolder.Click += async (_, _) => await AddFolderAsync();
        menu.Items.Add(addRepo);
        menu.Items.Add(addFolder);
        return menu;
    }

    private async Task AddRepoAsync()
    {
        var name = UniqueRepoName();
        var node = await _session.AddContainerAsync(name, null, null);
        _pendingRenameNodeId = node.NodeId;
        Render();
        // 动效 9: 弹性新增 — 对最后一个卡片播放弹性动画
        AnimateLastCardSpringIn();
    }

    private async Task AddFolderAsync()
    {
        var picker = new System.Windows.Forms.FolderBrowserDialog { Description = "选择要挂入的文件夹" };
        if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            var name = Path.GetFileName(picker.SelectedPath);
            await InvokeAddAsync(() => _session.AddResourceFromPathAsync(picker.SelectedPath, name, null));
        }
    }

    private async Task InvokeAddAsync(Func<Task> addAction)
    {
        try
        {
            await addAction();
            Render();
            AnimateLastCardSpringIn();
        }
        catch (InvalidOperationException ex) { MessageBox.Show(ex.Message, "操作未完成", MessageBoxButton.OK, MessageBoxImage.Information); }
    }

    private void AnimateLastCardSpringIn()
    {
        if (CardsHost.Children.Count > 0 && CardsHost.Children[^1] is FrameworkElement lastCard)
        {
            CardAnimations.SpringIn(lastCard);
        }
    }

    private string UniqueRepoName()
    {
        var names = _session.GetCurrentChildren().Select(n => n.Name).ToHashSet();
        if (!names.Contains("新建仓库")) return "新建仓库";
        for (var i = 2; ; i++)
        {
            var candidate = "新建仓库" + i;
            if (!names.Contains(candidate)) return candidate;
        }
    }

    // —— 拖放 ——
    private void OnSurfaceDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnSurfaceDrop(object sender, DragEventArgs e)
    {
        if (e.Handled) return;
        e.Handled = true;

        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var dropped = FilesFromDrop(e);

        if (_realStack.Count > 0)
        {
            var targetDir = _realStack.Peek();
            foreach (var (path, name) in dropped)
            {
                try
                {
                    var dest = Path.Combine(targetDir, name);
                    if (File.Exists(path) && path != dest)
                    {
                        File.Copy(path, dest, overwrite: false);
                    }
                    else if (Directory.Exists(path) && path != dest)
                    {
                        CopyDir(path, dest);
                    }
                }
                catch (Exception ex) { LogError(ex); }
            }
            Render();
            return;
        }

        var countBefore = CardsHost.Children.Count;
        foreach (var (path, _) in dropped)
        {
            try { await _session.AddResourceFromPathAsync(path, null, null); }
            catch (Exception ex) { LogError(ex); }
        }
        Render();
        // 仅对新增的卡片播放弹性动画，不重置整体已有卡片
        for (var i = countBefore; i < CardsHost.Children.Count; i++)
        {
            if (CardsHost.Children[i] is FrameworkElement fe)
                CardAnimations.SpringIn(fe);
        }
    }

    private void CopyDir(string src, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dest, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dest, Path.GetFileName(d)));
    }

    private async void OnCardDrop(NodeItem parent, DragEventArgs e)
    {
        if (e.Handled) return;
        e.Handled = true;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        // 1. 如果拖入真实文件夹仓库
        if (parent.RealKind is RealTargetKind.Directory && !string.IsNullOrEmpty(parent.RealPath))
        {
            foreach (var (path, name) in FilesFromDrop(e))
            {
                try
                {
                    var dest = Path.Combine(parent.RealPath, name);
                    if (File.Exists(path) && path != dest)
                    {
                        File.Copy(path, dest, overwrite: false);
                    }
                    else if (Directory.Exists(path) && path != dest)
                    {
                        CopyDir(path, dest);
                    }
                }
                catch (Exception ex) { LogError(ex); }
            }
            Render();
            return;
        }

        // 2. 如果拖入虚拟子仓库容器 (使用 parent.NodeId 正确挂载到该子容器)
        if (parent.Kind is NodeKind.Container)
        {
            foreach (var (path, _) in FilesFromDrop(e))
            {
                try { await _session.AddResourceFromPathAsync(path, null, parent.NodeId); }
                catch (Exception ex) { LogError(ex); }
            }
            Render();
            return;
        }

        // 3. 普通文件卡片：将其添加到当前层级
        var countBefore = CardsHost.Children.Count;
        foreach (var (path, _) in FilesFromDrop(e))
        {
            try { await _session.AddResourceFromPathAsync(path, null, null); }
            catch (Exception ex) { LogError(ex); }
        }
        Render();
        for (var i = countBefore; i < CardsHost.Children.Count; i++)
        {
            if (CardsHost.Children[i] is FrameworkElement fe)
                CardAnimations.SpringIn(fe);
        }
    }

    private static List<(string Path, string Name)> FilesFromDrop(DragEventArgs e)
    {
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        return files.Select(f => (f, Path.GetFileName(f))).ToList();
    }

    // —— 渲染(惰性 + 上限,防大目录卡死/崩;异常不闪退) ——
    private void Render()
    {
        CardsHost.Children.Clear();
        EmptyHintPanel.Visibility = Visibility.Collapsed;
        try
        {
            if (_realStack.Count > 0)
            {
                Breadcrumb.Text = "📁 " + _realStack.Peek();
                BackButton.Visibility = Visibility.Visible;
                AddCapped(_session.ListRealFolder(_realStack.Peek()).Select(MakeRealCard));
                return;
            }

            Breadcrumb.Text = _session.GetBreadcrumb();
            BackButton.Visibility = _session.CanGoBack ? Visibility.Visible : Visibility.Collapsed;

            var items = _session.GetCurrentChildren();
            if (items.Count == 0)
            {
                EmptyHintPanel.Visibility = Visibility.Visible;
                return;
            }
            AddCapped(items.Select(MakeCard));
        }
        catch (Exception ex)
        {
            LogError(ex);
            CardsHost.Children.Clear();
            CardsHost.Children.Add(new TextBlock
            {
                Text = $"渲染出错:{ex.GetType().Name}: {ex.Message}\n详情见:{ErrorLogPath}",
                Foreground = TextMuted,
                FontSize = 13,
                Margin = new Thickness(40, 60, 40, 0),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = Width - 80
            });
        }
    }

    /// <summary>渲染 + 自动播放级联入场动画。</summary>
    private void RenderWithStagger()
    {
        Render();
        CardAnimations.StaggerCards(CardsHost.Children);
    }

    private void AddCapped(IEnumerable<FrameworkElement> cards)
    {
        var i = 0;
        using var e = cards.GetEnumerator();
        while (true)
        {
            bool moved;
            try { moved = e.MoveNext(); }
            catch (Exception ex) { LogError(ex); CardsHost.Children.Add(BadCardPlaceholder()); i++; continue; }
            if (!moved) break;
            if (i >= MaxCards) { CardsHost.Children.Add(TrailingHint()); return; }
            try { CardsHost.Children.Add(e.Current); }
            catch (Exception ex) { LogError(ex); CardsHost.Children.Add(BadCardPlaceholder()); }
            i++;
        }
    }

    private static FrameworkElement TrailingHint()
    {
        return new Border
        {
            Width = CardW,
            Height = CardH,
            Background = CardBrush,
            CornerRadius = new CornerRadius(18),
            Margin = new Thickness(6),
            Child = new TextBlock
            {
                Text = $"仅显示前 {MaxCards} 项\n(目录过大)",
                Foreground = TextMuted,
                FontSize = 13,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    // —— 预览:九宫格/图标/缩略图 ——
    private FrameworkElement MakePreview(NodeItem item)
    {
        // 虚拟容器(仓库):九宫格(前 9 个子项图标)
        if (item.Kind is NodeKind.Container)
        {
            var children = _session.GetChildrenOf(item.NodeId);
            if (children.Count == 0) return IconImage(ShellIcons.Folder, 40);
            return Grid9(children.Take(9).Select(IconForNode).ToList());
        }

        // 上传的真实文件夹:单图标,不用九宫格
        if (item.RealKind is RealTargetKind.Directory)
        {
            return IconImage(ShellIcons.Folder, 40);
        }

        return IconImage(ShellIcons.ForPath(item.RealPath), 40);
    }

    // 真实浏览视图:子项一律单图标(文件夹→文件夹图标,文件→文件图标),不用九宫格
    private FrameworkElement MakeRealPreview(RealEntry entry) =>
        IconImage(entry.IsDirectory ? ShellIcons.Folder : ShellIcons.ForPath(entry.FullPath), 40);

    private static ImageSource? IconForNode(NodeItem child) =>
        child.RealPath is not null ? ShellIcons.ForPath(child.RealPath) : ShellIcons.Folder;

    private static FrameworkElement IconImage(ImageSource? source, double size)
    {
        var img = new Image
        {
            Source = source,
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Stretch = Stretch.Uniform
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        return img;
    }

    private static Grid Grid9(IReadOnlyList<ImageSource?> cells)
    {
        var grid = new Grid
        {
            Width = 96,
            Height = 96,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        for (var i = 0; i < 3; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = new Image
            {
                Source = cells[i],
                Width = 24,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(cell, BitmapScalingMode.HighQuality);
            Grid.SetColumn(cell, i % 3);
            Grid.SetRow(cell, i / 3);
            grid.Children.Add(cell);
        }
        return grid;
    }

    // —— 卡片 ——
    private Border MakeCard(NodeItem item)
    {
        var iconHost = new Grid { Width = IconSize, Height = IconSize, HorizontalAlignment = HorizontalAlignment.Center };
        iconHost.Children.Add(MakePreview(item));

        var (nameBlock, nameEdit) = MakeNameArea(item.Name);

        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(iconHost);
        panel.Children.Add(new Grid { Margin = new Thickness(0, 6, 0, 0), Children = { nameBlock, nameEdit } });

        var border = new Border
        {
            Width = CardW,
            Height = CardH,
            Background = CardBrush,
            CornerRadius = new CornerRadius(18),
            Child = panel,
            Cursor = Cursors.Hand,
            AllowDrop = true,
            Tag = item,
            Margin = new Thickness(6)
        };

        if (_selectedEntryIds.Contains(item.EntryId))
        {
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
            border.BorderThickness = new Thickness(1.5);
            border.Background = new SolidColorBrush(Color.FromArgb(0x28, 0x58, 0xA6, 0xFF));
        }

        // 初始化动画所需的 TransformGroup
        CardAnimations.EnsureTransform(border);

        border.MouseLeftButtonUp += (s, e) =>
        {
            if (nameEdit.Visibility == Visibility.Visible) return;

            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                if (_selectedEntryIds.Contains(item.EntryId))
                    _selectedEntryIds.Remove(item.EntryId);
                else
                    _selectedEntryIds.Add(item.EntryId);

                UpdateSelectionUI();
                e.Handled = true;
                return;
            }

            if (_selectedEntryIds.Count > 0 && !_selectedEntryIds.Contains(item.EntryId))
            {
                _selectedEntryIds.Clear();
                _selectedRealPaths.Clear();
                _selectedEntryIds.Add(item.EntryId);
                UpdateSelectionUI();
                return;
            }

            Enter(item);
        };

        border.DragOver += OnCardDragOver;
        border.Drop += (_, e) => OnCardDrop(item, e);
        border.ContextMenu = BuildCardMenu(item, nameBlock, nameEdit);
        border.ContextMenu.Placement = PlacementMode.Top;
        border.ContextMenu.PlacementTarget = border;

        if (_pendingRenameNodeId == item.NodeId)
        {
            _pendingRenameNodeId = null;
            Dispatcher.BeginInvoke(new Action(() => BeginRename(item, nameBlock, nameEdit)));
        }
        return border;
    }

    private Border MakeRealCard(RealEntry entry)
    {
        var iconHost = new Grid { Width = IconSize, Height = IconSize, HorizontalAlignment = HorizontalAlignment.Center };
        iconHost.Children.Add(MakeRealPreview(entry));
        var nameBlock = new TextBlock
        {
            Text = entry.Name,
            FontSize = 14,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = CardW - 16,
            Margin = new Thickness(0, 6, 0, 0)
        };
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(iconHost);
        panel.Children.Add(nameBlock);

        var border = new Border
        {
            Width = CardW,
            Height = CardH,
            Background = CardBrush,
            CornerRadius = new CornerRadius(18),
            Child = panel,
            Cursor = Cursors.Hand,
            AllowDrop = entry.IsDirectory,
            Tag = entry,
            Margin = new Thickness(6)
        };

        if (_selectedRealPaths.Contains(entry.FullPath))
        {
            border.BorderBrush = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
            border.BorderThickness = new Thickness(1.5);
            border.Background = new SolidColorBrush(Color.FromArgb(0x28, 0x58, 0xA6, 0xFF));
        }

        // 初始化动画所需的 TransformGroup
        CardAnimations.EnsureTransform(border);

        if (entry.IsDirectory)
        {
            border.DragOver += OnCardDragOver;
            border.Drop += (_, e) => OnRealCardDrop(entry, e);
        }

        border.MouseLeftButtonUp += (s, e) =>
        {
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                if (_selectedRealPaths.Contains(entry.FullPath))
                    _selectedRealPaths.Remove(entry.FullPath);
                else
                    _selectedRealPaths.Add(entry.FullPath);

                UpdateSelectionUI();
                e.Handled = true;
                return;
            }

            if (_selectedRealPaths.Count > 0 && !_selectedRealPaths.Contains(entry.FullPath))
            {
                _selectedEntryIds.Clear();
                _selectedRealPaths.Clear();
                _selectedRealPaths.Add(entry.FullPath);
                UpdateSelectionUI();
                return;
            }

            OpenRealEntry(entry);
        };

        var menu = new ContextMenu();
        var open = new MenuItem { Header = "打开" };
        open.Click += (_, _) => OpenRealEntry(entry);
        var loc = new MenuItem { Header = "打开所在位置" };
        loc.Click += (_, _) => OpenLocation(entry.FullPath);
        menu.Items.Add(open);
        menu.Items.Add(loc);
        border.ContextMenu = menu;
        return border;
    }

    // —— 多选交互系统 (Lasso 框选 + Ctrl/Shift 点选 + 批量操作) ——

    private void UpdateSelectionUI()
    {
        var count = _selectedEntryIds.Count + _selectedRealPaths.Count;
        foreach (var child in CardsHost.Children)
        {
            if (child is Border b)
            {
                var isSelected = false;
                if (b.Tag is NodeItem item)
                    isSelected = _selectedEntryIds.Contains(item.EntryId);
                else if (b.Tag is RealEntry re)
                    isSelected = _selectedRealPaths.Contains(re.FullPath);

                if (isSelected)
                {
                    b.BorderBrush = new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF));
                    b.BorderThickness = new Thickness(1.5);
                    b.Background = new SolidColorBrush(Color.FromArgb(0x28, 0x58, 0xA6, 0xFF));
                }
                else
                {
                    b.BorderBrush = Brushes.Transparent;
                    b.BorderThickness = new Thickness(0);
                    b.Background = CardBrush;
                }
            }
        }

        if (count > 0)
        {
            BatchCountText.Text = $"已选择 {count} 项";
            FloatingBatchBar.Visibility = Visibility.Visible;
        }
        else
        {
            FloatingBatchBar.Visibility = Visibility.Collapsed;
        }
    }

    private void SelectAllCards()
    {
        _selectedEntryIds.Clear();
        _selectedRealPaths.Clear();
        foreach (var child in CardsHost.Children)
        {
            if (child is Border b)
            {
                if (b.Tag is NodeItem item)
                    _selectedEntryIds.Add(item.EntryId);
                else if (b.Tag is RealEntry re)
                    _selectedRealPaths.Add(re.FullPath);
            }
        }
        UpdateSelectionUI();
    }

    private void OnClearSelection(object? sender, RoutedEventArgs? e)
    {
        _selectedEntryIds.Clear();
        _selectedRealPaths.Clear();
        UpdateSelectionUI();
    }

    private async void OnBatchDelete(object sender, RoutedEventArgs e)
    {
        var toDeleteIds = _selectedEntryIds.ToList();
        if (toDeleteIds.Count == 0) return;

        var cardsToAnimate = CardsHost.Children.OfType<Border>()
            .Where(b => b.Tag is NodeItem item && toDeleteIds.Contains(item.EntryId))
            .ToList();

        foreach (var card in cardsToAnimate)
        {
            CardAnimations.DisperseOut(card);
        }

        await Task.Delay(200);

        foreach (var id in toDeleteIds)
        {
            try { await _session.RemoveEntryAsync(id); }
            catch (Exception ex) { LogError(ex); }
        }

        _selectedEntryIds.Clear();
        _selectedRealPaths.Clear();
        UpdateSelectionUI();
        Render();
    }

    // —— 鼠标空白拖拽框选 (Lasso Drag Selection) ——
    private void OnCardsContainerMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource == CardsScroll || e.OriginalSource == CardsHost)
        {
            _isLassoDragging = true;
            _lassoStartPoint = e.GetPosition(LassoCanvas);
            Canvas.SetLeft(LassoRect, _lassoStartPoint.X);
            Canvas.SetTop(LassoRect, _lassoStartPoint.Y);
            LassoRect.Width = 0;
            LassoRect.Height = 0;
            LassoRect.Visibility = Visibility.Visible;

            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                _selectedEntryIds.Clear();
                _selectedRealPaths.Clear();
                UpdateSelectionUI();
            }

            CardsScroll.CaptureMouse();
        }
    }

    private void OnCardsContainerMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isLassoDragging) return;

        var curr = e.GetPosition(LassoCanvas);
        var x = Math.Min(_lassoStartPoint.X, curr.X);
        var y = Math.Min(_lassoStartPoint.Y, curr.Y);
        var w = Math.Abs(curr.X - _lassoStartPoint.X);
        var h = Math.Abs(curr.Y - _lassoStartPoint.Y);

        Canvas.SetLeft(LassoRect, x);
        Canvas.SetTop(LassoRect, y);
        LassoRect.Width = w;
        LassoRect.Height = h;

        var lassoBounds = new Rect(x, y, w, h);

        foreach (var child in CardsHost.Children)
        {
            if (child is Border b)
            {
                try
                {
                    var transform = b.TransformToAncestor(LassoCanvas);
                    var cardBounds = transform.TransformBounds(new Rect(0, 0, b.ActualWidth, b.ActualHeight));

                    if (lassoBounds.IntersectsWith(cardBounds))
                    {
                        if (b.Tag is NodeItem item) _selectedEntryIds.Add(item.EntryId);
                        else if (b.Tag is RealEntry re) _selectedRealPaths.Add(re.FullPath);
                    }
                }
                catch { }
            }
        }

        UpdateSelectionUI();
    }

    private void OnCardsContainerMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_isLassoDragging)
        {
            _isLassoDragging = false;
            LassoRect.Visibility = Visibility.Collapsed;
            CardsScroll.ReleaseMouseCapture();
        }
    }

    private void OnRealCardDrop(RealEntry targetFolder, DragEventArgs e)
    {
        if (e.Handled) return;
        e.Handled = true;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        foreach (var (path, name) in FilesFromDrop(e))
        {
            try
            {
                var dest = Path.Combine(targetFolder.FullPath, name);
                if (File.Exists(path) && path != dest)
                {
                    File.Copy(path, dest, overwrite: false);
                }
                else if (Directory.Exists(path) && path != dest)
                {
                    CopyDir(path, dest);
                }
            }
            catch (Exception ex) { LogError(ex); }
        }
        Render();
    }

    private void OpenRealEntry(RealEntry entry)
    {
        try
        {
            if (entry.IsDirectory)
            {
                // 动效 7: 下钻 — 向左滑出再渲染新内容
                NavigateWithDrillDown(() =>
                {
                    _realStack.Push(entry.FullPath);
                    Render();
                });
                return;
            }
            _session.OpenRealFile(entry.FullPath);
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法打开:" + ex.Message, "Locus", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static (TextBlock NameBlock, TextBox NameEdit) MakeNameArea(string name)
    {
        var nameBlock = new TextBlock
        {
            Text = name,
            FontSize = 14,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = CardW - 16
        };
        var nameEdit = new TextBox
        {
            Visibility = Visibility.Collapsed,
            FontSize = 14,
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x6A, 0x6E, 0x6A)),
            Padding = new Thickness(4, 2, 4, 2),
            MaxWidth = CardW - 16,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        return (nameBlock, nameEdit);
    }

    private ContextMenu BuildCardMenu(NodeItem item, TextBlock nameBlock, TextBox nameEdit)
    {
        var menu = new ContextMenu();
        var open = new MenuItem { Header = "打开" };
        open.Click += (_, _) => Enter(item);
        var rename = new MenuItem { Header = "重命名" };
        rename.Click += (_, _) => BeginRename(item, nameBlock, nameEdit);
        var delete = new MenuItem { Header = "删除" };
        // 动效 10: 物理碎裂移除 — 播放动画后再执行真正删除
        delete.Click += (_, _) => AnimateAndDelete(item);

        menu.Items.Add(open);
        menu.Items.Add(rename);
        // 仅真实文件/文件夹(有真实路径)才显示"打开所在位置";自建仓库不显示。
        if (item.RealPath is not null)
        {
            var loc = new MenuItem { Header = "打开所在位置" };
            loc.Click += (_, _) => OpenLocation(item.RealPath);
            menu.Items.Add(loc);
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        return menu;
    }

    /// <summary>动效 10: 碎裂消散后真正删除节点（安静移除，不触发整体级联交错动画）。</summary>
    private async void AnimateAndDelete(NodeItem item)
    {
        // 找到对应卡片
        Border? targetCard = null;
        foreach (UIElement el in CardsHost.Children)
        {
            if (el is Border b && b.Tag is NodeItem n && n.EntryId == item.EntryId)
            {
                targetCard = b;
                break;
            }
        }

        if (targetCard is not null)
        {
            CardAnimations.DisperseOut(targetCard, async () =>
            {
                await _session.RemoveEntryAsync(item.EntryId);
                Render();
            });
        }
        else
        {
            await _session.RemoveEntryAsync(item.EntryId);
            Render();
        }
    }

    // —— 内联重命名(参考 Windows 新建文件夹:建好即可改名) ——
    private bool _isCommittingRename;

    private void BeginRename(NodeItem item, TextBlock nameBlock, TextBox nameEdit)
    {
        nameEdit.Text = item.Name;
        nameBlock.Visibility = Visibility.Collapsed;
        nameEdit.Visibility = Visibility.Visible;
        nameEdit.Focus();
        nameEdit.SelectAll();

        KeyEventHandler? onKeyDown = null;
        RoutedEventHandler? onLostFocus = null;

        void Cleanup()
        {
            if (onKeyDown is not null) nameEdit.KeyDown -= onKeyDown;
            if (onLostFocus is not null) nameEdit.LostFocus -= onLostFocus;
        }

        onKeyDown = async (s, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Cleanup();
                await CommitRename(item, nameEdit.Text);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Cleanup();
                nameBlock.Visibility = Visibility.Visible;
                nameEdit.Visibility = Visibility.Collapsed;
            }
        };

        onLostFocus = async (s, e) =>
        {
            Cleanup();
            if (nameEdit.Visibility == Visibility.Visible)
            {
                await CommitRename(item, nameEdit.Text);
            }
        };

        nameEdit.KeyDown += onKeyDown;
        nameEdit.LostFocus += onLostFocus;
    }

    private async Task CommitRename(NodeItem item, string newName)
    {
        if (_isCommittingRename) return;
        _isCommittingRename = true;
        try
        {
            var trimmed = newName?.Trim();
            if (!string.IsNullOrEmpty(trimmed) && trimmed != item.Name)
            {
                try { await _session.RenameNodeAsync(item.NodeId, trimmed); }
                catch (InvalidOperationException) { }
            }
            Render();
        }
        finally
        {
            _isCommittingRename = false;
        }
    }

    private static void OpenLocation(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch { }
    }

    // —— 动效 7: 层级下钻与返回过渡动画 ——

    /// <summary>先把当前卡片向左滑出，完成后执行 renderAction（加载新内容），再向右滑入。</summary>
    private void NavigateWithDrillDown(Action renderAction)
    {
        if (_isAnimatingNavigation) return;
        _isAnimatingNavigation = true;

        CardAnimations.SlideOutLeft(CardsHost.Children, () =>
        {
            Dispatcher.Invoke(() =>
            {
                renderAction();
                CardAnimations.SlideInRight(CardsHost.Children);
                _isAnimatingNavigation = false;
            });
        });
    }

    /// <summary>先把当前卡片向右滑出，完成后执行 renderAction（加载上级内容），再向左滑入。</summary>
    private void NavigateWithDrillUp(Action renderAction)
    {
        if (_isAnimatingNavigation) return;
        _isAnimatingNavigation = true;

        CardAnimations.SlideOutRight(CardsHost.Children, () =>
        {
            Dispatcher.Invoke(() =>
            {
                renderAction();
                CardAnimations.SlideInLeft(CardsHost.Children);
                _isAnimatingNavigation = false;
            });
        });
    }

    private void Enter(NodeItem item)
    {
        try
        {
            if (item.Kind is NodeKind.Container)
            {
                NavigateWithDrillDown(() =>
                {
                    _realStack.Clear();
                    _session.NavigateInto(item.EntryId);
                    Render();
                });
                return;
            }
            if (item.RealKind is RealTargetKind.Directory && item.RealPath is not null)
            {
                NavigateWithDrillDown(() =>
                {
                    _realStack.Clear();
                    _realStack.Push(item.RealPath);
                    Render();
                });
                return;
            }
            if (item.RealPath is not null)
            {
                _session.OpenRealFile(item.RealPath);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("无法打开:" + ex.Message, "Locus", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void GoBack()
    {
        if (_realStack.Count > 0)
        {
            NavigateWithDrillUp(() =>
            {
                _realStack.Pop();
                Render();
            });
            return;
        }
        if (_session.CanGoBack)
        {
            NavigateWithDrillUp(() =>
            {
                _session.GoBack();
                Render();
            });
        }
    }

    private void OnCardDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static SolidColorBrush MakeBrush(double opacity)
    {
        return new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), 0, 0, 0));
    }
}
