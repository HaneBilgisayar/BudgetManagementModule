using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Tip 33 sabit kıymet bütçe tanımı. Başlık aydır (SKB0yyyyMM). Satır o ayın proje ve hesap tutarıdır.
    /// </summary>
    public static class FixedAssetBudgetDefinition
    {
        public static DataTable Headers(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("SkbDefHdr", @"
SELECT b.RecId, b.BudgetNo, MONTH(b.StartDate) Ay, b.StartDate, b.EndDate,
       ISNULL(b.Explanation, N'') Explanation,
       COUNT(i.RecId) LineCount,
       SUM(ISNULL(i.Amount, 0)) Amount
FROM Erp_Budget b WITH (NOLOCK)
LEFT JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId AND ISNULL(i.IsDeleted, 0) = 0
WHERE b.CompanyId = @C
  AND b.BudgetType = @T
  AND b.BudgetNo LIKE @No
  AND b.StartDate >= DATEFROMPARTS(@Y, 1, 1)
  AND b.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0
GROUP BY b.RecId, b.BudgetNo, b.StartDate, b.EndDate, b.Explanation
ORDER BY b.StartDate, b.BudgetNo",
                BudgetDb.Args(
                    "C", companyId,
                    "T", BudgetManagementConsts.FixedAssetBudgetType,
                    "Y", year,
                    "No", FixedAssetBudgetReceipt.Prefix + year.ToString(CultureInfo.InvariantCulture) + "%"));
            table.Columns.Add("MonthName", typeof(string));
            foreach (DataRow row in table.Rows)
                row["MonthName"] = BudgetManagementConsts.MonthName(BudgetDb.Int(row["Ay"]));
            return table;
        }

        public static DataTable Lines(int companyId, int budgetId)
        {
            return BudgetDb.Query("SkbDefLine", @"
SELECT b.BudgetNo, b.StartDate, ISNULL(b.Explanation, N'') Explanation,
       ISNULL(p.ProjectCode, N'') ProjectCode, ISNULL(p.ProjectName, N'') ProjectName,
       ISNULL(a.AccountCode, N'') AccountCode, ISNULL(a.AccountName, N'') AccountName,
       ISNULL(cc.CostCenterCode, N'') CostCenter, ISNULL(i.Amount, 0) Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = i.ProjectId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
WHERE b.CompanyId = @C
  AND b.RecId = @B
  AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0
ORDER BY ISNULL(p.ProjectCode, N''), ISNULL(a.AccountCode, N''), i.ItemOrderNo",
                BudgetDb.Args("C", companyId, "B", budgetId, "T", BudgetManagementConsts.FixedAssetBudgetType));
        }
    }
}
