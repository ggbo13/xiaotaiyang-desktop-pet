using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace SunFrog
{
    public static class Art
    {
        static readonly Dictionary<string, Brush> colors = new Dictionary<string, Brush>();
        static readonly Dictionary<string, Geometry> shapes = new Dictionary<string, Geometry>();

        public static Brush Ink(string hex)
        {
            Brush b;
            if (!colors.TryGetValue(hex, out b))
            {
                b = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + hex));
                b.Freeze();
                colors.Add(hex, b);
            }
            return b;
        }

        static Pen Line(string c, double width)
        {
            var p = new Pen(Ink(c), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            p.Freeze();
            return p;
        }

        static void Path(DrawingContext d, string data, string fill, string edge = null, double weight = 2.8)
        {
            Geometry shape;
            if (!shapes.TryGetValue(data, out shape))
            {
                shape = Geometry.Parse(data);
                shape.Freeze();
                shapes.Add(data, shape);
            }
            d.DrawGeometry(fill == null ? null : Ink(fill), edge == null ? null : Line(edge, weight), shape);
        }

        static void Dot(DrawingContext d, double x, double y, double w, double h, string fill, string outline = null)
        {
            d.DrawEllipse(Ink(fill), outline == null ? null : Line(outline, 2.8), new Point(x, y), w, h);
        }

        const string Cocoa = "503728", Cream = "FFF8D9", Lemon = "FFDC58", Jade = "49CC99", Pine = "205D50";

        public static void Frog(DrawingContext d, Point center, double size, double time, double bite, double look, bool moving, bool asleep = false)
        {
            double hop = moving ? Math.Abs(Math.Sin(time * 9)) * 5 : 0;
            double breath = Math.Sin(time * 3.5) * 1.7;
            d.PushTransform(new TranslateTransform(center.X, center.Y));
            d.PushTransform(new ScaleTransform(size / 120, size / 120));
            Dot(d, 0, 52, 41 - hop, 5, "38223132");
            d.PushTransform(new TranslateTransform(0, -hop));
            // 蹼足在跳跃时交替收起，围巾的尾端跟随身体摆动。
            for (int side = -1; side <= 1; side += 2)
            {
                d.PushTransform(new ScaleTransform(side, 1));
                d.PushTransform(new RotateTransform(moving ? side * Math.Sin(time * 9) * 15 : 0, 20, 36));
                Path(d, "M18 32 Q34 17 42 31 Q47 40 37 43 C52 48 40 54 33 51 Q26 54 19 48 Z", "F9B43D", Cocoa);
                d.Pop(); d.Pop();
            }
            Path(d, "M-25 12 C-44 53 -20 50 0 50 C25 51 38 46 25 13Z", Lemon, Cocoa);
            Dot(d, 0, 35, 21, 13, Cream);
            d.PushTransform(new RotateTransform(-breath * 4 - hop, -24, 18));
            Path(d, "M-23 17 Q-45 12 -56 21 L-47 24 L-51 33 Q-33 31 -23 17Z", Jade, Pine);
            Path(d, "M-40 23 L-47 24", null, "ABF5BF", 2);
            d.Pop();
            Path(d, "M-29 12 Q0 21 30 10 L31 21 Q1 35 -31 22Z", Jade, Pine);
            Dot(d, 12, 24, 6, 6, "FFAD45", Cocoa);
            Dot(d, 10, 22, 2, 2, Cream);
            for (int side = -1; side <= 1; side += 2)
            {
                d.PushTransform(new ScaleTransform(side, 1));
                Path(d, "M27 24 Q38 39 25 43 Q19 45 18 40 L16 31", Lemon, Cocoa);
                Path(d, "M23 40 L24 42", null, "BC7937", 1.6);
                d.Pop();
            }
            d.PushTransform(new TranslateTransform(0, breath - bite * 2));
            d.PushTransform(new RotateTransform(look * 4));
            // 两颊与眼窝采用一条轮廓，让小尺寸下的脸仍然清晰。
            const string face = "M-43 -12 C-49 -45 -24 -52 -12 -33 Q0 -36 12 -33 C26 -52 50 -43 43 -12 C64 14 34 21 0 21 C-39 21 -61 11 -43 -12Z";
            Path(d, face, Lemon, Cocoa, 3.5);
            Path(d, "M-46 6 Q-41 -8 -19 -5 Q0 -3 20 -5 Q42 -8 46 6 C39 24 -39 24 -46 6Z", Cream);
            Path(d, face, null, Cocoa, 3.5);
            for (int side = -1; side <= 1; side += 2)
            {
                double x = 27 * side;
                Dot(d, x * 1.21, 1, 8, 4.3, "FF9376");
                Dot(d, x * 1.27 - 1, 0, 2, 1.1, "FFD5A5");
                if (asleep || time % 3.8 > 3.65 || bite > .84)
                {
                    d.PushTransform(new TranslateTransform(x, -20));
                    Path(d, asleep ? "M-7 0 Q0 6 7 0" : "M-7 0 Q0 -8 7 0", null, Cocoa, 3.8);
                    d.Pop();
                }
                else
                {
                    Dot(d, x, -21, 10.7, 12.6, "FFFEF4");
                    Dot(d, x + look * 2.2, -20, 7, 9.2, "392B26");
                    Dot(d, x + look * 2.2 - 2.3, -24, 2.7, 2.7, "FFFFFF");
                    Dot(d, x + look * 2.2 + 2, -16, 1.25, 1.25, "FDD877");
                }
                Dot(d, 4.5 * side, -8, 1.35, 1.65, "A16B37");
            }
            if (bite < .08) Path(d, "M-13 1 Q0 12 13 1", null, Cocoa, 3.2);
            else
            {
                Dot(d, 0, 4, 13 + 4 * bite, 2 + 10 * bite, "79392F", Cocoa);
                Dot(d, 0, 5 + 5 * bite, 9 + 2 * bite, 1 + 3.3 * bite, "FF887C");
            }
            // 歪荷叶帽、叶脉和一朵白花。
            d.PushTransform(new RotateTransform(-12 + breath * 1.8, -8, -38));
            Path(d, "M-8 -39 Q-18 -55 -9 -57", null, Pine, 3.4);
            Path(d, "M-35 -38 Q-29 -51 -9 -49 Q16 -50 21 -36 L5 -38 L11 -32 Q-15 -28 -35 -38Z", Jade, Pine, 2.7);
            Path(d, "M-25 -38 L-9 -42 L-4 -36 M-9 -42 L5 -44", null, "BCF5AE", 2);
            for (int n = 0; n < 5; ++n)
                Dot(d, 9 + Math.Cos(n * 1.257) * 5.5, -43 + Math.Sin(n * 1.257) * 5.5, 4, 4, "FFFDF0");
            Dot(d, 9, -43, 3.4, 3.4, "FFAF29");
            d.Pop(); d.Pop(); d.Pop(); d.Pop(); d.Pop(); d.Pop();
        }

        public static void Pearl(DrawingContext d, Point p, double radius, Tile tile, int index)
        {
            d.PushTransform(new TranslateTransform(p.X, p.Y));
            d.PushTransform(new ScaleTransform(radius / 15, radius / 15));
            Dot(d, 0, 2, 15, 15, "41223B38");
            Dot(d, 0, 0, 14.5, 14.5, index % 4 == 3 ? "88E3B5" : "FFD35B", Cocoa);
            Dot(d, 0, -1, 11.4, 11.4, "FFF6CC");
            if (tile.Image != null) d.DrawImage(tile.Image, new Rect(-8, -9, 16, 16));
            else Dot(d, 0, 0, 5, 5, Jade);
            Dot(d, -8, -10, 3.5, 1.9, "FFFFFF");
            d.Pop(); d.Pop();
        }

        public static void Spark(DrawingContext d, Point p, double size)
        {
            d.PushTransform(new TranslateTransform(p.X, p.Y));
            d.PushTransform(new ScaleTransform(size / 10, size / 10));
            Path(d, "M0 -11 Q1 -1 9 0 Q1 1 0 11 Q-1 1 -9 0 Q-1 -1 0 -11Z", "FFF5A9", "FFBB42", 1.3);
            d.Pop(); d.Pop();
        }

        public static void React(DrawingContext d, double age, bool feeding)
        {
            if (feeding && age < .82)
            {
                double f = age / .82;
                d.PushTransform(new TranslateTransform(48 * (1 - f), 4 - 50 * Math.Sin(f * Math.PI)));
                double size = Math.Min(1, (1 - f) * 4);
                d.PushTransform(new ScaleTransform(size, size));
                Path(d, "M0 13 C-22 -2 -12 -16 0 -10 C14 -16 19 0 0 13Z", "FF616B", Cocoa, 2);
                Path(d, "M-10 -10 L-3 -11 L0 -17 L4 -11 L10 -10 L0 -6Z", Jade, Pine, 1.5);
                Dot(d, -5, -2, 1.4, 2, Cream);
                Dot(d, 4, -3, 1.4, 2, Cream);
                Dot(d, 0, 4, 1.4, 2, Cream);
                d.Pop(); d.Pop();
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                double t = (age - (feeding ? .82 : 0) - i * .2) / 1.2;
                if (t < 0 || t > 1) continue;
                d.PushOpacity(1 - t * t);
                d.PushTransform(new TranslateTransform((i == 1 ? -1 : 1) * (34 + t * 18), -20 - t * 44));
                Path(d, "M0 8 C-19 -3 -6 -13 0 -6 C6 -13 19 -3 0 8Z", "FF7084", "FFF5DE", 1.6);
                d.Pop(); d.Pop();
            }
        }
    }

    public sealed class Mascot : FrameworkElement
    {
        public double Seconds;
        public double Excited;
        public bool Sleeping, Walking, Feeding;
        public double Direction, ReactionAge = 10;
        protected override void OnRender(DrawingContext d)
        {
            double size = Math.Min(ActualWidth, ActualHeight) * .94;
            bool reacting = ReactionAge < (Feeding ? 2.42 : 1.6);
            double bite = reacting ? (Feeding && ReactionAge < .5 ? .2 : .93) : Excited;
            double look = Walking ? Direction : Math.Sin(Seconds * .9) * .52;
            if (Sleeping)
            {
                d.PushTransform(new ScaleTransform(1, .85, ActualWidth / 2, ActualHeight));
                Art.Frog(d, new Point(ActualWidth / 2, ActualHeight / 2), size, Seconds * .45, 0, -.4, false, true);
                d.Pop();
                for (int i = 0; i < 2; i++)
                {
                    double t = (Seconds * .48 + i * .5) % 1;
                    d.PushOpacity(Math.Sin(t * Math.PI));
                    d.PushTransform(new TranslateTransform(ActualWidth - 28 + t * 18, 37 - t * 30));
                    d.DrawText(new FormattedText("Z", System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, new Typeface("Arial Black"), 12 + t * 5, Art.Ink("42977D"), 1.25), new Point(-6,-9));
                    d.Pop(); d.Pop();
                }
                return;
            }
            Art.Frog(d, new Point(ActualWidth / 2, ActualHeight / 2), size, Seconds, bite, look, Walking || reacting);
            if (reacting)
            {
                d.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
                Art.React(d, ReactionAge, Feeding);
                d.Pop();
            }
        }
    }
}
