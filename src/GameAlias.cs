// GameAlias - Playnite 游戏别名插件
// 功能：编辑游戏详情界面增加"别名"字段；别名非空时游戏列表显示别名。
// 不修改 Game.Name，因此下载/搜索游戏资料等功能仍使用原游戏名称。
// 目标：.NET Framework 4.x (Playnite SDK 6.x)，C# 5 语法（使用系统自带 csc 编译）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Playnite.SDK;
using Playnite.SDK.Data;
using Playnite.SDK.Events;
using Playnite.SDK.Models;
using Playnite.SDK.Plugins;

namespace GameAlias
{
    public class GameAliasPlugin : GenericPlugin
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private readonly Guid pluginId = Guid.Parse("d7a4c2f1-58b3-4e6a-9f0d-3c8b2a7e5d19");

        private readonly Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly object dataLock = new object();
        private string dataFile;

        private AliasNameConverter converter;
        private DispatcherTimer timer;
        private readonly List<WeakReference> patchedBlocks = new List<WeakReference>();
        private readonly HashSet<Window> injectedWindows = new HashSet<Window>();
        private bool desktopMode;

        public override Guid Id
        {
            get { return pluginId; }
        }

        public GameAliasPlugin(IPlayniteAPI api) : base(api)
        {
            converter = new AliasNameConverter(this);
        }

        #region 别名存储

