using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public sealed class ControlProject
    {
        public string Code;
        public string Name;
    }

    public static class ControlReportCatalog
    {
        public static readonly ControlProject[] Projects =
        {
            new ControlProject { Code = "6100", Name = "Yönetim" },
            new ControlProject { Code = "6200", Name = "Yıkama" },
            new ControlProject { Code = "6300", Name = "Kuru Temizleme" },
            new ControlProject { Code = "6400", Name = "Dış Çamaşırhane" },
            new ControlProject { Code = "6500", Name = "Üretim Destek" },
            new ControlProject { Code = "6600", Name = "Arıtma" },
            new ControlProject { Code = "6700", Name = "Pazarlama Satış" },
            new ControlProject { Code = BudgetManagementConsts.CanteenProjectCode, Name = "Yemekhane" },
            new ControlProject { Code = "6900", Name = "Genel Yönetim" }
        };

        public static string BudgetNo(int year, string projectCode)
        {
            return year.ToString() + (projectCode ?? string.Empty);
        }
    }

    /// <summary>Proje gider yeri tablosu. ANT üyelik listesine 6800 eklemez. Fiş yazmaz.</summary>
    public static class ControlReportService
    {
        public static DataTable Load(int companyId, int year, string projectCode)
        {
            DataTable grid = Grid();
            if (companyId <= 0 || year <= 0 || string.IsNullOrWhiteSpace(projectCode))
                return grid;

            string acct = BudgetManagementConsts.BudgetAccountExpr;
            string filter = BudgetWriter.ActiveBudgetFilter;
            DataTable source = BudgetDb.Query("Control", $@"
SELECT ISNULL(g.BudgetGroupCode,N'') MainGroup, ISNULL(g.BudgetGroupName,N'') MainGroupName,
       ISNULL(cc.CostCenterCode,N'') CostCenter, ISNULL(cc.CostCenterName,N'') CostCenterName,
       ISNULL(p.ProjectCode,N'') ProjectCode, ISNULL(p.ProjectName,N'') ProjectName,
       ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
       MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = cc.BudgetGroupId AND ISNULL(g.IsDeleted,0)=0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = i.ProjectId
WHERE b.CompanyId=@C AND b.BudgetType={BudgetManagementConsts.GLAccountBudgetType}
  AND b.BudgetNo=@No
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  AND YEAR(b.StartDate)=@Y{filter}
GROUP BY ISNULL(g.BudgetGroupCode,N''), ISNULL(g.BudgetGroupName,N''),
         ISNULL(cc.CostCenterCode,N''), ISNULL(cc.CostCenterName,N''),
         ISNULL(p.ProjectCode,N''), ISNULL(p.ProjectName,N''),
         ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''), MONTH(i.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "No", ControlReportCatalog.BudgetNo(year, projectCode)));

            Dictionary<string, DataRow> map = new Dictionary<string, DataRow>();
            foreach (DataRow src in source.Rows)
            {
                string key = BudgetDb.Str(src["MainGroup"]) + "|" + BudgetDb.Str(src["CostCenter"]) + "|"
                    + BudgetDb.Str(src["ProjectCode"]) + "|" + BudgetDb.Str(src["AccountCode"]);
                if (!map.TryGetValue(key, out DataRow row))
                {
                    row = grid.NewRow();
                    row["MainGroup"] = BudgetDb.Str(src["MainGroup"]);
                    row["MainGroupName"] = BudgetDb.Str(src["MainGroupName"]);
                    row["CostCenter"] = BudgetDb.Str(src["CostCenter"]);
                    row["CostCenterName"] = BudgetDb.Str(src["CostCenterName"]);
                    row["ProjectCode"] = BudgetDb.Str(src["ProjectCode"]);
                    row["ProjectName"] = BudgetDb.Str(src["ProjectName"]);
                    row["AccountCode"] = BudgetDb.Str(src["AccountCode"]);
                    row["AccountName"] = BudgetDb.Str(src["AccountName"]);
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

        static DataTable Grid()
        {
            DataTable table = new DataTable("ControlReport");
            foreach (string name in new[] { "MainGroup", "MainGroupName", "CostCenter", "CostCenterName", "ProjectCode", "ProjectName", "AccountCode", "AccountName" })
                table.Columns.Add(name, typeof(string));
            for (int m = 1; m <= 12; m++)
                table.Columns.Add("M" + m, typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            return table;
        }
    }
}
