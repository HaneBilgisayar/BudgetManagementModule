using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using D = DocumentFormat.OpenXml.Drawing;
using Xdr = DocumentFormat.OpenXml.Drawing.Spreadsheet;
using SS = DocumentFormat.OpenXml.Spreadsheet;

namespace BudgetManagementModule.Services
{
    /// <summary>Yıkama Kg sayfasındaki ay tablosundan kümelenmiş sütun grafiği kurar.</summary>
    static class WashKgExcelChart
    {
        public static void Add(string path, string sheetName, int headerRow, int seriesCount, int categoryCount, string title, IList<string> colors, IList<string> categories, IList<IList<decimal>> values, IList<string> seriesNames)
        {
            if (string.IsNullOrEmpty(path) || seriesCount < 1 || categoryCount < 1)
                return;
            using (SpreadsheetDocument document = SpreadsheetDocument.Open(path, true))
            {
                WorkbookPart workbook = document.WorkbookPart;
                SS.Sheet sheet = workbook.Workbook.Sheets.Elements<SS.Sheet>().First(item => item.Name == sheetName);
                WorksheetPart worksheet = (WorksheetPart)workbook.GetPartById(sheet.Id);
                DrawingsPart drawings = worksheet.AddNewPart<DrawingsPart>();
                SS.Drawing marker = new SS.Drawing { Id = worksheet.GetIdOfPart(drawings) };
                OpenXmlElement before = worksheet.Worksheet.ChildElements.FirstOrDefault(child =>
                    child is SS.LegacyDrawing
                    || child is SS.LegacyDrawingHeaderFooter
                    || child is SS.Picture
                    || child is SS.OleObjects
                    || child is SS.TableParts);
                if (before != null)
                    worksheet.Worksheet.InsertBefore(marker, before);
                else
                    worksheet.Worksheet.Append(marker);

                ChartPart chartPart = drawings.AddNewPart<ChartPart>();
                chartPart.ChartSpace = Build(sheetName, headerRow, seriesCount, categoryCount, title, colors, categories, values, seriesNames);
                chartPart.ChartSpace.Save();

                int fromRow = headerRow + seriesCount;
                int toRow = fromRow + 18;
                int toColumn = Math.Max(10, categoryCount + 1);
                drawings.WorksheetDrawing = new Xdr.WorksheetDrawing(Anchor(drawings.GetIdOfPart(chartPart), fromRow, toRow, toColumn));
                drawings.WorksheetDrawing.Save();
                worksheet.Worksheet.Save();
                workbook.Workbook.Save();
            }
        }

        static Xdr.TwoCellAnchor Anchor(string chartId, int fromRow, int toRow, int toColumn)
        {
            Xdr.GraphicFrame frame = new Xdr.GraphicFrame { Macro = "" };
            frame.NonVisualGraphicFrameProperties = new Xdr.NonVisualGraphicFrameProperties(
                new Xdr.NonVisualDrawingProperties { Id = 2U, Name = "Yıkama Kg" },
                new Xdr.NonVisualGraphicFrameDrawingProperties(new D.GraphicFrameLocks { NoGrouping = true }));
            frame.Transform = new Xdr.Transform(
                new D.Offset { X = 0L, Y = 0L },
                new D.Extents { Cx = 0L, Cy = 0L });
            frame.Append(new D.Graphic(
                new D.GraphicData(new C.ChartReference { Id = chartId })
                {
                    Uri = "http://schemas.openxmlformats.org/drawingml/2006/chart"
                }));
            return new Xdr.TwoCellAnchor(
                Marker(0, fromRow),
                Marker(toColumn, toRow),
                frame,
                new Xdr.ClientData());
        }

