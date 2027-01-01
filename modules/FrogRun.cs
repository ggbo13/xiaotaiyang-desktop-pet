using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SunFrog
{
    public sealed class Run : FrameworkElement
    {
        public Point Head { get; private set; }
        public bool Paused;
        public double Speed = 1;
        public int Eaten { get; private set; }
        public int Total { get { return route.Length; } }
        public bool Done { get { return reveal >= 1.5; } }
        public int Screen { get { return screens[Math.Min(Eaten, Total - 1)]; } }
        public bool ShowingGrid { get { return Eaten == Total; } }
        public double Seconds { get; private set; }
        public readonly Layout State;
        readonly Tile[] route;
        readonly int[] screens;
        readonly Dictionary<string, Pixel> sorted;
        readonly List<Point> trail = new List<Point>();
        readonly DrawingGroup[] icons;
        readonly double unit, spacing;
        double chew, reveal, look = -1;

        public Run(Layout layout, Dictionary<string, Pixel> target)
        {
            State = layout;
            sorted = target;
            // 沿网格的反对角线交替折返，规则网格也能从一个图标斜走到下一个。
            var order = new List<Tile>();
            foreach (var monitor in layout.Tiles.GroupBy(t => layout.Monitor(t.Position)).OrderBy(g => g.Key))
            {
                Rect area = layout.Areas[monitor.Key];
                var stripes = monitor.GroupBy(t => Math.Floor((t.Position.X - area.Left) / layout.Step.X)
                    + Math.Floor((t.Position.Y - area.Top) / layout.Step.Y)).OrderBy(g => g.Key);
                bool down = true;
                foreach (var stripe in stripes)
                {
                    order.AddRange(stripe.OrderBy(t => down ? t.Position.Y : -t.Position.Y)
                        .ThenBy(t => down ? -t.Position.X : t.Position.X));
                    down = !down;
                }
            }
            route = order.ToArray();
            screens = route.Select(t => layout.Monitor(t.Position)).ToArray();
            unit = Math.Max(.6, Math.Min(2.4, Math.Min(layout.Step.X / 76.0, layout.Step.Y / 86.0)));
            spacing = 26 * unit;
            icons = route.Select(MakeIcon).ToArray();
            BeginScreen();
        }

        Point Center(Pixel pos)
        {
            Rect area = State.Areas[Screen];
            return new Point(pos.X - area.Left + 16 * unit, pos.Y - area.Top + 16 * unit);
        }

        void BeginScreen()
        {
            var area = State.Areas[Screen];
            var goal = Center(route[Eaten].Position);
            double distance = Math.Min(area.Width * .36, unit * 300);
            double rise = Math.Min(distance * .52, area.Height * .32);
            Head = new Point(goal.X < area.Width / 2 ? goal.X + distance : goal.X - distance,
                goal.Y < area.Height / 2 ? goal.Y + rise : goal.Y - rise);
            trail.Clear();
            trail.Add(Head);
        }

        public void Advance(double elapsed)
        {
            if (Paused || Done || elapsed <= 0) return;
            double dt = Math.Min(.06, elapsed) * Speed;
            Seconds += dt;
            if (ShowingGrid) { reveal += dt / .84; return; }
            if (chew > 0)
            {
                chew -= dt;
                if (chew > 0) return;
                int previous = Screen;
                Eaten++;
                if (Screen != previous) BeginScreen();
                return;
            }
            var goal = Center(route[Eaten].Position);
            Vector delta = goal - Head;
            // 以路径长度限速，斜向与水平移动的速度一致，到达目标时停在中心。
            look = delta.X / Math.Max(.01, delta.Length);
            double amount = dt * 820 * unit;
            if (delta.Length > amount) delta *= amount / delta.Length;
            Head += delta;
            // 忽略浮点舍入带来的微小叉积，长斜线也只保留端点。
            if (trail.Count > 1 && Math.Abs(Vector.CrossProduct(trail[0] - trail[1], delta)) < .00001
                && Vector.Multiply(trail[0] - trail[1], delta) >= 0) trail[0] = Head;
            else trail.Insert(0, Head);
            if ((goal - Head).Length < .01) chew = .095;
        }

        public Point[] Tail()
        {
            var points = new Point[Eaten];
            int j = 1;
            double walked = 0;
            for (int i = 0; i < Eaten; ++i)
            {
                double offset = (i + 1.5) * spacing;
                while (j < trail.Count && walked + (trail[j] - trail[j - 1]).Length < offset)
                {
                    walked += (trail[j] - trail[j - 1]).Length;
                    j++;
                }
                if (j == trail.Count) points[i] = trail[j - 1];
                else
                {
                    Vector edge = trail[j] - trail[j - 1];
                    points[i] = trail[j - 1] + edge * ((offset - walked) / Math.Max(.001, edge.Length));
                }
            }
            return points;
        }

        DrawingGroup MakeIcon(Tile tile)
        {
            var group = new DrawingGroup();
            using (var g = group.Open())
            {
                if (tile.Image != null) g.DrawImage(tile.Image, new Rect(-16, -16, 32, 32));
                else
                {
                    string[] colors = { "FFC75A", "86DEA8", "A6BAFF", "FF9C91" };
                    g.DrawRoundedRectangle(Art.Ink(colors[(int)tile.Key[0] % 4]), null, new Rect(-15, -14, 18, 10), 3, 3);
                    g.DrawRoundedRectangle(Art.Ink("FFF6D4"), null, new Rect(-13, -10, 26, 18), 2, 2);
                    g.DrawRoundedRectangle(Art.Ink(colors[(int)tile.Key[0] % 4]), null, new Rect(-16, -6, 32, 21), 4, 4);
                }
                var font = new Typeface("Microsoft YaHei UI");
                var label = new FormattedText(tile.Name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    font, 12, Brushes.White, 1.25) { TextAlignment = TextAlignment.Center, MaxTextWidth = 74,
                    MaxLineCount = 2, Trimming = TextTrimming.CharacterEllipsis };
                label.SetForegroundBrush(Art.Ink("AA182626"));
                g.DrawText(label, new Point(-36, 20));
                label.SetForegroundBrush(Brushes.White);
                g.DrawText(label, new Point(-37, 19));
            }
            group.Freeze();
            return group;
        }

        protected override void OnRender(DrawingContext d)
        {
            Rect area = State.Areas[Screen];
            d.PushTransform(new ScaleTransform(ActualWidth / area.Width, ActualHeight / area.Height));
            if (ShowingGrid && reveal >= .32)
            {
                double v = Math.Min(1, (reveal - .32) * 1.55);
                for (int i = 0; i < Total; ++i)
                {
                    if (screens[i] != Screen) continue;
                    Point end = Center(sorted[route[i].Key]);
                    double u = Math.Max(0, Math.Min(1, v * 1.4 - i * .4 / Total));
                    Point p = Head + (end - Head) * (1 - Math.Pow(1 - u, 3));
                    DrawIcon(d, i, p, u);
                }
                var perch = new Point(area.Width - 78 * unit, area.Height - 84 * unit);
                Art.Frog(d, perch, 94 * unit, Seconds, .48, -.45, true);
                Art.Spark(d, perch + new Vector(-52,-25) * unit, 9 * unit);
                Art.Spark(d, perch + new Vector(42,-41) * unit, 6 * unit);
                d.Pop();
                return;
            }
            for (int i = Eaten + 1; i < Total; ++i)
                if (screens[i] == Screen) DrawIcon(d, i, Center(route[i].Position), 1);
            Point goal = ShowingGrid ? Head : Center(route[Eaten].Position);
            double distance = (goal - Head).Length / unit;
            double bite = chew > 0 ? Math.Min(1, chew / .075) : Math.Max(0, 1 - distance / 65);
            Point[] tail = Tail();
            for (int i = tail.Length - 1; i >= 0; --i)
                Art.Pearl(d, tail[i], unit * (14.3 + Math.Sin(Seconds * 6 - i * .6) * .45), route[i], i);
            Point face = new Point(Math.Max(37 * unit, Math.Min(area.Width - 37 * unit, Head.X)),
                Math.Max(44 * unit, Math.Min(area.Height - 38 * unit, Head.Y)));
            Art.Frog(d, face, 82 * unit, Seconds, bite, look, chew <= 0);
            if (chew > 0 || ShowingGrid)
            {
                for (int i = 0; i < 5; ++i)
                {
                    double a = i * Math.PI * .4 + .3;
                    Art.Spark(d, face + new Vector(Math.Cos(a), Math.Sin(a)) * (42 + 19 * (1 - bite)) * unit,
                        (4 + 5 * bite) * unit);
                }
            }
            else
            {
                if (distance > 58)
                {
                    double r = (23 + Math.Sin(Seconds * 8) * 2) * unit;
                    d.DrawEllipse(Art.Ink("28FFF6B6"), new Pen(Art.Ink("DCFFF0A0"), 2 * unit), goal, r, r);
                }
                DrawIcon(d, Eaten, goal + (face - goal) * bite, 1 - bite);
            }
            d.Pop();
        }

        void DrawIcon(DrawingContext d, int i, Point p, double scale)
        {
            if (scale <= .001) return;
            d.PushTransform(new TranslateTransform(p.X, p.Y));
            d.PushTransform(new ScaleTransform(unit * scale, unit * scale));
            d.DrawDrawing(icons[i]);
            d.Pop(); d.Pop();
        }

        // 试吃使用虚构图标，无需访问桌面或读取壁纸。
        public static Layout Sample(int width, int height)
        {
            string[] names = { "照片", "旅行", "日记", "小池塘", "下载", "画稿", "游戏", "读书", "工作", "剪辑", "收藏", "音乐" };
            double[] x = { .09,.09,.09,.23,.23,.4,.4,.4,.56,.7,.7,.86 };
            double[] y = { .15,.48,.77,.64,.29,.14,.45,.76,.62,.53,.2,.68 };
            return new Layout { Step = new Pixel(76,86), Areas = new[] { new Rect(0, 0, width, height) },
                Tiles = names.Select((name, i) => new Tile { Name = name, Kind = (i % 4).ToString(), Key = ((char)('A' + i)).ToString(),
                    Position = new Pixel((int)(width * x[i]), (int)(height * y[i])) }).ToArray() };
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SystemParametersInfo(int action, int size, StringBuilder result, int update);

        public static Brush BackgroundFor(bool demo)
        {
            if (!demo)
            {
                var path = new StringBuilder(1024);
                try
                {
                    if (SystemParametersInfo(0x73, path.Capacity, path, 0) && System.IO.Path.IsPathRooted(path.ToString())
                        && !path.ToString().StartsWith(@"\\"))
                    {
                        var img = new BitmapImage();
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        img.UriSource = new Uri(path.ToString());
                        img.DecodePixelWidth = 2048;
                        img.EndInit();
                        img.Freeze();
                        return new ImageBrush(img) { Stretch = Stretch.UniformToFill };
                    }
                }
                catch (Exception) { }
            }
            var pond = new DrawingGroup();
            pond.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 1280, 760));
            using (var d = pond.Open())
            {
                var sky = new LinearGradientBrush(Color.FromRgb(92, 183, 173), Color.FromRgb(28, 95, 99), 75);
                d.DrawRectangle(sky, null, new Rect(0, 0, 1280, 760));
                var rand = new Random(17);
                for (int i = 0; i < 50; i++)
                {
                    var p = new Point(rand.Next(1280), rand.Next(760));
                    int size = rand.Next(12, 70);
                    d.DrawEllipse(null, new Pen(Art.Ink("2098EED6"), 1.7), p, size, size * .29);
                }
                for (int i = 0; i < 12; ++i)
                {
                    d.PushTransform(new TranslateTransform((i % 2 == 0 ? 100 : 1110) + rand.Next(-135,135), rand.Next(70,725)));
                    d.PushTransform(new ScaleTransform(1, .59));
                    d.PushTransform(new RotateTransform(rand.Next(360)));
                    d.DrawGeometry(Art.Ink(i % 3 == 0 ? "5092DE85" : "503B916B"), null,
                        Geometry.Parse("M0 0 L68 -17 A70 70 0 1 0 68 17Z"));
                    d.Pop(); d.Pop(); d.Pop();
                }
            }
            pond.Freeze();
            return new DrawingBrush(pond) { Stretch = Stretch.UniformToFill };
        }
    }
}