        private void LoadAliases()
        {
            try
            {
                dataFile = Path.Combine(GetPluginUserDataPath(), "aliases.json");
                if (File.Exists(dataFile))
                {
                    var loaded = Serialization.FromJsonFile<Dictionary<string, string>>(dataFile);
                    if (loaded != null)
                    {
                        lock (dataLock)
                        {
                            aliases.Clear();
                            foreach (var kv in loaded)
                            {
                                if (!string.IsNullOrWhiteSpace(kv.Value))
                                {
                                    aliases[kv.Key] = kv.Value.Trim();
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Error(ex, "GameAlias: 读取别名数据失败");
            }
        }

        private void SaveAliases()
        {
            try
            {
                if (dataFile == null)
                {
                    dataFile = Path.Combine(GetPluginUserDataPath(), "aliases.json");
                }

                var dir = Path.GetDirectoryName(dataFile);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                Dictionary<string, string> snapshot;
                lock (dataLock)
                {
                    snapshot = new Dictionary<string, string>(aliases, StringComparer.OrdinalIgnoreCase);
                }

                File.WriteAllText(dataFile, Serialization.ToJson(snapshot, true));
            }
            catch (Exception ex)
            {
                logger.Error(ex, "GameAlias: 保存别名数据失败");
            }
        }

        public string GetAlias(Guid gameId)
        {
            lock (dataLock)
            {
                string value;
                if (aliases.TryGetValue(gameId.ToString(), out value) && !string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }

                return null;
            }
        }

        public void SetAlias(Guid gameId, string alias)
        {
            var normalized = alias == null ? string.Empty : alias.Trim();
            lock (dataLock)
            {
                if (string.IsNullOrEmpty(normalized))
                {
                    aliases.Remove(gameId.ToString());
                }
                else
                {
                    aliases[gameId.ToString()] = normalized;
                }
            }

            SaveAliases();
            RefreshOnDispatcher();
        }

        private void RemoveAliases(List<Game> removedGames)
        {
            if (removedGames == null || removedGames.Count == 0)
            {
                return;
            }

            bool changed = false;
            lock (dataLock)
            {
                foreach (var game in removedGames)
                {
                    if (aliases.Remove(game.Id.ToString()))
                    {
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                SaveAliases();
            }
        }

        #endregion

        #region 生命周期

        public override void OnApplicationStarted(OnApplicationStartedEventArgs args)
        {
            LoadAliases();
            PlayniteApi.Database.Games.ItemCollectionChanged += Games_ItemCollectionChanged;

            desktopMode = PlayniteApi.ApplicationInfo.Mode == ApplicationMode.Desktop;
            if (!desktopMode)
            {
                // 全屏模式使用另一套主题模板，本插件只处理桌面模式。
                return;
            }

            var dispatcher = PlayniteApi.MainView.UIDispatcher;
            timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
            timer.Interval = TimeSpan.FromMilliseconds(700);
            timer.Tick += Timer_Tick;
            timer.Start();
        }

        public override void OnApplicationStopped(OnApplicationStoppedEventArgs args)
        {
            StopTimer();
            PlayniteApi.Database.Games.ItemCollectionChanged -= Games_ItemCollectionChanged;
        }

        public override void Dispose()
        {
            StopTimer();
            base.Dispose();
        }

        private void StopTimer()
        {
            if (timer != null)
            {
                timer.Stop();
                timer.Tick -= Timer_Tick;
                timer = null;
            }
        }

        private void Games_ItemCollectionChanged(object sender, ItemCollectionChangedEventArgs<Game> e)
        {
            if (e.RemovedItems == null || e.RemovedItems.Count == 0)
            {
                return;
            }

            var removed = new List<Game>(e.RemovedItems);
            var dispatcher = PlayniteApi.MainView.UIDispatcher;
            if (dispatcher != null)
            {
                dispatcher.BeginInvoke(new Action(() => RemoveAliases(removed)));
            }
            else
            {
                RemoveAliases(removed);
            }
        }

        #endregion

        #region 游戏菜单

        public override IEnumerable<GameMenuItem> GetGameMenuItems(GetGameMenuItemsArgs args)
        {
            var items = new List<GameMenuItem>();
            if (args.Games != null && args.Games.Count == 1)
            {
                items.Add(new GameMenuItem
                {
                    Description = "设置别名…",
                    Action = (a) =>
                    {
                        var game = a.Games[0];
                        var current = GetAlias(game.Id);
                        var result = PlayniteApi.Dialogs.SelectString(
                            "别名仅用于游戏列表显示，下载/搜索游戏资料仍使用原名称。留空则显示原名称。",
                            "设置别名 - " + game.Name,
                            current ?? string.Empty);
                        if (result.Result)
                        {
                            SetAlias(game.Id, result.SelectedString);
                        }
                    }
                });
            }

            return items;
        }

        #endregion

        #region 列表显示替换

        private void Timer_Tick(object sender, EventArgs e)
        {
            try
            {
                var app = Application.Current;
                if (app == null)
                {
                    return;
                }

                if (app.MainWindow != null)
                {
                    PatchVisualTree(app.MainWindow);
                }

                RefreshPatched();
                CheckEditWindows(app);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "GameAlias: 界面刷新失败");
            }
        }

        private void RefreshOnDispatcher()
        {
            var dispatcher = PlayniteApi.MainView.UIDispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.BeginInvoke(new Action(RefreshPatched));
            }
            else
            {
                RefreshPatched();
            }
        }

        private void PatchVisualTree(DependencyObject root)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var current = stack.Pop();
                var textBlock = current as TextBlock;
                if (textBlock != null)
                {
                    TryPatch(textBlock);
                }

                int count = VisualTreeHelper.GetChildrenCount(current);
                for (int i = 0; i < count; i++)
                {
                    stack.Push(VisualTreeHelper.GetChild(current, i));
                }
            }
        }

        private void TryPatch(TextBlock textBlock)
        {
            var expression = BindingOperations.GetBindingExpression(textBlock, TextBlock.TextProperty);
            if (expression == null || expression.ParentBinding == null)
            {
                return;
            }

            if (object.ReferenceEquals(expression.ParentBinding.Converter, converter))
            {
                Track(textBlock);
                return;
            }

            var path = expression.ParentBinding.Path == null ? null : expression.ParentBinding.Path.Path;
            if (path == null)
            {
                return;
            }

            var dataContext = textBlock.DataContext;
            if (dataContext == null)
            {
                return;
            }

            var contextTypeName = dataContext.GetType().Name;
            string newPath = null;

            // 详情列表 / 网格 / 列表视图的游戏项：DataContext 为 GamesCollectionViewEntry
            if (path == "DisplayName" && contextTypeName == "GamesCollectionViewEntry")
            {
                newPath = "Game";
            }
            // 游戏详情面板标题：DataContext 为 GameDetailsViewModel，绑定 Game.DisplayName
            else if (path == "Game.DisplayName" && contextTypeName == "GameDetailsViewModel")
            {
                newPath = "Game.Game";
            }

            if (newPath == null)
            {
                return;
            }

            var binding = new Binding(newPath);
            binding.Mode = BindingMode.OneWay;
            binding.Converter = converter;
            BindingOperations.SetBinding(textBlock, TextBlock.TextProperty, binding);
            Track(textBlock);
        }

        private void Track(TextBlock textBlock)
        {
            foreach (var reference in patchedBlocks)
            {
                if (object.ReferenceEquals(reference.Target, textBlock))
                {
                    return;
                }
            }

            patchedBlocks.Add(new WeakReference(textBlock));
        }

        private void RefreshPatched()
        {
            for (int i = patchedBlocks.Count - 1; i >= 0; i--)
            {
                var textBlock = patchedBlocks[i].Target as TextBlock;
                if (textBlock == null)
                {
                    patchedBlocks.RemoveAt(i);
                    continue;
                }

                var expression = BindingOperations.GetBindingExpression(textBlock, TextBlock.TextProperty);
                if (expression == null || expression.ParentBinding == null ||
                    !object.ReferenceEquals(expression.ParentBinding.Converter, converter))
                {
                    patchedBlocks.RemoveAt(i);
                    continue;
                }

                expression.UpdateTarget();
            }
        }

        private class AliasNameConverter : IValueConverter
        {
            private readonly GameAliasPlugin plugin;

            public AliasNameConverter(GameAliasPlugin plugin)
            {
                this.plugin = plugin;
            }

            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                var game = value as Game;
                if (game == null)
                {
                    return value;
                }

                var alias = plugin.GetAlias(game.Id);
                return string.IsNullOrEmpty(alias) ? game.Name : alias;
            }

            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                return DependencyProperty.UnsetValue;
            }
        }

        #endregion

        #region 编辑窗口注入

        private void CheckEditWindows(Application app)
        {
            var windows = new List<Window>();
            foreach (Window window in app.Windows)
            {
                windows.Add(window);
            }

            foreach (var window in windows)
            {
                if (window.GetType().Name != "GameEditWindow" || !window.IsLoaded)
                {
                    continue;
                }

                if (injectedWindows.Contains(window))
                {
                    continue;
                }

                InjectAliasField(window);
            }
        }

        private void InjectAliasField(Window window)
        {
            var textName = window.FindName("TextName") as TextBox;
            if (textName == null)
            {
                return; // 界面尚未就绪，下个周期重试
            }

            var grid = textName.Parent as Grid;
            if (grid == null)
            {
                return;
            }

            var viewModel = window.DataContext;
            if (viewModel == null)
            {
                return;
            }

            var vmType = viewModel.GetType();
            var editingGameProperty = vmType.GetProperty("EditingGame");
            if (editingGameProperty == null)
            {
                return;
            }

            var editingGame = editingGameProperty.GetValue(viewModel, null) as Game;
            if (editingGame == null)
            {
                return;
            }

            bool singleEdit = true;
            var singleProperty = vmType.GetProperty("IsSingleGameEdit");
            if (singleProperty != null)
            {
                singleEdit = (bool)singleProperty.GetValue(viewModel, null);
            }

            // 在"名称"行（第 0 行）之后插入一行，其余行整体下移
            grid.RowDefinitions.Insert(1, new RowDefinition { Height = GridLength.Auto });
            foreach (UIElement child in grid.Children)
            {
                int row = Grid.GetRow(child);
                if (row >= 1)
                {
                    Grid.SetRow(child, row + 1);
                }
            }

            var label = new TextBlock { Text = "别名" };
            Grid.SetRow(label, 1);
            Grid.SetColumn(label, 0);

            var aliasBox = new TextBox
            {
                Margin = new Thickness(3),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(aliasBox, 1);
            Grid.SetColumn(aliasBox, 2);

            if (singleEdit)
            {
                aliasBox.Text = GetAlias(editingGame.Id) ?? string.Empty;
                aliasBox.ToolTip = "仅用于游戏列表显示；下载/搜索游戏资料仍使用游戏名称。留空显示原名称，点\"确定\"保存。";
            }
            else
            {
                aliasBox.IsEnabled = false;
                aliasBox.ToolTip = "批量编辑游戏时不支持设置别名";
            }

            grid.Children.Add(label);
            grid.Children.Add(aliasBox);
            injectedWindows.Add(window);

            var gameId = editingGame.Id;
            EventHandler closedHandler = null;
            closedHandler = (s, e) =>
            {
                window.Closed -= closedHandler;
                injectedWindows.Remove(window);
                if (singleEdit && window.DialogResult == true)
                {
                    SetAlias(gameId, aliasBox.Text);
                }
            };
            window.Closed += closedHandler;
        }

        #endregion
    }
}