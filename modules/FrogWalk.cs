using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace SunFrog
{
    // 坐标统一用 WPF 的桌面坐标，保留主屏左上方副屏的负坐标。
    public sealed class WalkMap
    {
        public const double Radius = 62;
        readonly Rect[] monitors, areas, centers;
        readonly List<Bridge> bridges = new List<Bridge>();

        sealed class Bridge
        {
            public int From, To;
            public bool SideBySide;
            public Rect Passage;
        }

        public WalkMap(Rect[] screens, Rect[] work)
        {
            monitors = screens;
            areas = work;
            centers = work.Select(r => {
                r.Inflate(-Math.Min(Radius, r.Width / 2), -Math.Min(Radius, r.Height / 2));
                return r;
            }).ToArray();
            for (int i = 0; i < monitors.Length; i++)
                for (int j = 0; j < monitors.Length; j++)
                {
                    if (i == j) continue;
                    Rect a = centers[i], b = centers[j];
                    // 物理相邻由显示器边界决定，可通行区由两边留出小蛙身位后的工作区决定。
                    double top = Math.Max(a.Top, b.Top), bottom = Math.Min(a.Bottom, b.Bottom);
                    double left = Math.Max(a.Left, b.Left), right = Math.Min(a.Right, b.Right);
                    if (Math.Abs(monitors[i].Right - monitors[j].Left) <= 1 && bottom >= top)
                        bridges.Add(new Bridge { From = i, To = j, SideBySide = true,
                            Passage = new Rect(a.Right, top, b.Left - a.Right, bottom - top) });
                    if (Math.Abs(monitors[i].Bottom - monitors[j].Top) <= 1 && right >= left)
                        bridges.Add(new Bridge { From = i, To = j,
                            Passage = new Rect(left, a.Bottom, right - left, b.Top - a.Bottom) });
                }
        }

        public static WalkMap Read(DpiScale scale)
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            Func<System.Drawing.Rectangle, Rect> units = r => new Rect(
                new Point(r.Left / scale.DpiScaleX, r.Top / scale.DpiScaleY),
                new Point(r.Right / scale.DpiScaleX, r.Bottom / scale.DpiScaleY));
            return new WalkMap(screens.Select(s => units(s.Bounds)).ToArray(),
                screens.Select(s => units(s.WorkingArea)).ToArray());
        }

        public bool SameAs(WalkMap other)
        {
            return other != null && monitors.SequenceEqual(other.monitors) && areas.SequenceEqual(other.areas);
        }

        static Point Fit(Point p, Rect r)
        {
            return new Point(Math.Max(r.Left, Math.Min(p.X, r.Right)), Math.Max(r.Top, Math.Min(p.Y, r.Bottom)));
        }

        int ScreenIndex(Point p)
        {
            int best = 0;
            double distance = double.MaxValue;
            for (int i = 0; i < monitors.Length; i++)
            {
                double d = (Fit(p, monitors[i]) - p).LengthSquared;
                if (d < distance) { best = i; distance = d; }
            }
            return best;
        }

        public Rect WorkArea(Point p) { return areas[ScreenIndex(p)]; }

        public Point Constrain(Point p)
        {
            // 拖动经过公共边时也能连续移动，避免在两块屏幕间跳过一个身位。
            foreach (var bridge in bridges)
                if (bridge.Passage.Contains(p)) return p;
            return Fit(p, centers[ScreenIndex(p)]);
        }

        static Point Pick(Rect zone, Random random)
        {
            return new Point(zone.Left + zone.Width * random.NextDouble(), zone.Top + zone.Height * random.NextDouble());
        }

        public Point[] Route(Point from, bool cross, Random random)
        {
            int current = ScreenIndex(from);
            var exits = bridges.Where(link => link.From == current || link.To == current).ToArray();
            if (!cross || exits.Length == 0) return new[] { Pick(centers[current], random) };
            var bridge = exits[random.Next(exits.Length)];
            bool forward = current == bridge.From;
            int next = forward ? bridge.To : bridge.From;
            Rect pass = bridge.Passage;
            Point a = Pick(pass, random), b = a;
            double shift = random.NextDouble() * 100 - 50;
            if (bridge.SideBySide)
            {
                a.X = pass.Left;
                b.X = pass.Right;
                b.Y += shift;
            }
            else
            {
                a.Y = pass.Top;
                b.Y = pass.Bottom;
                b.X += shift;
            }
            b = Fit(b, pass);
            return new[] { forward ? a : b, forward ? b : a, Pick(centers[next], random) };
        }
    }
}
