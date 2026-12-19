using System;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using BudgetManagementModule.Common;
using ClosedXML.Excel;

namespace BudgetManagementModule.Services
{
    /// <summary>Excel aktarımında hücre türü. Metin olarak yazılan sayılar Excel'de yeşil uyarı alır.</summary>
    internal enum ExcelNumberKind
    {
        Text,
        Money,
        Quantity,
        Forex,
        /// <summary>Değer yüzde puanıdır (5,87 = %5,87). Excel'e 0,0587 ve yüzde biçimiyle yazılır.</summary>
        PercentPoints
    }

    /// <summary>
    /// Aktarım hücrelerini sayı olarak ve biçimiyle yazar.
    /// Tutar para birimi, miktar sayı, kur sayı, oran yüzde.
    /// </summary>
    internal static class ExcelWrite
    {
        public const string MoneyFormat = "#,##0.00 \"₺\"";
        public const string QuantityFormat = "#,##0.000";
        public const string ForexFormat = "#,##0.0000";
        public const string PercentFormat = "0.00%";

        public static bool IsMonthOrTotal(string column)
        {
            if (string.Equals(column, "Total", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.IsNullOrEmpty(column) || (column[0] != 'M' && column[0] != 'm'))
                return false;
            return int.TryParse(column.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int month)
                && month >= 1 && month <= 12;
        }

        public static ExcelNumberKind ForValueKind(string kind)
        {
            if (string.Equals(kind, BudgetReportValueKinds.Quantity, StringComparison.OrdinalIgnoreCase))
                return ExcelNumberKind.Quantity;
            if (string.Equals(kind, BudgetReportValueKinds.ForexRate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.Fx, StringComparison.OrdinalIgnoreCase))
                return ExcelNumberKind.Forex;
            if (string.Equals(kind, BudgetReportValueKinds.Rate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kind, BudgetReportValueKinds.Share, StringComparison.OrdinalIgnoreCase))
                return ExcelNumberKind.PercentPoints;
            return ExcelNumberKind.Money;
        }

        public static ExcelNumberKind ForSection(string section)
        {
            if (string.Equals(section, BudgetReportSections.Tonaj, StringComparison.OrdinalIgnoreCase))
                return ExcelNumberKind.Quantity;
            if (string.Equals(section, BudgetReportSections.Kur, StringComparison.OrdinalIgnoreCase))
                return ExcelNumberKind.Forex;
            return ExcelNumberKind.Money;
        }

        /// <summary>Bütçe toplam tablosu: ay ve toplam bölümüne göre, pay sütunu yüzde.</summary>
        public static ExcelNumberKind KindForSectionRow(string section, string column)
        {
            if (string.Equals(column, "SharePct", StringComparison.OrdinalIgnoreCase))
                return ExcelNumberKind.PercentPoints;
            if (!IsMonthOrTotal(column))
                return ExcelNumberKind.Text;
            return ForSection(section);
        }

        public static ExcelNumberKind KindForAmountRow(string column)
        {
            return IsMonthOrTotal(column) ? ExcelNumberKind.Money : ExcelNumberKind.Text;
        }

        public static void Header(IXLCell cell, string text)
        {
            cell.Value = text ?? string.Empty;
            cell.Style.Font.Bold = true;
        }

        /// <summary>Geçici klasöre yazar ve Excel'i açar. Kayıt yeri sorulmaz.</summary>
        public static void Open(XLWorkbook book, string fileName)
        {
            string path = Prepare(fileName);
            ReportStamp.Apply(book, fileName);
            book.SaveAs(path);
            Show(path);
        }

        public static string Prepare(string fileName)
        {
            return Path.Combine(Path.GetTempPath(), Sanitize(fileName));
        }

        public static void Show(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        static string Sanitize(string fileName)
        {
            string name = string.IsNullOrWhiteSpace(fileName) ? "Rapor" : fileName.Trim();
            if (name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 5);
            name = name.Replace('/', ' ');
            foreach (char invalid in Path.GetInvalidFileNameChars())
                name = name.Replace(invalid, ' ');
            while (name.Contains("  "))
                name = name.Replace("  ", " ");
            name = name.Trim();
            if (name.Length == 0)
                name = "Rapor";
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            return name + "-" + stamp + ".xlsx";
        }

        /// <summary>Ekran metnindeki tutar, miktar veya oranı sayı hücresine çevirir. ₺ ve % işaretini biçime bırakır.</summary>
        public static void DisplayNumber(IXLCell cell, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;
            string trimmed = text.Trim();
            if (trimmed == "—")
                return;
            bool percent = trimmed.IndexOf('%') >= 0;
            string raw = trimmed.Replace("₺", "").Replace("%", "").Trim();
            decimal number;
            if (!decimal.TryParse(raw, NumberStyles.Number, BudgetManagementConsts.Turkish, out number))
            {
                Cell(cell, text, ExcelNumberKind.Text);
                return;
            }
            if (percent)
            {
                Cell(cell, number, ExcelNumberKind.PercentPoints);
                return;
            }
            int comma = raw.LastIndexOf(',');
            int decimals = comma >= 0 ? raw.Length - comma - 1 : 0;
            Cell(cell, number, decimals >= 3 ? ExcelNumberKind.Quantity : ExcelNumberKind.Money);
        }

        public static void Cell(IXLCell cell, object value, ExcelNumberKind kind)
        {
            if (kind == ExcelNumberKind.Text)
            {
                if (value == null || value == DBNull.Value)
                    return;
                string text = Convert.ToString(value);
                if (text.Length == 0)
                    return;
                cell.Value = text;
                return;
            }

            cell.Style.NumberFormat.Format = FormatOf(kind);
            if (value == null || value == DBNull.Value)
                return;
            decimal number = Convert.ToDecimal(value);
            if (kind == ExcelNumberKind.PercentPoints)
                number /= 100m;
            cell.Value = number;
        }

        public static void WriteGrid(IXLWorksheet sheet, DataTable table, Func<DataRow, string, ExcelNumberKind> classify)
        {
            if (sheet == null || table == null)
                return;
            int excelCol = 1;
            int[] map = new int[table.Columns.Count];
            for (int c = 0; c < table.Columns.Count; c++)
            {
                if (BudgetGridTone.IsChromeColumn(table.Columns[c].ColumnName))
                {
                    map[c] = 0;
                    continue;
                }
                map[c] = excelCol;
                Header(sheet.Cell(1, excelCol), table.Columns[c].ColumnName);
                excelCol++;
            }
            for (int r = 0; r < table.Rows.Count; r++)
            {
                DataRow row = table.Rows[r];
                for (int c = 0; c < table.Columns.Count; c++)
                {
                    if (map[c] == 0)
                        continue;
                    string name = table.Columns[c].ColumnName;
                    Cell(sheet.Cell(r + 2, map[c]), row[c], classify(row, name));
                }
            }
            if (excelCol > 1)
                sheet.SheetView.FreezeRows(1);
            sheet.Columns().AdjustToContents();
        }

        static string FormatOf(ExcelNumberKind kind)
        {
            switch (kind)
            {
                case ExcelNumberKind.Quantity:
                    return QuantityFormat;
                case ExcelNumberKind.Forex:
                    return ForexFormat;
                case ExcelNumberKind.PercentPoints:
                    return PercentFormat;
                default:
                    return MoneyFormat;
            }
        }
    }
}
