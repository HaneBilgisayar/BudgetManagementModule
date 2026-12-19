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
    /// <summary>
    /// Şirkette kayıtlı tasarım yokken ön izlemenin açtığı Standart gövde.
    /// Alan adları sonuç kolonlarıyla aynıdır; satır zemini Grup değerine bakar.
    /// </summary>
    static class CoverReportTemplate
    {
        public readonly struct Field
        {
            public Field(string name, bool integer, bool numeric)
            {
                Name = name;
                Integer = integer;
                Numeric = numeric;
            }

            public string Name { get; }
            public bool Integer { get; }
            public bool Numeric { get; }
        }

        [SupportedOSPlatform("windows")]
        public static string Build(IReadOnlyList<Field> fields, string title, int year, string source)
        {
            float row = Units.Centimeters * 0.55f;
            float head = Units.Centimeters * 1.05f;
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
                schema.Columns.Add("Grup", typeof(string));
                report.RegisterData(schema, source);

                ReportPage page = new ReportPage();
                report.Pages.Add(page);
                page.Landscape = false;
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
                heading.Text = ReportStamp.Append(BudgetTitle.Words((string.IsNullOrEmpty(title) ? "Bütçe Kapak" : title) + " " + year.ToString()), year);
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

                for (int index = 0; index < fields.Count; index++)
                {
                    Field field = fields[index];
                    float width = widths[index];
                    TextObject caption = new TextObject();
                    caption.Parent = page.ColumnHeader;
                    caption.CreateUniqueName();
                    caption.Bounds = new RectangleF(left, 0f, width, head);
                    caption.Text = field.Name;
                    caption.Font = new Font("Arial", 7f, FontStyle.Bold);
                    caption.HorzAlign = HorzAlign.Center;
                    caption.VertAlign = VertAlign.Center;
                    caption.WordWrap = true;
                    caption.Fill = new SolidFill(HeaderColor(field.Name));
                    caption.TextColor = Color.FromArgb(31, 41, 55);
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
                    Paint(cell, source);
                    left += width;
                }

                return report.SaveToString();
            }
        }

        static float WidthOf(Field field)
        {
            if (field.Name == "Sıra")
                return Units.Centimeters * 1.4f;
            if (field.Name == "Kalem")
                return Units.Centimeters * 5.6f;
            if (field.Name.IndexOf("Sapma", StringComparison.Ordinal) >= 0)
                return Units.Centimeters * 1.8f;
            return Units.Centimeters * 2.3f;
        }

        static Color HeaderColor(string name)
        {
            if (name.IndexOf("Bütçe", StringComparison.Ordinal) >= 0)
                return Color.FromArgb(253, 224, 71);
            if (name.IndexOf("Fiili", StringComparison.Ordinal) >= 0)
                return Color.FromArgb(134, 239, 172);
            if (name.IndexOf("Fark", StringComparison.Ordinal) >= 0)
                return Color.FromArgb(253, 186, 116);
            if (name.IndexOf("Sapma", StringComparison.Ordinal) >= 0)
                return Color.FromArgb(196, 181, 253);
            return Color.FromArgb(226, 232, 240);
        }

        static void Frame(TextObject text)
        {
            text.Border.Lines = BorderLines.All;
            text.Border.Color = Color.FromArgb(203, 213, 225);
            text.Border.Width = 0.25f;
        }

        [SupportedOSPlatform("windows")]
        static void Paint(TextObject cell, string source)
        {
            Add(cell, source, "Gelir", Color.FromArgb(220, 252, 231), false);
            Add(cell, source, "GelirBaslik", Color.FromArgb(134, 239, 172), true);
            Add(cell, source, "Gider", Color.FromArgb(255, 237, 213), false);
            Add(cell, source, "GiderBaslik", Color.FromArgb(253, 186, 116), true);
            Add(cell, source, "Toplam", Color.FromArgb(147, 197, 253), true);
            Add(cell, source, "Sonuc", Color.FromArgb(224, 231, 255), false);
            Add(cell, source, "Ust", Color.FromArgb(226, 232, 240), false);
        }

        [SupportedOSPlatform("windows")]
        static void Add(TextObject cell, string source, string group, Color back, bool bold)
        {
            HighlightCondition condition = new HighlightCondition
            {
                Expression = "[" + source + ".Grup] == \"" + group + "\"",
                ApplyFill = true,
                Fill = new SolidFill(back),
                ApplyTextFill = true,
                TextFill = new SolidFill(Color.Black)
            };
            if (bold)
            {
                condition.ApplyFont = true;
                condition.Font = new Font("Arial", 7f, FontStyle.Bold);
            }
            cell.Highlight.Add(condition);
        }
    }
}
