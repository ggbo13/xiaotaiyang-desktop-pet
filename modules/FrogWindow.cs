using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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
        readonly bool demo;
        int screen = -1;
        public bool Completed { get; private set; }

        public Stage(Run game, bool preview)
        {
            run = game;
            demo = preview;
            Ui.Setup(this);
            Title = demo ? "奶油蛙 · 试吃" : "奶油蛙 · 整理中";
            Background = Run.BackgroundFor(demo);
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
                Rect rect = demo ? SystemParameters.WorkArea : run.State.Windows[screen];
                double dpi = demo ? 1 : scale.DpiScaleX;
                Left = rect.X / dpi; Top = rect.Y / dpi;
                Width = rect.Width / dpi; Height = rect.Height / dpi;
            }
            count.Text = (demo ? "试吃  " : "已吃  ") + run.Eaten + " / " + run.Total;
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
        double deadline, saved;

        public void Start(double now, bool rest)
        {
            Resting = rest;
            Paused = false;
            Active = true;
            deadline = now + (rest ? 300 : 1500);
        }
        public int Remaining(double now)
        {
            return Active ? (int)Math.Ceiling(Math.Max(0, Paused ? saved : deadline - now)) : 0;
        }
        public void Toggle(double now)
        {
            if (!Active) return;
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

    public sealed class Companion : Window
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
        Point dragStart;
        bool dragged;
        readonly FocusClock focus = new FocusClock();
        readonly TextBlock bubbleText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold };
        readonly TextBlock timerText = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold };
        readonly StackPanel buddy = new StackPanel();
        readonly Random random = new Random();
        Border bubble;
        Button switchPage, nap, stroll, focusButton, breakButton;
        MenuItem sleepMenu, walkMenu;
        string message, timerNotice;
        double messageUntil, reactionStart = -10, lastStep, nextTurn;
        Vector velocity;
        Rect bounds;
        double Now { get { return elapsed.Elapsed.TotalSeconds; } }

        public Companion(string dataFolder, EventWaitHandle signal)
        {
            folder = Path.Combine(dataFolder, "frog-layouts");
            wake = signal;
            Ui.Setup(this);
            Title = "奶油蛙 · 桌面整理";
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Width = 354; Height = 411;
            var desktop = SystemParameters.WorkArea;
            Left = desktop.Right - Width - 16;
            Top = desktop.Bottom - Height - 12;
            var panel = new StackPanel { Margin = new Thickness(21, 17, 21, 16) };
            card = Ui.PaperBox(panel);
            card.VerticalAlignment = VerticalAlignment.Top;
            card.Margin = new Thickness(15, 14, 15, 0);
            var header = new DockPanel();
            var close = Ui.Action("×", (s, e) => Close());
            close.ToolTip = "退出奶油蛙";
            close.FontSize = 20; close.Width = close.Height = 30;
            close.Padding = new Thickness(0);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            switchPage = Ui.Action("陪伴  ›", (s,e) => Page(!buddy.IsVisible));
            switchPage.Height = 30;
            switchPage.Margin = new Thickness(0,0,8,0);
            DockPanel.SetDock(switchPage, Dock.Right);
            header.Children.Add(switchPage);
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
            var start = Ui.Action("开始吃图标", (s, e) => Start(false), true);
            start.Height = 45; start.FontSize = 16; start.Margin = new Thickness(0, 12, 0, 6);
            panel.Children.Add(start);
            var tryIt = Ui.Action("先试吃", (s, e) => Start(true));
            tryIt.ToolTip = "用 12 个示例图标试一圈，不改桌面";
            restore = Ui.Action("恢复上次布局", (s, e) => Restore());
            restore.ToolTip = "恢复最近一次整理前的位置";
            restore.Background = tryIt.Background = Art.Ink(Ui.Paper);
            panel.Children.Add(Pair(tryIt, restore));
            var root = new Grid();
            root.Children.Add(card);
            frog.Width = frog.Height = 124;
            frog.VerticalAlignment = VerticalAlignment.Bottom;
            frog.Cursor = Cursors.Hand;
            frog.ToolTip = "单击展开或收起，按住拖动，右键互动";
            frog.MouseLeftButtonDown += (s, e) => { dragged = false; dragStart = PointToScreen(e.GetPosition(this)); frog.CaptureMouse(); };
            frog.MouseMove += (s, e) => {
                if (!frog.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                if ((PointToScreen(e.GetPosition(this)) - dragStart).Length < 5) return;
                dragged = true;
                Walk(false);
                frog.ReleaseMouseCapture();
                if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
                KeepVisible();
            };
            frog.MouseLeftButtonUp += (s, e) => {
                frog.ReleaseMouseCapture();
                if (!dragged)
                {
                    if (frog.Sleeping) Sleep(false);
                    Expand(!card.IsVisible);
                }
            };
            var exit = new MenuItem { Header = "退出奶油蛙" };
            exit.Click += (s, e) => Close();
            frog.ContextMenu = new ContextMenu();
            BuildBuddy(panel, root);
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
                frog.Seconds = Now;
                frog.ReactionAge = Now - reactionStart;
                UpdateBuddy();
                frog.Excited = frog.IsMouseOver ? .5 : 0;
                frog.InvalidateVisual();
            };
            Loaded += (s, e) => clock.Start();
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
            Menu("专注与休息…", () => Page(true));
            Menu("整理桌面…", () => Page(false));
            var pin = Menu("保持置顶", () => Topmost = !Topmost);
            pin.IsCheckable = pin.IsChecked = true;
            frog.ContextMenu.Items.Add(new Separator());
        }

        MenuItem Menu(string title, Action action)
        {
            var item = new MenuItem { Header = title };
            item.Click += (s,e) => action();
            frog.ContextMenu.Items.Add(item);
            return item;
        }

        void Page(bool showBuddy)
        {
            var panel = (StackPanel)card.Child;
            for (int i = 1; i < panel.Children.Count; i++)
            {
                var child = panel.Children[i];
                bool visible = child == buddy ? showBuddy : !showBuddy;
                child.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
            switchPage.Content = showBuddy ? "‹  整理" : "陪伴  ›";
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
            bounds = WorkArea();
            nextTurn = lastStep = Now;
            Say("出门啦！点我就停。", 2.5);
            Expand(false);
        }

        void Step(double now)
        {
            double dt = Math.Min(.1, now - lastStep);
            lastStep = now;
            if (frog.IsMouseOver || frog.IsMouseCaptured || frog.ContextMenu.IsOpen) return;
            if (now >= nextTurn)
            {
                double angle = .25 + random.NextDouble() * .65;
                velocity = new Vector(Math.Cos(angle) * (random.Next(2) == 0 ? -1 : 1),
                    Math.Sin(angle) * (random.Next(2) == 0 ? -1 : 1)) * 105;
                nextTurn = now + 3 + random.NextDouble() * 4;
                bounds = WorkArea();
            }
            // 只在当前屏幕工作区内反弹，给展开面板和任务栏都留出空间。
            double x = Left + dt * velocity.X, y = Top + dt * velocity.Y;
            if (x < bounds.Left || x > bounds.Right - Width) velocity.X *= -1;
            if (y < bounds.Top || y > bounds.Bottom - Height) velocity.Y *= -1;
            Left = Math.Max(bounds.Left, Math.Min(x, bounds.Right - Width));
            Top = Math.Max(bounds.Top, Math.Min(y, bounds.Bottom - Height));
            frog.Direction = Math.Sign(velocity.X);
        }

        void UpdateBuddy()
        {
            double now = Now;
            if (frog.Walking) Step(now);
            if (focus.FinishIfDue(now))
            {
                Sleep(false);
                timerNotice = focus.Resting ? "休息结束，可以继续啦！" : "专注完成，起来活动一下吧！";
                Say(timerNotice, 15);
                if (card.IsVisible && !buddy.IsVisible) Notice(timerNotice);
            }
            string label = now < messageUntil ? message : null;
            if (focus.Active)
            {
                int seconds = focus.Remaining(now);
                string title = focus.Paused ? "已暂停" : focus.Resting ? "休息" : "专注";
                label = label ?? string.Format("{0}   {1:00}:{2:00}", title, seconds / 60, seconds % 60);
            }
            timerText.Text = label ?? "专注计时";
            focusButton.Content = focus.Active ? (focus.Paused ? "继续" : "暂停") : "专注 25 分钟";
            breakButton.Content = focus.Active ? "结束计时" : "休息 5 分钟";
            bubbleText.Text = label;
            bubble.Visibility = label != null && !card.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        Rect WorkArea()
        {
            var rect = SystemParameters.WorkArea;
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
                var scale = VisualTreeHelper.GetDpi(this);
                rect = new Rect(area.X / scale.DpiScaleX, area.Y / scale.DpiScaleY,
                    area.Width / scale.DpiScaleX, area.Height / scale.DpiScaleY);
            }
            return rect;
        }

        void KeepVisible()
        {
            Rect rect = WorkArea();
            Left = Math.Max(rect.Left - 8, Math.Min(Left, rect.Right - Width + 8));
            Top = Math.Max(rect.Top - 6, Math.Min(Top, rect.Bottom - Height));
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

        void Start(bool demo)
        {
            if (stage != null) return;
            Sleep(false);
            try
            {
                Rect work = SystemParameters.WorkArea;
                Layout layout = demo ? Run.Sample((int)work.Width, (int)work.Height) : Desktop.Read();
                var target = layout.Sorted(byKind);
                stage = new Stage(new Run(layout, target), demo);
                stage.Closed += (sender, e) => {
                    bool finished = stage.Completed;
                    stage = null;
                    if (!clock.IsEnabled) return;
                    Show();
                    if (!finished) Notice("已取消，桌面布局没有改变。");
                    else if (demo) Notice("试吃完成，桌面没有改变。\n点「开始吃图标」就能正式整理。");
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
