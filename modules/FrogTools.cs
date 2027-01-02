using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Input;

namespace SunFrog
{
    // 独立保存小蛙的偏好，计时事项和正在运行的任务只保留到退出。
    public sealed class FrogPreferences
    {
        public bool Unpinned { get; set; }
        public bool Chime { get; set; }
        public int WaterMinutes { get; set; }
        public int StretchMinutes { get; set; }
        public bool Moved { get; set; }
        public double CenterX { get; set; }
        public double CenterY { get; set; }

        public static FrogPreferences Load(string path)
        {
            if (!File.Exists(path)) return new FrogPreferences();
            using (var input = File.OpenRead(path))
            {
                var json = new DataContractJsonSerializer(typeof(FrogPreferences));
                return (FrogPreferences)json.ReadObject(input) ?? new FrogPreferences();
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string staging = path + ".new";
            using (var output = File.Create(staging))
            {
                new DataContractJsonSerializer(typeof(FrogPreferences)).WriteObject(output, this);
                output.Flush(true);
            }
            if (File.Exists(path)) File.Replace(staging, path, null);
            else File.Move(staging, path);
        }
    }

    public sealed class IntervalReminder
    {
        double period, next;
        public void Set(int minutes, double now)
        {
            period = minutes * 60.0;
            next = now + period;
        }

        public bool Due(double now)
        {
            if (period <= 0 || now < next) return false;
            // 电脑休眠或动画暂停很久后，只提醒一次。
            next = now + period;
            return true;
        }
    }

    public sealed partial class Companion
    {
        static readonly ControlTemplate switchShape = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='CheckBox'>
  <Grid Background='Transparent' Name='Row'>
    <ContentPresenter VerticalAlignment='Center'/>
    <Border Name='Track' Width='42' Height='23' Background='#B2C8BE' CornerRadius='12' HorizontalAlignment='Right'>
      <Ellipse Name='Thumb' Width='17' Height='17' Margin='3' Fill='White' HorizontalAlignment='Left'/>
    </Border>
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsChecked' Value='True'>
      <Setter TargetName='Track' Property='Background' Value='#176650'/>
      <Setter TargetName='Thumb' Property='HorizontalAlignment' Value='Right'/>
    </Trigger>
    <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Track' Property='Opacity' Value='0.8'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Row' Property='Opacity' Value='0.5'/></Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>");
        readonly StackPanel timerPage = new StackPanel { Visibility = Visibility.Collapsed };
        readonly StackPanel settingsPage = new StackPanel { Visibility = Visibility.Collapsed };
        readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        readonly StackPanel timerEdit = new StackPanel();
        readonly StackPanel timerRunning = new StackPanel { Visibility = Visibility.Collapsed };
        readonly TextBox[] fields = new TextBox[3];
        readonly TextBox subject = new TextBox { MaxLength = 12, Width = 220, Height = 30 };
        readonly TextBlock timerError = new TextBlock { Foreground = Art.Ink("AC3F26"), FontSize = 12, Height = 20 };
        readonly TextBlock remaining = new TextBlock();
        readonly TextBlock currentTitle = new TextBlock();
        readonly ScaleTransform progress = new ScaleTransform();
        readonly IntervalReminder water = new IntervalReminder();
        readonly IntervalReminder stretch = new IntervalReminder();
        readonly CheckBox auto = new CheckBox();
        readonly CheckBox pin = new CheckBox();
        MenuItem autoItem, pinItem;
        Func<bool> readLogin;
        Action<bool> writeLogin;
        Button toggleTimer, extendTimer;
        string preferencesFile;
        FrogPreferences prefs;

        void BuildTabs(DockPanel header)
        {
            string[] names = { "整理", "陪伴", "计时", "设置" };
            StackPanel[] pages = { null, buddy, timerPage, settingsPage };
            for (int i = 0; i < pages.Length; i++)
            {
                var page = pages[i];
                var tab = Ui.Action(names[i], (s,e) => Page(page));
                tab.Tag = page;
                tab.Padding = new Thickness(0);
                tab.FontSize = 13;
                tab.Width = 46;
                tab.Height = 30;
                tabs.Children.Add(tab);
            }
            MarkTab(null);
            tabs.Margin = new Thickness(0,0,5,0);
            DockPanel.SetDock(tabs, Dock.Right);
            header.Children.Add(tabs);
        }

        void MarkTab(StackPanel page)
        {
            foreach (Button tab in tabs.Children)
            {
                bool selected = tab.Tag == page;
                tab.Background = selected ? Art.Ink(Ui.Soft) : Brushes.Transparent;
                tab.Foreground = Art.Ink(selected ? Ui.Green : "53695F");
                tab.FontWeight = selected ? FontWeights.Bold : FontWeights.Normal;
            }
        }

