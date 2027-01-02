using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SunFrog
{
    static class Ui
    {
        public const string Green = "176650", Dark = "203E35", Soft = "E8F1E7", Paper = "FFFEF5";

        static readonly ControlTemplate buttonShape = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
  <Border Name='Body' CornerRadius='11' Padding='{TemplateBinding Padding}' Background='{TemplateBinding Background}'>
    <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/>
  </Border>
  <ControlTemplate.Triggers>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Body' Property='Opacity' Value='0.78'/></Trigger>
    <Trigger Property='IsPressed' Value='True'><Setter TargetName='Body' Property='Opacity' Value='0.6'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Body' Property='Opacity' Value='0.4'/></Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");

        public static Button Action(string title, RoutedEventHandler handler, bool primary = false)
        {
            var b = new Button { Content = title, Template = buttonShape, Cursor = Cursors.Hand,
                FontSize = 14, FontWeight = FontWeights.SemiBold, Padding = new Thickness(10, 0, 10, 0),
                Height = 35, Foreground = Art.Ink(primary ? "FFFFFF" : Green),
                Background = Art.Ink(primary ? Green : Soft) };
            b.Click += handler;
            return b;
        }

        public static Border PaperBox(UIElement content)
        {
            return new Border { Child = content, Background = Art.Ink(Paper), CornerRadius = new CornerRadius(21),
                Effect = new DropShadowEffect { ShadowDepth = 4, BlurRadius = 17, Opacity = .22, Color = Colors.Black } };
        }

        public static void Setup(Window w)
        {
            w.WindowStyle = WindowStyle.None;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = false;
            w.Topmost = true;
            w.FontFamily = new FontFamily("Microsoft YaHei UI");
            w.Foreground = Art.Ink(Dark);
            w.UseLayoutRounding = true;
            w.WindowStartupLocation = WindowStartupLocation.Manual;
        }
    }

    public sealed class Stage : Window
    {
        readonly Run run;
        readonly Border toolbar;
        readonly TextBlock count;
        readonly Button pause, speed;
        readonly Stopwatch timer = new Stopwatch();
        readonly DispatcherTimer frame = new DispatcherTimer(DispatcherPriority.Render);
        int screen = -1;
        public bool Completed { get; private set; }

        public Stage(Run game, Brush background)
        {
            run = game;
            Ui.Setup(this);
            Title = "奶油蛙 · 整理中";
            Background = background;
            var canvas = new Grid { Background = Art.Ink("31072928"), ClipToBounds = true };
            canvas.Children.Add(run);
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 9, 10, 9) };
            count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 15,
                FontWeight = FontWeights.Bold, Margin = new Thickness(3, 0, 15, 0) };
            bar.Children.Add(count);
            pause = Ui.Action("暂停", (s, e) => Toggle(), true);
            pause.ToolTip = "空格键暂停或继续";
            speed = Ui.Action("1×", (s, e) => {
                run.Speed = run.Speed == 1 ? 2 : run.Speed == 2 ? 4 : 1;
                speed.Content = run.Speed + "×";
            });
            speed.ToolTip = "切换速度";
            var cancel = Ui.Action("取消  Esc", (s, e) => Close());
            foreach (var button in new[] { pause, speed, cancel })
            {
                button.Margin = new Thickness(3, 0, 3, 0);
                bar.Children.Add(button);
            }
            toolbar = Ui.PaperBox(bar);
            toolbar.Margin = new Thickness(16);
            toolbar.HorizontalAlignment = HorizontalAlignment.Right;
            toolbar.VerticalAlignment = VerticalAlignment.Top;
            canvas.Children.Add(toolbar);
            Content = canvas;
            PreviewKeyDown += (s, e) => {
                if (e.Key == Key.Escape) { e.Handled = true; Close(); }
                else if (e.Key == Key.Space) { e.Handled = true; if (!e.IsRepeat) Toggle(); }
            };
            frame.Interval = TimeSpan.FromMilliseconds(16);
            frame.Tick += (s, e) => {
                double dt = timer.Elapsed.TotalSeconds;
                timer.Restart();
                if (run.Paused) return;
                run.Advance(dt);
                if (run.Done) { Completed = true; Close(); return; }
                Refresh();
            };
            SourceInitialized += (s, e) => Refresh();
            Loaded += (s, e) => { timer.Start(); frame.Start(); };
            Closed += (s, e) => { frame.Stop(); timer.Stop(); };
        }

        void Toggle()
        {
            run.Paused = !run.Paused;
            pause.Content = run.Paused ? "继续" : "暂停";
        }

        void Refresh()
        {
            if (screen != run.Screen)
            {
                screen = run.Screen;
                var scale = VisualTreeHelper.GetDpi(this);
                Rect rect = run.State.Windows[screen];
                Left = rect.X / scale.DpiScaleX; Top = rect.Y / scale.DpiScaleY;
                Width = rect.Width / scale.DpiScaleX; Height = rect.Height / scale.DpiScaleY;
            }
            count.Text = "已吃  " + run.Eaten + " / " + run.Total;
            double x = run.Head.X / run.State.Areas[screen].Width;
            double y = run.Head.Y / run.State.Areas[screen].Height;
            if (run.ShowingGrid) toolbar.HorizontalAlignment = HorizontalAlignment.Right;
            else if (!toolbar.IsMouseOver && y < .23)
            {
                if (x > .58) toolbar.HorizontalAlignment = HorizontalAlignment.Left;
                if (x < .42) toolbar.HorizontalAlignment = HorizontalAlignment.Right;
            }
            run.InvalidateVisual();
        }
    }

    // 按实际经过的时间计算剩余秒数，窗口收起、整理图标时也继续计时。
    public sealed class FocusClock
    {
        public bool Paused { get; private set; }
        public bool Active { get; private set; }
        public bool Resting { get; private set; }
        public bool Custom { get; private set; }
        public int Duration { get; private set; }
        public string Title { get; private set; }
        public const int MaxSeconds = 7 * 24 * 3600;
        double deadline, saved;

        public void Start(double now, bool rest)
        {
            StartCountdown(now, rest ? 300 : 1500, rest ? "休息" : "专注");
            Custom = false;
            Resting = rest;
        }

        public void StartCountdown(double now, int seconds, string title)
        {
            if (Active) throw new InvalidOperationException("请先结束当前计时。");
            if (seconds < 1 || seconds > MaxSeconds) throw new ArgumentOutOfRangeException("seconds");
            Title = string.IsNullOrWhiteSpace(title) ? "倒计时" : title.Trim();
            Duration = seconds;
            Resting = false;
            Custom = true;
            Paused = false;
            Active = true;
            deadline = now + seconds;
        }

        public void AddMinute(double now)
        {
            if (!Active || Duration > MaxSeconds - 60 || Remaining(now) == 0) return;
            if (Paused) saved += 60;
            else deadline += 60;
            Duration += 60;
        }

        public string Readout(double now)
        {
            int seconds = Remaining(now);
            return (seconds >= 3600 ? (seconds / 3600).ToString("00") + ":" : "") +
                (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00");
        }
        public int Remaining(double now)
        {
            return Active ? (int)Math.Ceiling(Math.Max(0, Paused ? saved : deadline - now)) : 0;
        }
        public void Toggle(double now)
        {
            if (!Active || Remaining(now) == 0) return;
            if (Paused) deadline = now + saved;
            else saved = Math.Max(0, deadline - now);
            Paused = !Paused;
        }
        public void Stop() { Active = Paused = false; }
        public bool FinishIfDue(double now)
        {
            if (!Active || Paused || now < deadline) return false;
            Stop();
            return true;
        }
    }

    public sealed partial class Companion : Window
    {
        readonly DispatcherTimer clock = new DispatcherTimer();
        readonly Stopwatch elapsed = Stopwatch.StartNew();
        readonly Mascot frog = new Mascot();
        readonly TextBlock status;
        readonly Button name, kind, restore;
        readonly Border card;
        readonly string folder;
        readonly EventWaitHandle wake;
        bool byKind;
        Stage stage;
        Point dragStart, dragOrigin, center;
        readonly TranslateTransform frogOffset = new TranslateTransform();
        readonly TranslateTransform bubbleOffset = new TranslateTransform();
        readonly Queue<Point> route = new Queue<Point>();
        WalkMap map;
        bool crossNext, reopenPanel;
        bool dragged;
        readonly FocusClock focus = new FocusClock();
        readonly TextBlock bubbleText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold };
        readonly TextBlock timerText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold };
        readonly StackPanel buddy = new StackPanel();
        readonly Random random = new Random();
        Border bubble;
        Button nap, stroll, focusButton, breakButton;
        MenuItem sleepMenu, walkMenu;
        string message, timerNotice;
        double messageUntil, reactionStart = -10, lastStep, nextDisplayCheck;
        double Now { get { return elapsed.Elapsed.TotalSeconds; } }

        public Companion(string dataFolder, EventWaitHandle signal)
        {
            folder = Path.Combine(dataFolder, "frog-layouts");
            wake = signal;
            Ui.Setup(this);
            Title = "奶油蛙 · 桌面整理";
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Width = 374; Height = 430;
            var desktop = SystemParameters.WorkArea;
            Left = desktop.Right - Width - 16;
            Top = desktop.Bottom - Height - 12;
            center = new Point(Left + Width / 2, Top + Height - WalkMap.Radius);
            var panel = new StackPanel { Margin = new Thickness(21, 17, 21, 16) };
            card = Ui.PaperBox(panel);
            card.VerticalAlignment = VerticalAlignment.Top;
            card.Margin = new Thickness(15, 14, 15, 14);
            var header = new DockPanel();
            var close = Ui.Action("×", (s, e) => Close());
            close.ToolTip = "退出奶油蛙";
            close.FontSize = 20; close.Width = close.Height = 30;
            close.Padding = new Thickness(0);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            BuildTabs(header);
            header.Children.Add(new TextBlock { Text = "奶油蛙", FontSize = 21, FontWeight = FontWeights.Bold });
            panel.Children.Add(header);
            status = new TextBlock { Text = "吃完图标，按你选的顺序排好。\n只调整位置，文件都在原处。", FontSize = 13,
                Foreground = Art.Ink("48685C"), TextWrapping = TextWrapping.Wrap, LineHeight = 20,
                Height = 43, Margin = new Thickness(0, 7, 0, 12) };
            panel.Children.Add(status);
            name = Ui.Action("按名称", (s, e) => SelectSort(false));
            kind = Ui.Action("按类型", (s, e) => SelectSort(true));
            SelectSort(false);
            panel.Children.Add(Pair(name, kind));
            var start = Ui.Action("开始吃图标", (s, e) => Start(), true);
            start.Height = 45; start.FontSize = 16; start.Margin = new Thickness(0, 12, 0, 6);
            panel.Children.Add(start);
            restore = Ui.Action("恢复上次布局", (s, e) => Restore());
            restore.ToolTip = "恢复最近一次整理前的位置";
            restore.Background = Art.Ink(Ui.Paper);
            panel.Children.Add(restore);
            var root = new Grid();
            root.Children.Add(card);
            frog.Width = frog.Height = WalkMap.Radius * 2;
            frog.RenderTransform = frogOffset;
            frog.VerticalAlignment = VerticalAlignment.Bottom;
            frog.Cursor = Cursors.Hand;
            frog.ToolTip = "单击展开或收起，按住拖动，右键互动";
            frog.MouseLeftButtonDown += (s, e) => {
                dragged = false;
                dragOrigin = center;
                dragStart = PointToScreen(e.GetPosition(this));
                frog.CaptureMouse();
            };
            frog.MouseMove += (s, e) => {
                if (!frog.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                var delta = PointToScreen(e.GetPosition(this)) - dragStart;
                if (!dragged && delta.Length < 5) return;
                if (!dragged)
                {
                    dragged = true;
                    reopenPanel = card.IsVisible;
                    Walk(false);
                    Expand(false);
                }
                var scale = VisualTreeHelper.GetDpi(this);
                MovePetTo(dragOrigin + new Vector(delta.X / scale.DpiScaleX, delta.Y / scale.DpiScaleY));
            };
            frog.MouseLeftButtonUp += (s, e) => {
                frog.ReleaseMouseCapture();
                if (dragged)
                {
                    RememberPosition();
                    if (reopenPanel) Expand(true);
                }
                else
                {
                    if (frog.Sleeping) Sleep(false);
                    Expand(!card.IsVisible);
                }
            };
            var exit = new MenuItem { Header = "退出奶油蛙" };
            exit.Click += (s, e) => Close();
            frog.ContextMenu = new ContextMenu();
            BuildBuddy(panel, root);
            BuildTools(panel, dataFolder);
            frog.ContextMenu.Items.Add(exit);
            root.Children.Add(frog);
            Content = root;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Expand(false); };
            clock.Interval = TimeSpan.FromMilliseconds(65);
            clock.Tick += (s, e) => {
                if (wake != null && wake.WaitOne(0))
                {
                    if (stage != null) stage.Activate();
                    else { Expand(true); KeepVisible(); Activate(); }
                }
                if (!IsVisible) return;
                if (Now >= nextDisplayCheck && !frog.IsMouseCaptured) CheckDisplays();
                frog.Seconds = Now;
                frog.ReactionAge = Now - reactionStart;
                UpdateBuddy();
                frog.Excited = frog.IsMouseOver ? .5 : 0;
                frog.InvalidateVisual();
            };
            Loaded += (s, e) => { KeepVisible(); clock.Start(); };
            Closed += (s, e) => { clock.Stop(); if (stage != null) stage.Close(); };
        }

        void BuildBuddy(StackPanel panel, Grid root)
        {
            buddy.Visibility = Visibility.Collapsed;
            buddy.Margin = new Thickness(0,14,0,0);
            buddy.Children.Add(Pair(Ui.Action("摸摸", (s,e) => React(false)), Ui.Action("喂草莓", (s,e) => React(true))));
            nap = Ui.Action("打个盹", (s,e) => Sleep(!frog.Sleeping));
            stroll = Ui.Action("自由散步", (s,e) => Walk(!frog.Walking));
            var activity = Pair(nap, stroll);
            activity.Margin = new Thickness(0,8,0,14);
            buddy.Children.Add(activity);
            timerText.Margin = new Thickness(1, 0, 0, 8);
            timerText.Text = "专注计时";
            buddy.Children.Add(timerText);
            focusButton = Ui.Action("专注 25 分钟", (s,e) => {
                messageUntil = 0;
                if (focus.Active) focus.Toggle(Now);
                else focus.Start(Now, false);
                UpdateBuddy();
            }, true);
            breakButton = Ui.Action("休息 5 分钟", (s,e) => {
                messageUntil = 0;
                if (focus.Active) focus.Stop();
                else focus.Start(Now, true);
                UpdateBuddy();
            });
            buddy.Children.Add(Pair(focusButton, breakButton));
            var fold = Ui.Action("收起面板", (s,e) => Expand(false));
            fold.Background = Art.Ink(Ui.Paper);
            fold.Margin = new Thickness(0,4,0,0);
            buddy.Children.Add(fold);
            panel.Children.Add(buddy);
            bubble = Ui.PaperBox(bubbleText);
            bubble.RenderTransform = bubbleOffset;
            bubble.HorizontalAlignment = HorizontalAlignment.Center;
            bubble.VerticalAlignment = VerticalAlignment.Bottom;
            bubble.Padding = new Thickness(15,7,15,7);
            bubble.Margin = new Thickness(0,0,0,131);
            bubble.Visibility = Visibility.Collapsed;
            root.Children.Add(bubble);
            Menu("摸摸", () => React(false));
            Menu("喂草莓", () => React(true));
            sleepMenu = Menu("打个盹", () => Sleep(!frog.Sleeping));
            walkMenu = Menu("自由散步", () => Walk(!frog.Walking));
            frog.ContextMenu.Items.Add(new Separator());
            Menu("专注与休息…", () => Page(buddy));
            Menu("整理桌面…", () => Page(null));
        }

        MenuItem Menu(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (s,e) => action();
            frog.ContextMenu.Items.Add(item);
            return item;
        }

        void Page(StackPanel page)
        {
            var panel = (StackPanel)card.Child;
            for (int i = 1; i < panel.Children.Count; i++)
            {
                var child = panel.Children[i];
                bool isPage = child == buddy || child == timerPage || child == settingsPage;
                bool visible = isPage ? child == page : page == null;
                child.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
            MarkTab(page);
            if (page == settingsPage) ReadStartup();
            Expand(true);
        }

        void Expand(bool open)
        {
            if (open)
            {
                Walk(false);
                if (message != timerNotice) messageUntil = 0;
            }
            card.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (map != null) PositionPanel();
            UpdateBuddy();
        }

        void Say(string text, double seconds)
        {
            message = text;
            messageUntil = Now + seconds;
        }

        void React(bool feed)
        {
            Sleep(false);
            frog.Feeding = feed;
            reactionStart = Now;
            Say(feed ? "草莓好甜，再来一颗？" : "咕呱，好舒服呀！", 2.5);
            Expand(false);
        }

        void Sleep(bool asleep)
        {
            Walk(false);
            frog.Sleeping = asleep;
            reactionStart = -10;
            nap.Content = sleepMenu.Header = asleep ? "叫醒" : "打个盹";
            if (asleep)
            {
                Say("眯一会儿，点我叫醒。", 3);
                Expand(false);
            }
            else messageUntil = 0;
        }

        void Walk(bool enabled)
        {
            if (frog.Walking == enabled) return;
            frog.Walking = enabled;
            stroll.Content = walkMenu.Header = enabled ? "停下散步" : "自由散步";
            clock.Interval = TimeSpan.FromMilliseconds(enabled ? 28 : 65);
            if (!enabled) return;
            frog.Sleeping = false;
            nap.Content = sleepMenu.Header = "打个盹";
            KeepVisible();
            route.Clear();
            crossNext = true;
            lastStep = Now;
            Say("出门啦！点我就停。", 2.5);
            Expand(false);
        }

        void Step(double now)
        {
            double dt = Math.Min(.1, now - lastStep);
            lastStep = now;
            if (frog.IsMouseOver || frog.IsMouseCaptured || frog.ContextMenu.IsOpen) return;
            if (route.Count == 0)
            {
                foreach (Point p in map.Route(center, crossNext, random)) route.Enqueue(p);
                crossNext = !crossNext;
            }
            Vector delta = route.Peek() - center;
            double distance = delta.Length, step = dt * 165;
            frog.Direction = Math.Sign(delta.X);
            MovePetTo(distance <= step ? route.Dequeue() : center + delta * (step / distance));
        }

        void UpdateBuddy()
        {
            double now = Now;
            if (frog.Walking) Step(now);
            CheckAlerts(now);
            string label = now < messageUntil ? message : null;
            if (focus.Active)
            {
                string title = focus.Paused ? "已暂停" : focus.Title;
                label = label ?? title + "   " + focus.Readout(now);
            }
            RefreshTimer(now);
            timerText.Text = label ?? "专注计时";
            focusButton.Content = focus.Active ? (focus.Paused ? "继续" : "暂停") : "专注 25 分钟";
            breakButton.Content = focus.Active ? "结束计时" : "休息 5 分钟";
            bubbleText.Text = label;
            bool showAlert = label != null && label == timerNotice && !buddy.IsVisible;
            bubble.Visibility = label != null && (!card.IsVisible || showAlert) ? Visibility.Visible : Visibility.Collapsed;
        }

        void CheckDisplays()
        {
            nextDisplayCheck = Now + 2;
            var current = WalkMap.Read(VisualTreeHelper.GetDpi(this));
            if (current.SameAs(map)) return;
            map = current;
            route.Clear();
            crossNext = true;
            MovePetTo(center);
        }

        void KeepVisible()
        {
            CheckDisplays();
            MovePetTo(center);
        }

        public void MovePetTo(Point target)
        {
            if (map == null) map = WalkMap.Read(VisualTreeHelper.GetDpi(this));
            center = map.Constrain(target);
            PositionPanel();
        }

        void PositionPanel()
        {
            // 以小蛙中心为锚点，透明窗口和面板向屏幕内侧让位。
            Rect area = map.WorkArea(center);
            double r = WalkMap.Radius;
            double left = Math.Max(area.Left, Math.Min(center.X - Width / 2, area.Right - Width));
            if (!card.IsVisible)
            {
                // 行走和拖动时固定小蛙在窗口内的相对位置，避免跨屏瞬间窗口与绘制分两帧跳动。
                Left = center.X - Width / 2;
                Top = center.Y - Height / 2;
                frogOffset.X = 0;
                frog.VerticalAlignment = VerticalAlignment.Center;
                bubbleOffset.X = left - Left;
                bool below = center.Y - area.Top < 125;
                bubble.VerticalAlignment = below ? VerticalAlignment.Top : VerticalAlignment.Bottom;
                double gap = Height / 2 + r + 7;
                bubble.Margin = below ? new Thickness(0,gap,0,0) : new Thickness(0,0,0,gap);
                return;
            }
            Left = Math.Max(center.X - Width + r, Math.Min(left, center.X - r));
            frogOffset.X = center.X - Left - Width / 2;
            bool panelBelow = center.Y - area.Top < Math.Min(area.Height / 2, Height - r);
            Top = center.Y - (panelBelow ? r : Height - r);
            frog.VerticalAlignment = panelBelow ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            card.VerticalAlignment = panelBelow ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            bubbleOffset.X = 0;
            bubble.VerticalAlignment = panelBelow ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            bubble.Margin = panelBelow ? new Thickness(0,121,0,0) : new Thickness(0,0,0,121);
        }

        static Grid Pair(Button a, Button b)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition());
            a.Margin = new Thickness(0, 0, 4, 0);
            b.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(b, 1);
            row.Children.Add(a); row.Children.Add(b);
            return row;
        }

        void SelectSort(bool type)
        {
            byKind = type;
            name.Content = type ? "按名称" : "✓  按名称";
            kind.Content = type ? "✓  按类型" : "按类型";
            name.Background = Art.Ink(type ? Ui.Soft : "FFE290");
            kind.Background = Art.Ink(type ? "FFE290" : Ui.Soft);
            name.Foreground = Art.Ink(type ? Ui.Green : "5B401B");
            kind.Foreground = Art.Ink(type ? "5B401B" : Ui.Green);
        }

        void Notice(string message)
        {
            status.Text = message;
            status.ToolTip = message;
        }

        void Error(Exception ex)
        {
            if (ex is InvalidOperationException) Notice(ex.Message);
            else if (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
                Notice("无法读写布局备份，请检查数据目录。");
            else Notice("资源管理器没有响应，请刷新桌面后重试。");
        }

        async void Commit(Layout original, Dictionary<string, Pixel> target, bool saving)
        {
            card.IsEnabled = false;
            try
            {
                if (!Desktop.Apply(original, target, saving ? folder : null))
                {
                    Notice(saving ? "吃饱啦，图标本来就排好了。" : "已经是上次的布局啦。");
                    return;
                }
                Notice("正在核对图标位置…");
                await System.Threading.Tasks.Task.Delay(450);
                using (var check = new Desktop(false))
                {
                    if (check.State.Matches(target))
                        Notice(saving ? "吃完 " + original.Tiles.Length + " 个图标，已按" + (byKind ? "类型" : "名称") + "排好。\n需要时可以恢复上次布局。" : "已恢复上次整理前的位置。");
                    else Notice("Windows 调整了部分位置，请查看桌面。\n原布局备份仍然保留。");
                }
            }
            catch (Exception ex) { Error(ex); }
            finally { card.IsEnabled = true; }
        }

        void Restore()
        {
            try
            {
                Layout current;
                using (var desktop = new Desktop(false)) current = desktop.State;
                Commit(current, current.Previous(folder), false);
            }
            catch (Exception ex) { Error(ex); }
        }

        void Start()
        {
            if (stage != null) return;
            Sleep(false);
            try
            {
                Layout layout = Desktop.Read();
                var target = layout.Sorted(byKind);
                stage = new Stage(new Run(layout, target), Run.DesktopBackground());
                stage.Closed += (sender, e) => {
                    bool finished = stage.Completed;
                    stage = null;
                    if (!clock.IsEnabled) return;
                    Show();
                    if (!finished) Notice("已取消，桌面布局没有改变。");
                    else Commit(layout, target, true);
                };
                Hide();
                stage.Show();
                stage.Activate();
            }
            catch (Exception ex)
            {
                if (stage != null) stage.Close();
                Show();
                Error(ex);
            }
        }
    }
}
