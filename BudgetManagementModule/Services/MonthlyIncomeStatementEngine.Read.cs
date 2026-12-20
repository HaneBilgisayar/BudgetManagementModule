using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gelir Tablosu Aylık Bütçe. Satır kataloğu koddur; Erp_BudgetReport satırı değildir.
    /// Değer, dönem ve hareketsiz kutu fişi yeniden okumaz.
    /// </summary>

    public static partial class MonthlyIncomeStatementEngine
    {
        static List<GroupAmount> ReadGroups(int companyId, int year, bool actual)
        {
            Dictionary<string, GroupAmount> map = new Dictionary<string, GroupAmount>(StringComparer.OrdinalIgnoreCase);
            string sql = actual ? ActualGroupSql() : BudgetGroupSql();
            DataTable table = BudgetDb.Query(actual ? "GelirAylikFiiliGrup" : "GelirAylikButceGrup", sql, YearArgs(companyId, year));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Kod"]).Trim();
                if (!GroupCode(code))
                    continue;
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                if (!map.TryGetValue(code, out GroupAmount group))
                {
                    group = new GroupAmount { Code = code, Name = BudgetDb.Str(row["Ad"]).Trim() };
                    map[code] = group;
                }
                group.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            foreach (GroupAmount group in map.Values)
            {
                if (AbsGroup(group))
                {
                    for (int month = 1; month <= 12; month++)
                        group.Months[month] = Math.Abs(group.Months[month]);
                }
            }
            return map.Values.ToList();
        }

        static bool GroupCode(string code)
        {
            return code.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GC", StringComparison.OrdinalIgnoreCase);
        }

        static bool AbsGroup(GroupAmount group)
        {
            string code = (group.Code ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish).Replace("Ç", "C");
            if (code.StartsWith("GL", StringComparison.Ordinal) || code.StartsWith("GD", StringComparison.Ordinal) || code.StartsWith("GC", StringComparison.Ordinal))
                return false;
            return group.Name.IndexOf("iade", StringComparison.OrdinalIgnoreCase) >= 0
                || group.Name.IndexOf("iskonto", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string AccountJoin
        {
            get { return "COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))"; }
        }

        static string BudgetGroupSql()
        {
            return @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) Kod,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) Ad,
       MONTH(i.StartDate) Ay,
       SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + AccountJoin + @"
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
INNER JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = 2
  AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= @S AND i.StartDate < @E
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         MONTH(i.StartDate)";
        }

        static string ActualGroupSql()
        {
            return @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) Kod,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) Ad,
       MONTH(gli.ReceiptDate) Ay,
       SUM(CASE WHEN REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N'')))), N'Ç', N'C'), N'ç', N'c') LIKE N'GD%'
                  OR REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N'')))), N'Ç', N'C'), N'ç', N'c') LIKE N'GC%'
                  OR ISNULL(g.CDType, 0) = 1
                THEN ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)
                ELSE ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0) END) Tutar
FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli
INNER JOIN " + BudgetSql.HeaderLines("C", "YEAR(@S)") + @" gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gli.CostCenterId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE gl.CompanyId = @C
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         MONTH(gli.ReceiptDate)";
        }

        static decimal[] MainAccount(int companyId, int year, string prefix, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual ? ActualMainSql() : BudgetMainSql();
            Dictionary<string, object> args = YearArgs(companyId, year);
            args["P"] = prefix;
            DataTable table = BudgetDb.Query(actual ? "GelirAylikFiili" + prefix : "GelirAylikButce" + prefix, sql, args);
            AddMonths(months, table);
            return months;
        }

        static string BudgetMainSql()
        {
            return @"
SELECT MONTH(i.StartDate) Ay, SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + AccountJoin + @"
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND a.CompanyId = @C AND b.BudgetType = 2
  AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= @S AND i.StartDate < @E
  AND LEFT(LTRIM(a.AccountCode), 3) = @P
GROUP BY MONTH(i.StartDate)";
        }

        static string ActualMainSql()
        {
            return @"
SELECT MONTH(gli.ReceiptDate) Ay, SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) Tutar
FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli
INNER JOIN " + BudgetSql.HeaderLines("C", "YEAR(@S)") + @" gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE gl.CompanyId = @C AND a.CompanyId = @C
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
  AND LEFT(LTRIM(a.AccountCode), 3) = @P