        void BuildTools(StackPanel panel, string dataFolder)
        {
            preferencesFile = Path.Combine(dataFolder, "frog-settings.json");
            try { prefs = FrogPreferences.Load(preferencesFile); }
            catch (Exception)
            {
                prefs = new FrogPreferences();
                preferencesFile = null;
                Notice("设置文件读取失败，本次使用临时设置。");
            }
            if (prefs.Moved && !double.IsNaN(prefs.CenterX) && !double.IsNaN(prefs.CenterY)
                && !double.IsInfinity(prefs.CenterX) && !double.IsInfinity(prefs.CenterY))
            {
                center = new Point(prefs.CenterX, prefs.CenterY);
            }
            BuildTimer();
            panel.Children.Add(timerPage);
            Menu("倒计时…", () => Page(timerPage));
            Menu("设置与提醒…", () => Page(settingsPage));
            frog.ContextMenu.Items.Add(new Separator());
            autoItem = Menu("开机自启", () => SetStartup(autoItem.IsChecked));
            autoItem.IsCheckable = true;
            autoItem.IsEnabled = auto.IsEnabled = false;
            pinItem = Menu("保持置顶", () => SetPin(pinItem.IsChecked));
            pinItem.IsCheckable = true;
            pinItem.IsChecked = Topmost = !prefs.Unpinned;
            frog.ContextMenu.Items.Add(new Separator());

            settingsPage.Margin = new Thickness(0,10,0,0);
            settingsPage.Children.Add(Setting("开机自启", auto, false, SetStartup));
            settingsPage.Children.Add(Setting("保持置顶", pin, Topmost, SetPin));
            settingsPage.Children.Add(Setting("到点提示音", new CheckBox(), prefs.Chime, enabled => {
                prefs.Chime = enabled;
                SavePreferences();
            }));
            settingsPage.Children.Add(Interval("喝水提醒", prefs.WaterMinutes, water, value => prefs.WaterMinutes = value));
            settingsPage.Children.Add(Interval("起身活动", prefs.StretchMinutes, stretch, value => prefs.StretchMinutes = value));
            panel.Children.Add(settingsPage);
            bubble.IsHitTestVisible = false;
            bubbleText.MaxWidth = 310;
            bubbleText.TextWrapping = TextWrapping.Wrap;
        }

