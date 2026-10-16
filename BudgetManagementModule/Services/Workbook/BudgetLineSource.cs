using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>Ay + hesap + masraf yeri + proje anahtarında tek satır: bütçe toplamı ve fiili.</summary>
    public sealed class BudgetLine
    {
        public int Month;
        public int AccountId;
        public string AccountCode = string.Empty;
        public string AccountName = string.Empty;
        public int CostCenterId;
        public string CostCenterCode = string.Empty;
        public string CostCenterName = string.Empty;
        public int ProjectId;
        public string ProjectCode = string.Empty;
        public string ProjectName = string.Empty;
        public int GroupId;
        public string GroupCode = string.Empty;
        public string GroupName = string.Empty;
        public int GroupOrder;
        public decimal Budget;
        public decimal Actual;
        public bool HasBudget;

        public string AccountDisplay => WorkbookMath.Display(AccountCode, AccountName);
        public string CostCenterDisplay => WorkbookMath.Display(CostCenterCode, CostCenterName);
        public string ProjectDisplay => WorkbookMath.Display(ProjectCode, ProjectName);
        public string GroupDisplay => WorkbookMath.Display(GroupCode, GroupName);
    }

    /// <summary>
    /// Rapor kitabı gider/gelir kaynağı. Bütçe: tip 2, yıl aralığı, onaylı satır, hesap COALESCE(ItemId, AccountId).
    /// Gider: hesap kodu 6 ile başlamayanlar; fiili borç − alacak ve yalnız bütçede karşılığı olan anahtara yazılır.
    /// Gelir: 6 ile başlayan hesaplar; fiili alacak − borç; bütçesi olmayan fişli hesaplar masraf yeri ve proje boş olarak eklenir.
    /// Bütçe satırları anahtar başına toplandığı için fiili her anahtarda bir kez sayılır.
    /// </summary>
    public static class BudgetLineSource
    {
        public static List<BudgetLine> Expense(WorkbookContext context)
        {
            return context.Cached("lines.expense", () => Read(context.CompanyId, context.Year, false));
        }

        public static List<BudgetLine> Income(WorkbookContext context)
        {
            return context.Cached("lines.income", () => Read(context.CompanyId, context.Year, true));
        }

        static List<BudgetLine> Read(int companyId, int year, bool income)
        {
            string accountFilter = income
                ? " AND a.AccountCode >= N'6' AND a.AccountCode < N'7'"
                : " AND (a.AccountCode < N'6' OR a.AccountCode >= N'7')";
            byte cdType = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            string orderColumn = BudgetGroupOrder.Column(income);
            string unbudgeted = income ? @"
  UNION ALL
  SELECT x.Mon, x.AccountId, 0, 0, CAST(0 AS DECIMAL(28,8)), SUM(x.Amount), CAST(0 AS BIT)
  FROM Act x
  WHERE NOT EXISTS (SELECT 1 FROM Bud b WHERE b.AccountId = x.AccountId)
  GROUP BY x.Mon, x.AccountId
  HAVING SUM(x.Amount) <> 0" : string.Empty;

            string sql = @"
;WITH Bud AS (
  SELECT MONTH(i.StartDate) AS Mon, COALESCE(NULLIF(i.ItemId, 0), i.AccountId) AS AccountId,
         ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.ProjectId, 0) AS ProjectId, SUM(ISNULL(i.Amount, 0)) AS Amount
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL AND ISNULL(i.IsApproved, 0) = 1
    AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + accountFilter + (income ? string.Empty : BudgetSettings.PersonnelLikeSql("a", false)) + @"
  GROUP BY MONTH(i.StartDate), COALESCE(NULLIF(i.ItemId, 0), i.AccountId), ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)" + (income ? string.Empty : @"
  UNION ALL
  SELECT MONTH(i.StartDate), COALESCE(NULLIF(i.ItemId, 0), i.AccountId), 0, ISNULL(i.ProjectId, 0), SUM(ISNULL(i.Amount, 0))
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = @PersonnelType AND ISNULL(i.AccountId, 0) > 0
    AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + BudgetSettings.PersonnelLikeSql("a", true) + @"
  GROUP BY MONTH(i.StartDate), COALESCE(NULLIF(i.ItemId, 0), i.AccountId), ISNULL(i.ProjectId, 0)") + @"
), Act AS (
  SELECT MONTH(i.StartDate) AS Mon, COALESCE(NULLIF(i.ItemId, 0), i.AccountId) AS AccountId,
         ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.ProjectId, 0) AS ProjectId, SUM(ISNULL(i.Amount, 0)) AS Amount
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = @ActualType AND i.Pax IS NULL
    AND ISNULL(i.CDType, @CDType) = @CDType
    AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + accountFilter + @"
  GROUP BY MONTH(i.StartDate), COALESCE(NULLIF(i.ItemId, 0), i.AccountId), ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)
), Keys AS (
  SELECT b.Mon, b.AccountId, b.CostCenterId, b.ProjectId, CAST(b.Amount AS DECIMAL(28,8)) AS Budget, CAST(ISNULL(x.Amount, 0) AS DECIMAL(28,8)) AS Actual, CAST(1 AS BIT) AS HasBudget
  FROM Bud b
  LEFT JOIN Act x ON x.Mon = b.Mon AND x.AccountId = b.AccountId AND x.CostCenterId = b.CostCenterId AND x.ProjectId = b.ProjectId" + unbudgeted + @"
)
SELECT k.Mon, k.AccountId, k.CostCenterId, k.ProjectId, k.Budget, k.Actual, k.HasBudget,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(cc.CostCenterCode, N'') AS CostCenterCode, ISNULL(cc.CostCenterName, N'') AS CostCenterName,
       ISNULL(p.ProjectCode, N'') AS ProjectCode, ISNULL(p.ProjectName, N'') AS ProjectName,
       ISNULL(mg.RecId, 0) AS GroupId, ISNULL(mg.BudgetGroupCode, N'') AS GroupCode, ISNULL(mg.BudgetGroupName, N'') AS GroupName, mg." + orderColumn + @" AS GroupOrder
