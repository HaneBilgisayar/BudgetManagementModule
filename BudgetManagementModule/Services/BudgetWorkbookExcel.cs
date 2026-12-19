using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Rapor kitabı sayfalarını tek Excel dosyasına yazar (her sayfa bir sekme). Sayılar değer olarak, sayfa biçimiyle yazılır.
    /// Satır renkleri ekranla aynıdır; kapakta fiili satırı italik yazılmaz. Gelir dip şeridi tablonun altına eklenir.
    /// </summary>
    public static class BudgetWorkbookExcel
    {
        const int TitleRow = 1;
        const int HeaderRow = 3;

        public static string Save(string path, IList<WorkbookResult> results, Func<WorkbookResult, string> subtitle)
        {
            try
            {
                using (XLWorkbook workbook = new XLWorkbook())
                {
                    HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (WorkbookResult result in results)
                    {
                        string text = subtitle(result);
                        foreach (WorkbookResult sheet in result.ExcelSheets ?? new List<WorkbookResult> { result })
                            WriteSheet(workbook.Worksheets.Add(SheetName(sheet.Title, names)), sheet, text);
                    }
                    if (workbook.Worksheets.Count == 0)
                        workbook.Worksheets.Add("Sayfa");
                    ReportStamp.Save(workbook, path);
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
            if (name.Length == 0)
                name = "Sayfa";
            if (name.Length > 31)
                name = name.Substring(0, 31);
            string candidate = name;
            for (int i = 2; !used.Add(candidate); i++)
                candidate = name.Substring(0, Math.Min(name.Length, 28)) + " " + i;
            return candidate;
        }

        static void WriteSheet(IXLWorksheet sheet, WorkbookResult result, string subtitle)
        {
            WorkbookTheme theme = result.Page.Theme;
            List<WorkbookColumn> columns = result.Columns;
            sheet.Cell(TitleRow, 1).Value = BudgetTitle.Words(result.Title);
            sheet.Cell(TitleRow, 1).Style.Font.Bold = true;
            sheet.Cell(TitleRow, 1).Style.Font.FontSize = 14;
            sheet.Cell(TitleRow + 1, 1).Value = subtitle;

            for (int c = 0; c < columns.Count; c++)
            {
                IXLCell cell = sheet.Cell(HeaderRow, c + 1);
                cell.Value = columns[c].Caption;
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontColor = XLColor.FromHtml(columns[c].HeaderFore ?? WorkbookPalette.HeaderFore(theme));
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(columns[c].HeaderBack ?? WorkbookPalette.HeaderBack(theme));
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.WrapText = true;
            }

            int rowIndex = HeaderRow;
            foreach (DataRow row in result.Table.Rows)
            {
                string kind = Convert.ToString(row[WorkbookTable.KindColumn]);
                if (result.ExcelSkipReel && kind == WorkbookKinds.Reel)
                    continue;
                rowIndex++;
                string format = Convert.ToString(row[WorkbookTable.FormatColumn]);
                RowLook look = WorkbookPalette.Look(theme, kind, Convert.ToString(row[WorkbookTable.ToneColumn]));
                IXLRange range = sheet.Range(rowIndex, 1, rowIndex, columns.Count);
                if (look != null)
                {
                    range.Style.Fill.BackgroundColor = XLColor.FromHtml(look.Back);
                    if (!string.IsNullOrEmpty(look.Fore))
                        range.Style.Font.FontColor = XLColor.FromHtml(look.Fore);
                    range.Style.Font.Bold = look.IsBold;
                    range.Style.Font.Italic = look.Italic && theme != WorkbookTheme.Cover;
                }

                for (int c = 0; c < columns.Count; c++)
                {
                    WorkbookColumn column = columns[c];
                    IXLCell cell = sheet.Cell(rowIndex, c + 1);
                    if (look == null && !string.IsNullOrEmpty(column.CellBack))
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml(column.CellBack);
                    if (column.Bold)
                        cell.Style.Font.Bold = true;
                    object value = row[column.Field];
                    if (value == null || value == DBNull.Value)
                    {
                        if (column.IsNumber && !string.IsNullOrEmpty(column.NullText) && kind != WorkbookKinds.Header && kind != WorkbookKinds.Section)
                        {
                            cell.Value = column.NullText;
                            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        }
                        continue;
                    }
                    if (column.IsNumber)
                    {
                        cell.Value = Convert.ToDecimal(value);
                        cell.Style.NumberFormat.Format = WorkbookFormats.Excel(string.IsNullOrEmpty(column.Format) ? format : column.Format);
                    }
                    else
                        cell.Value = Convert.ToString(value);
                }
            }

            IXLRange table = sheet.Range(HeaderRow, 1, Math.Max(rowIndex, HeaderRow), Math.Max(1, columns.Count));
            string grid = theme == WorkbookTheme.Cover ? WorkbookPalette.CoverGrid : WorkbookPalette.Grid;
            table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            table.Style.Border.InsideBorderColor = XLColor.FromHtml(grid);
            table.Style.Border.OutsideBorderColor = XLColor.FromHtml(grid);

            if (result.Footer.Count > 0)
                WriteFooter(sheet, result.Footer, rowIndex + 2);

            for (int c = 0; c < columns.Count; c++)
                sheet.Column(c + 1).Width = Math.Max(8, columns[c].Width / 7);
            sheet.SheetView.Freeze(HeaderRow, columns.TakeWhile(col => !col.IsNumber).Count());
        }

        static void WriteFooter(IXLWorksheet sheet, IList<WorkbookFooterLine> footer, int startRow)
        {
            string[] captions = { string.Empty, "Bütçe", "Fiili", "Fark", "Sapma" };
            for (int c = 0; c < captions.Length; c++)
            {
                IXLCell cell = sheet.Cell(startRow, c + 1);
                cell.Value = SLanguage.GetString(captions[c]);
                cell.Style.Font.Bold = true;
            }
            int row = startRow;
            foreach (WorkbookFooterLine line in footer)
            {
                row++;
                IXLRange range = sheet.Range(row, 1, row, captions.Length);
                range.Style.Fill.BackgroundColor = XLColor.FromHtml(line.Back);
                range.Style.Font.Bold = line.IsBold;
                sheet.Cell(row, 1).Value = line.Label;
                SetMoney(sheet.Cell(row, 2), line.Budget);
                SetMoney(sheet.Cell(row, 3), line.Actual);
                SetMoney(sheet.Cell(row, 4), line.Actual - line.Budget);
                IXLCell rate = sheet.Cell(row, 5);
                if (line.Budget == 0m)
                {
                    rate.Value = WorkbookFormats.Dash;
                    rate.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                }
                else
                {
                    rate.Value = (line.Actual - line.Budget) / line.Budget;
                    rate.Style.NumberFormat.Format = WorkbookFormats.Excel(WorkbookFormats.P1);
                }
            }
        }

        static void SetMoney(IXLCell cell, decimal value)
        {
            cell.Value = value;
            cell.Style.NumberFormat.Format = WorkbookFormats.Excel(WorkbookFormats.Money2);
        }
    }
}
