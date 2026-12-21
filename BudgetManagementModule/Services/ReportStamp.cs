using System;
using System.Globalization;
using System.Text.RegularExpressions;
using BudgetManagementModule.Common;
using ClosedXML.Excel;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Excel başlığı iki satırdır. Birinci satır rapor adı, ikinci satır sağa dayalı alma ve fiili tarihidir.
    /// Yazdırma başlığında aynı tarihler rapor adının yanında durur.
    /// </summary>
    public static class ReportStamp
    {
        public const string CreatedLabel = "Rapor Oluşturma Tarihi";
        public const string ActualLabel = "Fiili Değerlerin Tarihi";
        static readonly Regex YearText = new Regex(@"\b(20\d{2})\b", RegexOptions.CultureInvariant);

        public static string Text(int year)
        {
            string created = DateTime.Now.ToString("dd.MM.yyyy HH:mm", BudgetManagementConsts.Turkish);
            string actualText;
            try
            {
                DateTime? actual = year > 0 ? ActualSnapshot.ReadAt(BudgetDb.CompanyId, year) : null;
                actualText = actual.HasValue
                    ? actual.Value.ToString("dd.MM.yyyy HH:mm", BudgetManagementConsts.Turkish)
                    : "—";
            }
            catch (Exception ex)
            {
                actualText = string.IsNullOrEmpty(ActualSnapshot.LastError)
                    ? ActualSnapshot.ReadFailText + " " + ex.Message
                    : ActualSnapshot.LastError;
            }
            return CreatedLabel + ": " + created + "    " + ActualLabel + ": " + actualText;
        }

        public static string Append(string title, int year)
        {
            string name = (title ?? string.Empty).Trim();
            string stamp = Text(year);
            if (name.IndexOf(CreatedLabel, StringComparison.Ordinal) >= 0)
                return name;
            return name.Length == 0 ? stamp : name + "    " + stamp;
        }

        public static void Apply(XLWorkbook book, string hint)
        {
            if (book == null)
                return;
            int year = YearOf(book, hint);
            string stamp = Text(year);
            foreach (IXLWorksheet sheet in book.Worksheets)
                StampSheet(sheet, hint, stamp);
        }

        public static void Save(XLWorkbook book, string path)
        {
            Apply(book, path);
            book.SaveAs(path);
        }

        static void StampSheet(IXLWorksheet sheet, string hint, string stamp)
        {
            if (sheet == null)
                return;
            IXLCell cell = sheet.Cell(1, 1);
            string title = CellText(cell);
            if (CellText(sheet.Cell(2, 1)).IndexOf(CreatedLabel, StringComparison.Ordinal) >= 0)
                return;

            int freeze = FreezeOf(sheet);
            int width = TitleWidth(sheet, cell);
            if (LooksLikeTitle(sheet, cell, title))
            {
                cell.Value = NameOnly(title);
                sheet.Row(2).InsertRowsAbove(1);
                WriteStamp(sheet, 2, width, stamp);
                if (freeze > 0)
                    sheet.SheetView.FreezeRows(freeze + 1);
                return;
            }

            sheet.Row(1).InsertRowsAbove(2);
            string name = TitleHint(hint);
            IXLCell nameCell = sheet.Cell(1, 1);
            nameCell.Value = name;
            nameCell.Style.Font.Bold = true;
            nameCell.Style.Font.FontSize = 12;
            if (width > 1)
                sheet.Range(1, 1, 1, width).Merge();
            WriteStamp(sheet, 2, width, stamp);
            if (freeze > 0)
                sheet.SheetView.FreezeRows(freeze + 2);
        }

        static void WriteStamp(IXLWorksheet sheet, int row, int width, string stamp)
        {
            if (width > 1)
                sheet.Range(row, 1, row, width).Merge();
            IXLCell cell = sheet.Cell(row, 1);
            cell.Value = stamp;
            cell.Style.Font.Bold = false;
            cell.Style.Font.FontSize = 10;
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            sheet.Row(row).Height = 18;
        }

        static string NameOnly(string title)
        {
            string name = title ?? string.Empty;
            int at = name.IndexOf(CreatedLabel, StringComparison.Ordinal);
            if (at >= 0)
                name = name.Substring(0, at);
            return name.Trim();
        }

        static int TitleWidth(IXLWorksheet sheet, IXLCell title)
        {
            if (title != null && title.IsMerged())
                return Math.Max(1, title.MergedRange().LastColumn().ColumnNumber());
            IXLColumn last = sheet.LastColumnUsed();
            return last == null ? 1 : Math.Max(1, last.ColumnNumber());
        }

        static int FreezeOf(IXLWorksheet sheet)
        {
            try
            {
                return sheet.SheetView.SplitRow;
            }
            catch
            {
                return 0;
            }
        }

        static bool LooksLikeTitle(IXLWorksheet sheet, IXLCell cell, string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                return false;
            if (cell.Style.Font.FontSize >= 14)
                return true;
            if (cell.IsMerged())
                return true;
            return string.IsNullOrWhiteSpace(CellText(sheet.Cell(2, 1)))
                && string.IsNullOrWhiteSpace(CellText(sheet.Cell(2, 2)))
                && title.Length > 8;
        }

        static int YearOf(XLWorkbook book, string hint)
        {
            int year = YearOfHint(hint);
            if (year > 0)
                return year;
            if (book != null)
            {
                foreach (IXLWorksheet sheet in book.Worksheets)
                {
                    year = YearOfHint(CellText(sheet.Cell(1, 1)));
                    if (year > 0)
                        return year;
                }
            }
            return BudgetSettings.WorkingYear;
        }

        static int YearOfHint(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0;
            Match match = YearText.Match(text);
            int year;
            if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out year))
                return year;
            return 0;
        }

        static string TitleHint(string hint)
        {
            if (string.IsNullOrWhiteSpace(hint))
                return "Rapor";
            string name = hint.Trim();
            int slash = Math.Max(name.LastIndexOf('\\'), name.LastIndexOf('/'));
            if (slash >= 0 && slash + 1 < name.Length)
                name = name.Substring(slash + 1);
            if (name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 5);
            return name.Trim();
        }

        static string CellText(IXLCell cell)
        {
            if (cell == null || cell.IsEmpty())
                return string.Empty;
            try
            {
                return (cell.GetString() ?? string.Empty).Trim();
            }
            catch
            {
                return Convert.ToString(cell.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }
    }
}
