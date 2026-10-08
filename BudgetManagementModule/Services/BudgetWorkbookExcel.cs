using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>Rapor kitabı sayfalarını renk ve sayı biçimleri korunarak tek Excel dosyasına (her sayfa bir sekme) yazar.</summary>
    public static class BudgetWorkbookExcel
    {
        const int TitleRow = 1;
        const int HeaderRow = 3;

        public static string Save(string path, IList<WorkbookResult> results, string subtitle)
        {
            try
            {
                using (XLWorkbook workbook = new XLWorkbook())
                {
                    HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (WorkbookResult result in results)
                        WriteSheet(workbook.Worksheets.Add(SheetName(result.Sheet.Title, names)), result, subtitle);
                    workbook.SaveAs(path);
                }
                return null;
            }
            catch (Exception ex)
            {
                return SLanguage.GetString("Excel dosyası yazılamadı.") + " " + ex.Message;
            }
        }

        static string SheetName(string title, HashSet<string> used)
        {
            string name = new string((title ?? "Sayfa").Select(c => "[]:*?/\\".IndexOf(c) >= 0 ? ' ' : c).ToArray()).Trim();
            if (name.Length > 31)
                name = name.Substring(0, 31);
            string candidate = name;
            for (int i = 2; !used.Add(candidate); i++)
                candidate = name.Substring(0, Math.Min(name.Length, 28)) + " " + i;
            return candidate;
        }

        static void WriteSheet(IXLWorksheet sheet, WorkbookResult result, string subtitle)
        {
            List<WorkbookColumn> columns = result.Columns;
            sheet.Cell(TitleRow, 1).Value = result.Sheet.Title;
            sheet.Cell(TitleRow, 1).Style.Font.Bold = true;
            sheet.Cell(TitleRow, 1).Style.Font.FontSize = 14;
            sheet.Cell(TitleRow + 1, 1).Value = subtitle;

            for (int c = 0; c < columns.Count; c++)
            {
                IXLCell cell = sheet.Cell(HeaderRow, c + 1);
                cell.Value = columns[c].Caption;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.White;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(WorkbookColors.HeaderBack);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.WrapText = true;
            }

            int rowIndex = HeaderRow;
            foreach (DataRow row in result.Table.Rows)
            {
                rowIndex++;
                string kind = Convert.ToString(row[BudgetWorkbookBuilder.KindColumn]);
                string format = Convert.ToString(row[BudgetWorkbookBuilder.FormatColumn]);
                IXLRange range = sheet.Range(rowIndex, 1, rowIndex, columns.Count);
                range.Style.Fill.BackgroundColor = XLColor.FromHtml(WorkbookColors.Back(kind));
                range.Style.Font.FontColor = XLColor.FromHtml(WorkbookColors.Fore(kind));
                range.Style.Font.Bold = WorkbookColors.Bold(kind);
                range.Style.Font.Italic = kind == WorkbookKinds.Reel;

                for (int c = 0; c < columns.Count; c++)
                {
                    object value = row[columns[c].Field];
                    if (value == null || value == DBNull.Value)
                        continue;
                    IXLCell cell = sheet.Cell(rowIndex, c + 1);
                    if (columns[c].IsNumber)
                    {
                        cell.Value = Convert.ToDecimal(value);
                        cell.Style.NumberFormat.Format = columns[c].IsPercent ? "#,##0.00\" %\"" : ExcelFormat(format);
                    }
                    else
                        cell.Value = Convert.ToString(value);
                }
            }

            IXLRange table = sheet.Range(HeaderRow, 1, Math.Max(rowIndex, HeaderRow), columns.Count);
            table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.InsideBorderColor = XLColor.FromHtml(WorkbookColors.Grid);
            table.Style.Border.OutsideBorderColor = XLColor.FromHtml(WorkbookColors.Grid);

            for (int c = 0; c < columns.Count; c++)
                sheet.Column(c + 1).Width = Math.Max(8, columns[c].Width / 7);
            sheet.SheetView.Freeze(HeaderRow, columns.TakeWhile(col => !col.IsNumber).Count());
        }

        static string ExcelFormat(string format)
        {
            switch (format)
            {
                case "N0":
                    return "#,##0";
                case "N4":
                    return "#,##0.0000";
                default:
                    return "#,##0.00";
            }
        }
    }

    /// <summary>Rapor kitabı satır renkleri (ekran ve Excel ortak).</summary>
    public static class WorkbookColors
    {
        public const string HeaderBack = "#F97316";
        public const string Grid = "#FDBA74";

        public static string Back(string kind)
        {
            switch (kind)
            {
                case CoverKinds.Meta:
                    return "#FED7AA";
                case CoverKinds.Header:
                    return "#1D4ED8";
                case CoverKinds.Total:
                    return "#93C5FD";
                case CoverKinds.Ratio:
                    return "#FEF08A";
                case WorkbookKinds.Reel:
                    return "#ECFDF5";
                default:
                    return "#FFF7ED";
            }
        }

        public static string Fore(string kind)
        {
            return kind == CoverKinds.Header ? "#FFFFFF" : "#000000";
        }

        public static bool Bold(string kind)
        {
            return kind == CoverKinds.Header || kind == CoverKinds.Total || kind == CoverKinds.Meta || kind == CoverKinds.Ratio;
        }
    }
}
