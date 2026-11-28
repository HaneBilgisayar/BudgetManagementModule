using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using ClosedXML.Excel;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public sealed class SalesExcelRow
    {
        public string ExcelCode { get; set; }
        public string ExcelName { get; set; }
        public long CurrentAccountId { get; set; }
        public string CurrentAccountCode { get; set; }
        public string CurrentAccountName { get; set; }
        public string Status { get; set; }
        public bool CanTransfer { get; set; }
        public decimal[] Prices { get; } = new decimal[13];
        public decimal[] Quantities { get; } = new decimal[13];

        public decimal YearQuantity => decimal.Round(Enumerable.Range(1, 12).Sum(m => Quantities[m]), 3, MidpointRounding.AwayFromZero);

        public decimal YearAmount => decimal.Round(Enumerable.Range(1, 12).Sum(m => decimal.Round(Prices[m] * Quantities[m], 2, MidpointRounding.AwayFromZero)), 2, MidpointRounding.AwayFromZero);
    }

    public sealed class SalesImportOptions
    {
        public int Year { get; set; }
        public long ServiceCardId { get; set; }
        public int UnitId { get; set; }
        public bool ByCustomer { get; set; }
        public int ForexId { get; set; }
        public decimal[] ForexRates { get; set; } = new decimal[13];
    }

    /// <summary>
    /// Satış (gelir) bütçe Excel aktarımı. "BÜTÇE GELİR" sayfasında başlık satırı otel adını taşır:
    /// cari kodu, otel adı, 12 ay kg fiyatı (önceki yıl Kasım/Aralık fiyatları atlanır), ay bazında tonaj.
    /// Başlık bulunamazsa eski düzen kullanılır: A cari kodu, B cari adı, C–N aylık fiyat, 15. kolondan itibaren ikişer kolon aylık miktar.
    /// </summary>
    public static class SalesExcelImportService
    {
        sealed class Account
        {
            public long RecId;
            public string Code;
            public string Name;
            public string Norm;
        }

        static string T(string key)
        {
            return SLanguage.GetString(key);
        }

        static readonly string[] MonthKeys = { "OCAK", "SUBAT", "MART", "NISAN", "MAYIS", "HAZIRAN", "TEMMUZ", "AGUSTOS", "EYLUL", "EKIM", "KASIM", "ARALIK" };

        public static List<SalesExcelRow> Read(string path, out string error)
        {
            error = null;
            List<SalesExcelRow> rows = new List<SalesExcelRow>();
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (XLWorkbook workbook = new XLWorkbook(stream))
                {
                    IXLWorksheet sheet = workbook.Worksheets.FirstOrDefault(w =>
                    {
                        string key = ExcelCells.Key(w.Name);
                        return key.Contains("BUTCE") && key.Contains("GELIR");
                    }) ?? workbook.Worksheets.FirstOrDefault();
                    if (sheet == null)
                    {
                        error = T("Excel sayfası yok.");
                        return rows;
                    }

                    List<Account> accounts = ReadAccounts();
                    if (!TryMap(sheet, out int headerRow, out int codeColumn, out int nameColumn, out int[] priceColumns, out int[] tonajColumns))
                    {
                        headerRow = 1;
                        codeColumn = 1;
                        nameColumn = 2;
                        priceColumns = new int[13];
                        tonajColumns = new int[13];
                        for (int m = 1; m <= 12; m++)
                        {
                            priceColumns[m] = 2 + m;
                            tonajColumns[m] = 13 + m * 2;
                        }
                    }

                    int lastRow = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 1, headerRow + 200);
                    for (int r = headerRow + 1; r <= lastRow; r++)
                    {
                        string excelName = ExcelCells.Text(sheet.Cell(r, nameColumn));
                        if (excelName.Length == 0)
                            break;
                        string norm = ExcelCells.Normalize(excelName);
                        if (norm == "GENEL TOPLAM" || norm == "KG / GÜN / AY" || norm == "KG / GUN / AY")
                            break;

                        SalesExcelRow row = new SalesExcelRow { ExcelCode = ExcelCells.Code(sheet.Cell(r, codeColumn)), ExcelName = excelName };
                        for (int m = 1; m <= 12; m++)
                        {
                            row.Prices[m] = ExcelCells.Number(sheet.Cell(r, priceColumns[m]));
                            row.Quantities[m] = ExcelCells.Number(sheet.Cell(r, tonajColumns[m]));
                        }
                        MatchAccount(row, norm, accounts);
                        rows.Add(row);
                    }
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return new List<SalesExcelRow>();
            }

            if (rows.Count == 0)
                error = T("Excel'de otel satırı yok. Otel adı B kolonunda olmalı.");
            return rows;
        }

        /// <summary>Başlık satırında otel adı, 12 ay fiyatı ve tonaj kolonlarını arar. Önceki yılın Kasım/Aralık fiyatı ve ciro kolonları alınmaz.</summary>
        static bool TryMap(IXLWorksheet sheet, out int headerRow, out int codeColumn, out int nameColumn, out int[] priceColumns, out int[] tonajColumns)
        {
            headerRow = 0;
            codeColumn = 1;
            nameColumn = 2;
            priceColumns = new int[13];
            tonajColumns = new int[13];
            int lastRow = Math.Min(sheet.LastRowUsed()?.RowNumber() ?? 1, 15);
            int lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 1, 60);
            for (int r = 1; r <= lastRow && headerRow == 0; r++)
            {
                for (int c = 1; c <= lastColumn; c++)
                {
                    if (ExcelCells.Key(ExcelCells.Text(sheet.Cell(r, c))).StartsWith("OTEL", StringComparison.Ordinal))
                    {
                        headerRow = r;
                        break;
                    }
                }
            }
            if (headerRow == 0)
                return false;

            for (int c = 1; c <= lastColumn; c++)
            {
                string key = ExcelCells.Key(ExcelCells.Text(sheet.Cell(headerRow, c)));
                if (key == "KODU" || key == "CARI KODU")
                    codeColumn = c;
                else if (key.StartsWith("OTEL", StringComparison.Ordinal))
                    nameColumn = c;
                else if (key.Contains("TONAJ") && !key.Contains("TOPLAM"))
                {
                    for (int m = 0; m < MonthKeys.Length; m++)
                        if (key.StartsWith(MonthKeys[m] + " ", StringComparison.Ordinal))
                            tonajColumns[m + 1] = c;
                }
                else
                {
                    for (int m = 0; m < MonthKeys.Length; m++)
                        if (key == MonthKeys[m])
                            priceColumns[m + 1] = c;
                }
            }
            for (int m = 1; m <= 12; m++)
                if (priceColumns[m] == 0 || tonajColumns[m] == 0)
                    return false;
            return true;
        }

        static List<Account> ReadAccounts()
        {
            DataTable table = BudgetDb.Query("CurrentAccounts", @"
SELECT RecId, ISNULL(CurrentAccountCode, N'') AS Code, ISNULL(CurrentAccountName, N'') AS Name
FROM Erp_CurrentAccount WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
            return table.Rows.Cast<DataRow>().Select(r => new Account
            {
                RecId = Convert.ToInt64(r["RecId"], CultureInfo.InvariantCulture),
                Code = BudgetDb.Str(r["Code"]).Trim(),
                Name = BudgetDb.Str(r["Name"]),
                Norm = ExcelCells.Normalize(BudgetDb.Str(r["Name"]))
            }).ToList();
        }

        static void MatchAccount(SalesExcelRow row, string excelName, List<Account> accounts)
        {
            row.Status = T("Cari yok");
            if (excelName == "BÜTÇE EK TALEP" || excelName == "BUTCE EK TALEP")
            {
                row.Status = T("Cari değil");
                return;
            }

            if (Pick(row, accounts.Where(a => a.Norm == excelName).ToList()))
                return;
            if (Pick(row, accounts.Where(a => a.Norm.StartsWith(excelName + " ", StringComparison.Ordinal)).ToList()))
                return;

            string[] tokens = excelName.Split(' ');
            if (tokens.Length >= 2)
            {
                string head = tokens[0] + " " + tokens[1];
                Pick(row, accounts.Where(a => a.Norm == head || a.Norm.StartsWith(head + " ", StringComparison.Ordinal)).ToList());
            }
        }

        /// <summary>Sonuç kesinleştiyse (eşleşti veya birden fazla aday) true döner.</summary>
        static bool Pick(SalesExcelRow row, List<Account> hits)
        {
            if (hits.Count == 0)
                return false;
            if (hits.Count > 1)
            {
                List<Account> byCode = hits.Where(a => string.Equals(a.Code, row.ExcelCode, StringComparison.Ordinal)).ToList();
                if (byCode.Count != 1)
                {
                    row.Status = T("Birden fazla cari");
                    row.CurrentAccountName = string.Join(" · ", hits.Select(a => a.Code + " " + a.Name));
                    return true;
                }
                hits = byCode;
            }
            row.CurrentAccountId = hits[0].RecId;
            row.CurrentAccountCode = hits[0].Code;
            row.CurrentAccountName = hits[0].Name;
            row.Status = T("Eşleşti");
            row.CanTransfer = true;
            return true;
        }

        /// <summary>Özel kodu parametredeki değere eşit hizmet kartları (varsayılan "Bütçe"). Kolonlar: RecId, Display, UnitId.</summary>
        public static DataTable Services()
        {
            return BudgetDb.Query("BudgetServices", @"
SELECT s.RecId, ISNULL(s.ServiceCode, N'') + N' - ' + ISNULL(s.ServiceName, N'') AS Display, ISNULL(u.RecId, 0) AS UnitId
FROM Erp_Service s WITH (NOLOCK)
OUTER APPLY (
    SELECT TOP (1) i.RecId FROM Meta_UnitSetItem i WITH (NOLOCK)
    WHERE i.UnitSetId = s.UnitId AND ISNULL(i.IsDeleted, 0) = 0
    ORDER BY ISNULL(i.IsMainUnit, 0) DESC, i.RecId) u
WHERE s.CompanyId = @CompanyId AND s.ServiceType = 2 AND s.SpecialCode = @SpecialCode AND ISNULL(s.IsDeleted, 0) = 0
ORDER BY s.ServiceCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "SpecialCode", BudgetSettings.SalesServiceSpecialCode));
        }

        public static int KgUnitId()
        {
            return BudgetDb.Int(BudgetDb.Scalar(@"
SELECT TOP (1) u.RecId
FROM Meta_UnitSetItem u WITH (NOLOCK)
INNER JOIN Meta_UnitSet s WITH (NOLOCK) ON s.RecId = u.UnitSetId
WHERE ISNULL(u.IsDeleted, 0) = 0 AND ISNULL(s.IsDeleted, 0) = 0 AND ISNULL(u.IsMainUnit, 0) = 1
  AND (s.SetCode = N'KILO' OR u.UnitName = N'Kilo')
ORDER BY CASE WHEN s.SetCode = N'KILO' THEN 0 ELSE 1 END, u.RecId"));
        }

        static string N(decimal value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        static string D(DateTime value)
        {
            return "'" + value.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "'";
        }

        static string CustomerBudgetNo(int year, string code)
        {
            string number = year.ToString(CultureInfo.InvariantCulture) + "-" + (code ?? string.Empty).Trim();
            return number.Length <= 100 ? number : number.Substring(0, 100);
        }

        /// <summary>Eşleşen carileri yazar. Başarıda null, hata halinde mesaj döner.</summary>
        public static string Write(IEnumerable<SalesExcelRow> source, SalesImportOptions options, out int documents, out int lines)
        {
            documents = 0;
            lines = 0;
            List<SalesExcelRow> ready = source.Where(r => r.CanTransfer && r.CurrentAccountId > 0).ToList();
            if (options.ServiceCardId <= 0)
                return T("Hizmet kartı seçin. Excel'de hizmet kodu yok.");
            if (options.UnitId <= 0)
                return T("Kilo birimi bulunamadı.");
            if (options.Year < 2000 || options.Year > 2100)
                return T("Bütçe yılı geçersiz.");
            if (ready.Count == 0)
                return T("Yazılacak eşleşmiş cari yok.");

            List<string> headers = new List<string>();
            List<string> items = new List<string>();
            int year = options.Year;

            void AddLine(string budgetNo, int order, int month, SalesExcelRow row)
            {
                decimal quantity = decimal.Round(row.Quantities[month], 3, MidpointRounding.AwayFromZero);
                decimal price = decimal.Round(row.Prices[month], 4, MidpointRounding.AwayFromZero);
                decimal amount = decimal.Round(price * quantity, 2, MidpointRounding.AwayFromZero);
                decimal rate = options.ForexId > 0 ? options.ForexRates[month] : 0m;
                decimal forexPrice = rate != 0m ? decimal.Round(price / rate, 4, MidpointRounding.AwayFromZero) : 0m;
                decimal forexAmount = rate != 0m ? decimal.Round(forexPrice * quantity, 2, MidpointRounding.AwayFromZero) : 0m;
                items.Add(string.Format(CultureInfo.InvariantCulture, "({0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12})",
                    ExcelCells.SqlText(budgetNo), order, D(new DateTime(year, month, 1)), D(BudgetManagementConsts.MonthEnd(year, month)),
                    row.CurrentAccountId, ExcelCells.SqlText(row.CurrentAccountCode), N(price), N(quantity), N(amount),
                    ExcelCells.SqlText(row.ExcelName), N(rate), N(forexPrice), N(forexAmount)));
            }

            if (options.ByCustomer)
            {
                foreach (SalesExcelRow row in ready)
                {
                    string budgetNo = CustomerBudgetNo(year, row.CurrentAccountCode);
                    headers.Add(string.Format(CultureInfo.InvariantCulture, "({0},{1},{2},{3},{4},0)",
                        ExcelCells.SqlText(budgetNo), D(new DateTime(year, 1, 1)), D(new DateTime(year, 12, 31)),
                        ExcelCells.SqlText(row.CurrentAccountName), ExcelCells.SqlText(year.ToString(CultureInfo.InvariantCulture))));
                    for (int m = 1; m <= 12; m++)
                        AddLine(budgetNo, m, m, row);
                }
            }
            else
            {
                for (int m = 1; m <= 12; m++)
                {
                    string budgetNo = BudgetManagementConsts.BudgetNo(year, m);
                    headers.Add(string.Format(CultureInfo.InvariantCulture, "({0},{1},{2},{3},N'',{4})",
                        ExcelCells.SqlText(budgetNo), D(new DateTime(year, m, 1)), D(BudgetManagementConsts.MonthEnd(year, m)),
                        ExcelCells.SqlText(T("Satış bütçesi") + " - " + BudgetManagementConsts.MonthName(m)),
                        N(options.ForexId > 0 ? options.ForexRates[m] : 0m)));
                    int order = 1;
                    foreach (SalesExcelRow row in ready.Where(r => decimal.Round(r.Quantities[m], 3, MidpointRounding.AwayFromZero) != 0m))
                        AddLine(budgetNo, order++, m, row);
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @H TABLE (BudgetNo NVARCHAR(25), StartDate DATETIME, EndDate DATETIME, Explanation NVARCHAR(100), SpecialCode NVARCHAR(15), ForexRate DECIMAL(28,8));");
            foreach (IEnumerable<string> chunk in headers.Select((v, i) => new { v, i }).GroupBy(x => x.i / 500, x => x.v))
                sb.AppendLine("INSERT INTO @H VALUES " + string.Join(",", chunk) + ";");
            sb.AppendLine("DECLARE @L TABLE (BudgetNo NVARCHAR(25), OrderNo INT, StartDate DATETIME, EndDate DATETIME, CurrentAccountId BIGINT, CurrentAccountCode NVARCHAR(25), UnitPrice DECIMAL(28,8), Quantity DECIMAL(28,8), Amount DECIMAL(28,8), Explanation NVARCHAR(100), ForexRate DECIMAL(28,8), ForexUnitPrice DECIMAL(28,8), ForexAmount DECIMAL(28,8));");
            foreach (IEnumerable<string> chunk in items.Select((v, i) => new { v, i }).GroupBy(x => x.i / 500, x => x.v))
                sb.AppendLine("INSERT INTO @L VALUES " + string.Join(",", chunk) + ";");
            sb.AppendLine(@"
UPDATE b
SET StartDate = h.StartDate, EndDate = h.EndDate, Explanation = h.Explanation, ForexId = @ForexId, ForexRate = h.ForexRate,
    SpecialCode = CASE WHEN h.SpecialCode <> N'' THEN h.SpecialCode ELSE b.SpecialCode END, UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_Budget b
INNER JOIN @H h ON h.BudgetNo = b.BudgetNo
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND ISNULL(b.IsDeleted, 0) = 0;

INSERT INTO Erp_Budget (CompanyId, BudgetType, BudgetNo, StartDate, EndDate, Explanation, ForexId, ForexRate, SpecialCode, ControlCode,
                        IsChecked, IsApproved, ApprovedAt, ApprovedBy, IsLocked, IsClosed, IsCancelled, IsDeleted, InsertedAt, InsertedBy)
SELECT @CompanyId, @BudgetType, h.BudgetNo, h.StartDate, h.EndDate, h.Explanation, @ForexId, h.ForexRate, h.SpecialCode, 0,
       0, 1, GETDATE(), @UserId, 0, 0, 0, 0, GETDATE(), @UserId
FROM @H h
WHERE NOT EXISTS (SELECT 1 FROM Erp_Budget b WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = h.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0);

DECLARE @T TABLE (BudgetNo NVARCHAR(25), BudgetId BIGINT, BaseOrder INT);
INSERT INTO @T (BudgetNo, BudgetId, BaseOrder)
SELECT h.BudgetNo, MIN(b.RecId), 0
FROM @H h
INNER JOIN Erp_Budget b ON b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND b.BudgetNo = h.BudgetNo AND ISNULL(b.IsDeleted, 0) = 0
GROUP BY h.BudgetNo;

UPDATE i SET IsDeleted = 1, DeletedAt = GETDATE(), DeletedBy = @UserId
FROM Erp_BudgetItem i
INNER JOIN @T t ON t.BudgetId = i.BudgetId
WHERE i.ServiceCardId = @ServiceCardId AND ISNULL(i.IsDeleted, 0) = 0;

UPDATE t SET BaseOrder = ISNULL((SELECT MAX(x.ItemOrderNo) FROM Erp_BudgetItem x WHERE x.BudgetId = t.BudgetId AND ISNULL(x.IsDeleted, 0) = 0), 0)
FROM @T t;

INSERT INTO Erp_BudgetItem (BudgetId, StartDate, EndDate, CurrentAccountId, CurrentAccountCode, ServiceCardId, ItemId, ItemType, UnitId,
                            UnitPrice, Quantity, Amount, Explanation, ItemOrderNo, ForexId, ForexRate, ForexUnitPrice, ForexAmount,
                            IsDeleted, IsCancelled, IsApproved, ApprovedAt, ApprovedBy, ControlCode, InsertedAt, InsertedBy)
SELECT t.BudgetId, l.StartDate, l.EndDate, l.CurrentAccountId, LEFT(l.CurrentAccountCode, 25), @ServiceCardId, @ServiceCardId, 2, @UnitId,
       l.UnitPrice, l.Quantity, l.Amount, LEFT(l.Explanation, 100), t.BaseOrder + l.OrderNo,
       CASE WHEN l.ForexRate <> 0 THEN @ForexId END, l.ForexRate, l.ForexUnitPrice, l.ForexAmount,
       0, 0, 1, GETDATE(), @UserId, 0, GETDATE(), @UserId
FROM @L l
INNER JOIN @T t ON t.BudgetNo = l.BudgetNo;");

            string error = BudgetDb.Execute(sb.ToString(), BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "UserId", BudgetDb.UserId,
                "BudgetType", BudgetManagementConsts.SalesBudgetType,
                "ServiceCardId", options.ServiceCardId,
                "UnitId", options.UnitId,
                "ForexId", options.ForexId > 0 ? (object)options.ForexId : DBNull.Value));
            if (error != null)
                return error;

            documents = headers.Count;
            lines = items.Count;
            return null;
        }
    }
}