FROM Keys k
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = k.AccountId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(k.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(k.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE k.Mon BETWEEN 1 AND 12";

            DataTable table = BudgetDb.Query("WorkbookLines", sql, BudgetDb.Args(
                "CompanyId", companyId, "Year", year,
                "BudgetType", BudgetManagementConsts.GLAccountBudgetType,
                "PersonnelType", BudgetManagementConsts.PersonnelBudgetType,
                "ActualType", BudgetManagementConsts.ActualBudgetType,
                "CDType", cdType));
            return table.Rows.Cast<DataRow>().Select(r => new BudgetLine
            {
                Month = BudgetDb.Int(r["Mon"]),
                AccountId = BudgetDb.Int(r["AccountId"]),
                AccountCode = BudgetDb.Str(r["AccountCode"]).Trim(),
                AccountName = BudgetDb.Str(r["AccountName"]).Trim(),
                CostCenterId = BudgetDb.Int(r["CostCenterId"]),
                CostCenterCode = BudgetDb.Str(r["CostCenterCode"]).Trim(),
                CostCenterName = BudgetDb.Str(r["CostCenterName"]).Trim(),
                ProjectId = BudgetDb.Int(r["ProjectId"]),
                ProjectCode = BudgetDb.Str(r["ProjectCode"]).Trim(),
                ProjectName = BudgetDb.Str(r["ProjectName"]).Trim(),
                GroupId = BudgetDb.Int(r["GroupId"]),
                GroupCode = BudgetDb.Str(r["GroupCode"]).Trim(),
                GroupName = BudgetDb.Str(r["GroupName"]).Trim(),
                GroupOrder = BudgetGroupOrder.Key(r["GroupOrder"]),
                Budget = BudgetDb.Dec(r["Budget"]),
                Actual = BudgetDb.Dec(r["Actual"]),
                HasBudget = BudgetDb.Int(r["HasBudget"]) == 1
            }).ToList();
        }
    }
}
