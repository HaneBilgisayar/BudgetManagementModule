using System;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>Bütçe ve fiili detay satırından hesap kartı, ekstre ve ay hareketi okur.</summary>
    public static class BudgetAccountMoves
    {
        public static int FindAccountId(int companyId, string accountCode)
        {
            string code = (accountCode ?? "").Trim();
            if (companyId <= 0 || code.Length == 0)
                return 0;
            object id = BudgetDb.Scalar(@"
SELECT TOP 1 RecId
FROM Erp_GLAccount WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
  AND LTRIM(RTRIM(ISNULL(AccountCode, N''))) = @A
ORDER BY RecId",
                BudgetDb.Args("C", companyId, "A", code));
            return BudgetDb.Int(id);
        }

        public static string AccountName(int companyId, int accountId)
        {
            if (companyId <= 0 || accountId <= 0)
                return "";
            object name = BudgetDb.Scalar(@"
SELECT TOP 1 ISNULL(AccountName, N'')
FROM Erp_GLAccount WITH (NOLOCK)
WHERE CompanyId = @C AND RecId = @A AND ISNULL(IsDeleted, 0) = 0",
                BudgetDb.Args("C", companyId, "A", accountId));
            return BudgetDb.Str(name);
        }

        /// <summary>Hesabın seçilen aydaki onaylı bütçe kalemleri.</summary>
        public static DataTable Budget(int companyId, int year, int accountId, int month)
        {
            if (companyId <= 0 || year <= 0 || accountId <= 0 || month < 1 || month > 12)
                return new DataTable("BudgetAccountMoves");
            return BudgetDb.Query("BudgetAccountMoves", @"
SELECT ISNULL(b.BudgetNo, N'') ReceiptNo,
       CONVERT(nvarchar(10), i.StartDate, 104) MoveDate,
       ISNULL(i.Explanation, N'') Explanation,
       ISNULL(c.CostCenterCode, N'') CostCenterCode,
       ISNULL(p.ProjectCode, N'') ProjectCode,
       ISNULL(i.Amount, 0) Amount
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = NULLIF(i.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND a.RecId = @A
  AND MONTH(i.StartDate) = @M
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
ORDER BY i.StartDate, b.BudgetNo, i.RecId",
                BudgetDb.Args("C", companyId, "T", (int)BudgetManagementConsts.GLAccountBudgetType, "A", accountId, "M", month, "Y", year));
        }

        /// <summary>Hesabın seçilen aydaki onaylı fiili satırları.</summary>
        public static DataTable Actual(int companyId, int year, int accountId, int month)
        {
            return IncomeAccountTrialEngine.Movements(companyId, year, accountId, month);
        }
    }
}
