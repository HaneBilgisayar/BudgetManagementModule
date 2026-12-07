using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Fiili tutar, bütçe tipi 20 satırlarında tutulur. Anahtar ay + hesap + masraf yeri + proje, tutar Amount.
    /// </summary>
    public static class ActualEntryService
    {
        public static DataTable Load(int year, bool income)
        {
            byte cdType = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            string sql = @"
SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId) AS AccountId,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(cc.CostCenterCode, N'') AS CostCenterCode, ISNULL(cc.CostCenterName, N'') AS CostCenterName,
       ISNULL(i.ProjectId, 0) AS ProjectId, ISNULL(p.ProjectCode, N'') AS ProjectCode, ISNULL(p.ProjectName, N'') AS ProjectName,
       MONTH(i.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = NULLIF(i.CostCenterId, 0)
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType AND i.Pax IS NULL
  AND ISNULL(i.CDType, @CDType) = @CDType
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY COALESCE(NULLIF(i.ItemId, 0), i.AccountId), ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''),
         ISNULL(i.CostCenterId, 0), ISNULL(cc.CostCenterCode, N''), ISNULL(cc.CostCenterName, N''),
         ISNULL(i.ProjectId, 0), ISNULL(p.ProjectCode, N''), ISNULL(p.ProjectName, N''), MONTH(i.StartDate)";

            DataTable source = BudgetDb.Query("ActualEntry", sql, BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId, "Year", year, "BudgetType", BudgetManagementConsts.ActualBudgetType, "CDType", cdType));

            DataTable grid = NewGrid();
            Dictionary<string, DataRow> rows = new Dictionary<string, DataRow>();
            foreach (DataRow src in source.Rows)
            {
                int month = BudgetDb.Int(src["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                string key = BudgetActualService.Key(BudgetDb.Int(src["AccountId"]), BudgetDb.Int(src["CostCenterId"]), BudgetDb.Int(src["ProjectId"]));
                if (!rows.TryGetValue(key, out DataRow row))
                {
                    row = grid.NewRow();
                    row["AccountId"] = BudgetDb.Int(src["AccountId"]);
                    row["AccountCode"] = BudgetDb.Str(src["AccountCode"]);
                    row["AccountName"] = BudgetDb.Str(src["AccountName"]);
                    row["CostCenterId"] = BudgetDb.Int(src["CostCenterId"]);
                    row["CostCenterCode"] = BudgetDb.Str(src["CostCenterCode"]);
                    row["CostCenterName"] = BudgetDb.Str(src["CostCenterName"]);
                    row["ProjectId"] = BudgetDb.Int(src["ProjectId"]);
                    row["ProjectCode"] = BudgetDb.Str(src["ProjectCode"]);
                    row["ProjectName"] = BudgetDb.Str(src["ProjectName"]);
                    for (int m = 1; m <= 12; m++)
                        row[BudgetManagementConsts.MonthColumn(m)] = 0m;
                    grid.Rows.Add(row);
                    rows[key] = row;
                }
                row[BudgetManagementConsts.MonthColumn(month)] = BudgetDb.Dec(src["Amount"]);
            }
            grid.DefaultView.Sort = "AccountCode, CostCenterCode, ProjectCode";
            return grid;
        }

        /// <summary>Onaylı fiş toplamını tip 20 satırlarına yazar. Gider borç−alacak, gelir alacak−borç.</summary>
        public static string FillFromReceipts(int year, bool income)
        {
            string accountFilter = income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            string amount = income ? "ISNULL(gi.Credit, 0) - ISNULL(gi.Debit, 0)" : "ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)";
            byte cdType = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            string dimensions = income
                ? "CAST(0 AS INT) AS CostCenterId, CAST(0 AS INT) AS ProjectId"
                : "ISNULL(gi.CostCenterId, 0) AS CostCenterId, ISNULL(gi.ProjectId, 0) AS ProjectId";
            string group = income
                ? "gi.AccountId, MONTH(gi.ReceiptDate)"
                : "gi.AccountId, ISNULL(gi.CostCenterId, 0), ISNULL(gi.ProjectId, 0), MONTH(gi.ReceiptDate)";
            string sql = @"
SELECT gi.AccountId, " + dimensions + @", MONTH(gi.ReceiptDate) AS Mon, SUM(" + amount + @") AS Amount
FROM " + BudgetSql.ApprovedActual + @" gi
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) g ON g.RecId = gi.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
WHERE g.CompanyId = @CompanyId
  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetActualService.ReceiptFilter + accountFilter + @"
GROUP BY " + group + @"
HAVING SUM(" + amount + ") <> 0";

            DataTable table = BudgetDb.Query("ActualSeed", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Year", year));
            List<FixtureLine> lines = new List<FixtureLine>();
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                if (BudgetDb.Int(row["AccountId"]) <= 0)
                    return "Hesap kartı yok, kayıt yazılmadı.";
                lines.Add(new FixtureLine
                {
                    Month = month,
                    AccountId = BudgetDb.Int(row["AccountId"]),
                    CostCenterId = income ? 0 : BudgetDb.Int(row["CostCenterId"]),
                    ProjectId = income ? 0 : BudgetDb.Int(row["ProjectId"]),
                    Amount = BudgetDb.Dec(row["Amount"]),
                    CDType = cdType
                });
            }
            if (lines.Count == 0)
                return null;
            return BudgetWriter.SaveFixture(year, BudgetManagementConsts.ActualBudgetType, lines, income ? "Fiili gelir" : "Fiili gider");
        }

        public static string Save(int year, DataTable grid, bool income)
        {
            if (grid == null)
                return null;
            byte cdType = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            List<FixtureLine> lines = new List<FixtureLine>();
            foreach (DataRow row in grid.Rows)
            {
                if (row.RowState == DataRowState.Deleted)
                    continue;
                int accountId = BudgetDb.Int(row["AccountId"]);
                bool any = false;
                for (int month = 1; month <= 12; month++)
                {
                    if (BudgetDb.Dec(row[BudgetManagementConsts.MonthColumn(month)]) != 0m)
                        any = true;
                }
                if (any && accountId <= 0)
                    return "Hesap kartı yok, kayıt yazılmadı.";
                if (accountId <= 0)
                    continue;
                for (int month = 1; month <= 12; month++)
                {
                    lines.Add(new FixtureLine
                    {
                        Month = month,
                        AccountId = accountId,
                        CostCenterId = income ? 0 : BudgetDb.Int(row["CostCenterId"]),
                        ProjectId = income ? 0 : BudgetDb.Int(row["ProjectId"]),
                        Amount = BudgetDb.Dec(row[BudgetManagementConsts.MonthColumn(month)]),
                        CDType = cdType
                    });
                }
            }
            return BudgetWriter.SaveFixture(year, BudgetManagementConsts.ActualBudgetType, lines, income ? "Fiili gelir" : "Fiili gider");
        }

        /// <summary>Raporlardaki fiili tarafı: tip 20, tutar olduğu gibi. Kolon sırası AccountId, CostCenterId, ProjectId, Mon, 0, Amount.</summary>
        public static string ReportSelect(string companySql, string yearStart, string yearEnd, string accountFilter, string dimensionSelect, byte cdType)
        {
            return "  SELECT COALESCE(NULLIF(i.ItemId, 0), i.AccountId), " + dimensionSelect + ", MONTH(i.StartDate), CAST(0 AS DECIMAL(28,8)), ISNULL(i.Amount, 0)\r\n"
                + "  FROM Erp_BudgetItem i WITH (NOLOCK)\r\n"
                + "  INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId\r\n"
                + "  INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)\r\n"
                + "  WHERE b.CompanyId = " + companySql + " AND b.BudgetType = " + BudgetManagementConsts.ActualBudgetType.ToString(CultureInfo.InvariantCulture) + "\r\n"
                + "    AND i.Pax IS NULL AND ISNULL(i.CDType, " + cdType.ToString(CultureInfo.InvariantCulture) + ") = " + cdType.ToString(CultureInfo.InvariantCulture) + "\r\n"
                + "    AND i.StartDate >= " + yearStart + " AND i.StartDate < " + yearEnd + BudgetWriter.ActiveBudgetFilter + accountFilter;
        }

        static DataTable NewGrid()
        {
            DataTable grid = new DataTable("ActualEntry");
            grid.Columns.Add("AccountId", typeof(int));
            grid.Columns.Add("AccountCode", typeof(string));
            grid.Columns.Add("AccountName", typeof(string));
            grid.Columns.Add("CostCenterId", typeof(int));
            grid.Columns.Add("CostCenterCode", typeof(string));
            grid.Columns.Add("CostCenterName", typeof(string));
            grid.Columns.Add("ProjectId", typeof(int));
            grid.Columns.Add("ProjectCode", typeof(string));
            grid.Columns.Add("ProjectName", typeof(string));
            for (int m = 1; m <= 12; m++)
                grid.Columns.Add(BudgetManagementConsts.MonthColumn(m), typeof(decimal));
            return grid;
        }
    }
}
