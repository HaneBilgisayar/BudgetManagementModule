using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;


namespace BudgetManagementModule.PresentationModels
{
    public partial class WashKgChartPM : BudgetPMBase
    {
        void RebuildTracks()
        {
            _trackFront = Box(new Rect(0, Depth, _face, BarMax));
            _trackTop = Quad(0, Depth, Depth, 0, _face + Depth, 0, _face, Depth);
            _trackSide = Quad(_face, Depth, _face + Depth, 0, _face + Depth, BarMax, _face, Depth + BarMax);
        }


        void Scale(List<WashGroup> groups)
        {
            double top = 0d;
            foreach (WashGroup group in groups)
            foreach (WashBar bar in group.Bars)
                top = Math.Max(top, Math.Abs((double)bar.Value));
            double usable = Math.Max(1d, BarMax - _labelHeadroom);
            double ceiling = top <= 0d ? 1d : top * BarMax / usable;
            foreach (WashGroup group in groups)
            foreach (WashBar bar in group.Bars)
            {
                bar.Height = top <= 0d || bar.Value == 0m ? 0d : Math.Max(8d, BarMax * Math.Abs((double)bar.Value) / ceiling);
            }
        }

        /// <summary>Kolonun ön, üst ve yan yüzü. Üst açık, yan koyu olduğunda kolon derin görünür.</summary>
        void Faces(WashBar bar)
        {
            if (_trackFront == Geometry.Empty)
                RebuildTracks();
            bar.TrackFront = _trackFront;
            bar.TrackTop = _trackTop;
            bar.TrackSide = _trackSide;
            Skin(bar);
            if (_profit && _page != PageGroup)
            {
                FaceFromZero(bar);
                return;
            }
            if (bar.Height <= 0d)
            {
                ClearFaces(bar);
                PlaceValue(bar, Depth + BarMax);
                Floor(bar, Depth + BarMax);
                return;
            }
            double y = Depth + (BarMax - bar.Height);
            if (_shape == ChartShape.Pyramid3D)
            {
                Pyramid(bar, y, Depth + BarMax, false);
                PlaceValue(bar, y);
                return;
            }
            if (_shape == ChartShape.IsoBar)
            {
                IsoBox(bar, y, Depth + BarMax);
                PlaceValue(bar, y - Depth * 0.5d);
                return;
            }
            bar.FrontFace = Box(new Rect(0, y, _face, bar.Height));
            bar.TopFace = Quad(0, y, Depth, y - Depth, _face + Depth, y - Depth, _face, y);
            bar.SideFace = Quad(_face, y, _face + Depth, y - Depth, _face + Depth, y + bar.Height - Depth, _face, y + bar.Height);
            Glass(bar, y, bar.Height);
            Floor(bar, Depth + BarMax);
            PlaceValue(bar, y - Depth);
        }

        void IsoBox(WashBar bar, double top, double bottom)
        {
            double rise = Depth * 0.5d;
            bar.FrontFace = Quad(0, top + rise, _face, top, _face, bottom, 0, bottom + rise);
            bar.TopFace = Quad(0, top + rise, Depth, top + rise - Depth, _face + Depth, top - Depth, _face, top);
            bar.SideFace = Quad(_face, top, _face + Depth, top - Depth, _face + Depth, bottom - Depth, _face, bottom);
            bar.FloorFace = Quad(2, bottom + rise + 3, Depth, bottom + rise - Depth + 3, _face + Depth + 2, bottom - Depth + 3, _face, bottom + 3);
            bar.FloorBrush = Freeze(Color.FromArgb(0x55, 0x64, 0x74, 0x8B));
            bar.GlassFace = Geometry.Empty;
        }

        void Pyramid(WashBar bar, double top, double bottom, bool pointDown)
        {
            double width = _face + Depth;
            double mid = width / 2d;
            double inset = Depth * 0.55d;
            double apexY = pointDown ? bottom : top;
            double baseY = pointDown ? top : bottom;
            bar.FrontFace = Triangle(mid, apexY, 0, baseY - inset, mid, baseY);
            bar.SideFace = Triangle(mid, apexY, mid, baseY, width, baseY - inset);
            bar.TopFace = Geometry.Empty;
            bar.GlassFace = Geometry.Empty;
            bar.FloorFace = Geometry.Empty;
        }