        static Xdr.MarkerType Marker(int column, int row)
        {
            // FromMarker and ToMarker share the same child shape.
            if (column == 0 && row >= 0)
                return new Xdr.FromMarker(
                    new Xdr.ColumnId(column.ToString(CultureInfo.InvariantCulture)),
                    new Xdr.ColumnOffset("0"),
                    new Xdr.RowId(row.ToString(CultureInfo.InvariantCulture)),
                    new Xdr.RowOffset("0"));
            return new Xdr.ToMarker(
                new Xdr.ColumnId(column.ToString(CultureInfo.InvariantCulture)),
                new Xdr.ColumnOffset("0"),
                new Xdr.RowId(row.ToString(CultureInfo.InvariantCulture)),
                new Xdr.RowOffset("0"));
        }

        static C.ChartSpace Build(string sheetName, int headerRow, int seriesCount, int categoryCount, string title, IList<string> colors, IList<string> categories, IList<IList<decimal>> values, IList<string> seriesNames)
        {
            C.BarChart bars = new C.BarChart();
            bars.Append(new C.BarDirection { Val = C.BarDirectionValues.Column });
            bars.Append(new C.BarGrouping { Val = C.BarGroupingValues.Clustered });
            bars.Append(new C.VaryColors { Val = false });
            string sheet = "'" + (sheetName ?? "").Replace("'", "''") + "'";
            string first = Column(2);
            string last = Column(1 + categoryCount);
            string cats = sheet + "!$" + first + "$" + headerRow.ToString(CultureInfo.InvariantCulture) + ":$" + last + "$" + headerRow.ToString(CultureInfo.InvariantCulture);
            for (int series = 0; series < seriesCount; series++)
            {
                int row = headerRow + 1 + series;
                string rowText = row.ToString(CultureInfo.InvariantCulture);
                string name = seriesNames != null && series < seriesNames.Count ? seriesNames[series] : "";
                IList<decimal> rowValues = values != null && series < values.Count ? values[series] : null;
                bars.Append(Series(series, sheet + "!$A$" + rowText, cats, sheet + "!$" + first + "$" + rowText + ":$" + last + "$" + rowText, Color(colors, series), name, categories, rowValues));
            }
            bars.Append(new C.GapWidth { Val = 70 });
            bars.Append(new C.AxisId { Val = 1U });
            bars.Append(new C.AxisId { Val = 2U });

            C.PlotArea plot = new C.PlotArea();
            plot.Append(new C.Layout());
            plot.Append(bars);
            plot.Append(CategoryAxis());
            plot.Append(ValueAxis());

            C.Chart chart = new C.Chart();
            chart.Append(Title(title));
            chart.Append(new C.AutoTitleDeleted { Val = false });
            chart.Append(plot);
            chart.Append(new C.Legend(
                new C.LegendPosition { Val = C.LegendPositionValues.Bottom },
                new C.Overlay { Val = false }));
            chart.Append(new C.PlotVisibleOnly { Val = true });
            return new C.ChartSpace(
                new C.Date1904 { Val = false },
                new C.EditingLanguage { Val = "tr-TR" },
                new C.RoundedCorners { Val = false },
                chart);
        }

        static C.BarChartSeries Series(int index, string nameRef, string cats, string valuesRef, string color, string name, IList<string> categories, IList<decimal> rowValues)
        {
            C.BarChartSeries series = new C.BarChartSeries();
            series.Append(new C.Index { Val = (uint)index });
            series.Append(new C.Order { Val = (uint)index });
            C.StringReference title = new C.StringReference();
            title.Append(new C.Formula(nameRef));
            title.Append(OneString(name));
            series.Append(new C.SeriesText(title));
            C.ChartShapeProperties paint = new C.ChartShapeProperties();
            paint.Append(new D.SolidFill(new D.RgbColorModelHex { Val = color }));
            paint.Append(new D.Outline(new D.NoFill()));
            series.Append(paint);
            C.StringReference catRef = new C.StringReference();
            catRef.Append(new C.Formula(cats));
            catRef.Append(CategoryCache(categories));
            series.Append(new C.CategoryAxisData { StringReference = catRef });
            C.NumberReference numRef = new C.NumberReference();
            numRef.Append(new C.Formula(valuesRef));
            numRef.Append(NumberCache(rowValues));
            series.Append(new C.Values { NumberReference = numRef });
            return series;
        }

