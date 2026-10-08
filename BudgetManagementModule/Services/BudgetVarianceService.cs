using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Reports;

namespace BudgetManagementModule.Services
{
    public sealed class VarianceLine
    {
        public string SortKey;
        public string Code;
        public string Name;
        public decimal[] Budget = new decimal[13];
        public decimal[] Actual = new decimal[13];
    }

    /// <summary>
    /// Tip 2 bütçe ile onaylı muhasebe fişi fiilisini seçilen boyutta ay ay okur (Bütçe Rapor Kitabı sayfaları).
    /// Gider fiili borç − alacak, gelir fiili alacak − borç. Kişi sayısı satırları (Pax) tutara katılmaz.
    /// </summary>
    public static class BudgetVarianceService
    {
        public static List<VarianceLine> Read(BudgetVarianceDimension dimension, bool income, int companyId, int year)
        {
            string accountFilter = income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            byte cdType = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            string actualValue = income ? "ISNULL(gi.Credit, 0) - ISNULL(gi.Debit, 0)" : "ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)";
            bool byAccount = dimension == BudgetVarianceDimension.Account;
            string dims = byAccount ? "0, 0" : "ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)";
            string actualDims = byAccount ? "0, 0" : "ISNULL(gi.CostCenterId, 0), ISNULL(gi.ProjectId, 0)";
            string groupOrder = BudgetGroupOrder.Sql("mg", income) + " + N'|' + ISNULL(mg.BudgetGroupCode, N'')";

            string code, name, sort;
            switch (dimension)
            {
                case BudgetVarianceDimension.Group:
                    code = "ISNULL(mg.BudgetGroupCode, N'')";
                    name = "ISNULL(mg.BudgetGroupName, N'')";
                    sort = "MIN(" + groupOrder + ")";
                    break;
                case BudgetVarianceDimension.CostCenter:
                    code = "ISNULL(cc.CostCenterCode, N'')";
                    name = "ISNULL(cc.CostCenterName, N'')";
                    sort = "MIN(ISNULL(cc.CostCenterCode, N''))";
                    break;
                case BudgetVarianceDimension.Project:
                    code = "ISNULL(p.ProjectCode, N'')";
                    name = "ISNULL(p.ProjectName, N'')";
                    sort = "MIN(ISNULL(p.ProjectCode, N''))";
                    break;
                default:
                    code = "ISNULL(a.AccountCode, N'')";
                    name = "ISNULL(a.AccountName, N'')";
                    sort = "MIN(" + groupOrder + " + N'|' + ISNULL(a.AccountCode, N''))";
                    break;
            }

            string sql = @"
;WITH Src (AccountId, CostCenterId, ProjectId, Mon, Bud, Act) AS (
  SELECT i.AccountId, " + dims + @", MONTH(i.StartDate), ISNULL(i.Amount, 0), CAST(0 AS DECIMAL(28,8))
  FROM Erp_BudgetItem i WITH (NOLOCK)
  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
  WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
    AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1) AND i.Pax IS NULL
    AND ISNULL(i.CDType, @CDType) = @CDType" + BudgetWriter.ActiveBudgetFilter + accountFilter + @"
  UNION ALL
  SELECT gi.AccountId, " + actualDims + @", MONTH(gi.ReceiptDate), 0, " + actualValue + @"
  FROM Erp_GLReceiptItem gi WITH (NOLOCK)
  INNER JOIN Erp_GLReceipt g WITH (NOLOCK) ON g.RecId = gi.GLReceiptId
  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
  WHERE g.CompanyId = @CompanyId
    AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetActualService.ReceiptFilter + accountFilter + @"
)
SELECT " + sort + @" AS SortKey, " + code + @" AS Code, " + name + @" AS Name, s.Mon, SUM(s.Bud) AS Bud, SUM(s.Act) AS Act
FROM Src s
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = s.AccountId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(s.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(s.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup mg WITH (NOLOCK) ON mg.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0)) AND ISNULL(mg.IsDeleted, 0) = 0
WHERE s.Mon BETWEEN 1 AND 12
GROUP BY " + code + ", " + name + ", s.Mon";

            DataTable table = BudgetDb.Query("BudgetVariance", sql, BudgetDb.Args(
                "CompanyId", companyId, "Year", year, "BudgetType", BudgetManagementConsts.GLAccountBudgetType, "CDType", (int)cdType));

            Dictionary<string, VarianceLine> lines = new Dictionary<string, VarianceLine>(StringComparer.Ordinal);
            foreach (DataRow row in table.Rows)
            {
                string lineCode = BudgetDb.Str(row["Code"]);
                string lineName = BudgetDb.Str(row["Name"]);
                string key = lineCode + "\u0001" + lineName;
                if (!lines.TryGetValue(key, out VarianceLine line))
                {
                    line = new VarianceLine { Code = lineCode, Name = lineName, SortKey = BudgetDb.Str(row["SortKey"]) };
                    lines.Add(key, line);
                }
                string sortKey = BudgetDb.Str(row["SortKey"]);
                if (string.CompareOrdinal(sortKey, line.SortKey) < 0)
                    line.SortKey = sortKey;
                int month = BudgetDb.Int(row["Mon"]);
                line.Budget[month] += BudgetDb.Dec(row["Bud"]);
                line.Actual[month] += BudgetDb.Dec(row["Act"]);
            }
            return lines.Values.OrderBy(l => l.SortKey, StringComparer.Ordinal).ThenBy(l => l.Code, StringComparer.Ordinal).ToList();
        }
    }
}
