using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;

namespace BudgetManagementModule.PresentationModels
{
    public partial class YearComparePM : BudgetPMBase
    {
        void ShowChart()
        {
            PullChoice();
            DataRow row = CurrentGridRow("gridYearCompare");
            if (row == null)
            {
                Warn(Text("Grafik için bir satır seçin."));
                return;
            }
            ChartSeriesColors.Current.Load(BudgetDb.CompanyId);
            ValueSelection choice = _choice ?? ValueSelection.Reels();
            List<ChartSeries> series = ChartSeriesOf(choice);
            if (series.Count == 0)
            {
                Warn(Text("Yıl Veri Değerleri seçilmedi."));
                return;
            }
            int[] months = _period == "Yıllık" ? Enumerable.Range(1, 12).ToArray() : ColumnMonths();
            if (months.Length == 0)
            {
                Warn(Text("Ay seçilmedi."));
                return;
            }
            string title = (BudgetDb.Str(row["Code"]) + " " + BudgetDb.Str(row["Name"])).Trim();
            if (title.Length == 0)
                title = Text("Karşılaştırma");
            var groups = new List<ChartGroup>();
            foreach (int month in months)
            {
                var bars = new List<ChartBar>();
                foreach (ChartSeries item in series)
                    bars.Add(new ChartBar(item.Caption, item.Brush, MonthAmount(row, month, item.Field)));
                groups.Add(new ChartGroup(BudgetManagementConsts.MonthName(month), bars));
            }
            string period = _period == "Yıllık" ? "Yıllık" : _period == "Dönemsel" ? "Dönemsel" : "Aylık";
            string values = string.Join(", ", series.Select(item => item.Caption));
            Rect work = SystemParameters.WorkArea;
            Window window = new Window
            {
                Title = title,
                WindowStartupLocation = WindowStartupLocation.Manual,
                WindowState = WindowState.Maximized,
                Left = work.Left,
                Top = work.Top,
                Width = work.Width,
                Height = work.Height,
                MinWidth = 960,
                MinHeight = 640,
                Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
                Content = ChartPage(title, period, values, groups)
            };
            window.Show();
        }