GROUP BY MONTH(gli.ReceiptDate)";
        }

        static List<AccountAmount> ReadIncomeAccounts(int companyId, int year)
        {
            Dictionary<string, AccountAmount> map = new Dictionary<string, AccountAmount>(StringComparer.Ordinal);
            DataTable table = BudgetDb.Query("GelirAylikHesap", @"
SELECT LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) Kod, MONTH(i.StartDate) Ay, SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + AccountJoin + @"
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND a.CompanyId = @C AND b.BudgetType = 2
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND " + LedgerBudgetSide.IncomeSql("b") + @"
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= @S AND i.StartDate < @E
  AND LEFT(LTRIM(a.AccountCode), 1) = N'6'
  AND (
        (LEFT(LTRIM(a.AccountCode), 3) >= N'600' AND LEFT(LTRIM(a.AccountCode), 3) < N'610')
     OR (LEFT(LTRIM(a.AccountCode), 3) >= N'610' AND LEFT(LTRIM(a.AccountCode), 3) < N'612')
     OR (LEFT(LTRIM(a.AccountCode), 3) >= N'640' AND LEFT(LTRIM(a.AccountCode), 3) < N'650')
     OR (LEFT(LTRIM(a.AccountCode), 3) >= N'670' AND LEFT(LTRIM(a.AccountCode), 3) < N'680')
     OR ISNULL(a.CDType, 0) = 2
  )
GROUP BY LTRIM(RTRIM(ISNULL(a.AccountCode, N''))), MONTH(i.StartDate)", YearArgs(companyId, year));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Kod"]).Trim();
                string main = code.Length >= 3 ? code.Substring(0, 3) : code;
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12 || main.Length == 0)
                    continue;
                if (!map.TryGetValue(main, out AccountAmount item))
                {
                    item = new AccountAmount { Main = main };
                    map[main] = item;
                }
                item.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return map.Values.ToList();
        }

        static decimal[] Sheet(int companyId, int year, IReadOnlyList<string> projects, string from, string to, bool actual, string queryName)
        {
            decimal[] months = new decimal[13];
            if (!actual)
            {
                foreach (AntBudgetLine line in AntBudgetSource.Lines(companyId, year, projects, from, to))
                {
                    if (line.Month >= 1 && line.Month <= 12)
                        months[line.Month] += line.Amount;
                }
                return months;
            }
            Dictionary<string, object> args = BudgetDb.Args(
                "C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1), "From", from, "To", to);
            string list = BudgetSql.Codes(args, projects, "Pc");
            DataTable table = BudgetDb.Query(queryName, @"
SELECT MONTH(gli.ReceiptDate) Ay, SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) Tutar
FROM " + BudgetSql.ActualLines("C", "YEAR(@S)") + @" gli
INNER JOIN " + BudgetSql.HeaderLines("C", "YEAR(@S)") + @" gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE gl.CompanyId = @C
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
  AND a.AccountCode >= @From AND a.AccountCode < @To
  AND LEFT(LTRIM(a.AccountCode), 3) NOT IN (N'711', N'721', N'731', N'741', N'751', N'761', N'771', N'781', N'791')
  AND (p.ProjectCode IN (" + list + @") OR gli.ProjectId IS NULL OR ISNULL(p.ProjectCode, N'') = N'')
GROUP BY MONTH(gli.ReceiptDate)",
                args);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return months;
        }

        static void ReadTonaj(int companyId, int year, decimal[] budget, decimal[] actual)
        {
            DataTable budgetTable = BudgetDb.Query("GelirAylikTonaj", @"
WITH Satir AS (
    SELECT MONTH(i.StartDate) Ay, SUM(ISNULL(i.Quantity, 0)) Deger
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND ISNULL(i.CurrentAccountId, 0) <> 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= @S AND i.StartDate < @E
    GROUP BY MONTH(i.StartDate)
    UNION ALL
    SELECT MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0))
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND ISNULL(i.CurrentAccountId, 0) = 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= @S AND i.StartDate < @E
      AND NOT EXISTS (
            SELECT 1 FROM Erp_BudgetItem c WITH (NOLOCK)
            WHERE c.BudgetId = i.BudgetId
              AND ISNULL(c.ServiceCardId, 0) = ISNULL(i.ServiceCardId, 0)
              AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0
              AND ISNULL(c.CurrentAccountId, 0) <> 0)
    GROUP BY MONTH(i.StartDate)
)
SELECT Ay, SUM(Deger) Tutar FROM Satir GROUP BY Ay",
                BudgetDb.Args("C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1), "T", (int)BudgetManagementConsts.SalesBudgetType));
            AddMonths(budget, budgetTable);
            string kilo = InvoiceNum("UD_Kilo");
            string bedelsiz = InvoiceNum("UD_Bedelsiz");
            string beyan = InvoiceColumn("UD_Beyan")
                ? "CASE WHEN LTRIM(RTRIM(ISNULL(INV.UD_Beyan, N''))) IN (N'', N'Temiz') THEN N'Temiz' ELSE LTRIM(RTRIM(INV.UD_Beyan)) END"
                : "N'Temiz'";
            DataTable actualTable = BudgetDb.Query("GelirAylikKg", @"
SELECT MONTH(INV.ReceiptDate) Ay,
       CAST(SUM(CASE
            WHEN K.Beyan IN (N'Temiz', N'SözleşmeGereğiBedelsiz', N'SözleşmeDışıBedelsiz')
                THEN " + kilo + @"
                   - CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
                   - CASE WHEN K.Beyan = N'SözleşmeDışıBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
            ELSE 0 END) AS decimal(18, 3)) Tutar
FROM " + BudgetSql.InvoiceActual + @" INV
INNER JOIN Erp_CurrentAccount C WITH (NOLOCK) ON C.RecId = INV.CurrentAccountId
CROSS APPLY (SELECT " + beyan + @" AS Beyan) K
WHERE INV.CompanyId = @C AND C.CompanyId = @C AND INV.ReceiptType = @R
  AND ISNULL(C.TradingGroupId, 0) = @G
  AND ISNULL(INV.IsApproved, 0) = 1 AND ISNULL(INV.IsCancelled, 0) = 0 AND ISNULL(INV.IsDeleted, 0) = 0
  AND INV.ReceiptDate >= @S AND INV.ReceiptDate < @E
GROUP BY MONTH(INV.ReceiptDate)",
                BudgetDb.Args("C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1),
                    "R", (int)BudgetSettings.InvoiceTonnageReceiptType, "G", BudgetSettings.InvoiceTonnageTradingGroupId));
            AddMonths(actual, actualTable);
        }

        static bool InvoiceColumn(string column)
        {
            return InvoiceColumns.Exists(column);
        }

        static string InvoiceNum(string column)
        {
            return InvoiceColumn(column) ? "ISNULL(INV." + column + ", 0)" : "0";
        }

        static void ReadKur(int companyId, int year, decimal[] budget, decimal[] actual)
        {
            DataTable cells = BudgetDb.Query("GelirAylikKur", @"
SELECT MONTH(b.StartDate) Ay, f.RecId ForexId, ISNULL(f.ForexCode, N'') Kod, ISNULL(i.ForexRate, 0) Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = 10
  AND b.BudgetNo LIKE CONVERT(NCHAR(4), @Y) + N'%'
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.BudgetInUse, 0) = 1
  AND b.StartDate >= @S AND b.StartDate < @E
ORDER BY f.RecId, MONTH(b.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1)));
            int chosen = 0;
            bool eur = false;
            foreach (DataRow row in cells.Rows)
            {
                if (BudgetDb.Str(row["Kod"]).IndexOf("EUR", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    eur = true;
                    break;
                }
            }
            if (!eur && cells.Rows.Count > 0)
                chosen = BudgetDb.Int(cells.Rows[0]["ForexId"]);
            foreach (DataRow row in cells.Rows)
            {
                bool take = eur
                    ? BudgetDb.Str(row["Kod"]).IndexOf("EUR", StringComparison.OrdinalIgnoreCase) >= 0
                    : BudgetDb.Int(row["ForexId"]) == chosen;
                if (!take)
                    continue;
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    budget[month] = BudgetDb.Dec(row["Kur"]);
            }
            DataTable rates = BudgetDb.Query("GelirAylikKurFiili", @"
SELECT MONTH(r.RateDate) Ay, AVG(CAST(r.Price AS decimal(18, 6))) Kur
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId
WHERE ISNULL(r.IsDeleted, 0) = 0 AND f.ForexCode = N'EUR'
  AND r.RateDate >= @S AND r.RateDate < @E
GROUP BY MONTH(r.RateDate)",
                BudgetDb.Args("S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1)));
            foreach (DataRow row in rates.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    actual[month] = BudgetDb.Dec(row["Kur"]);
            }
        }

    }
}