        static DockPanel Option(string text, FrameworkElement control)
        {
            var row = new DockPanel { Height = 38 };
            control.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            row.Children.Add(new TextBlock { Text = text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        static CheckBox Setting(string label, CheckBox field, bool value, Action<bool> changed)
        {
            field.Content = label;
            field.Template = switchShape;
            field.Height = 35;
            field.VerticalContentAlignment = VerticalAlignment.Center;
            field.FontSize = 14;
            field.Foreground = Art.Ink(Ui.Dark);
            field.IsChecked = value;
            field.Cursor = Cursors.Hand;
            field.Click += (s,e) => changed(field.IsChecked == true);
            return field;
        }

        DockPanel Interval(string name, int minutes, IntervalReminder reminder, Action<int> assign)
        {
            int[] choices = { 0, 20, 30, 45, 60, 90, 120 };
            var list = new ComboBox { Width = 136, Height = 29, FontSize = 13, Padding = new Thickness(8,4,4,4) };
            foreach (int m in choices) list.Items.Add(m == 0 ? "关闭" : "每 " + m + " 分钟");
            list.SelectedIndex = Math.Max(0, Array.IndexOf(choices, minutes));
            reminder.Set(choices[list.SelectedIndex], Now);
            list.SelectionChanged += (s,e) => {
                if (list.SelectedIndex < 0) return;
                int value = choices[list.SelectedIndex];
                assign(value);
                reminder.Set(value, Now);
                SavePreferences();
            };
            return Option(name, list);
        }

        void SetPin(bool enabled)
        {
            Topmost = pinItem.IsChecked = enabled;
            pin.IsChecked = enabled;
            prefs.Unpinned = !enabled;
            SavePreferences();
        }

        void RememberPosition()
        {
            prefs.CenterX = center.X;
            prefs.CenterY = center.Y;
            prefs.Moved = true;
            SavePreferences();
        }

        void SavePreferences()
        {
            try
            {
                if (preferencesFile == null) throw new IOException();
                prefs.Save(preferencesFile);
            }
            catch (Exception)
            {
                Alert("设置仅本次生效，请检查数据目录。", false);
            }
        }

        public void ConfigureStartup(Func<bool> read, Action<bool> write, bool atLogin)
        {
            readLogin = read;
            writeLogin = write;
            ReadStartup();
            frog.ContextMenu.Opened += (s,e) => ReadStartup();
            if (atLogin)
            {
                ShowActivated = false;
                Expand(false);
            }
        }

        void ReadStartup()
        {
            if (readLogin == null) return;
            try
            {
                auto.IsChecked = autoItem.IsChecked = readLogin();
                auto.IsEnabled = autoItem.IsEnabled = true;
                auto.ToolTip = autoItem.ToolTip = "登录 Windows 后只显示小蛙";
            }
            catch (Exception)
            {
                auto.IsEnabled = autoItem.IsEnabled = false;
                auto.ToolTip = autoItem.ToolTip = "无法读取当前用户的启动设置";
            }
        }

        void SetStartup(bool enabled)
        {
            try
            {
                writeLogin(enabled);
                ReadStartup();
                if (!auto.IsEnabled || autoItem.IsChecked != enabled) throw new IOException();
                Alert(enabled ? "开机自启已开启" : "开机自启已关闭", false);
            }
            catch (Exception ex)
            {
                ReadStartup();
                string detail = ex.GetBaseException().Message;
                Alert(detail.StartsWith("其他位置") || detail.StartsWith("启动路径") ? detail : "设置失败，请检查登录启动权限。", false);
            }
        }

        void BuildTimer()
        {
            timerPage.Margin = new Thickness(0,10,0,0);
            timerPage.Children.Add(timerEdit);
            timerPage.Children.Add(timerRunning);
            var editor = new UniformGrid { Columns = 3, Height = 48 };
            string[] units = { "时", "分", "秒" };
            for (int i = 0; i < fields.Length; i++)
            {
                int index = i;
                var field = new TextBox { Text = i == 1 ? "10" : "00", MaxLength = i == 0 ? 3 : 2,
                    FontFamily = new FontFamily("Consolas"), FontSize = 26, FontWeight = FontWeights.Bold,
                    BorderThickness = new Thickness(0), TextAlignment = TextAlignment.Center,
                    Foreground = Art.Ink(Ui.Dark), Background = Brushes.Transparent,
                    VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "输入数字或滚动鼠标滚轮" };
                field.GotKeyboardFocus += (s,e) => field.SelectAll();
                field.PreviewMouseLeftButtonDown += (s,e) => {
                    if (!field.IsKeyboardFocusWithin) { field.Focus(); e.Handled = true; }
                };
                field.PreviewMouseWheel += (s,e) => {
                    int value;
                    int.TryParse(field.Text, out value);
                    int max = index == 0 ? 168 : 59;
                    value = Math.Max(0, Math.Min(max, value + Math.Sign(e.Delta)));
                    field.Text = value.ToString("00");
                    field.SelectAll();
                    e.Handled = true;
                };
                field.LostKeyboardFocus += (s,e) => {
                    int value;
                    if (int.TryParse(field.Text, out value)) field.Text = value.ToString("00");
                };
                field.TextChanged += (s,e) => timerError.Text = "";
                fields[i] = field;
                var cell = new DockPanel();
                var unit = new TextBlock { Text = units[i], Foreground = Art.Ink(Ui.Green),
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,9,0) };
                DockPanel.SetDock(unit, Dock.Right);
                cell.Children.Add(unit);
                cell.Children.Add(field);
                editor.Children.Add(new Border { Background = Art.Ink(Ui.Soft), CornerRadius = new CornerRadius(11),
                    Child = cell, Margin = new Thickness(2,0,2,0) });
            }
            timerEdit.Children.Add(editor);
            var presets = new UniformGrid { Columns = 4, Margin = new Thickness(0,7,0,4) };
            foreach (int minutes in new[] { 1, 5, 10, 30 })
            {
                var preset = Ui.Action(minutes + " 分钟", (s,e) => {
                    fields[0].Text = fields[2].Text = "00";
                    fields[1].Text = minutes.ToString("00");
                    timerError.Text = "";
                });
                preset.Margin = new Thickness(2,0,2,0);
                preset.Height = 30;
                preset.FontSize = 13;
                preset.Padding = new Thickness(1);
                preset.Background = Art.Ink("FFF0BE");
                preset.Foreground = Art.Ink("68481A");
                presets.Children.Add(preset);
            }
            timerEdit.Children.Add(presets);
            subject.Padding = new Thickness(7,3,7,3);
            subject.FontSize = 14;
            subject.BorderBrush = Art.Ink("AFCCB8");
            subject.ToolTip = "可选，最多 12 个字";
            timerEdit.Children.Add(Option("事项", subject));
            timerEdit.Children.Add(timerError);
            var start = Ui.Action("开始倒计时", (s,e) => StartCountdown(), true);
            start.Height = 40;
            timerEdit.Children.Add(start);
            timerEdit.PreviewKeyDown += (s,e) => {
                if (e.Key == Key.Enter && e.OriginalSource is TextBox) { e.Handled = true; StartCountdown(); }
            };

            currentTitle.HorizontalAlignment = remaining.HorizontalAlignment = HorizontalAlignment.Center;
            currentTitle.FontSize = 14;
            remaining.FontSize = 38;
            remaining.FontWeight = FontWeights.Bold;
            remaining.FontFamily = new FontFamily("Consolas");
            remaining.Foreground = Art.Ink(Ui.Green);
            timerRunning.Children.Add(currentTitle);
            timerRunning.Children.Add(remaining);
            var fill = new Border { Background = Art.Ink("4DC891"), CornerRadius = new CornerRadius(3),
                RenderTransform = progress };
            timerRunning.Children.Add(new Border { Height = 6, Background = Art.Ink(Ui.Soft), Child = fill,
                Margin = new Thickness(1,6,1,14), CornerRadius = new CornerRadius(3) });
            toggleTimer = Ui.Action("暂停", (s,e) => { focus.Toggle(Now); UpdateBuddy(); }, true);
            extendTimer = Ui.Action("加 1 分钟", (s,e) => { focus.AddMinute(Now); UpdateBuddy(); });
            timerRunning.Children.Add(Pair(toggleTimer, extendTimer));
            var controls = Pair(Ui.Action("收起面板", (s,e) => Expand(false)), Ui.Action("结束计时", (s,e) => {
                focus.Stop();
                UpdateBuddy();
            }));
            controls.Margin = new Thickness(0,8,0,0);
            timerRunning.Children.Add(controls);
        }

        void StartCountdown()
        {
            if (focus.Active) return;
            int[] values = new int[3];
            for (int i = 0; i < fields.Length; i++)
            {
                if (!int.TryParse(fields[i].Text, NumberStyles.None, CultureInfo.InvariantCulture, out values[i])
                    || values[i] > (i == 0 ? 168 : 59))
                {
                    timerError.Text = "小时填 0–168，分钟和秒填 0–59。";
                    fields[i].Focus();
                    fields[i].SelectAll();
                    return;
                }
            }
            int seconds = values[0] * 3600 + values[1] * 60 + values[2];
            if (seconds == 0 || seconds > FocusClock.MaxSeconds)
            {
                timerError.Text = "请设置 1 秒到 7 天的时长。";
                return;
            }
            timerError.Text = "";
            Sleep(false);
            focus.StartCountdown(Now, seconds, subject.Text);
            UpdateBuddy();
        }

        void RefreshTimer(double now)
        {
            if (!timerPage.IsVisible) return;
            timerEdit.Visibility = focus.Active ? Visibility.Collapsed : Visibility.Visible;
            timerRunning.Visibility = focus.Active ? Visibility.Visible : Visibility.Collapsed;
            if (!focus.Active) return;
            currentTitle.Text = focus.Title + (focus.Paused ? " · 已暂停" : "");
            remaining.Text = focus.Readout(now);
            progress.ScaleX = (double)focus.Remaining(now) / focus.Duration;
            toggleTimer.Content = focus.Paused ? "继续" : "暂停";
            extendTimer.IsEnabled = focus.Duration <= FocusClock.MaxSeconds - 60;
        }

        void Alert(string text, bool timed)
        {
            timerNotice = text;
            Say(text, timed ? 15 : 5);
            if (timed && prefs.Chime)
            {
                try { System.Media.SystemSounds.Asterisk.Play(); }
                catch (InvalidOperationException) { }
            }
        }

        void CheckAlerts(double now)
        {
            if (focus.FinishIfDue(now))
            {
                Sleep(false);
                string notice = focus.Resting ? "休息结束，可以继续啦！" : "专注完成，起来活动一下吧！";
                if (focus.Custom) notice = focus.Title + "，时间到啦！";
                Alert(notice, true);
                return;
            }
            if (now < messageUntil) return;
            bool drink = water.Due(now), move = stretch.Due(now);
            if (drink || move)
            {
                string reminder = drink ? "喝口水吧！" : "起来活动一下吧！";
                Alert(drink && move ? "起来走走，顺便喝口水吧！" : reminder, true);
            }
        }
    }
}