        static C.StringCache OneString(string text)
        {
            C.StringPoint point = new C.StringPoint { Index = 0U };
            point.Append(new C.NumericValue(text ?? ""));
            C.StringCache cache = new C.StringCache();
            cache.Append(new C.PointCount { Val = 1U });
            cache.Append(point);
            return cache;
        }

        static C.StringCache CategoryCache(IList<string> categories)
        {
            C.StringCache cache = new C.StringCache();
            int count = categories == null ? 0 : categories.Count;
            cache.Append(new C.PointCount { Val = (uint)count });
            for (int i = 0; i < count; i++)
            {
                C.StringPoint point = new C.StringPoint { Index = (uint)i };
                point.Append(new C.NumericValue(categories[i] ?? ""));
                cache.Append(point);
            }
            return cache;
        }

        static C.NumberingCache NumberCache(IList<decimal> values)
        {
            C.NumberingCache cache = new C.NumberingCache();
            int count = values == null ? 0 : values.Count;
            cache.Append(new C.FormatCode("#,##0"));
            cache.Append(new C.PointCount { Val = (uint)count });
            for (int i = 0; i < count; i++)
            {
                C.NumericPoint point = new C.NumericPoint { Index = (uint)i };
                point.Append(new C.NumericValue(values[i].ToString(CultureInfo.InvariantCulture)));
                cache.Append(point);
            }
            return cache;
        }

        static C.Title Title(string text)
        {
            D.Paragraph paragraph = new D.Paragraph(
                new D.ParagraphProperties(new D.DefaultRunProperties { FontSize = 1400, Bold = true }),
                new D.Run(
                    new D.RunProperties { Language = "tr-TR", FontSize = 1400, Bold = true },
                    new D.Text(text ?? "")));
            return new C.Title(
                new C.ChartText(new C.RichText(new D.BodyProperties(), new D.ListStyle(), paragraph)),
                new C.Overlay { Val = false });
        }

        static C.CategoryAxis CategoryAxis()
        {
            C.CategoryAxis axis = new C.CategoryAxis();
            axis.Append(new C.AxisId { Val = 1U });
            axis.Append(new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }));
            axis.Append(new C.Delete { Val = false });
            axis.Append(new C.AxisPosition { Val = C.AxisPositionValues.Bottom });
            axis.Append(new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo });
            axis.Append(new C.CrossingAxis { Val = 2U });
            axis.Append(new C.Crosses { Val = C.CrossesValues.AutoZero });
            axis.Append(new C.AutoLabeled { Val = true });
            axis.Append(new C.LabelAlignment { Val = C.LabelAlignmentValues.Center });
            axis.Append(new C.LabelOffset { Val = 100 });
            return axis;
        }

        static C.ValueAxis ValueAxis()
        {
            C.ValueAxis axis = new C.ValueAxis();
            axis.Append(new C.AxisId { Val = 2U });
            axis.Append(new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }));
            axis.Append(new C.Delete { Val = false });
            axis.Append(new C.AxisPosition { Val = C.AxisPositionValues.Left });
            axis.Append(new C.MajorGridlines());
            axis.Append(new C.NumberingFormat { FormatCode = "#,##0", SourceLinked = false });
            axis.Append(new C.TickLabelPosition { Val = C.TickLabelPositionValues.NextTo });
            axis.Append(new C.CrossingAxis { Val = 1U });
            axis.Append(new C.Crosses { Val = C.CrossesValues.AutoZero });
            axis.Append(new C.CrossBetween { Val = C.CrossBetweenValues.Between });
            return axis;
        }

        static string Color(IList<string> colors, int index)
        {
            if (colors != null && index >= 0 && index < colors.Count && !string.IsNullOrEmpty(colors[index]))
                return colors[index];
            return "1D4ED8";
        }

        static string Column(int index)
        {
            string name = "";
            while (index > 0)
            {
                index--;
                name = (char)('A' + (index % 26)) + name;
                index /= 26;
            }
            return name;
        }
    }
}
