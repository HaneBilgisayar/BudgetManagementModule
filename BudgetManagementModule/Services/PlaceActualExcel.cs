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
    public static class PlaceActualExcel
    {
        const string MoneyFormat = "#,##0.00 \"₺\"";

        public static string Save(string path, string workbookTitle, IList<KeyValuePair<string, DataTable>> sheets, int year, int month)
        {
            try
            {
                using (XLWorkbook workbook = new XLWorkbook())
                {
                    HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (KeyValuePair<string, DataTable> sheet in sheets)
                        WriteSheet(workbook.Worksheets.Add(SheetName(sheet.Key, used)), workbookTitle, sheet.Value, year, month);
                    if (workbook.Worksheets.Count == 0)
                        workbook.Worksheets.Add("Sayfa");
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
            string name = (title ?? PlaceActualService.ReportTitle).Replace('/', '-');
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '-');
            if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                name += ".xlsx";
            return name;
        }

        static void WriteSheet(IXLWorksheet sheet, string title, DataTable table, int year, int month)
        {
            sheet.Cell(1, 1).Value = title ?? string.Empty;
            sheet.Cell(1, 1).Style.Font.Bold = true;
            sheet.Cell(1, 1).Style.Font.FontSize = 14;

            sheet.Cell(3, 1).Value = "Kod";
            sheet.Cell(3, 2).Value = "Hesap Tanımı";
            for (int m = 1; m <= month; m++)
            {
                int col = m + 2;
                sheet.Cell(3, col).Value = BudgetManagementConsts.MonthName(m);
                sheet.Cell(4, col).Value = year;
            }
            sheet.Cell(3, month + 3).Value = "TOPLAM";
            sheet.Range(3, 1, 4, month + 3).Style.Font.Bold = true;
            sheet.Range(3, 1, 4, month + 3).Style.Font.FontColor = XLColor.White;
            sheet.Range(3, 1, 4, month + 3).Style.Fill.BackgroundColor = XLColor.FromHtml("#0F2744");
            sheet.Range(3, 1, 4, 1).Merge();
            sheet.Range(3, 2, 4, 2).Merge();
            sheet.Range(3, month + 3, 4, month + 3).Merge();

            if (table == null)
                return;

            int rowIndex = 4;
            foreach (DataRow row in table.Rows)
            {
                rowIndex++;
                bool bold = row["IsBold"] != DBNull.Value && Convert.ToBoolean(row["IsBold"]);
                if (bold)
                    sheet.Range(rowIndex, 1, rowIndex, month + 3).Style.Font.Bold = true;

                sheet.Cell(rowIndex, 1).Value = Convert.ToString(row["Code"]);
                sheet.Cell(rowIndex, 2).Value = Convert.ToString(row["Name"]);
                for (int m = 1; m <= month; m++)
                {
                    object value = row["M" + m.ToString("00", System.Globalization.CultureInfo.InvariantCulture)];
                    IXLCell cell = sheet.Cell(rowIndex, m + 2);
                    cell.Style.NumberFormat.Format = MoneyFormat;
                    if (value != null && value != DBNull.Value)
                        cell.Value = Convert.ToDecimal(value);
                }
                IXLCell total = sheet.Cell(rowIndex, month + 3);
                total.Style.NumberFormat.Format = MoneyFormat;
                if (row["Total"] != null && row["Total"] != DBNull.Value)
                    total.Value = Convert.ToDecimal(row["Total"]);
            }
            sheet.Columns().AdjustToContents();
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
