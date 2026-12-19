using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Runtime.Versioning;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using FastReport;
using FastReport.Format;
using FastReport.Utils;

namespace BudgetManagementModule.Reports
{
    /// <summary>Yıllık Gelir Karşılaştırma ön izlemesi. Kayıtlı tasarım yokken Standart gövde budur.</summary>
    static class IncomeYearCompareTemplate
    {
        public readonly struct Field
        {
            public Field(string name, string caption, bool integer, bool numeric, string kind)
            {
                Name = name;
                Caption = caption;
                Integer = integer;
                Numeric = numeric;
                Kind = kind ?? "";
            }

            public string Name { get; }
            public string Caption { get; }
            public bool Integer { get; }
            public bool Numeric { get; }
            public string Kind { get; }
        }

        [SupportedOSPlatform("windows")]
        public static string Build(IReadOnlyList<Field> fields, string title, int year, int compareYear, string source)
        {
            float row = Units.Centimeters * 0.5f;
            float head = Units.Centimeters * 1.15f;
            float left = 0f;
            var widths = new List<float>();
            foreach (Field field in fields)
                widths.Add(WidthOf(field));
            float content = 0f;
            foreach (float width in widths)
                content += width;

            using (Report report = new Report())
            {
                DataTable schema = new DataTable(source);
                foreach (Field field in fields)
                    schema.Columns.Add(field.Name, field.Numeric || field.Integer ? typeof(decimal) : typeof(string));
                report.RegisterData(schema, source);

                ReportPage page = new ReportPage();
                report.Pages.Add(page);
                page.Landscape = true;
                page.LeftMargin = 8f;
                page.RightMargin = 8f;
                page.TopMargin = 8f;
                page.BottomMargin = 8f;
                page.PaperHeight = 210f;
                page.PaperWidth = Math.Max(297f, 16f + content / Units.Millimeters);

                page.ReportTitle = new ReportTitleBand { Height = Units.Centimeters * 1.6f };
                page.ReportTitle.CreateUniqueName();
                TextObject heading = new TextObject();
                heading.Parent = page.ReportTitle;
                heading.CreateUniqueName();
                heading.Bounds = new RectangleF(0f, 0f, content, page.ReportTitle.Height);
                heading.Text = ReportStamp.Append(BudgetTitle.Words((string.IsNullOrEmpty(title) ? "Yıllık Gelir Karşılaştırma Raporu" : title) + "  " + year + " / " + compareYear), year);
                heading.Font = new Font("Arial", 11f, FontStyle.Bold);
                heading.HorzAlign = HorzAlign.Center;
                heading.VertAlign = VertAlign.Center;

                page.ColumnHeader = new ColumnHeaderBand { Height = head };
                page.ColumnHeader.CreateUniqueName();

                DataBand data = new DataBand { Height = row };
                page.Bands.Add(data);
                data.CreateUniqueName();
                data.DataSource = report.GetDataSource(source);
                data.PrintIfDatasourceEmpty = true;

                page.PageFooter = new PageFooterBand { Height = Units.Centimeters * 0.5f };
                page.PageFooter.CreateUniqueName();
                TextObject pageNo = new TextObject();
                pageNo.Parent = page.PageFooter;
                pageNo.CreateUniqueName();
                pageNo.Bounds = new RectangleF(0f, 0f, content, page.PageFooter.Height);
                pageNo.Text = "[Page] / [TotalPages]";
                pageNo.Font = new Font("Arial", 8f);
                pageNo.HorzAlign = HorzAlign.Right;
                pageNo.VertAlign = VertAlign.Center;

                for (int index = 0; index < fields.Count; index++)
                {
                    Field field = fields[index];
                    float width = widths[index];
                    TextObject caption = new TextObject();
                    caption.Parent = page.ColumnHeader;
                    caption.CreateUniqueName();
                    caption.Bounds = new RectangleF(left, 0f, width, head);
                    caption.Text = field.Caption;
                    caption.Font = new Font("Arial", 7f, FontStyle.Bold);
                    caption.HorzAlign = HorzAlign.Center;
                    caption.VertAlign = VertAlign.Center;
                    caption.WordWrap = true;
                    caption.Fill = new SolidFill(HeaderColor(field.Kind));
                    caption.TextColor = Color.FromArgb(17, 24, 39);
                    Frame(caption);

                    TextObject cell = new TextObject();
                    cell.Parent = data;
                    cell.CreateUniqueName();
                    cell.Bounds = new RectangleF(left, 0f, width, row);
                    cell.Text = "[" + source + "." + field.Name + "]";
                    cell.Font = new Font("Arial", 7f);
                    cell.HorzAlign = field.Numeric || field.Integer ? HorzAlign.Right : HorzAlign.Left;
                    cell.VertAlign = VertAlign.Center;
                    cell.WordWrap = false;
                    cell.TextColor = Color.Black;
                    cell.TextFill = new SolidFill(Color.Black);
                    Frame(cell);
                    if (field.Numeric)
                    {
                        cell.Formats.Clear();
                        cell.Format = new NumberFormat
                        {
                            UseLocale = false,
                            DecimalDigits = 2,
                            DecimalSeparator = ",",
                            GroupSeparator = ".",
                            NegativePattern = 1
                        };
                    }
                    PaintTotal(cell, TotalExpression(fields, source));
                    left += width;
                }

                return report.SaveToString();
            }
        }

