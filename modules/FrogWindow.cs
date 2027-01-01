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
            frog.ToolTip = "单击展开或收起，按住拖动，右键退出";
            frog.MouseLeftButtonDown += (s, e) => { dragged = false; dragStart = PointToScreen(e.GetPosition(this)); frog.CaptureMouse(); };
            frog.MouseMove += (s, e) => {
                if (!frog.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                if ((PointToScreen(e.GetPosition(this)) - dragStart).Length < 5) return;
                dragged = true;
                frog.ReleaseMouseCapture();
                if (Mouse.LeftButton == MouseButtonState.Pressed) DragMove();
                KeepVisible();
            };
            frog.MouseLeftButtonUp += (s, e) => {
                frog.ReleaseMouseCapture();
                if (!dragged) card.Visibility = card.IsVisible ? Visibility.Collapsed : Visibility.Visible;
            };
            var exit = new MenuItem { Header = "退出奶油蛙" };
            exit.Click += (s, e) => Close();
            frog.ContextMenu = new ContextMenu();
            frog.ContextMenu.Items.Add(exit);
            root.Children.Add(frog);
            Content = root;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) card.Visibility = Visibility.Collapsed; };
            clock.Interval = TimeSpan.FromMilliseconds(65);
            clock.Tick += (s, e) => {
                if (wake != null && wake.WaitOne(0))
                {
                    if (stage != null) stage.Activate();
                    else { card.Visibility = Visibility.Visible; KeepVisible(); Activate(); }
                }
                if (!IsVisible) return;
                frog.Seconds = elapsed.Elapsed.TotalSeconds;
                frog.Excited = frog.IsMouseOver ? .5 : 0;
                frog.InvalidateVisual();
            };
            Loaded += (s, e) => clock.Start();
            Closed += (s, e) => { clock.Stop(); if (stage != null) stage.Close(); };
        }

        void KeepVisible()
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
