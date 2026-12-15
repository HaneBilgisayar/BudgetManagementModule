using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BudgetManagementModule.Common;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public sealed class ExpenseExcelLine
    {
        public int Row { get; set; }
        public string ProjectCode { get; set; }
        public string CostCenterCode { get; set; }
        public string Name { get; set; }
        public string AccountName { get; set; }
        public string ExcelAccount { get; set; }
        public string AccountCode { get; set; }
        public decimal[] Months { get; set; } = new decimal[13];
        public int ProjectId { get; set; }
        public int CostCenterId { get; set; }
        public int AccountId { get; set; }
        public string Status { get; set; }
        public bool Matched => ProjectId > 0 && CostCenterId > 0 && AccountId > 0;
    }

    public sealed class ExpenseExcelResult
    {
        public string Error { get; set; }
        public int Year { get; set; }
        public int SkippedRows { get; set; }
        public List<ExpenseExcelLine> Lines { get; } = new List<ExpenseExcelLine>();
    }

    /// <summary>
    /// Muhasebe gider bütçe Excel aktarımı. İlk sayfa: proje, masraf yeri, hesap, açıklama ve Ocak–Aralık.
    /// Yıl dosyada yoksa ekrandan gelir. Ay başlığı tarih de olabilir. Hesap kodu boşluklu veya tireli yazılır.
    /// </summary>
    public static class ExpenseExcelImportService
    {
        static readonly Regex AccountPattern = new Regex(@"^\d{3}(?:[ -]\d{2}){3,5}$", RegexOptions.CultureInvariant);
        static readonly string[] MonthNames = { "", "OCAK", "SUBAT", "MART", "NISAN", "MAYIS", "HAZIRAN", "TEMMUZ", "AGUSTOS", "EYLUL", "EKIM", "KASIM", "ARALIK" };

        static string T(string key)
        {
            return SLanguage.GetString(key);
        }

        public static ExpenseExcelResult Read(string path)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (XLWorkbook workbook = new XLWorkbook(stream))
                {
                    IXLWorksheet sheet = workbook.Worksheets.FirstOrDefault();
                    if (sheet == null)
                        return new ExpenseExcelResult { Error = T("Sayfa yok.") };
                    ExpenseExcelResult result = ReadSheet(sheet);
                    if (result.Error == null)
                        Match(result);
                    return result;
                }
            }
            catch (Exception ex)
            {
                return new ExpenseExcelResult { Error = ex.Message };
            }
        }

        sealed class HeaderMap
        {
            public int Row;
            public int ProjectColumn;
            public int CostCenterColumn;
            public int AccountColumn;
            public int NameColumn;
            public int AccountNameColumn;
            public int Year;
            public int[] MonthColumns = new int[13];
        }

        static int MonthOf(string key)
        {
            for (int m = 1; m <= 12; m++)
            {
                if (key == MonthNames[m] || key.StartsWith(MonthNames[m] + " ", StringComparison.Ordinal))
                    return m;
            }
            return 0;
        }

        static bool TryYear(IXLCell cell, out int year)
        {
            year = 0;
            decimal number = ExcelCells.Number(cell);
            if (number >= 2000m && number <= 2100m && number == decimal.Truncate(number))
            {
                year = (int)number;
                return true;
            }
            return int.TryParse(ExcelCells.Text(cell), out year) && year >= 2000 && year <= 2100;
        }

        static HeaderMap FindHeader(IXLWorksheet sheet)
        {
            int lastRow = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 1, 25);
            int lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 1, 40);
            for (int r = 1; r <= lastRow; r++)
            {
                HeaderMap map = new HeaderMap { Row = r };
                Dictionary<int, int> months = new Dictionary<int, int>();
                int dateYear = 0;
                for (int c = 1; c <= lastColumn; c++)
                {
                    IXLCell cell = sheet.Cell(r, c);
                    string key = ExcelCells.Key(ExcelCells.Text(cell));
                    int month = MonthOf(key);
                    if (key == "PROJE" || key == "PROJE KODU") map.ProjectColumn = c;
                    else if (key == "MASRAF YERI" || key == "MASRAF YERI KODU") map.CostCenterColumn = c;
                    else if (key == "HESAP KODU") map.AccountColumn = c;
                    else if (key == "HESAP" && map.AccountColumn == 0) map.AccountColumn = c;
                    else if (key == "MASRAF ADI" || key == "HESAP ADI" || key == "ACIKLAMA")
                    {
                        if (map.NameColumn == 0)
                            map.NameColumn = c;
                        if (key == "HESAP ADI")
                            map.AccountNameColumn = c;
                    }
                    else if (month > 0)
                        months[month] = c;
                    else if (ExcelCells.TryMonth(cell, out DateTime date))
                    {
                        if (dateYear == 0)
                            dateYear = date.Year;
                        if (date.Year == dateYear)
                            months[date.Month] = c;
                    }
                    else if (map.Year == 0 && TryYear(cell, out int year))
                    {
                        map.Year = year;
                        if (map.NameColumn == 0)
                            map.NameColumn = c;
                    }
                }

                if (map.ProjectColumn == 0 || map.CostCenterColumn == 0 || map.AccountColumn == 0)
                    continue;
                if (!Enumerable.Range(1, 12).All(months.ContainsKey))
                    continue;
                if (map.Year == 0)
                    map.Year = dateYear;
                for (int m = 1; m <= 12; m++)
                    map.MonthColumns[m] = months[m];
                return map;
            }
            return null;
        }

        static ExpenseExcelResult ReadSheet(IXLWorksheet sheet)
        {
            HeaderMap header = FindHeader(sheet);
            if (header == null)
                return new ExpenseExcelResult { Error = T("Başlık satırı yok. Proje, masraf yeri, hesap ve 12 ay adı aranıyor.") };

            ExpenseExcelResult result = new ExpenseExcelResult { Year = header.Year };
            int lastRow = sheet.LastRowUsed()?.RowNumber() ?? header.Row;
            for (int r = header.Row + 1; r <= lastRow; r++)
            {
                string project = ExcelCells.Code(sheet.Cell(r, header.ProjectColumn));
                string costCenter = ExcelCells.Code(sheet.Cell(r, header.CostCenterColumn));
                string account = ExcelCells.Text(sheet.Cell(r, header.AccountColumn));
                string name = header.NameColumn > 0 ? ExcelCells.Text(sheet.Cell(r, header.NameColumn)) : string.Empty;
                string accountName = header.AccountNameColumn > 0 && header.AccountNameColumn != header.NameColumn
                    ? ExcelCells.Text(sheet.Cell(r, header.AccountNameColumn))
                    : string.Empty;

                if (project.Length == 0 && costCenter.Length == 0 && account.Length == 0 && name.Length == 0)
                    continue;
                if (account.Length == 0)
                {
                    result.SkippedRows++;
                    continue;
                }
                if (!AccountPattern.IsMatch(account))
                    return new ExpenseExcelResult { Error = string.Format(T("Satır {0}: hesap kodu bu düzene uymuyor ({1})."), r, account) };
                if (project.Length == 0)
                    return new ExpenseExcelResult { Error = string.Format(T("Satır {0}: proje kodu boş."), r) };
                if (costCenter.Length == 0)
                    return new ExpenseExcelResult { Error = string.Format(T("Satır {0}: masraf yeri boş."), r) };

                ExpenseExcelLine line = new ExpenseExcelLine
                {
                    Row = r,
                    ProjectCode = project,
                    CostCenterCode = costCenter,
                    Name = name,
                    AccountName = accountName,
                    ExcelAccount = account,
                    AccountCode = ToErpAccount(account)
                };
                if (!BudgetCdTypeRules.IsExpenseBudgetAccount(line.AccountCode))
                    line.Status = T("Gider hesabı değil.");
                for (int m = 1; m <= 12; m++)
                    line.Months[m] = BudgetManagementConsts.Round2(ExcelCells.Number(sheet.Cell(r, header.MonthColumns[m])));
                result.Lines.Add(line);
            }

            if (result.Lines.Count == 0)
                return new ExpenseExcelResult { Error = T("Yazılacak hesap satırı yok.") };
            return result;
        }

        public static string ToErpAccount(string excelAccount)
        {
            string[] parts = (excelAccount ?? string.Empty).Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).ToArray();
            if (parts.Length >= 2 && parts[1] == "93")
                parts[1] = "03";
            return string.Join(" ", parts);
        }

        static Dictionary<string, List<int>> CodeMap(DataTable table, string codeColumn)
        {
            Dictionary<string, List<int>> map = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row[codeColumn]).Trim();
                if (!map.TryGetValue(code, out List<int> ids))
                {
                    ids = new List<int>();
                    map[code] = ids;
                }
                ids.Add(BudgetDb.Int(row["RecId"]));
            }
            return map;
        }

        static int Resolve(Dictionary<string, List<int>> map, string code, string missing, string duplicate, List<string> problems)
        {
            if (!map.TryGetValue(code.Trim(), out List<int> ids) || ids.Count == 0)
            {
                problems.Add(missing);
                return 0;
            }
            if (ids.Count > 1)
            {
                problems.Add(duplicate);
                return 0;
            }
            return ids[0];
        }

        static void Match(ExpenseExcelResult result)
        {
            Dictionary<string, List<int>> projects = CodeMap(BudgetLookupData.Projects(), "ProjectCode");
            Dictionary<string, List<int>> costCenters = CodeMap(BudgetLookupData.CostCenters(), "CostCenterCode");
            Dictionary<string, List<int>> accounts = CodeMap(BudgetLookupData.Accounts(BudgetActualService.ExpenseAccountFilter), "AccountCode");

            foreach (ExpenseExcelLine line in result.Lines)
            {
                if (!string.IsNullOrEmpty(line.Status))
                    continue;
                List<string> problems = new List<string>();
                line.ProjectId = Resolve(projects, line.ProjectCode, T("Proje kodu bulunamadı."), T("Proje kodu birden fazla kartta var."), problems);
                line.CostCenterId = Resolve(costCenters, line.CostCenterCode, T("Eşleşmeyen masraf yeri var."), T("Masraf yeri birden fazla kartta var."), problems);
                line.AccountId = Resolve(accounts, line.AccountCode, T("Eşleşmeyen hesap kodu var."), T("Hesap kodu birden fazla kartta var."), problems);
                line.Status = problems.Count == 0 ? T("Eşleşti") : string.Join(" ", problems);
            }
        }

        /// <summary>
        /// Kayıt seçilen yıla yazılır. replaceMatching doğruysa yalnız o yıldaki aynı proje, masraf yeri ve hesap satırları silinip yeniden yazılır.
        /// Satır yoksa yeni bütçe başlığı ve detayı açılır. Diğer yılların hareketleri durur.
        /// </summary>
        public static string Write(ExpenseExcelResult result, IEnumerable<ExpenseExcelLine> lines, int year, bool replaceMatching)
        {
            List<ExpenseExcelLine> list = lines.ToList();
            ExpenseExcelLine broken = list.FirstOrDefault(l => !l.Matched);
            if (broken != null)
                return string.Format(T("Satır {0}: {1}"), broken.Row, broken.Status);
            if (list.Count == 0)
                return T("Yazılacak hesap satırı yok.");
            if (year < 2000 || year > 2100)
                return T("Yıl seçin.");

            string prelude = replaceMatching ? ReplaceMatchingPrelude(list) : null;

            List<BudgetCell> cells = list
                .GroupBy(l => new { l.AccountId, l.CostCenterId, l.ProjectId })
                .SelectMany(g => Enumerable.Range(1, 12).Select(m => new BudgetCell
                {
                    Month = m,
                    AccountId = g.Key.AccountId,
                    CostCenterId = g.Key.CostCenterId,
                    ProjectId = g.Key.ProjectId,
                    Kind = BudgetLineKind.Amount,
                    Amount = g.Sum(l => l.Months[m]),
                    CDType = BudgetManagementConsts.CDTypeExpense
                }))
                .ToList();
            return BudgetWriter.Save(year, cells, T("Muhasebe Gider Bütçe Excel Transfer"), BudgetManagementConsts.GLAccountBudgetType, prelude);
        }

        static string ReplaceMatchingPrelude(IReadOnlyList<ExpenseExcelLine> lines)
        {
            var keys = lines
                .Select(l => new { l.AccountId, l.CostCenterId, l.ProjectId })
                .Distinct()
                .ToList();
            if (keys.Count == 0)
                return null;

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("DECLARE @Keys TABLE (AccountId INT, CostCenterId INT, ProjectId INT);");
            const int chunk = 800;
            for (int start = 0; start < keys.Count; start += chunk)
            {
                sb.AppendLine("INSERT INTO @Keys (AccountId, CostCenterId, ProjectId) VALUES");
                sb.AppendLine(string.Join(",\r\n", keys.Skip(start).Take(chunk).Select(k =>
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, "({0},{1},{2})", k.AccountId, k.CostCenterId, k.ProjectId))) + ";");
            }
            sb.AppendLine(@"
UPDATE i SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN Erp_Budget b ON b.RecId = i.BudgetId
INNER JOIN @Keys k ON ISNULL(i.AccountId, 0) = k.AccountId
  AND ISNULL(i.CostCenterId, 0) = k.CostCenterId
  AND ISNULL(i.ProjectId, 0) = k.ProjectId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(b.IsDeleted, 0) = 0
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(i.IsDeleted, 0) = 0 AND i.Pax IS NULL AND ISNULL(i.CDType, 1) = 1;");
            return sb.ToString();
        }
    }
}
