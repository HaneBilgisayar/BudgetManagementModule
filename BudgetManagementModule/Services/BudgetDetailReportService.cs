using System;
using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>Seçili yılın satış, gelir, gider ve kur fişini okur. Fiş yazmaz.</summary>
    public static class BudgetDetailReportService
    {
        public static DataTable Build(int companyId, int year, bool accountMode)
        {
            DataTable grid = Grid();
            if (companyId <= 0 || year <= 0)
                return grid;

            string filter = BudgetWriter.ActiveBudgetFilter;
            string acct = BudgetManagementConsts.BudgetAccountExpr;
            string bodies = ExpenseBodySql(year);

            DataTable sales = BudgetDb.Query("TbtSales", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Quantity,0)) Qty,
       ISNULL(s.ServiceCode,N'') Code, ISNULL(s.ServiceName,N'') Name
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ItemId
WHERE b.CompanyId=@C AND b.BudgetType={BudgetManagementConsts.SalesBudgetType}
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(s.ServiceCode,N''), ISNULL(s.ServiceName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            AddGroup(grid, sales);

            DataTable forex = BudgetDb.Query("TbtFx", $@"
SELECT MONTH(i.StartDate) Mon, ISNULL(i.ForexRate,0) Rate
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId=@C AND b.BudgetType={BudgetManagementConsts.ForexBudgetType}
  AND ISNULL(f.ForexCode,N'')=N'EUR'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}",
                BudgetDb.Args("C", companyId, "Y", year));
            AddForex(grid, forex);

            DataTable income = BudgetDb.Query("TbtInc", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt,
       ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId,0)
WHERE b.CompanyId=@C AND b.BudgetType={BudgetManagementConsts.GLAccountBudgetType}
  AND {LedgerBudgetSide.IncomeSql("b")}
  AND ISNULL(p.ProjectCode,N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            AddAmount(grid, "Gelir", income, accountMode ? "Account" : "Account", true);

            DataTable expense = BudgetDb.Query("TbtExp", $@"
SELECT MONTH(i.StartDate) Mon, SUM(ISNULL(i.Amount,0)) Amt,
       ISNULL(a.AccountCode,N'') AccountCode, ISNULL(a.AccountName,N'') AccountName,
       ISNULL(cc.CostCenterCode,N'') CostCode, ISNULL(cc.CostCenterName,N'') CostName
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = {acct}
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId,0)
WHERE b.CompanyId=@C AND b.BudgetType={BudgetManagementConsts.GLAccountBudgetType}
  AND ({LedgerBudgetSide.ExpenseSql("b")}{bodies})
  AND ISNULL(p.ProjectCode,N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  AND i.StartDate >= DATEFROMPARTS(@Y,1,1) AND i.StartDate < DATEFROMPARTS(@Y+1,1,1){filter}
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode,N''), ISNULL(a.AccountName,N''),
         ISNULL(cc.CostCenterCode,N''), ISNULL(cc.CostCenterName,N'')",
                BudgetDb.Args("C", companyId, "Y", year));
            AddAmount(grid, "Gider", expense, accountMode ? "Account" : "Cost", false);
            ApplyShare(grid);
            Paint(grid);
            return grid;
        }

        static void Paint(DataTable grid)
        {
            BudgetGridTone.Ensure(grid);
            foreach (DataRow row in grid.Rows)
            {
                string section = BudgetDb.Str(row["Section"]);
                bool empty = BudgetGridTone.IsZero(row);
                string format = BudgetGridTone.Money;
                if (section == BudgetReportSections.Tonaj)
                    format = BudgetGridTone.Qty;
                else if (section == BudgetReportSections.Kur)
                    format = BudgetGridTone.Rate;
                string kind = section;
                if (section == BudgetReportSections.Gider)
                    kind = string.IsNullOrEmpty(BudgetDb.Str(row["Account"])) ? "Masraf" : "Hesap";
                string tone = ReportSectionPaint.Classify(BudgetDb.Str(row["Code"]), kind, BudgetDb.Str(row["Name"]), format);
                if (tone == null)
                    tone = empty ? BudgetGridTone.Empty : BudgetGridTone.Detail;
                BudgetGridTone.Paint(row, tone, format);
            }
        }

        static string ExpenseBodySql(int year)
        {
            string sql = string.Empty;
            for (int project = 6100; project <= 6900; project += 100)
                sql += " OR (b.CDType IS NULL AND b.BudgetNo LIKE N'%" + year.ToString() + project.ToString() + "%')";
            return sql;
        }

        static void AddGroup(DataTable grid, DataTable source)
        {
            Dictionary<string, DataRow> map = new Dictionary<string, DataRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow src in source.Rows)
            {
                string code = BudgetDb.Str(src["Code"]);
                if (!map.TryGetValue(code, out DataRow row))
                {
                    row = NewRow(grid, "Tonaj", code, BudgetDb.Str(src["Name"]), null, null);
                    map[code] = row;
                }
                AddMonth(row, BudgetDb.Int(src["Mon"]), BudgetDb.Dec(src["Qty"]));
            }
            if (map.Count == 0)
                NewRow(grid, "Tonaj", "TONAJ", "Aylık Yıkama KG", null, null);
        }

        static void AddForex(DataTable grid, DataTable source)
        {
            DataRow row = NewRow(grid, "Kur", "EUR", "Kur", null, null);
            decimal sum = 0m;
            int n = 0;
            foreach (DataRow src in source.Rows)
            {
                int month = BudgetDb.Int(src["Mon"]);
                decimal rate = BudgetDb.Dec(src["Rate"]);
                if (month < 1 || month > 12 || rate == 0m)
                    continue;
                row["M" + month] = rate;
                sum += rate;
                n++;
            }
            row["Total"] = n == 0 ? 0m : Math.Round(sum / n, 6, MidpointRounding.AwayFromZero);
        }

        static void AddAmount(DataTable grid, string section, DataTable source, string mode, bool income)
        {
            Dictionary<string, DataRow> map = new Dictionary<string, DataRow>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow src in source.Rows)
            {
                bool account = mode == "Account";
                string code = account ? BudgetDb.Str(src["AccountCode"]) : BudgetDb.Str(src["CostCode"]);
                string name = account ? BudgetDb.Str(src["AccountName"]) : BudgetDb.Str(src["CostName"]);
                string accountCode = account ? code : null;
                string cost = account ? null : code;
                if (!map.TryGetValue(code, out DataRow row))
                {
                    row = NewRow(grid, section, code, name, income || account ? accountCode : null, income ? null : cost);
                    map[code] = row;
                }
                AddMonth(row, BudgetDb.Int(src["Mon"]), BudgetDb.Dec(src["Amt"]));
            }
        }

        static void ApplyShare(DataTable grid)
        {
            decimal expense = 0m;
            foreach (DataRow row in grid.Rows)
            {
                if (BudgetDb.Str(row["Section"]) == "Gider")
                    expense += BudgetDb.Dec(row["Total"]);
            }
            if (expense == 0m)
                return;
            foreach (DataRow row in grid.Rows)
            {
                if (BudgetDb.Str(row["Section"]) != "Gider")
                    continue;
                row["SharePct"] = Math.Round(BudgetDb.Dec(row["Total"]) / expense * 100m, 2, MidpointRounding.AwayFromZero);
            }
        }

        static void AddMonth(DataRow row, int month, decimal value)
        {
            if (month < 1 || month > 12)
                return;
            row["M" + month] = BudgetDb.Dec(row["M" + month]) + value;
            row["Total"] = BudgetDb.Dec(row["Total"]) + value;
        }

        static DataRow NewRow(DataTable grid, string section, string code, string name, string account, string cost)
        {
            DataRow row = grid.NewRow();
            row["Section"] = section;
            row["Code"] = code;
            row["Name"] = name;
            row["Account"] = (object)account ?? DBNull.Value;
            row["CostCenter"] = (object)cost ?? DBNull.Value;
            for (int m = 1; m <= 12; m++)
                row["M" + m] = 0m;
            row["Total"] = 0m;
            grid.Rows.Add(row);
            return row;
        }

        static DataTable Grid()
        {
            DataTable table = new DataTable("BudgetDetailReport");
            table.Columns.Add("Section", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Account", typeof(string));
            table.Columns.Add("CostCenter", typeof(string));
            for (int m = 1; m <= 12; m++)
                table.Columns.Add("M" + m, typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            table.Columns.Add("SharePct", typeof(decimal));
            return table;
        }
    }
}
