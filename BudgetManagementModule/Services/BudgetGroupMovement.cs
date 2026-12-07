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
            return Select(account, "ISNULL(a.AccountName, N'')", "ISNULL(i.Amount, 0)", "ISNULL(c.CostCenterCode, N'')", "ISNULL(p.ProjectCode, N'')", "ISNULL(b.BudgetNo, N'')", "CAST(0 AS decimal(18, 2))", "CAST(0 AS decimal(18, 2))") + @"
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
            return Select(account, "ISNULL(a.AccountName, N'')", "ISNULL(i.Amount, 0)", "ISNULL(c.CostCenterCode, N'')", "ISNULL(p.ProjectCode, N'')", "ISNULL(b.BudgetNo, N'')", "CAST(0 AS decimal(18, 2))", "CAST(0 AS decimal(18, 2))") + @"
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
            return Select(account, accountName, amount, "ISNULL(i.CostCenterCode, N'')", "ISNULL(i.ProjectCode, N'')", "ISNULL(i.ReceiptNo, N'')", "ISNULL(i.Debit, 0)", "ISNULL(i.Credit, 0)");
        }

        static string Select(string account, string accountName, string amount, string cost, string project, string receipt, string debit, string credit)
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
       " + amount + @" AS Tutar";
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
