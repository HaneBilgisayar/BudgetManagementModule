using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Rapor ızgarası: tutarlar tr-TR ile en fazla dört hane, satır tonu ve kolon başlığı ManagementBudget paleti.
    /// </summary>
    public static class BudgetScreenGrid
    {
        static readonly ConditionalWeakTable<GridControl, object> Hooked = new ConditionalWeakTable<GridControl, object>();
        static readonly Dictionary<string, Brush> Brushes = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);

        public static void Apply(GridControl grid)
        {
            Apply(grid, true);
        }

        /// <param name="paintHeaders">Yanlışsa kolon başlığı Live öndeğerinde kalır.</param>
        public static void Apply(GridControl grid, bool paintHeaders)
        {
            if (grid == null)
                return;
            Hooked.GetValue(grid, g =>
            {
                g.CustomColumnDisplayText += OnDisplay;
                return new object();
            });

            if (grid.View is TableView view)
            {
                view.IsColumnMenuEnabled = true;
                view.AllowConditionalFormattingMenu = true;
                view.AllowSorting = true;
                view.AllowColumnFiltering = true;
                view.UseLightweightTemplates = UseLightweightTemplates.Row | UseLightweightTemplates.GroupRow;
                var rowStyle = view.GetType().GetProperty("RowStyle");
                if (rowStyle != null && rowStyle.CanWrite && typeof(Style).IsAssignableFrom(rowStyle.PropertyType))
                    rowStyle.SetValue(view, BuildRowStyle());
                PaintNegativeAmounts(view);
            }

            foreach (GridColumn column in grid.Columns)
            {
                if (column == null || BudgetGridTone.IsChromeColumn(column.FieldName))
                    continue;
                string field = column.FieldName ?? string.Empty;
                string back = HeaderBack(field);
                string fore = "#1F2937";
                if (!paintHeaders)
                {
                    try
                    {
                        column.HeaderTemplate = null;
                    }
                    catch (Exception ex)
                    {
                        // Şablon kalkmazsa kolon düz başlıkla kalır. Tutar değişmez.
                        Trace.WriteLine("BudgetScreenGrid başlık şablonu kaldırılamadı: " + ex.Message);
                    }
                    if (!IsNumeric(field))
                        continue;
                }
                else
                {
                    string caption = column.Header as string;
                    if (string.IsNullOrEmpty(caption))
                        caption = field;
                    try
                    {
                        column.HeaderTemplate = HeaderTemplate(caption, back, fore);
                    }
                    catch (Exception ex)
                    {
                        // Şablon kurulamazsa kolon düz başlıkla kalır. Tutar değişmez.
                        Trace.WriteLine("BudgetScreenGrid başlık şablonu kurulamadı: " + ex.Message);
                    }
                }
                if (!IsNumeric(field))
                    continue;
                TextEditSettings settings = column.EditSettings as TextEditSettings;
                if (settings == null)
                {
                    settings = new TextEditSettings();
                    column.EditSettings = settings;
                }
                settings.HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right;
                try
                {
                    if (column.Width.UnitType == GridColumnUnitType.Pixel && column.Width.Value > 0 && column.Width.Value < MinWidth(field))
                        column.Width = MinWidth(field);
                }
                catch (Exception ex)
                {
                    // Genişlik yazılamazsa kolon mevcut genişlikte kalır.
                    Trace.WriteLine("BudgetScreenGrid kolon genişliği yazılamadı: " + ex.Message);
                }
            }
        }

        static void OnDisplay(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (e.Column == null || e.Value == null || e.Value == DBNull.Value)
                return;
            if (!(e.Value is decimal value))
                return;
            string field = e.Column.FieldName ?? string.Empty;
            if (!IsNumeric(field))
                return;
            string format = BudgetGridTone.Money;
            if (!IsPercent(field))
            {
                DataRow row = RowAt(sender as GridControl, e.ListSourceIndex);
                if (row != null && row.Table.Columns.Contains(BudgetGridTone.FormatColumn))
                {
                    string custom = BudgetDb.Str(row[BudgetGridTone.FormatColumn]);
                    if (custom.Length > 0)
                        format = custom;
                }
            }
            e.DisplayText = value.ToString(format, BudgetManagementConsts.Turkish);
        }

        static DataRow RowAt(GridControl grid, int index)
        {
            if (grid == null || index < 0)
                return null;
            DataView view = grid.ItemsSource as DataView;
            if (view == null && grid.ItemsSource is DataTable table)
                view = table.DefaultView;
            if (view == null || index >= view.Count)
                return null;
            return view[index].Row;
        }

        static bool IsNumeric(string field)
        {
            if (field.Length == 0)
                return false;
            if (IsMonth(field) || IsTotal(field) || IsPercent(field) || IsActual(field) || IsBudget(field) || IsDiff(field))
                return true;
            return field == "Amount" || field == "Quantity" || field == "Annual"
                || field.EndsWith("Amount", StringComparison.Ordinal)
                || field.EndsWith("Quantity", StringComparison.Ordinal)
                || field.EndsWith("Rate", StringComparison.Ordinal);
        }

        static bool IsMonth(string field)
        {
            if (field.Length == 2 && field[0] == 'Q' && field[1] >= '1' && field[1] <= '4')
                return true;
            if (field.Length == 3 && field.StartsWith("AQ", StringComparison.Ordinal) && field[2] >= '1' && field[2] <= '4')
                return true;
            if (field.Length < 2 || field.Length > 3)
                return false;
            if (field[0] != 'M' && field[0] != 'A' && field[0] != 'D')
                return false;
            int month;
            return int.TryParse(field.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out month)
                && month >= 1 && month <= 12;
        }

        static bool IsTotal(string field)
        {
            return field == "Total" || field.EndsWith("Total", StringComparison.Ordinal);
        }

        static bool IsPercent(string field)
        {
            return field == "SharePct" || field == "Rate" || field.EndsWith("Pct", StringComparison.Ordinal);
        }

        static bool IsActual(string field)
        {
            return field.IndexOf("Actual", StringComparison.OrdinalIgnoreCase) >= 0
                || field.StartsWith("Last", StringComparison.Ordinal);
        }

        static bool IsBudget(string field)
        {
            return field.IndexOf("Budget", StringComparison.OrdinalIgnoreCase) >= 0
                || field.StartsWith("This", StringComparison.Ordinal);
        }

        static bool IsDiff(string field)
        {
            return field == "Diff" || field.EndsWith("Diff", StringComparison.Ordinal);
        }

        static double MinWidth(string field)
        {
            if (IsPercent(field))
                return 80;
            if (IsTotal(field))
                return 110;
            return 100;
        }

        /// <summary>Ay sarı, toplam mavi, oran pembe, fiili yeşil, bütçe indigo, fark amber. Etiket kolonları da sarı.</summary>
        static string HeaderBack(string field)
        {
            if (IsTotal(field))
                return "#93C5FD";
            if (IsPercent(field))
                return "#FBCFE8";
            if (IsActual(field) || (field.Length > 0 && field[0] == 'A' && IsMonth(field)))
                return "#A7F3D0";
            if (IsBudget(field))
                return "#E0E7FF";
            if (IsDiff(field) || (field.Length > 0 && field[0] == 'D' && IsMonth(field)))
                return "#FDE68A";
            return "#FACC15";
        }

        public static void SetHeader(GridColumn column, string caption, string back)
        {
            if (column == null)
                return;
            column.Header = caption ?? string.Empty;
            try
            {
                column.HeaderTemplate = HeaderTemplate(caption, string.IsNullOrEmpty(back) ? "#FACC15" : back, "#1F2937");
            }
            catch (Exception ex)
            {
                // Şablon kurulamazsa kolon düz başlıkla kalır. Tutar değişmez.
                Trace.WriteLine("BudgetScreenGrid başlık yazılamadı: " + ex.Message);
            }
        }

        static DataTemplate HeaderTemplate(string caption, string back, string fore)
        {
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, BrushOf(back));
            border.SetValue(Border.PaddingProperty, new Thickness(4, 3, 4, 3));
            border.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetValue(TextBlock.TextProperty, caption ?? string.Empty);
            text.SetValue(TextBlock.ForegroundProperty, BrushOf(fore));
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            text.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            text.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            border.AppendChild(text);
            return new DataTemplate { VisualTree = border };
        }

        sealed class ExcelTone
        {
            public string Back;
            public string Fore;
            public bool Bold;
        }

        static readonly Dictionary<string, ExcelTone> ExcelTones = new Dictionary<string, ExcelTone>(StringComparer.Ordinal)
        {
            { BudgetGridTone.Empty, new ExcelTone { Back = "#FECACA", Fore = "#7F1D1D" } },
            { BudgetGridTone.Meta, new ExcelTone { Back = "#FEF3C7", Bold = true } },
            { BudgetGridTone.Section, new ExcelTone { Back = "#FDE047", Bold = true } },
            { BudgetGridTone.Account, new ExcelTone { Back = "#DBEAFE", Bold = true } },
            { BudgetGridTone.Group, new ExcelTone { Back = "#E8EEF4", Bold = true } },
            { BudgetGridTone.Total, new ExcelTone { Back = "#BFDBFE", Bold = true } },
            { BudgetGridTone.Ratio, new ExcelTone { Back = "#FBCFE8", Bold = true } },
            { BudgetGridTone.Result, new ExcelTone { Back = "#DCFCE7", Bold = true } },
            { BudgetGridTone.Over, new ExcelTone { Back = "#FECACA" } },
            { BudgetGridTone.Under, new ExcelTone { Back = "#BBF7D0" } },
            { BudgetGridTone.Unbudgeted, new ExcelTone { Back = "#FDE68A" } },
            { BudgetGridTone.Zero, new ExcelTone { Back = "#E2E8F0" } }
        };

        /// <summary>Excel satırı, ekrandaki satır tonuyla aynı zemini ve yazı kalınlığını alır.</summary>
        public static void PaintExcelRow(IXLRange range, string tone)
        {
            if (range == null || string.IsNullOrEmpty(tone))
                return;
            if (!ExcelTones.TryGetValue(tone, out ExcelTone look))
            {
                ReportSectionPaint.Section section = ReportSectionPaint.Color(tone, BudgetDb.CompanyId);
                if (section == null)
                    return;
                look = new ExcelTone { Back = section.Back, Fore = section.Fore, Bold = section.Bold };
            }
            range.Style.Fill.BackgroundColor = XLColor.FromHtml(look.Back);
            if (!string.IsNullOrEmpty(look.Fore))
                range.Style.Font.FontColor = XLColor.FromHtml(look.Fore);
            if (look.Bold)
                range.Style.Font.Bold = true;
        }

        static void PaintNegativeAmounts(TableView view)
        {
            foreach (FormatConditionBase condition in view.FormatConditions)
            {
                FormatCondition known = condition as FormatCondition;
                if (known != null && known.Expression != null && known.Expression.IndexOf(BudgetGridTone.Plain, StringComparison.Ordinal) >= 0)
                    return;
            }
            Format format = new Format { Foreground = BrushOf("#DC2626") };
            foreach (string field in AmountFields())
            {
                view.FormatConditions.Add(new FormatCondition
                {
                    FieldName = field,
                    Expression = "[" + BudgetGridTone.ToneColumn + "] = '" + BudgetGridTone.Plain + "' And [" + field + "] < 0",
                    Format = format
                });
            }
        }

        static IEnumerable<string> AmountFields()
        {
            for (int month = 1; month <= 12; month++)
            {
                yield return "M" + month.ToString(CultureInfo.InvariantCulture);
                yield return "A" + month.ToString(CultureInfo.InvariantCulture);
                yield return "D" + month.ToString(CultureInfo.InvariantCulture);
            }
            yield return "Total";
            yield return "ActualTotal";
            yield return "DiffTotal";
        }

        /// <summary>Düz satırda eksi tutarın yazısı kırmızıdır. Zemin değişmez.</summary>
        public static void PaintNegativeExcel(IXLCell cell, string tone, decimal number)
        {
            if (cell == null || number >= 0m || !string.Equals(tone, BudgetGridTone.Plain, StringComparison.Ordinal))
                return;
            cell.Style.Font.FontColor = XLColor.FromHtml("#DC2626");
        }

        static Style BuildRowStyle()
        {
            Style style = new Style(typeof(RowControl));
            Add(style, BudgetGridTone.Empty, "#FECACA", "#7F1D1D", null);
            Add(style, BudgetGridTone.Meta, "#FEF3C7", null, FontWeights.SemiBold);
            Add(style, BudgetGridTone.Section, "#FDE047", null, FontWeights.Bold);
            Add(style, BudgetGridTone.Account, "#DBEAFE", null, FontWeights.SemiBold);
            Add(style, BudgetGridTone.Group, "#E8EEF4", null, FontWeights.Bold);
            Add(style, BudgetGridTone.Total, "#BFDBFE", null, FontWeights.Bold);
            Add(style, BudgetGridTone.Ratio, "#FBCFE8", null, FontWeights.SemiBold);
            Add(style, BudgetGridTone.Result, "#DCFCE7", null, FontWeights.Bold);
            Add(style, BudgetGridTone.Over, "#FECACA", null, null);
            Add(style, BudgetGridTone.Under, "#BBF7D0", null, null);
            Add(style, BudgetGridTone.Unbudgeted, "#FDE68A", null, null);
            Add(style, BudgetGridTone.Zero, "#E2E8F0", null, null);
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Load(BudgetDb.CompanyId))
                Add(style, section.Key, section.Back, section.Fore, section.Bold ? FontWeights.Bold : (FontWeight?)null);
            return style;
        }

        static void Add(Style style, string tone, string back, string fore, FontWeight? weight)
        {
            DataTrigger trigger = new DataTrigger
            {
                Binding = new Binding("Row." + BudgetGridTone.ToneColumn),
                Value = tone
            };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, BrushOf(back)));
            if (!string.IsNullOrEmpty(fore))
                trigger.Setters.Add(new Setter(Control.ForegroundProperty, BrushOf(fore)));
            if (weight.HasValue)
                trigger.Setters.Add(new Setter(TextElement.FontWeightProperty, weight.Value));
            style.Triggers.Add(trigger);
        }

        static Brush BrushOf(string hex)
        {
            Brush brush;
            if (Brushes.TryGetValue(hex, out brush))
                return brush;
            Color color = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush solid = new SolidColorBrush(color);
            solid.Freeze();
            Brushes[hex] = solid;
            return solid;
        }
    }
}
