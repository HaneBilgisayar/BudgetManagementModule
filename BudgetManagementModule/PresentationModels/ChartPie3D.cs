using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>3D pasta dilimi. Üst elips, yan duvar ve kesit yüzü birlikte çizilir.</summary>
    static class ChartPie3D
    {
        static readonly System.Collections.Generic.Dictionary<int, Brush> DarkWalls = new System.Collections.Generic.Dictionary<int, Brush>();

        public static void Slice(Canvas canvas, double cx, double cy, double rx, double ry, double thick, double start, double sweep, Brush top, Brush side)
        {
            if (canvas == null || sweep <= 0.2d || rx < 4d || ry < 3d)
                return;
            Brush wall = side ?? Darker(top);
            if (sweep >= 359.9d)
            {
                canvas.Children.Add(FrontWall(cx, cy, rx, ry, thick, 0d, 180d, wall));
                canvas.Children.Add(Disk(cx, cy + thick, rx, ry, wall));
                canvas.Children.Add(Disk(cx, cy, rx, ry, top));
                return;
            }
            Path wallPath = FrontWall(cx, cy, rx, ry, thick, start, start + sweep, wall);
            if (wallPath != null)
                canvas.Children.Add(wallPath);
            canvas.Children.Add(Radial(cx, cy, rx, ry, thick, start, wall));
            canvas.Children.Add(Radial(cx, cy, rx, ry, thick, start + sweep, wall));
            canvas.Children.Add(Wedge(cx, cy, rx, ry, start, sweep, top));
        }

        public static Point LabelPoint(double cx, double cy, double rx, double ry, double start, double sweep)
        {
            double mid = (start + sweep / 2d) * Math.PI / 180d;
            return new Point(cx + Math.Cos(mid) * rx * 0.58d, cy + Math.Sin(mid) * ry * 0.58d);
        }

        public static void Explode(double start, double sweep, double gap, double rx, double ry, out double dx, out double dy)
        {
            double mid = (start + sweep / 2d) * Math.PI / 180d;
            dx = Math.Cos(mid) * gap;
            dy = Math.Sin(mid) * gap * (rx <= 0d ? 1d : ry / rx);
        }

        public static double Frontness(double start, double sweep)
        {
            double mid = (start + sweep / 2d) * Math.PI / 180d;
            return Math.Sin(mid);
        }

        static Path FrontWall(double cx, double cy, double rx, double ry, double thick, double start, double end, Brush fill)
        {
            var geometry = new PathGeometry();
            double from = start;
            while (from < end - 0.2d)
            {
                double to = Math.Min(end, from + 8d);
                double mid = (from + to) / 2d;
                if (Math.Sin(mid * Math.PI / 180d) >= -0.02d)
                    geometry.Figures.Add(WallFigure(cx, cy, rx, ry, thick, from, to - from));
                from = to;
            }
            if (geometry.Figures.Count == 0)
                return null;
            geometry.Freeze();
            return new Path { Data = geometry, Fill = fill };
        }

        static PathFigure WallFigure(double cx, double cy, double rx, double ry, double thick, double start, double sweep)
        {
            double a0 = start * Math.PI / 180d;
            double a1 = (start + sweep) * Math.PI / 180d;
            Point t0 = At(cx, cy, rx, ry, a0);
            Point t1 = At(cx, cy, rx, ry, a1);
            Point b1 = At(cx, cy + thick, rx, ry, a1);
            Point b0 = At(cx, cy + thick, rx, ry, a0);
            var figure = new PathFigure { StartPoint = t0, IsClosed = true };
            figure.Segments.Add(new ArcSegment(t1, new Size(rx, ry), 0, sweep > 180d, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(b1, true));
            figure.Segments.Add(new ArcSegment(b0, new Size(rx, ry), 0, sweep > 180d, SweepDirection.Counterclockwise, true));
            return figure;
        }

        static Path Radial(double cx, double cy, double rx, double ry, double thick, double angle, Brush fill)
        {
            double a = angle * Math.PI / 180d;
            Point top = At(cx, cy, rx, ry, a);
            Point bottom = new Point(top.X, top.Y + thick);
            var figure = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
            figure.Segments.Add(new LineSegment(top, true));
            figure.Segments.Add(new LineSegment(bottom, true));
            figure.Segments.Add(new LineSegment(new Point(cx, cy + thick), true));
            return Face(figure, fill);
        }

        static Path Wedge(double cx, double cy, double rx, double ry, double start, double sweep, Brush fill)
        {
            double a0 = start * Math.PI / 180d;
            double a1 = (start + sweep) * Math.PI / 180d;
            var figure = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
            figure.Segments.Add(new LineSegment(At(cx, cy, rx, ry, a0), true));
            figure.Segments.Add(new ArcSegment(At(cx, cy, rx, ry, a1), new Size(rx, ry), 0, sweep > 180d, SweepDirection.Clockwise, true));
            return Face(figure, fill);
        }

        static Ellipse Disk(double cx, double cy, double rx, double ry, Brush fill)
        {
            var disk = new Ellipse { Width = rx * 2d, Height = ry * 2d, Fill = fill };
            Canvas.SetLeft(disk, cx - rx);
            Canvas.SetTop(disk, cy - ry);
            return disk;
        }

        static Path Face(PathFigure figure, Brush fill)
        {
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            geometry.Freeze();
            return new Path { Data = geometry, Fill = fill };
        }

        static Point At(double cx, double cy, double rx, double ry, double radian)
        {
            return new Point(cx + Math.Cos(radian) * rx, cy + Math.Sin(radian) * ry);
        }

        static Brush Darker(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            Color color = solid == null ? Colors.SteelBlue : solid.Color;
            int key = (color.R << 16) | (color.G << 8) | color.B;
            Brush cached;
            if (DarkWalls.TryGetValue(key, out cached))
                return cached;
            var darker = new SolidColorBrush(Color.FromRgb(
                (byte)(color.R * 0.62),
                (byte)(color.G * 0.62),
                (byte)(color.B * 0.62)));
            darker.Freeze();
            DarkWalls[key] = darker;
            return darker;
        }
    }
}
