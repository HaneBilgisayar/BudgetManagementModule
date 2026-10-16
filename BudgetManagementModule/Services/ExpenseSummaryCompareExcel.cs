using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using BudgetManagementModule.Common;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public static class ExpenseSummaryCompareExcel
    {
        const string MoneyFormat = "#,##0.00 \"₺\"";
        const string PercentFormat = "0%";

        public static string Save(string path, string workbookTitle, IList<KeyValuePair<string, DataTable>> sheets)
        {
            try
            {
                using (XLWorkbook workbook = new XLWorkbook())
                {
                    HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (KeyValuePair<string, DataTable> sheet in sheets)
                        WriteSheet(workbook.Worksheets.Add(SheetName(sheet.Key, used)), workbookTitle, sheet.Value);
                    if (workbook.Worksheets.Count == 0)
                        workbook.Worksheets.Add("Şablon");
                    workbook.Properties.Title = workbookTitle ?? string.Empty;
                    workbook.SaveAs(path);
                }
                return null;
            }
            catch (Exception ex)
            {
                return SLanguage.GetString("Excel dosyası yazılamadı.") + " " + ex.Message;
            }
        }

        public static string FileNameFromTitle(string title)
        {
            string name = (title ?? ExpenseSummaryCompareService.ReportTitle).Replace('/', '-');
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '-');
            if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                name += ".xlsx";
            return name;
        }

        static void WriteSheet(IXLWorksheet sheet, string title, DataTable table)
        {
            string monthCap = table?.ExtendedProperties["MonthCaption"] as string ?? "Ay";
            string periodCap = table?.ExtendedProperties["PeriodCaption"] as string ?? "Dönem";

            sheet.Cell(1, 1).Value = title ?? string.Empty;
            sheet.Cell(1, 1).Style.Font.Bold = true;
            sheet.Cell(1, 1).Style.Font.FontSize = 14;

            string[] headers =
            {
                "Kod", "Hesap Tanımı",
                monthCap + " Bütçe", monthCap + " Fiili", monthCap + " Sapma", monthCap + " %",
                periodCap + " Bütçe", periodCap + " Fiili", periodCap + " Sapma", periodCap + " %"
            };
            for (int c = 0; c < headers.Length; c++)
            {
                IXLCell cell = sheet.Cell(3, c + 1);
                cell.Value = headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F2937");
            }

            if (table == null)
                return;

            int rowIndex = 3;
            foreach (DataRow row in table.Rows)
            {
                rowIndex++;
                bool bold = row["IsBold"] != DBNull.Value && Convert.ToBoolean(row["IsBold"]);
                string back = Convert.ToString(row["BackColor"]);
                bool has = row["HasAmounts"] != DBNull.Value && Convert.ToBoolean(row["HasAmounts"]);

                IXLRange range = sheet.Range(rowIndex, 1, rowIndex, headers.Length);
                if (!string.IsNullOrEmpty(back))
                    range.Style.Fill.BackgroundColor = XLColor.FromHtml(back);
                if (bold)
                    range.Style.Font.Bold = true;

                sheet.Cell(rowIndex, 1).Value = Convert.ToString(row["Code"]);
                sheet.Cell(rowIndex, 2).Value = Convert.ToString(row["Name"]);

                WriteMoney(sheet.Cell(rowIndex, 3), row["MonthBudget"], has);
                WriteMoney(sheet.Cell(rowIndex, 4), row["MonthActual"], has);
                WriteMoney(sheet.Cell(rowIndex, 5), row["MonthDiff"], has);
                WritePct(sheet.Cell(rowIndex, 6), row["MonthPct"], has);
                WriteMoney(sheet.Cell(rowIndex, 7), row["PeriodBudget"], has);
                WriteMoney(sheet.Cell(rowIndex, 8), row["PeriodActual"], has);
                WriteMoney(sheet.Cell(rowIndex, 9), row["PeriodDiff"], has);
                WritePct(sheet.Cell(rowIndex, 10), row["PeriodPct"], has);
            }

            sheet.Columns().AdjustToContents();
        }

        static void WriteMoney(IXLCell cell, object value, bool has)
        {
            cell.Style.NumberFormat.Format = MoneyFormat;
            if (!has || value == null || value == DBNull.Value)
                return;
            cell.Value = Convert.ToDecimal(value);
        }

        static void WritePct(IXLCell cell, object value, bool has)
        {
            cell.Style.NumberFormat.Format = PercentFormat;
            if (!has || value == null || value == DBNull.Value)
                return;
            cell.Value = Convert.ToDecimal(value) / 100m;
        }

        static string SheetName(string title, HashSet<string> used)
        {
            string name = new string((title ?? "Sayfa").Select(c => "[]:*?/\\".IndexOf(c) >= 0 ? ' ' : c).ToArray()).Trim();
            if (name.Length == 0)
                name = "Sayfa";
            if (name.Length > 31)
                name = name.Substring(0, 31);
            string candidate = name;
            for (int i = 2; !used.Add(candidate); i++)
                candidate = name.Substring(0, Math.Min(name.Length, 28)) + " " + i;
            return candidate;
        }
    }
}
