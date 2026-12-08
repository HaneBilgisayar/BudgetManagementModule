using System;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe raporu ay hücresinin hareketi. Tutar, o hücrenin topladığı işaretle yazılır.
    /// GL ve GD, 6 ile başlayan hesaptır. GÇ, 7 ile başlayan hesaptır. 6800 yemekhane girmez.
    /// </summary>
    public static class BudgetGroupMovement
    {
        public static bool IsMainGroup(string code)
        {
            string norm = BudgetDetailEngine.Norm(code);
            if (norm.Length < 3 || !char.IsDigit(norm[2]))
                return false;
            return norm.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || norm.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || norm.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase);
        }

        public static DataTable Lines(int companyId, int year, string groupCode, int month, bool actual)
        {
            string norm = BudgetDetailEngine.Norm(groupCode);
            if (companyId <= 0 || year <= 0 || month < 1 || month > 12 || !IsMainGroup(norm))
                return new DataTable();
            string folded = Fold(norm);
            bool gc = norm.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase);
            bool gd = norm.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
            string sql = gc
                ? (actual ? ActualExpense() : BudgetExpense())
                : (actual ? ActualIncome(gd) : BudgetIncome(gd));
            return BudgetDb.Query("GroupMovement", sql, BudgetDb.Args("C", companyId, "Y", year, "M", month, "G", folded, "T", (int)BudgetManagementConsts.GLAccountBudgetType));
        }

        /// <summary>
        /// Fiili hareket satırının muhasebe fişi. Fiş no ve fiş tarihi ile bulunur.
        /// Düzen, hesap ekstresindeki Hareket Detayıdır: fişin bütün satırları.
        /// </summary>
        public static DataTable Voucher(int companyId, string receiptNo, DateTime date, string accountCode)
        {
            string no = (receiptNo ?? "").Trim();
            string account = (accountCode ?? "").Trim();
            if (companyId <= 0 || no.Length == 0 || date.Year < 1900)
                return new DataTable();
            string sql = @"
SELECT ISNULL(a.AccountCode, N'') AS HesapKodu,
       ISNULL(a.AccountName, N'') AS HesapAdi,
       ISNULL(c.CostCenterCode, N'') AS MasrafKodu,
       ISNULL(c.CostCenterName, N'') AS MasrafAdi,
       ISNULL(p.ProjectCode, N'') AS ProjeKodu,
       ISNULL(p.ProjectName, N'') AS ProjeAdi,
       ISNULL(gi.Explanation, N'') AS Aciklama,
       ISNULL(gi.SpecialCode, N'') AS OzelKod,
       CAST(ISNULL(gi.Debit, 0) AS decimal(18, 2)) AS Borc,
       CAST(ISNULL(gi.Credit, 0) AS decimal(18, 2)) AS Alacak
FROM Erp_GLReceipt g WITH (NOLOCK)
INNER JOIN Erp_GLReceiptItem gi WITH (NOLOCK) ON gi.GLReceiptId = g.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = NULLIF(gi.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
WHERE g.CompanyId = @C
  AND LTRIM(RTRIM(ISNULL(g.ReceiptNo, N''))) = @No
  AND g.ReceiptType IN (1, 2, 3)
  AND ISNULL(g.TfrsUfrsType, 0) <> 6
  AND ISNULL(g.IsApproved, 0) = 1 AND ISNULL(g.IsDeleted, 0) = 0 AND ISNULL(g.IsCancelled, 0) = 0
  AND ISNULL(gi.IsApproved, 0) = 1 AND ISNULL(gi.IsDeleted, 0) = 0
  AND EXISTS (
        SELECT 1
        FROM Erp_GLReceiptItem d WITH (NOLOCK)
        INNER JOIN Erp_GLAccount da WITH (NOLOCK) ON da.RecId = d.AccountId
        WHERE d.GLReceiptId = g.RecId
          AND CAST(d.ReceiptDate AS date) = @Date
          AND ISNULL(d.IsDeleted, 0) = 0
          AND (@Account = N'' OR LTRIM(RTRIM(ISNULL(da.AccountCode, N''))) = @Account))
ORDER BY gi.RecId";
            return BudgetDb.Query("GroupMovementVoucher", sql, BudgetDb.Args("C", companyId, "No", no, "Date", date.Date, "Account", account));
        }

        static string ActualIncome(bool gd)
        {
            string account = Account("i", "a");
            string group = "ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N''))";
            string amount = gd
                ? "ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)"
                : "ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)";
            return Select(account, "ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N''))", amount) + @"
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND i.FiscalMonth = @M
  AND " + account + @" >= N'6' AND " + account + @" < N'7'
  AND ISNULL(i.ProjectCode, N'') <> N'" + Canteen + @"'
  AND ISNULL(p.ProjectCode, N'') <> N'" + Canteen + @"'
  AND " + FoldSql(group) + @" = @G
  " + (gd ? "" : "AND " + KeepIncome(account)) + @"
ORDER BY Hesap, Tarih, FisNo";
        }

        static string BudgetIncome(bool gd)
        {
            string account = "ISNULL(a.AccountCode, N'')";
            string group = "ISNULL(g.BudgetGroupCode, N'')";
            return Select(account, "ISNULL(a.AccountName, N'')", "ISNULL(i.Amount, 0)", "ISNULL(c.CostCenterCode, N'')", "ISNULL(p.ProjectCode, N'')", "ISNULL(b.BudgetNo, N'')", "CAST(0 AS decimal(18, 2))", "CAST(0 AS decimal(18, 2))", "ISNULL(a.RecId, 0)") + @"
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND MONTH(i.StartDate) = @M
  AND " + account + @" >= N'6' AND " + account + @" < N'7'
  AND ISNULL(p.ProjectCode, N'') <> N'" + Canteen + @"'
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND " + FoldSql(group) + @" = @G
  " + (gd ? "" : "AND " + KeepIncome(account)) + @"
ORDER BY Hesap, Tarih, FisNo";
        }

        static string ActualExpense()
        {
            string account = Account("i", "a");
            string wins = FoldSql("ag.BudgetGroupCode") + " IN (N'GC33', N'GC34')";
            string group = "CASE WHEN " + wins + " THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(i.BudgetGroupCode, N'') END";
            return Select(account, "ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N''))", "ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)") + @"
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
  AND i.FiscalMonth = @M
  AND " + account + @" >= N'7' AND " + account + @" < N'8'
  AND ISNULL(i.ProjectCode, N'') <> N'" + Canteen + @"'
  AND ISNULL(p.ProjectCode, N'') <> N'" + Canteen + @"'
  AND " + account + @" NOT LIKE N'" + Canteen + @"%'
  AND " + FoldSql(group) + @" = @G
ORDER BY Hesap, Tarih, FisNo";
        }

        static string BudgetExpense()
        {
            string account = "ISNULL(a.AccountCode, N'')";
            string wins = FoldSql("ag.BudgetGroupCode") + " IN (N'GC33', N'GC34')";
            string group = "CASE WHEN " + wins + " THEN ISNULL(ag.BudgetGroupCode, N'') ELSE ISNULL(g.BudgetGroupCode, N'') END";
            return Select(account, "ISNULL(a.AccountName, N'')", "ISNULL(i.Amount, 0)", "ISNULL(c.CostCenterCode, N'')", "ISNULL(p.ProjectCode, N'')", "ISNULL(b.BudgetNo, N'')", "CAST(0 AS decimal(18, 2))", "CAST(0 AS decimal(18, 2))", "ISNULL(a.RecId, 0)") + @"
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = c.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND MONTH(i.StartDate) = @M
  AND " + account + @" >= N'7' AND " + account + @" < N'8'
  AND ISNULL(p.ProjectCode, N'') <> N'" + Canteen + @"'
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND " + FoldSql(group) + @" = @G
ORDER BY Hesap, Tarih, FisNo";
        }

        static string Select(string account, string accountName, string amount)
        {
            return Select(account, accountName, amount, "ISNULL(i.CostCenterCode, N'')", "ISNULL(i.ProjectCode, N'')", "ISNULL(i.ReceiptNo, N'')", "ISNULL(i.Debit, 0)", "ISNULL(i.Credit, 0)", "ISNULL(i.AccountId, 0)");
        }

        static string Select(string account, string accountName, string amount, string cost, string project, string receipt, string debit, string credit, string accountId)
        {
            return @"
SELECT CONVERT(nvarchar(10), i.StartDate, 104) AS Tarih,
       " + receipt + @" AS FisNo,
       " + account + @" AS Hesap,
       " + accountName + @" AS HesapAdi,
       " + cost + @" AS Masraf,
       " + project + @" AS Proje,
       ISNULL(i.Explanation, N'') AS Aciklama,
       " + debit + @" AS Borc,
       " + credit + @" AS Alacak,
       " + amount + @" AS Tutar,
       " + accountId + @" AS AccountId";
        }

        static string KeepIncome(string account)
        {
            return "(" + account + " NOT LIKE N'610%' AND " + account + " NOT LIKE N'611%' AND ("
                + account + " LIKE N'60%' OR " + account + " LIKE N'64%' OR " + account + " LIKE N'67%'))";
        }

        static string Account(string item, string account)
        {
            return "ISNULL(NULLIF(LTRIM(RTRIM(" + item + ".AccountCode)), N''), ISNULL(" + account + ".AccountCode, N''))";
        }

        static string FoldSql(string expression)
        {
            return "REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(" + expression + ", N'')))), N'Ç', N'C'), N'ç', N'c')";
        }

        static string Fold(string code)
        {
            return (code ?? "").Trim().ToUpper(BudgetManagementConsts.Turkish).Replace('Ç', 'C').Replace('ç', 'C');
        }

        const string Canteen = "6800";
    }
}