        List<ChartSeries> ChartSeriesOf(ValueSelection choice)
        {
            int compare = CompareYear > 0 ? CompareYear : Year - 1;
            var list = new List<ChartSeries>();
            if (choice.SelBudget)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.SelBudgetKey, Year, compare), "BudgetThis", ChartSeriesColors.Current.Budget));
            if (choice.SelReel)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.SelReelKey, Year, compare), "ActualThis", ChartSeriesColors.Current.Reel));
            if (choice.CmpBudget)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.CmpBudgetKey, Year, compare), "BudgetPrior", ChartSeriesColors.Current.CompareBudget));
            if (choice.CmpReel)
                list.Add(new ChartSeries(YearComparePolicy.Caption(YearComparePolicy.CmpReelKey, Year, compare), "ActualPrior", ChartSeriesColors.Current.CompareReel));
            return list;
        }

        decimal MonthAmount(DataRow row, int month, string field)
        {
            string pivot = "PvM" + month.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(2, '0') + PivotField(field);
            if (row.Table.Columns.Contains(pivot))
                return BudgetDb.Dec(row[pivot]);
            if (_source == null || !_source.Columns.Contains(field))
                return 0m;
            int sira = row.Table.Columns.Contains("Sira") ? BudgetDb.Int(row["Sira"]) : 0;
            string name = BudgetDb.Str(row["Name"]);
            string code = BudgetDb.Str(row["Code"]);
            decimal sum = 0m;
            foreach (DataRow source in _source.Rows)
            {
                if (BudgetDb.Int(source["Month"]) != month || !SameChartLine(source, sira, name, code))
                    continue;
                sum += BudgetDb.Dec(source[field]);
            }
            return sum;
        }

        static string PivotField(string sourceField)
        {
            if (sourceField == "BudgetThis")
                return "SelBudget";
            if (sourceField == "ActualThis")
                return "SelActual";
            if (sourceField == "BudgetPrior")
                return "CmpBudget";
            return "CmpActual";
        }

        static bool SameChartLine(DataRow source, int sira, string name, string code)
        {
            if (sira > 0 && source.Table.Columns.Contains("Sira") && BudgetDb.Int(source["Sira"]) == sira)
                return true;
            if (!string.Equals(BudgetDb.Str(source["Name"]), name, StringComparison.OrdinalIgnoreCase))
                return false;
            string shown = ShownCode(source);
            return string.Equals(shown, code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(BudgetDb.Str(source["Code"]), code, StringComparison.OrdinalIgnoreCase);
        }

        static UIElement ChartPage(string title, string period, string values, List<ChartGroup> groups)
        {
            var root = new Grid { Margin = new Thickness(16, 14, 16, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            UIElement header = ChartHeader(title, period, values, groups);
            var plotHost = new Grid();
            var tableHost = new ContentControl();
            Grid.SetRow(plotHost, 1);
            Grid.SetRow(tableHost, 2);
            root.Children.Add(header);
            root.Children.Add(plotHost);
            root.Children.Add(tableHost);
            double drawnWidth = -1;
            double drawnHeight = -1;
            bool queued = false;
            void Draw()
            {
                double width = root.ActualWidth;
                double plotHeight = plotHost.ActualHeight;
                if (width < 80 || plotHeight < 80)
                    return;
                if (Math.Abs(width - drawnWidth) < 1 && Math.Abs(plotHeight - drawnHeight) < 1)
                    return;
                drawnWidth = width;
                drawnHeight = plotHeight;
                plotHost.Children.Clear();
                plotHost.Children.Add(ChartPlot(groups, width, plotHeight));
                tableHost.Content = ChartTable(groups, width);
            }
            void RequestDraw()
            {
                if (queued)
                    return;
                queued = true;
                root.Dispatcher.BeginInvoke(new Action(() =>
                {
                    queued = false;
                    Draw();
                }), DispatcherPriority.ContextIdle);
            }
            root.Loaded += (sender, args) => RequestDraw();
            root.SizeChanged += (sender, args) => RequestDraw();
            plotHost.SizeChanged += (sender, args) => RequestDraw();
            return root;
        }

        static UIElement ChartHeader(string title, string period, string values, List<ChartGroup> groups)
        {
            var header = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 14) };
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var excel = new Button
            {
                Content = "Excel Aktar",
                MinWidth = 108,
                MinHeight = 28,
                Margin = new Thickness(12, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4)
            };
            excel.Click += (sender, args) => ExportChart(title, period, values, groups);
            actions.Children.Add(excel);
            DockPanel.SetDock(actions, Dock.Right);
            header.Children.Add(actions);
            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24, 0, 0, 0) };
            if (groups.Count > 0)
            {
                foreach (ChartBar bar in groups[0].Bars)
                    legend.Children.Add(LegendItem(bar.Caption, bar.Brush));
            }
            DockPanel.SetDock(legend, Dock.Right);
            header.Children.Add(legend);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                VerticalAlignment = VerticalAlignment.Center
            });
            left.Children.Add(InfoChip("Dönem", period));
            left.Children.Add(InfoChip("Yıl Veri Değerleri", values));
            header.Children.Add(left);
            return header;
        }

        static UIElement SideCaption(string caption, Brush brush)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Height = 22 };
            item.Children.Add(new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            item.Children.Add(new TextBlock
            {
                Text = caption,
                Margin = new Thickness(6, 0, 4, 0),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            return item;
        }

        static UIElement LegendItem(string caption, Brush brush)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            item.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = brush,
                VerticalAlignment = VerticalAlignment.Center
            });
            item.Children.Add(new TextBlock
            {
                Text = caption,
                Margin = new Thickness(6, 0, 0, 0),
                Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                VerticalAlignment = VerticalAlignment.Center
            });
            return item;
        }

        static UIElement InfoChip(string label, string value)
        {
            var chip = new Border
            {
                Margin = new Thickness(16, 0, 0, 0),
                Padding = new Thickness(10, 4, 10, 4),
                Background = new SolidColorBrush(Color.FromRgb(0xF8, 0xFA, 0xFC)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                VerticalAlignment = VerticalAlignment.Center
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = label, FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)) });
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A)),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 420
            });
            chip.Child = stack;
            return chip;
        }

        const double ChartCardPad = 14;
        const double ChartLegend = 118;
        const double ChartGutter = 150;
        const double ChartValueFont = 10;
        const double ChartValueHeight = 16;
        const double ChartValueGap = 8;
        const double ChartHeaderGap = 22;
        const double ChartValueStack = 4;

        static double ChartMonthWidth(double width, int monthCount)
        {
            int count = Math.Max(1, monthCount);
            double inner = Math.Max(0, width - ChartCardPad * 2);
            return Math.Max(0, (inner - ChartLegend - ChartGutter) / count);
        }

        static UIElement ChartPlot(List<ChartGroup> groups, double width, double plotHeight)
        {
            const double depth = 5;
            int series = groups.Count == 0 ? 1 : Math.Max(1, groups[0].Bars.Count);
            int monthCount = Math.Max(1, groups.Count);
            double labelRoom = ChartHeaderGap + series * (ChartValueHeight + ChartValueStack) + ChartValueGap + depth;
            double barMax = Math.Max(180, plotHeight - 64);
            double column = ChartMonthWidth(width, monthCount);
            double face = Math.Max(10, (column - 18) / series - depth);
            decimal peak = 0m;
            decimal floor = 0m;
            foreach (ChartGroup group in groups)
            {
                foreach (ChartBar bar in group.Bars)
                {
                    peak = Math.Max(peak, bar.Value);
                    floor = Math.Min(floor, bar.Value);
                }
            }
            if (peak == floor)
                peak = floor + 1m;
            double span = (double)(peak - floor);
            var card = new Border
            {
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(ChartCardPad, 12, ChartCardPad, 12),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12)
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var legendHost = new Grid { Width = ChartLegend, Height = barMax + 64, VerticalAlignment = VerticalAlignment.Bottom };
            legendHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
            legendHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(barMax) });
            var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (groups.Count > 0)
            {
                foreach (ChartBar sample in groups[0].Bars)
                    legend.Children.Add(SideCaption(sample.Caption, sample.Brush));
            }
            Grid.SetRow(legend, 1);
            legendHost.Children.Add(legend);
            row.Children.Add(legendHost);
            var axis = new Grid { Width = ChartGutter - 6, Height = barMax + 64, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 6, 0) };
            axis.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            axis.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            axis.RowDefinitions.Add(new RowDefinition { Height = new GridLength(barMax) });
            var ticks = new Grid { Height = barMax };
            double scale = Math.Max(1, barMax - labelRoom);
            for (int slice = 0; slice <= 4; slice++)
            {
                decimal mark = peak - (peak - floor) * slice / 4m;
                double y = span <= 0d ? labelRoom : labelRoom + (double)(peak - mark) / span * scale;
                var label = new TextBlock
                {
                    Text = Compact(mark),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, y - 6, 0, 0)
                };
                ticks.Children.Add(label);
            }
            Grid.SetRow(ticks, 2);
            axis.Children.Add(ticks);
            row.Children.Add(axis);
            double[] labelY = ChartLabelYs(groups, column, face, depth, barMax, peak, span, labelRoom);
            var months = new StackPanel { Orientation = Orientation.Horizontal };
            for (int index = 0; index < groups.Count; index++)
            {
                int count = groups[index].Bars.Count;
                double[] monthY = new double[count];
                for (int bar = 0; bar < count; bar++)
                    monthY[bar] = labelY[index * series + bar];
                months.Children.Add(MonthColumn(groups[index], index, column, face, depth, barMax, peak, span, labelRoom, monthY));
            }
            row.Children.Add(months);
            card.Child = row;
            return card;
        }

        static UIElement MonthColumn(ChartGroup group, int index, double column, double face, double depth, double barMax, decimal peak, double span, double labelRoom, double[] labelY)
        {
            Brush zebra = MonthZebra(index);
            var stack = new StackPanel { Width = column };
            stack.Children.Add(new Border
            {
                Height = 26,
                Margin = new Thickness(2, 2, 2, 4),
                Background = zebra,
                CornerRadius = new CornerRadius(8),
                Child = new TextBlock
                {
                    Text = group.Month,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.Black
                }
            });
            stack.Children.Add(SliceNames(group, face, depth));
            var plot = new StackPanel { Orientation = Orientation.Horizontal, Height = barMax, HorizontalAlignment = HorizontalAlignment.Center, Background = zebra };
            for (int bar = 0; bar < group.Bars.Count; bar++)
                plot.Children.Add(BarColumn(group.Bars[bar], face, depth, barMax, peak, span, labelRoom, group.Month, labelY[bar]));
            stack.Children.Add(plot);
            return stack;
        }

        static UIElement SliceNames(ChartGroup group, double face, double depth)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Height = 32,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            foreach (ChartBar bar in group.Bars)
            {
                string line1;
                string line2;
                SplitCaption(bar.Caption, out line1, out line2);
                var name = new StackPanel { Width = face + depth + 4, VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(SliceLine(line1));
                name.Children.Add(SliceLine(line2));
                row.Children.Add(name);
            }
            return row;
        }

        static TextBlock SliceLine(string text)
        {
            return new TextBlock
            {
                Text = text ?? "",
                FontSize = 9,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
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

        static Brush MonthZebra(int index)
        {
            string key = index % 2 == 0 ? "CHART_MONTH_A" : "CHART_MONTH_B";
            string fallback = index % 2 == 0 ? "#DBEAFE" : "#DCFCE7";
            return SectionBrush(key, fallback);
        }

        static Brush SectionBrush(string key, string fallback)
        {
            ReportSectionPaint.Section section = ReportSectionPaint.Color(key, BudgetDb.CompanyId);
            Color color;
            if (section != null && TryHex(section.Back, out color))
                return Freeze(color);
            if (TryHex(fallback, out color))
                return Freeze(color);
            return Brushes.White;
        }

        static bool TryHex(string text, out Color color)
        {
            color = default;
            string raw = ReportSectionPaint.ColorOf(text);
            if (string.IsNullOrEmpty(raw) || raw.Length != 7)
                return false;
            color = Color.FromRgb(
                Convert.ToByte(raw.Substring(1, 2), 16),
                Convert.ToByte(raw.Substring(3, 2), 16),
                Convert.ToByte(raw.Substring(5, 2), 16));
            return true;
        }

        static UIElement BarColumn(ChartBar bar, double face, double depth, double barMax, decimal peak, double span, double labelRoom, string month, double labelY)
        {
            double top;
            double bottom;
            double capY;
            BarEnds(bar.Value, barMax, peak, span, labelRoom, depth, out top, out bottom, out capY);
            var host = new Grid
            {
                Width = face + depth + 4,
                Height = barMax,
                ClipToBounds = false,
                ToolTip = bar.Caption + " · " + month + " · " + bar.Value.ToString("N2", BudgetManagementConsts.Turkish)
            };
            Color color = bar.Brush is SolidColorBrush solid ? solid.Color : Colors.SteelBlue;
            if (bottom - top >= 0.5d && bar.Value != 0m)
            {
                host.Children.Add(Face(Box(new Rect(0, top, face, bottom - top)), bar.Brush));
                double shift = bar.Value > 0m ? -depth : depth;
                double cap = bar.Value > 0m ? top : bottom;
                host.Children.Add(Face(Quad(0, cap, depth, cap + shift, face + depth, cap + shift, face, cap), Freeze(Shift(color, 0.42))));
                host.Children.Add(Face(Quad(face, top, face + depth, top + shift, face + depth, bottom + shift, face, bottom), Freeze(Shift(color, -0.32))));
            }
            host.Children.Add(new TextBlock
            {
                Text = bar.Value.ToString("N2", BudgetManagementConsts.Turkish),
                FontSize = ChartValueFont,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, labelY, 0, 0),
                ToolTip = bar.Caption + " · " + month + " · " + bar.Value.ToString("N2", BudgetManagementConsts.Turkish)
            });
            return host;
        }

        static double[] ChartLabelYs(List<ChartGroup> groups, double column, double face, double depth, double barMax, decimal peak, double span, double labelRoom)
        {
            int months = groups.Count;
            int series = months == 0 ? 0 : groups[0].Bars.Count;
            int total = months * series;
            var y = new double[total];
            if (total == 0)
                return y;
            double colW = face + depth + 4;
            double barsWidth = series * colW;
            double inset = Math.Max(0, (column - barsWidth) / 2d);
            var desired = new double[total];
            var x = new double[total];
            var w = new double[total];
            var positive = new bool[total];
            int slot = 0;
            for (int month = 0; month < months; month++)
            {
                for (int bar = 0; bar < series; bar++)
                {
                    ChartBar item = groups[month].Bars[bar];
                    string text = item.Value.ToString("N2", BudgetManagementConsts.Turkish);
                    double top;
                    double bottom;
                    double capY;
                    BarEnds(item.Value, barMax, peak, span, labelRoom, depth, out top, out bottom, out capY);
                    double raw = item.Value >= 0m
                        ? capY - ChartValueGap - ChartValueHeight
                        : capY + ChartValueGap;
                    desired[slot] = Math.Max(ChartHeaderGap, Math.Min(barMax - ChartValueHeight, raw));
                    w[slot] = LabelWidth(text);
                    x[slot] = month * column + inset + bar * colW + (colW - w[slot]) / 2d;
                    positive[slot] = item.Value >= 0m;
                    slot++;
                }
            }
            return PlaceLabels(desired, x, w, positive, ChartValueHeight, ChartValueStack, ChartHeaderGap, barMax - ChartValueHeight);
        }

        static double[] PlaceLabels(double[] desired, double[] x, double[] w, bool[] positive, double height, double gap, double minY, double maxY)
        {
            int count = desired.Length;
            var y = new double[count];
            int[] order = Enumerable.Range(0, count).OrderBy(index => desired[index]).ThenBy(index => index).ToArray();
            var placed = new List<int>();
            foreach (int index in order)
            {
                double candidate = Math.Max(minY, Math.Min(maxY, desired[index]));
                for (int step = 0; step < count + 1; step++)
                {
                    int hit = -1;
                    foreach (int other in placed)
                    {
                        if (LabelsOverlap(x[index], candidate, w[index], height, x[other], y[other], w[other], height))
                        {
                            hit = other;
                            break;
                        }
                    }
                    if (hit < 0)
                        break;
                    double up = y[hit] - height - gap;
                    double down = y[hit] + height + gap;
                    double next;
                    if (positive[index] && up >= minY)
                        next = up;
                    else if (down <= maxY)
                        next = down;
                    else if (up >= minY)
                        next = up;
                    else
                        break;
                    if (Math.Abs(next - candidate) < 0.5d)
                        break;
                    candidate = next;
                }
                y[index] = Math.Max(minY, Math.Min(maxY, candidate));
                placed.Add(index);
            }
            return y;
        }

        static bool LabelsOverlap(double x, double y, double w, double h, double otherX, double otherY, double otherW, double otherH)
        {
            const double pad = 3;
            return x < otherX + otherW + pad && x + w + pad > otherX && y < otherY + otherH + pad && y + h + pad > otherY;
        }

        static double LabelWidth(string text)
        {
            var formatted = new FormattedText(
                text ?? "",
                BudgetManagementConsts.Turkish,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                ChartValueFont,
                Brushes.Black,
                1d);
            return Math.Max(ChartValueHeight, formatted.Width);
        }

        static void BarEnds(decimal value, double barMax, decimal peak, double span, double labelRoom, double depth, out double top, out double bottom, out double capY)
        {
            double scale = Math.Max(1, barMax - labelRoom);
            double yValue = span <= 0d ? labelRoom : labelRoom + (double)(peak - value) / span * scale;
            double yZero = span <= 0d ? labelRoom : labelRoom + (double)peak / span * scale;
            top = Math.Min(yValue, yZero);
            bottom = Math.Max(yValue, yZero);
            capY = value >= 0m ? top - depth : bottom;
        }

        static Path Face(Geometry data, Brush fill)
        {
            return new Path { Data = data, Fill = fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        }

        static UIElement ChartTable(List<ChartGroup> groups, double width)
        {
            int months = Math.Max(1, groups.Count);
            double cell = ChartMonthWidth(width, months);
            var card = new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(ChartCardPad, 8, ChartCardPad, 10),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ChartLegend + ChartGutter) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var labels = new StackPanel();
            labels.Children.Add(new Border { Height = 26, BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)), BorderThickness = new Thickness(0, 0, 0, 1) });
            int series = groups.Count == 0 ? 0 : groups[0].Bars.Count;
            for (int s = 0; s < series; s++)
            {
                ChartBar sample = groups[0].Bars[s];
                var line = new StackPanel { Orientation = Orientation.Horizontal, Height = 28 };
                line.Children.Add(new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = sample.Brush,
                    VerticalAlignment = VerticalAlignment.Center
                });
                line.Children.Add(new TextBlock
                {
                    Text = sample.Caption,
                    Margin = new Thickness(8, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                labels.Children.Add(line);
            }
            var body = new StackPanel();
            var heads = new StackPanel { Orientation = Orientation.Horizontal, Height = 26 };
            for (int month = 0; month < groups.Count; month++)
            {
                ChartGroup group = groups[month];
                heads.Children.Add(new Border
                {
                    Width = cell,
                    Background = MonthZebra(month),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Child = new TextBlock
                    {
                        Text = group.Month,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                        FontSize = 11,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x0F, 0x17, 0x2A))
                    }
                });
            }
            body.Children.Add(heads);
            for (int s = 0; s < series; s++)
            {
                var cells = new StackPanel { Orientation = Orientation.Horizontal, Height = 28 };
                for (int month = 0; month < groups.Count; month++)
                {
                    ChartBar bar = groups[month].Bars[s];
                    cells.Children.Add(new Border
                    {
                        Width = cell,
                        Background = MonthZebra(month),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(0xF1, 0xF5, 0xF9)),
                        BorderThickness = new Thickness(0, 0, 0, 1),
                        Child = new TextBlock
                        {
                            Text = bar.Value.ToString("N2", BudgetManagementConsts.Turkish),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center,
                            FontSize = 11,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = Brushes.Black
                        }
                    });
                }
                body.Children.Add(cells);
            }
            Grid.SetColumn(body, 1);
            grid.Children.Add(labels);
            grid.Children.Add(body);
            card.Child = grid;
            return card;
        }

        static void ExportChart(string title, string period, string values, List<ChartGroup> groups)
        {
            if (groups.Count == 0 || groups[0].Bars.Count == 0)
                return;
            const int header = 5;
            const string sheetName = "Grafik";
            int series = groups[0].Bars.Count;
            var colors = new List<string>();
            var categories = new List<string>();
            var seriesNames = new List<string>();
            var seriesValues = new List<IList<decimal>>();
            foreach (ChartGroup group in groups)
                categories.Add(group.Month ?? "");
            for (int row = 0; row < series; row++)
            {
                seriesNames.Add(groups[0].Bars[row].Caption ?? "");
                var numbers = new List<decimal>();
                for (int column = 0; column < groups.Count; column++)
                    numbers.Add(groups[column].Bars[row].Value);
                colors.Add(Hex(groups[0].Bars[row].Brush));
                seriesValues.Add(numbers);
            }
            string chartTitle = title ?? "";
            if (!string.IsNullOrWhiteSpace(period))
                chartTitle += " · " + period;
            if (!string.IsNullOrWhiteSpace(values))
                chartTitle += " · " + values;
            string path = ExcelWrite.Prepare(title + " grafik");
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add(sheetName);
                sheet.Cell(1, 1).Value = BudgetTitle.Words(title ?? "");
                sheet.Cell(1, 1).Style.Font.Bold = true;
                sheet.Cell(1, 1).Style.Font.FontSize = 14;
                sheet.Cell(2, 1).Value = "Dönem";
                sheet.Cell(2, 1).Style.Font.Bold = true;
                sheet.Cell(2, 2).Value = period ?? "";
                sheet.Cell(3, 1).Value = "Yıl Veri Değerleri";
                sheet.Cell(3, 1).Style.Font.Bold = true;
                sheet.Cell(3, 2).Value = values ?? "";
                ExcelWrite.Header(sheet.Cell(header, 1), "Değer");
                for (int month = 0; month < groups.Count; month++)
                    ExcelWrite.Header(sheet.Cell(header, month + 2), groups[month].Month);
                for (int row = 0; row < series; row++)
                {
                    ExcelWrite.Header(sheet.Cell(header + 1 + row, 1), seriesNames[row]);
                    for (int month = 0; month < groups.Count; month++)
                    {
                        IXLCell cell = sheet.Cell(header + 1 + row, month + 2);
                        cell.Value = seriesValues[row][month];
                        cell.Style.NumberFormat.Format = "#,##0.00";
                    }
                }
                sheet.SheetView.FreezeRows(header);
                sheet.Columns().AdjustToContents();
                ReportStamp.Save(book, path);
            }
            WashKgExcelChart.Add(path, sheetName, header, series, groups.Count, chartTitle, colors, categories, seriesValues, seriesNames);
            ExcelWrite.Show(path);
        }

        static string Hex(Brush brush)
        {
            SolidColorBrush solid = brush as SolidColorBrush;
            if (solid == null)
                return "1D4ED8";
            Color color = solid.Color;
            return color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        static string Compact(decimal value)
        {
            decimal abs = Math.Abs(value);
            string sign = value < 0m ? "-" : "";
            if (abs >= 1000000m)
                return sign + (abs / 1000000m).ToString("0.#", BudgetManagementConsts.Turkish) + " Mn";
            if (abs >= 1000m)
                return sign + (abs / 1000m).ToString("0.#", BudgetManagementConsts.Turkish) + " B";
            return value.ToString("N0", BudgetManagementConsts.Turkish);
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

        static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
                brush.Freeze();
            return brush;
        }

        sealed class ChartSeries
        {
            public readonly string Caption;
            public readonly string Field;
            public readonly Brush Brush;
            public ChartSeries(string caption, string field, Brush brush)
            {
                Caption = caption;
                Field = field;
                Brush = brush ?? Brushes.SteelBlue;
            }
        }

        sealed class ChartGroup
        {
            public readonly string Month;
            public readonly List<ChartBar> Bars;
            public ChartGroup(string month, List<ChartBar> bars)
            {
                Month = month;
                Bars = bars;
            }
        }

        sealed class ChartBar
        {
            public readonly string Caption;
            public readonly Brush Brush;
            public readonly decimal Value;
            public ChartBar(string caption, Brush brush, decimal value)
            {
                Caption = caption;
                Brush = brush;
                Value = value;
            }
        }
    }
}