        static float WidthOf(Field field)
        {
            if (field.Name == "Sira")
                return Units.Centimeters * 1.3f;
            if (field.Name == "GroupCode")
                return Units.Centimeters * 2.6f;
            if (field.Name == "GroupName")
                return Units.Centimeters * 4.4f;
            if (field.Name == "PlaceCode" || field.Name == "AccountCode")
                return Units.Centimeters * 3.2f;
            if (field.Name == "PlaceName")
                return Units.Centimeters * 4.6f;
            if (field.Name == "AccountName")
                return Units.Centimeters * 5.4f;
            if (field.Kind == "rate")
                return Units.Centimeters * 1.7f;
            return Units.Centimeters * 2.3f;
        }

        static Color HeaderColor(string kind)
        {
            if (kind == "current")
                return Color.FromArgb(191, 219, 254);
            if (kind == "prior")
                return Color.FromArgb(167, 243, 208);
            if (kind == "diff")
                return Color.FromArgb(253, 230, 138);
            if (kind == "rate")
                return Color.FromArgb(221, 214, 254);
            return Color.FromArgb(226, 232, 240);
        }

        static void Frame(TextObject text)
        {
            text.Border.Lines = BorderLines.All;
            text.Border.Color = Color.FromArgb(203, 213, 225);
            text.Border.Width = 0.25f;
        }

        [SupportedOSPlatform("windows")]
        static string TotalExpression(IReadOnlyList<Field> fields, string source)
        {
            List<string> parts = new List<string>();
            foreach (Field field in fields)
            {
                if (field.Name == "AccountName" || field.Name == "GroupName" || field.Name == "PlaceName")
                    parts.Add("[" + source + "." + field.Name + "] == \"Genel Toplam\"");
            }
            return string.Join(" || ", parts);
        }

        [SupportedOSPlatform("windows")]
        static void PaintTotal(TextObject cell, string expression)
        {
            if (string.IsNullOrEmpty(expression))
                return;
            HighlightCondition condition = new HighlightCondition
            {
                Expression = expression,
                ApplyFill = true,
                Fill = new SolidFill(Color.FromArgb(253, 224, 71)),
                ApplyTextFill = true,
                TextFill = new SolidFill(Color.Black),
                ApplyFont = true,
                Font = new Font("Arial", 7f, FontStyle.Bold)
            };
            cell.Highlight.Add(condition);
        }
    }
}
