using System;
using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static class FixedAssetBudgetService
    {
        public const string Explanation = "Sabit kıymet bütçe";

        public static string Save(int year, int accountId, int costCenterId, int projectId, decimal annual, DateTime? start, DateTime? end, DateTime? sold)
        {
            if (year <= 0)
                return "Yıl seçili değil.";
            if (accountId <= 0)
                return "Hesap seçili değil.";
            string deleted = BudgetWriter.DeleteLine(year, accountId, costCenterId, projectId, 0, BudgetLineKind.Amount);
            if (deleted != null)
                return deleted;
            decimal[] months = DepreciationBudgetMath.Months(annual, start, end, sold, year);
            List<BudgetCell> cells = new List<BudgetCell>();
            for (int month = 1; month <= 12; month++)
            {
                if (months[month] == 0m)
                    continue;
                cells.Add(new BudgetCell
                {
                    Month = month,
                    AccountId = accountId,
                    CostCenterId = costCenterId,
                    ProjectId = projectId,
                    Kind = BudgetLineKind.Amount,
                    Amount = months[month],
                    CDType = BudgetManagementConsts.CDTypeExpense
                });
            }
            if (cells.Count == 0)
                return "Dağıtılacak ay tutarı yok.";
            return BudgetWriter.Save(year, cells, Explanation, BudgetManagementConsts.GLAccountBudgetType);
        }

        public static DataTable Report(int companyId, int year)
        {
            DataTable grid = new DataTable("FixedAssetBudget");
            grid.Columns.Add("AccountCode", typeof(string));
            grid.Columns.Add("AccountName", typeof(string));
            grid.Columns.Add("CostCenter", typeof(string));
            grid.Columns.Add("ProjectCode", typeof(string));
            for (int m = 1; m <= 12; m++)
                grid.Columns.Add("M" + m, typeof(decimal));
            grid.Columns.Add("Total", typeof(decimal));
            if (companyId <= 0 || year <= 0)
                return grid;

            string acct = BudgetManagementConsts.BudgetAccountExpr;
            DataTable source = BudgetDb.Query("FaRpt", $@"
SELECT ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
       ISNULL(cc.CostCenterCode,N'') CostCenter, ISNULL(p.ProjectCode,N'') ProjectCode,
       MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = i.ProjectId
WHERE b.CompanyId=@C AND b.BudgetType={BudgetManagementConsts.GLAccountBudgetType}
  AND b.Explanation LIKE N'Sabit kıymet%'
  AND YEAR(b.StartDate)=@Y AND ISNULL(b.IsDeleted,0)=0 AND ISNULL(i.IsDeleted,0)=0
GROUP BY ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''), ISNULL(cc.CostCenterCode,N''), ISNULL(p.ProjectCode,N''), MONTH(i.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year));

            Dictionary<string, DataRow> map = new Dictionary<string, DataRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow src in source.Rows)
            {
                string key = BudgetDb.Str(src["AccountCode"]) + "|" + BudgetDb.Str(src["CostCenter"]) + "|" + BudgetDb.Str(src["ProjectCode"]);
                if (!map.TryGetValue(key, out DataRow row))
                {
                    row = grid.NewRow();
                    row["AccountCode"] = BudgetDb.Str(src["AccountCode"]);
                    row["AccountName"] = BudgetDb.Str(src["AccountName"]);
                    row["CostCenter"] = BudgetDb.Str(src["CostCenter"]);
                    row["ProjectCode"] = BudgetDb.Str(src["ProjectCode"]);
                    for (int m = 1; m <= 12; m++)
                        row["M" + m] = 0m;
                    row["Total"] = 0m;
                    grid.Rows.Add(row);
                    map[key] = row;
                }
                int month = BudgetDb.Int(src["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                decimal amount = BudgetDb.Dec(src["Amt"]);
                row["M" + month] = BudgetDb.Dec(row["M" + month]) + amount;
                row["Total"] = BudgetDb.Dec(row["Total"]) + amount;
            }
            BudgetGridTone.PaintAmounts(grid);
            return grid;
        }
    }
}
