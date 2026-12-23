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
        void ExportExcel()
        {
            if (Months == null || Months.Count == 0 || TableRows == null || TableRows.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            string sheetName = _page == PageGroup ? "Butce Grup" : _profit ? (_profitKind == 2 ? "E Bitda" : _profitKind == 1 ? "Amortisman Haric" : "Kar Zarar") : _page == PageNet ? "Net Gelir" : "Yıkama Kg";
            string name = ChartTitle;
            if (!string.IsNullOrWhiteSpace(PeriodLabel))
                name += " " + PeriodLabel;
            string title = ChartTitle;
            if (!string.IsNullOrWhiteSpace(PeriodLabel))
                title += " · " + PeriodLabel;
            if (!string.IsNullOrWhiteSpace(ValueLabel))
                title += " · " + ValueLabel;
            const int header = 5;
            var colors = new List<string>();
            var categories = new List<string>();
            var seriesNames = new List<string>();
            var seriesValues = new List<IList<decimal>>();
            foreach (WashGroup month in Months)
                categories.Add(month.Title ?? "");
            for (int row = 0; row < TableRows.Count; row++)
            {
                seriesNames.Add(TableRows[row].Caption ?? "");
                var numbers = new List<decimal>();
                string color = "1D4ED8";
                for (int column = 0; column < Months.Count; column++)
                {
                    WashBar bar = Months[column].Bars != null && row < Months[column].Bars.Count ? Months[column].Bars[row] : null;
                    numbers.Add(bar == null ? 0m : bar.Value);
                    if (column == 0 && bar != null)
                        color = Hex(bar.Brush);
                }
                colors.Add(color);
                seriesValues.Add(numbers);
            }
            string path = ExcelWrite.Prepare(name);
            using (XLWorkbook book = new XLWorkbook())
            {
                IXLWorksheet sheet = book.Worksheets.Add(sheetName);
                sheet.Cell(1, 1).Value = BudgetTitle.Words(ChartTitle);
                sheet.Cell(1, 1).Style.Font.Bold = true;
                sheet.Cell(1, 1).Style.Font.FontSize = 14;
                sheet.Cell(2, 1).Value = "Dönem";
                sheet.Cell(2, 2).Value = PeriodLabel ?? "";
                sheet.Cell(3, 1).Value = "Yıl Veri Değerleri";
                sheet.Cell(3, 2).Value = ValueLabel ?? "";
                ExcelWrite.Header(sheet.Cell(header, 1), "");
                for (int column = 0; column < Months.Count; column++)
                    ExcelWrite.Header(sheet.Cell(header, column + 2), Months[column].Title);
                for (int row = 0; row < TableRows.Count; row++)
                {
                    ExcelWrite.Header(sheet.Cell(header + 1 + row, 1), seriesNames[row]);
                    for (int column = 0; column < seriesValues[row].Count; column++)
                    {
                        IXLCell cell = sheet.Cell(header + 1 + row, column + 2);
                        cell.Value = seriesValues[row][column];
                        cell.Style.NumberFormat.Format = _page == PageNet ? "#,##0.00" : "#,##0";
                    }
                }
                sheet.SheetView.FreezeRows(header);
                sheet.Columns().AdjustToContents();
                ReportStamp.Save(book, path);
            }
            WashKgExcelChart.Add(path, sheetName, header, TableRows.Count, Months.Count, title, colors, categories, seriesValues, seriesNames);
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

        void PrintChart()
        {
            FrameworkElement header = FCtrl("ChartHeader") as FrameworkElement;
            FrameworkElement cards = FCtrl("ChartCards") as FrameworkElement;
            if (header == null || header.ActualWidth < 1)
            {
                Warn(Text("Yazdırılacak grafik yok."));
                return;
            }

            PrintDialog dialog = new PrintDialog();
            try
            {
                if (dialog.PrintTicket == null)
                    dialog.PrintTicket = new PrintTicket();
                dialog.PrintTicket.PageOrientation = PageOrientation.Landscape;
            }
            catch (Exception ex)
            {
                Warn(Text("Yazıcı yatay sayfa düzenini kabul etmedi.") + " " + ex.Message);
            }

            bool? accepted;
            try
            {
                accepted = dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            if (accepted != true)
                return;

            FrameworkElement button = FCtrl("ChartActions") as FrameworkElement;
            FrameworkElement axis = FCtrl("ChartSide") as FrameworkElement ?? FCtrl("ChartAxis") as FrameworkElement;
            FrameworkElement months = FCtrl("ChartColumns") as FrameworkElement ?? FCtrl("ChartMonths") as FrameworkElement;
            FrameworkElement empty = FCtrl("ChartEmpty") as FrameworkElement;
            FrameworkElement tableLabels = FCtrl("ChartTableLabels") as FrameworkElement;
            FrameworkElement tableBody = FCtrl("ChartTableBody") as FrameworkElement;
            Visibility buttonVisibility = Visibility.Visible;
            if (button != null)
            {
                buttonVisibility = button.Visibility;
                button.Visibility = Visibility.Collapsed;
                header.UpdateLayout();
            }
            try
            {
                double y = 0;
                double width = header.ActualWidth;
                double height = header.ActualHeight;
                if (cards != null)
                {
                    width = Math.Max(width, cards.ActualWidth);
                    height += 14 + cards.ActualHeight;
                }
                bool plot = PlotVisibility == Visibility.Visible && months != null && months.ActualWidth > 1 && months.ActualHeight > 1;
                double axisW = plot && axis != null ? axis.ActualWidth : 0;
                double axisH = plot && axis != null ? axis.ActualHeight : 0;
                double monthsW = plot ? months.ActualWidth : 0;
                double monthsH = plot ? months.ActualHeight : 0;
                if (plot)
                {
                    width = Math.Max(width, axisW + monthsW);
                    height += 14 + Math.Max(axisH, monthsH);
                }
                else if (EmptyVisibility == Visibility.Visible && empty != null)
                    height += 14 + Math.Max(24, empty.ActualHeight);
                bool table = PlotVisibility == Visibility.Visible && tableBody != null && tableBody.ActualWidth > 1 && tableBody.ActualHeight > 1;
                double tableLabelsW = table && tableLabels != null ? tableLabels.ActualWidth : 0;
                if (table)
                {
                    width = Math.Max(width, tableLabelsW + tableBody.ActualWidth);
                    height += 14 + Math.Max(tableBody.ActualHeight, tableLabels != null ? tableLabels.ActualHeight : 0);
                }
                if (width < 1 || height < 1)
                {
                    Warn(Text("Yazdırılacak grafik yok."));
                    return;
                }

                const double margin = 28;
                double availW = Math.Max(1, dialog.PrintableAreaWidth - margin * 2);
                double availH = Math.Max(1, dialog.PrintableAreaHeight - margin * 2);
                double scale = Math.Min(availW / width, availH / height);
                if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
                    scale = 1;
                if (scale > 1)
                    scale = 1;
                double offsetX = margin + Math.Max(0, (availW - width * scale) / 2);

                DrawingVisual page = new DrawingVisual();
                using (DrawingContext dc = page.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
                    dc.PushTransform(new TranslateTransform(offsetX, margin));
                    dc.PushTransform(new ScaleTransform(scale, scale));
                    Paint(dc, header, 0, y, header.ActualWidth, header.ActualHeight);
                    y += header.ActualHeight + 14;
                    if (cards != null && cards.ActualHeight > 1)
                    {
                        Paint(dc, cards, 0, y, cards.ActualWidth, cards.ActualHeight);
                        y += cards.ActualHeight + 14;
                    }
                    if (plot)
                    {
                        const double axisGap = 0;
                        double plotW = axisW + axisGap + monthsW;
                        double plotH = Math.Max(axisH, monthsH);
                        Pen border = new Pen(Freeze(Color.FromRgb(0xE2, 0xE8, 0xF0)), 1);
                        border.Freeze();
                        dc.DrawRectangle(Brushes.White, border, new Rect(0, y, plotW, plotH));
                        if (axis != null)
                            Paint(dc, axis, 0, y + Math.Max(0, plotH - axisH), axisW, axisH);
                        Paint(dc, months, axisW + axisGap, y + Math.Max(0, plotH - monthsH), monthsW, monthsH);
                        y += plotH + 14;
                    }
                    else if (EmptyVisibility == Visibility.Visible && empty != null)
                    {
                        Paint(dc, empty, 0, y, Math.Max(empty.ActualWidth, 240), Math.Max(empty.ActualHeight, 24));
                        y += Math.Max(empty.ActualHeight, 24) + 14;
                    }
                    if (table)
                    {
                        if (tableLabels != null)
                            Paint(dc, tableLabels, 0, y, tableLabelsW, tableLabels.ActualHeight);
                        Paint(dc, tableBody, tableLabelsW, y, tableBody.ActualWidth, tableBody.ActualHeight);
                    }
                    dc.Pop();
                    dc.Pop();
                    FormattedText stamp = new FormattedText(
                        ReportStamp.Append(ChartTitle, Year),
                        CultureInfo.GetCultureInfo("tr-TR"),
                        FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"),
                        11,
                        Brushes.Black,
                        1.0);
                    stamp.MaxTextWidth = Math.Max(1, dialog.PrintableAreaWidth - margin * 2);
                    dc.DrawText(stamp, new Point(margin, Math.Max(margin, dialog.PrintableAreaHeight - margin - stamp.Height)));
                }
                string job = ChartTitle;
                if (!string.IsNullOrWhiteSpace(PeriodLabel) || !string.IsNullOrWhiteSpace(ValueLabel))
                    job = ChartTitle + " - " + PeriodLabel + " - " + ValueLabel;
                dialog.PrintVisual(page, job);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
            finally
            {
                if (button != null)
                    button.Visibility = buttonVisibility;
            }
        }

        static void Paint(DrawingContext dc, Visual visual, double x, double y, double width, double height)
        {
            if (visual == null || width < 1 || height < 1)
                return;
            VisualBrush brush = new VisualBrush(visual)
            {
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, width, height),
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, width, height)
            };
            dc.DrawRectangle(brush, null, new Rect(x, y, width, height));
        }
    }
}