        static Geometry Triangle(double x1, double y1, double x2, double y2, double x3, double y3)
        {
            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(new Point(x1, y1), true, true);
                context.LineTo(new Point(x2, y2), true, false);
                context.LineTo(new Point(x3, y3), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        void Skin(WashBar bar)
        {
            Color color = SourceColor(bar.Brush);
            Color top = Shift(color, 0.42);
            Color side = Shift(color, -0.32);
            bar.CalloutBrush = Freeze(Color.FromArgb(0xE6, 255, 255, 255));
            if (_shape == ChartShape.Column3D)
            {
                bar.FrontBrush = Freeze(Color.FromArgb(0xC4, color.R, color.G, color.B));
                bar.TopBrush = Freeze(Color.FromArgb(0xDC, top.R, top.G, top.B));
                bar.SideBrush = Freeze(Color.FromArgb(0xB0, side.R, side.G, side.B));
                bar.FloorBrush = Freeze(Color.FromArgb(0x88, color.R, color.G, color.B));
                bar.GlassBrush = Freeze(Color.FromArgb(0x66, 255, 255, 255));
                return;
            }
            if (_shape == ChartShape.Pyramid3D)
            {
                bar.FrontBrush = Freeze(top);
                bar.TopBrush = Freeze(top);
                bar.SideBrush = Freeze(side);
                bar.FloorBrush = Brushes.Transparent;
                bar.GlassBrush = Brushes.Transparent;
                return;
            }
            bar.FrontBrush = bar.Brush ?? Freeze(color);
            bar.TopBrush = Freeze(top);
            bar.SideBrush = Freeze(side);
            bar.FloorBrush = Brushes.Transparent;
            bar.GlassBrush = Brushes.Transparent;
            if (_shape == ChartShape.IsoBar)
                bar.CalloutBrush = Freeze(Color.FromRgb(0xF8, 0xFA, 0xFC));
        }

        void MarkCallouts(List<WashGroup> groups)
        {
            if (_shape != ChartShape.IsoBar || groups == null)
                return;
            decimal peak = 0m;
            foreach (WashGroup group in groups)
            foreach (WashBar bar in group.Bars)
                peak = Math.Max(peak, Math.Abs(bar.Value));
            if (peak <= 0m)
                return;
            Brush bubble = Freeze(Color.FromRgb(0x84, 0xCC, 0x16));
            foreach (WashGroup group in groups)
            foreach (WashBar bar in group.Bars)
            {
                if (Math.Abs(bar.Value) == peak)
                    bar.CalloutBrush = bubble;
            }
        }

        static void ClearFaces(WashBar bar)
        {
            bar.FrontFace = Geometry.Empty;
            bar.TopFace = Geometry.Empty;
            bar.SideFace = Geometry.Empty;
            bar.GlassFace = Geometry.Empty;
            bar.FloorFace = Geometry.Empty;
        }

        void Glass(WashBar bar, double top, double height)
        {
            if (_shape != ChartShape.Column3D || height < 8d || _face < 6d)
            {
                bar.GlassFace = Geometry.Empty;
                return;
            }
            double inset = Math.Max(1.5d, _face * 0.18d);
            double shine = Math.Max(2d, _face * 0.22d);
            bar.GlassFace = Quad(inset, top + 3, inset + shine, top + 3, inset + shine, top + height - 3, inset, top + height - 3);
        }

        void Floor(WashBar bar, double baseline)
        {
            if (_shape != ChartShape.Column3D)
            {
                bar.FloorFace = Geometry.Empty;
                return;
            }
            double y = baseline + 2;
            bar.FloorFace = Quad(1, y, Depth, y - Depth + 1, _face + Depth - 1, y - Depth + 1, _face - 1, y);
        }

        static Geometry Box(Rect rect)
        {
            RectangleGeometry geometry = new RectangleGeometry(rect);
            geometry.Freeze();
            return geometry;
        }

        static Geometry Quad(double x1, double y1, double x2, double y2, double x3, double y3, double x4, double y4)
        {
            StreamGeometry geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(new Point(x1, y1), true, true);
                context.LineTo(new Point(x2, y2), true, false);
                context.LineTo(new Point(x3, y3), true, false);
                context.LineTo(new Point(x4, y4), true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        static Color SourceColor(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            return solid == null ? Colors.SteelBlue : solid.Color;
        }

        static Color Shift(Color color, double amount)
        {
            double target = amount >= 0d ? 255d : 0d;
            double span = Math.Abs(amount);
            byte Mix(byte channel)
            {
                return (byte)Math.Max(0d, Math.Min(255d, channel + (target - channel) * span));
            }
            return Color.FromRgb(Mix(color.R), Mix(color.G), Mix(color.B));
        }

        void DrawOverlay()
        {
            Canvas trend = FCtrl("ChartTrend") as Canvas;
            Canvas pie = FCtrl("ChartPie") as Canvas;
            Canvas slab = FCtrl("ChartBase") as Canvas;
            if (trend != null)
                trend.Children.Clear();
            if (pie != null)
                pie.Children.Clear();
            if (slab != null)
                slab.Children.Clear();
            if (Months == null || Months.Count == 0)
                return;
            double width = ColumnWidth * Months.Count;
            if (width < 8)
                return;
            if (_shape == ChartShape.Bar3D && slab != null)
                DrawPlatform(slab, width);
            if (_profit && trend != null && ChartShape.IsSolid3D(_shape))
                DrawZero(trend);
            if (ChartShape.IsPie(_shape))
            {
                if (pie != null)
                    DrawPie(pie, width);
                return;
            }
            if (ChartShape.IsOverlay(_shape) && trend != null)
                DrawTrend(trend, width);
        }

        void DrawPlatform(Canvas canvas, double width)
        {
            canvas.Width = width + Depth + 4;
            double top = Depth + BarMax - 1;
            double thick = 10;
            canvas.Children.Add(FacePath(Quad(0, top, Depth, top - Depth, width + Depth, top - Depth, width, top), Freeze(Color.FromRgb(0xE2, 0xE8, 0xF0))));
            canvas.Children.Add(FacePath(Box(new Rect(0, top, width, thick)), Freeze(Color.FromRgb(0xCB, 0xD5, 0xE1))));
            canvas.Children.Add(FacePath(Quad(width, top, width + Depth, top - Depth, width + Depth, top - Depth + thick, width, top + thick), Freeze(Color.FromRgb(0x94, 0xA3, 0xB8))));
        }

        static System.Windows.Shapes.Path FacePath(Geometry data, Brush fill)
        {
            return new System.Windows.Shapes.Path { Data = data, Fill = fill };
        }

        void DrawZero(Canvas canvas)
        {
            if (canvas == null || Months == null || Months.Count == 0)
                return;
            double width = ColumnWidth * Months.Count;
            if (width < 8)
                return;
            canvas.Width = width;
            double span = _axisMax - _axisMin;
            if (span <= 0d)
                span = 1d;
            double y = PlotTop + _axisMax / span * BarMax;
            canvas.Children.Add(new Line
            {
                X1 = 0,
                X2 = width,
                Y1 = y,
                Y2 = y,
                Stroke = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8)),
                StrokeThickness = 1.2
            });
        }

        void FaceFromZero(WashBar bar)
        {
            double span = _axisMax - _axisMin;
            if (span <= 0d)
                span = 1d;
            double yValue = PlotTop + (_axisMax - (double)bar.Value) / span * BarMax;
            double yZero = PlotTop + _axisMax / span * BarMax;
            double top = Math.Min(yValue, yZero);
            double bottom = Math.Max(yValue, yZero);
            if (bar.Value == 0m || bottom - top < 0.5d)
            {
                ClearFaces(bar);
                PlaceValue(bar, yZero);
                Floor(bar, yZero);
                return;
            }
            if (_shape == ChartShape.Pyramid3D)
            {
                Pyramid(bar, top, bottom, bar.Value < 0m);
                PlaceValue(bar, bar.Value > 0m ? top : bottom + 2, bar.Value < 0m);
                return;
            }
            if (_shape == ChartShape.IsoBar)
            {
                IsoBox(bar, top, bottom);
                PlaceValue(bar, bar.Value > 0m ? top - Depth * 0.5d : bottom + 2, bar.Value < 0m);
                return;
            }
            bar.FrontFace = Box(new Rect(0, top, _face, bottom - top));
            double shift = bar.Value > 0m ? -Depth : Depth;
            double cap = bar.Value > 0m ? top : bottom;
            bar.TopFace = Quad(0, cap, Depth, cap + shift, _face + Depth, cap + shift, _face, cap);
            bar.SideFace = Quad(_face, top, _face + Depth, top + shift, _face + Depth, bottom + shift, _face, bottom);
            Glass(bar, top, bottom - top);
            Floor(bar, yZero);
            PlaceValue(bar, bar.Value > 0m ? cap + shift : bottom + 2, bar.Value < 0m);
        }

        static void PlaceValue(WashBar bar, double capY)
        {
            PlaceValue(bar, capY, false);
        }

        static void PlaceValue(WashBar bar, double capY, bool below)
        {
            int lines = 1;
            if (!string.IsNullOrEmpty(bar.ValueText) && bar.ValueText.IndexOf('\n') >= 0)
                lines = 2;
            double step = LabelStep * lines;
            double lift = 4 + step + Math.Max(0, bar.SeriesIndex) * step;
            double top = below ? capY + 2 + Math.Max(0, bar.SeriesIndex) * step : capY - lift;
            if (top < 1)
                top = 1;
            bar.ValueMargin = new Thickness(0, top, 0, 0);
        }

        static void SplitCaption(string caption, out string line1, out string line2)
        {
            string text = caption ?? "";
            int space = text.IndexOf(' ');
            if (space <= 0)
            {
                line1 = text;
                line2 = "";
                return;
            }
            line1 = text.Substring(0, space);
            line2 = text.Substring(space + 1);
        }

        void DrawTrend(Canvas canvas, double width)
        {
            canvas.Width = width;
            double span = _axisMax - _axisMin;
            if (span <= 0d)
                span = 1d;
            double Y(double value)
            {
                return PlotTop + (_axisMax - value) / span * BarMax;
            }
            DrawZero(canvas);
            int series = 0;
            foreach (WashGroup group in Months)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            if (series == 0)
                return;
            bool bars = _shape == ChartShape.Bar;
            bool line = _shape == ChartShape.Line;
            bool dots = _shape != ChartShape.Bar;
            for (int s = 0; s < series; s++)
            {
                Brush brush = Brushes.SteelBlue;
                var points = new PointCollection();
                Polyline stroke = null;
                if (line)
                {
                    stroke = new Polyline
                    {
                        Points = points,
                        StrokeThickness = 2.2,
                        StrokeLineJoin = PenLineJoin.Round
                    };
                    canvas.Children.Add(stroke);
                }
                for (int i = 0; i < Months.Count; i++)
                {
                    WashBar bar = Months[i].Bars != null && s < Months[i].Bars.Count ? Months[i].Bars[s] : null;
                    if (bar == null)
                        continue;
                    brush = bar.Brush ?? brush;
                    double x = bars
                        ? i * ColumnWidth + s * (ColumnWidth / series) + (ColumnWidth / series) / 2d
                        : i * ColumnWidth + ColumnWidth / 2d;
                    double y = Y((double)bar.Value);
                    points.Add(new Point(x, y));
                    if (bars)
                    {
                        double zeroY = Y(0);
                        double top = Math.Min(y, zeroY);
                        double height = Math.Max(1d, Math.Abs(zeroY - y));
                        double slot = Math.Max(4d, ColumnWidth / series - 4d);
                        var column = new Rectangle
                        {
                            Width = slot,
                            Height = height,
                            Fill = brush,
                            RadiusX = 2,
                            RadiusY = 2
                        };
                        Canvas.SetLeft(column, x - slot / 2d);
                        Canvas.SetTop(column, top);
                        canvas.Children.Add(column);
                    }
                    if (dots)
                    {
                        var dot = new Ellipse
                        {
                            Width = 8,
                            Height = 8,
                            Fill = brush,
                            Stroke = Brushes.White,
                            StrokeThickness = 1.5
                        };
                        Canvas.SetLeft(dot, x - 4);
                        Canvas.SetTop(dot, y - 4);
                        canvas.Children.Add(dot);
                    }
                    double labelWidth = Math.Max(44d, ColumnWidth - 6d);
                    var label = new TextBlock
                    {
                        Text = bar.ValueText,
                        Width = labelWidth,
                        TextAlignment = TextAlignment.Center,
                        FontSize = 9,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Brushes.Black
                    };
                    double labelY = bar.Value >= 0m ? y - 16 - s * LabelStep : y + 6 + s * LabelStep;
                    if (labelY < 1)
                        labelY = 1;
                    Canvas.SetLeft(label, x - labelWidth / 2d);
                    Canvas.SetTop(label, labelY);
                    canvas.Children.Add(label);
                }
                if (stroke != null)
                    stroke.Stroke = brush;
            }
        }

        void DrawPie(Canvas canvas, double width)
        {
            canvas.Width = width;
            int series = 0;
            int columns = Months.Count;
            bool dropTotal = columns > 1 && string.Equals(Months[columns - 1].Title, "Toplam", StringComparison.OrdinalIgnoreCase);
            int used = dropTotal ? columns - 1 : columns;
            if (used <= 0)
                return;
            foreach (WashGroup group in Months)
                series = Math.Max(series, group.Bars == null ? 0 : group.Bars.Count);
            if (series == 0)
                return;
            double pieWidth = Math.Max(160d, width / series);
            double radius = Math.Min(120d, pieWidth / 2d - 36d);
            if (radius < 36d)
                radius = 36d;
            bool solid = _shape == ChartShape.Pie3D;
            double cy = PlotTop + radius + (solid ? 4d : 8d);
            for (int s = 0; s < series; s++)
            {
                double total = 0d;
                var values = new double[used];
                string caption = "";
                for (int i = 0; i < used; i++)
                {
                    WashBar bar = Months[i].Bars != null && s < Months[i].Bars.Count ? Months[i].Bars[s] : null;
                    values[i] = bar == null ? 0d : Math.Abs((double)bar.Value);
                    total += values[i];
                    if (caption.Length == 0 && bar != null)
                        caption = bar.Caption ?? "";
                }
                double cx = pieWidth * s + pieWidth / 2d;
                var title = new TextBlock
                {
                    Text = caption,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Freeze(Color.FromRgb(0x0F, 0x17, 0x2A))
                };
                Canvas.SetLeft(title, cx - radius);
                Canvas.SetTop(title, 0);
                canvas.Children.Add(title);
                if (total <= 0d)
                    continue;
                if (solid)
                    DrawSolidPie(canvas, cx, cy, radius, values, used, total);
                else
                    DrawFlatPie(canvas, cx, cy, radius, values, used, total);
            }
        }

        void DrawFlatPie(Canvas canvas, double cx, double cy, double radius, double[] values, int used, double total)
        {
            double angle = -90d;
            for (int i = 0; i < used; i++)
            {
                if (values[i] <= 0d)
                    continue;
                double sweep = values[i] / total * 360d;
                Brush fill = MonthBrush(i);
                if (sweep >= 359.9d)
                {
                    var disk = new Ellipse { Width = radius * 2, Height = radius * 2, Fill = fill };
                    Canvas.SetLeft(disk, cx - radius);
                    Canvas.SetTop(disk, cy - radius);
                    canvas.Children.Add(disk);
                }
                else
                    canvas.Children.Add(Wedge(cx, cy, radius, angle, sweep, fill));
                PlacePieLabel(canvas, Months[i].Title, cx, cy, radius, radius, angle, sweep);
                angle += sweep;
            }
        }

        void DrawSolidPie(Canvas canvas, double cx, double cy, double radius, double[] values, int used, double total)
        {
            double rx = radius;
            double ry = radius * 0.58d;
            double thick = Math.Max(16d, radius * 0.28d);
            double gap = Math.Max(6d, radius * 0.08d);
            var slices = new List<int>();
            var starts = new double[used];
            var sweeps = new double[used];
            double angle = -90d;
            for (int i = 0; i < used; i++)
            {
                starts[i] = angle;
                sweeps[i] = values[i] <= 0d ? 0d : values[i] / total * 360d;
                if (sweeps[i] > 0d)
                    slices.Add(i);
                angle += sweeps[i];
            }
            slices.Sort((left, right) => ChartPie3D.Frontness(starts[left], sweeps[left]).CompareTo(ChartPie3D.Frontness(starts[right], sweeps[right])));
            foreach (int i in slices)
            {
                double dx;
                double dy;
                ChartPie3D.Explode(starts[i], sweeps[i], gap, rx, ry, out dx, out dy);
                Brush fill = MonthBrush(i);
                ChartPie3D.Slice(canvas, cx + dx, cy + dy, rx, ry, thick, starts[i], sweeps[i], fill, null);
            }
            foreach (int i in slices)
            {
                double dx;
                double dy;
                ChartPie3D.Explode(starts[i], sweeps[i], gap, rx, ry, out dx, out dy);
                PlacePieLabel(canvas, Months[i].Title, cx + dx, cy + dy, rx, ry, starts[i], sweeps[i]);
            }
        }

        static void PlacePieLabel(Canvas canvas, string text, double cx, double cy, double rx, double ry, double start, double sweep)
        {
            if (sweep < 18d)
                return;
            Point at = ChartPie3D.LabelPoint(cx, cy, rx, ry, start, sweep);
            var tag = new TextBlock
            {
                Text = text,
                FontSize = 10,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold
            };
            Canvas.SetLeft(tag, at.X - 16);
            Canvas.SetTop(tag, at.Y - 8);
            canvas.Children.Add(tag);
        }

        static System.Windows.Shapes.Path Wedge(double cx, double cy, double radius, double start, double sweep, Brush brush)
        {
            double a0 = start * Math.PI / 180d;
            double a1 = (start + sweep) * Math.PI / 180d;
            var figure = new PathFigure { StartPoint = new Point(cx, cy), IsClosed = true };
            figure.Segments.Add(new LineSegment(new Point(cx + Math.Cos(a0) * radius, cy + Math.Sin(a0) * radius), true));
            figure.Segments.Add(new ArcSegment(
                new Point(cx + Math.Cos(a1) * radius, cy + Math.Sin(a1) * radius),
                new Size(radius, radius),
                0,
                sweep > 180d,
                SweepDirection.Clockwise,
                true));
            var geometry = new PathGeometry();
            geometry.Figures.Add(figure);
            geometry.Freeze();
            return new System.Windows.Shapes.Path { Data = geometry, Fill = brush };
        }

        Brush MonthBrush(int month)
        {
            Color[] colors =
            {
                Color.FromRgb(0x1D, 0x4E, 0xD8),
                Color.FromRgb(0x15, 0x80, 0x3D),
                Color.FromRgb(0xC2, 0x41, 0x0C),
                Color.FromRgb(0x6D, 0x28, 0xD9),
                Color.FromRgb(0x0F, 0x76, 0x6E),
                Color.FromRgb(0xB4, 0x53, 0x09),
                Color.FromRgb(0xBE, 0x12, 0x3C),
                Color.FromRgb(0x1E, 0x40, 0xAF),
                Color.FromRgb(0x4D, 0x7C, 0x0F),
                Color.FromRgb(0x7C, 0x3A, 0xED),
                Color.FromRgb(0x0E, 0x74, 0x90),
                Color.FromRgb(0xB9, 0x1C, 0x1C)
            };
            int index = month < 0 ? 0 : month % colors.Length;
            return Freeze(colors[index]);
        }

        void ClearChart()
        {
            Totals = new List<WashBar>();
            Legend = new List<WashBar>();
            Months = new List<WashGroup>();
            TableRows = new List<WashTableRow>();
            ColumnWidth = 72;
            BarWidth = 16;
            AxisTop = "";
            AxisMid = "";
            AxisTicks = Ticks(0, 0);
            AxisBottom = "0";
            PlotCaption = "";
            PlotVisibility = Visibility.Collapsed;
            EmptyVisibility = Visibility.Visible;
            ClassicVisibility = Visibility.Collapsed;
            TrendVisibility = Visibility.Collapsed;
            PieVisibility = Visibility.Collapsed;
            TrackVisibility = Visibility.Collapsed;
            BaseVisibility = Visibility.Collapsed;
        }
    }
}
