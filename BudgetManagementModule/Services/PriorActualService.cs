using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public sealed class PriorActualBatch
    {
        public string Error;
        public short BudgetType;
        public DataTable Preview;
        public List<FixtureLine> Lines = new List<FixtureLine>();
    }

    /// <summary>Fiili kümeden satış, gelir, gider ve kur okur. Karşılaştırma iki yılı da bu kümeden alır.</summary>
    public static class PriorActualService
    {
        public const int Expense = 0;
        public const int Income = 1;
        public const int Sales = 2;
        public const int Forex = 3;

        public static PriorActualBatch Build(int year, int kind)
        {
            if (kind == Sales)
                return BuildSales(year);
            if (kind == Forex)
                return BuildForex(year);
            return BuildLedger(year, kind == Income);
        }

        public static DataTable Archive(int year, int kind)
        {
            if (kind == Sales)
                return BudgetDb.Query("ArchiveSales", SalesArchiveSql(), Args(year));
            if (kind == Forex)
                return BudgetDb.Query("ArchiveForex", ForexArchiveSql(), Args(year));
            return BudgetDb.Query("ArchiveLedger", LedgerArchiveSql(kind == Income), Args(year, kind == Income));
        }

        public static string Compare(int year, int kind, out DataTable grid)
        {
            return Compare(year, year - 1, kind, out grid);
        }

        public static string Compare(int year, int compareYear, int kind, out DataTable grid)
        {
            if (compareYear <= 0)
                compareYear = year - 1;
            PriorActualBatch current = Build(year, kind);
            if (current.Error != null)
            {
                grid = PreviewTable();
                return current.Error;
            }
            PriorActualBatch last = Build(compareYear, kind);
            if (last.Error != null)
            {
                grid = PreviewTable();
                return last.Error;
            }
            grid = CompareTable();
            Dictionary<string, DataRow> rows = new Dictionary<string, DataRow>(StringComparer.Ordinal);
            foreach (DataRow src in current.Preview.Rows)
                Touch(rows, grid, Key(src), src, true);
            foreach (DataRow src in last.Preview.Rows)
                Touch(rows, grid, Key(src), src, false);
            foreach (DataRow row in grid.Rows)
            {
                bool hasThis = row["ThisAmount"] != DBNull.Value || row["ThisQuantity"] != DBNull.Value || row["ThisRate"] != DBNull.Value;
                bool hasLast = row["LastAmount"] != DBNull.Value || row["LastQuantity"] != DBNull.Value || row["LastRate"] != DBNull.Value;
                if (!hasThis || !hasLast)
                    continue;
                decimal left = Value(row, "LastAmount", "LastQuantity", "LastRate");
                decimal right = Value(row, "ThisAmount", "ThisQuantity", "ThisRate");
                row["Diff"] = right - left;
                row["Rate"] = left == 0m ? (object)DBNull.Value : (right - left) / left;
            }
            grid.DefaultView.Sort = "Code, Month";
            return null;
        }

        static void Touch(Dictionary<string, DataRow> rows, DataTable grid, string key, DataRow src, bool current)
        {
            if (!rows.TryGetValue(key, out DataRow row))
            {
                row = grid.NewRow();
                row["Month"] = BudgetDb.Int(src["Month"]);
                row["MonthName"] = BudgetManagementConsts.MonthName(BudgetDb.Int(src["Month"]));
                row["Code"] = BudgetDb.Str(src["Code"]);
                row["Name"] = BudgetDb.Str(src["Name"]);
                row["Detail"] = BudgetDb.Str(src["Detail"]);
                if (src.Table.Columns.Contains("AccountName"))
                    row["AccountName"] = BudgetDb.Str(src["AccountName"]);
                grid.Rows.Add(row);
                rows[key] = row;
            }
            else if (grid.Columns.Contains("AccountName") && src.Table.Columns.Contains("AccountName") && BudgetDb.Str(row["AccountName"]).Length == 0)
                row["AccountName"] = BudgetDb.Str(src["AccountName"]);
            string prefix = current ? "This" : "Last";
            Copy(row, prefix + "Amount", src, "Amount");
            Copy(row, prefix + "Quantity", src, "Quantity");
            Copy(row, prefix + "Rate", src, "Rate");
        }

        static void Copy(DataRow target, string targetColumn, DataRow source, string sourceColumn)
        {
            if (!source.Table.Columns.Contains(sourceColumn) || source[sourceColumn] == DBNull.Value)
                return;
            decimal value = BudgetDb.Dec(source[sourceColumn]);
            if (value == 0m && sourceColumn != "Amount")
                return;
            if (sourceColumn == "Amount" && value == 0m && (!source.Table.Columns.Contains("Quantity") || BudgetDb.Dec(source["Quantity"]) == 0m))
                return;
            target[targetColumn] = value;
        }

        static decimal Value(DataRow row, string amount, string quantity, string rate)
        {
            if (row[rate] != DBNull.Value)
                return BudgetDb.Dec(row[rate]);
            if (row[quantity] != DBNull.Value && BudgetDb.Dec(row[quantity]) != 0m)
                return BudgetDb.Dec(row[quantity]);
            return row[amount] == DBNull.Value ? 0m : BudgetDb.Dec(row[amount]);
        }

        static string Key(DataRow row)
        {
            return BudgetDb.Int(row["Month"]) + "|" + BudgetDb.Str(row["Code"]) + "|" + BudgetDb.Str(row["Detail"]);
        }

        static PriorActualBatch BuildLedger(int year, bool income)
        {
            PriorActualBatch batch = new PriorActualBatch { BudgetType = BudgetManagementConsts.ActualBudgetType, Preview = PreviewTable() };
            string blocked = income ? BudgetActualService.IncomeAccountFilter : BudgetActualService.ExpenseAccountFilter;
            string amount = income ? "ISNULL(gi.Credit, 0) - ISNULL(gi.Debit, 0)" : "ISNULL(gi.Debit, 0) - ISNULL(gi.Credit, 0)";
            string dims = income
                ? "CAST(0 AS INT) AS CostCenterId, CAST(0 AS INT) AS ProjectId"
                : "ISNULL(gi.CostCenterId, 0) AS CostCenterId, ISNULL(gi.ProjectId, 0) AS ProjectId";
            string group = income
                ? "gi.AccountId, MONTH(gi.ReceiptDate), a.AccountCode, a.AccountName"
                : "gi.AccountId, ISNULL(gi.CostCenterId, 0), ISNULL(gi.ProjectId, 0), MONTH(gi.ReceiptDate), a.AccountCode, a.AccountName, ISNULL(cc.CostCenterCode, N''), ISNULL(p.ProjectCode, N'')";
            string detail = income ? "N''" : "ISNULL(cc.CostCenterCode, N'') + N' / ' + ISNULL(p.ProjectCode, N'')";
            string joins = income ? string.Empty : @"
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gi.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gi.ProjectId";
            DataTable table = BudgetDb.Query("PriorLedger", @"
SELECT gi.AccountId, " + dims + @", MONTH(gi.ReceiptDate) AS Month,
       a.AccountCode AS Code, a.AccountName AS Name, " + detail + @" AS Detail, SUM(" + amount + @") AS Amount
FROM " + BudgetSql.ApprovedActual + @" gi
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) g ON g.RecId = gi.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId" + joins + @"
WHERE g.CompanyId = @CompanyId
  AND gi.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND gi.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetActualService.ReceiptFilter + blocked + @"
GROUP BY " + group + @"
HAVING SUM(" + amount + ") <> 0", Args(year));
            byte cd = income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                AddPreview(batch, month, BudgetDb.Str(row["Code"]), BudgetDb.Str(row["Name"]), BudgetDb.Str(row["Detail"]), 0m, BudgetDb.Dec(row["Amount"]), 0m);
                batch.Lines.Add(new FixtureLine
                {
                    Month = month,
                    AccountId = BudgetDb.Int(row["AccountId"]),
                    CostCenterId = income ? 0 : BudgetDb.Int(row["CostCenterId"]),
                    ProjectId = income ? 0 : BudgetDb.Int(row["ProjectId"]),
                    Amount = BudgetDb.Dec(row["Amount"]),
                    CDType = cd
                });
            }
            return batch;
        }

        static PriorActualBatch BuildSales(int year)
        {
            PriorActualBatch batch = new PriorActualBatch { BudgetType = BudgetManagementConsts.SalesActualBudgetType, Preview = PreviewTable() };
            DataTable table = BudgetDb.Query("PriorSales", @"
SELECT i.ServiceCardId, i.CurrentAccountId, i.FiscalMonth AS Month,
       ISNULL(i.ServiceCode, N'') AS Code, ISNULL(i.ServiceName, N'') AS Name,
       ISNULL(c.CurrentAccountCode, N'') AS Detail, ISNULL(c.CurrentAccountName, N'') AS AccountName,
       SUM(ISNULL(i.Quantity, 0)) AS Quantity, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
WHERE a.CompanyId = @CompanyId AND a.FiscalYear = @Year AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
GROUP BY i.ServiceCardId, i.CurrentAccountId, i.FiscalMonth, i.ServiceCode, i.ServiceName, c.CurrentAccountCode, c.CurrentAccountName
HAVING SUM(ISNULL(i.Quantity, 0)) <> 0 OR SUM(ISNULL(i.Amount, 0)) <> 0", Args(year));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                decimal qty = BudgetDb.Dec(row["Quantity"]);
                decimal amount = BudgetDb.Dec(row["Amount"]);
                AddPreview(batch, month, BudgetDb.Str(row["Code"]), BudgetDb.Str(row["Name"]), BudgetDb.Str(row["Detail"]), qty, amount, 0m, BudgetDb.Str(row["AccountName"]));
                batch.Lines.Add(new FixtureLine
                {
                    Month = month,
                    ServiceCardId = BudgetDb.Int(row["ServiceCardId"]),
                    CurrentAccountId = BudgetDb.Int(row["CurrentAccountId"]),
                    Quantity = qty,
                    Amount = amount,
                    UnitPrice = qty == 0m ? 0m : amount / qty
                });
            }
            return batch;
        }

        static PriorActualBatch BuildForex(int year)
        {
            PriorActualBatch batch = new PriorActualBatch { BudgetType = BudgetManagementConsts.ForexActualBudgetType, Preview = PreviewTable() };
            DataTable table = BudgetDb.Query("PriorForex", @"
SELECT r.ForexId, MONTH(r.RateDate) AS Month, AVG(CAST(r.Price AS DECIMAL(28, 8))) AS Rate,
       ISNULL(f.ForexCode, N'') AS Code, ISNULL(f.ForexName, N'') AS Name
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.InUse, 0) = 1
WHERE r.RateDate >= DATEFROMPARTS(@Year, 1, 1) AND r.RateDate < DATEFROMPARTS(@Year + 1, 1, 1) AND ISNULL(r.Price, 0) <> 0
GROUP BY r.ForexId, MONTH(r.RateDate), f.ForexCode, f.ForexName", Args(year));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Month"]);
                if (month < 1 || month > 12)
                    continue;
                decimal rate = decimal.Round(BudgetDb.Dec(row["Rate"]), 8, MidpointRounding.AwayFromZero);
                AddPreview(batch, month, BudgetDb.Str(row["Code"]), BudgetDb.Str(row["Name"]), string.Empty, 0m, 0m, rate);
                batch.Lines.Add(new FixtureLine { Month = month, ForexId = BudgetDb.Int(row["ForexId"]), ForexRate = rate });
            }
            return batch;
        }

        static void AddPreview(PriorActualBatch batch, int month, string code, string name, string detail, decimal quantity, decimal amount, decimal rate, string accountName = null)
        {
            DataRow row = batch.Preview.NewRow();
            row["Month"] = month;
            row["MonthName"] = BudgetManagementConsts.MonthName(month);
            row["Code"] = code;
            row["Name"] = name;
            row["Detail"] = detail;
            row["AccountName"] = accountName ?? string.Empty;
            row["Quantity"] = quantity;
            row["Amount"] = amount;
            row["Rate"] = rate;
            batch.Preview.Rows.Add(row);
        }

        static DataTable PreviewTable()
        {
            DataTable table = new DataTable("PriorActual");
            table.Columns.Add("Month", typeof(int));
            table.Columns.Add("MonthName", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Detail", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("Quantity", typeof(decimal));
            table.Columns.Add("Amount", typeof(decimal));
            table.Columns.Add("Rate", typeof(decimal));
            return table;
        }

        static DataTable CompareTable()
        {
            DataTable table = new DataTable("YearCompare");
            table.Columns.Add("Month", typeof(int));
            table.Columns.Add("MonthName", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Detail", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            foreach (string name in new[] { "ThisAmount", "LastAmount", "ThisQuantity", "LastQuantity", "ThisRate", "LastRate", "Diff", "Rate" })
                table.Columns.Add(name, typeof(decimal));
            return table;
        }

        static string LedgerArchiveSql(bool income)
        {
            string detail = income ? "N''" : "ISNULL(cc.CostCenterCode, N'') + N' / ' + ISNULL(p.ProjectCode, N'')";
            string joins = income ? string.Empty : @"
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = i.ProjectId";
            return @"
SELECT MONTH(i.StartDate) AS Month, ISNULL(a.AccountCode, N'') AS Code, ISNULL(a.AccountName, N'') AS Name, " + detail + @" AS Detail,
       CAST(0 AS DECIMAL(28,8)) AS Quantity, ISNULL(i.Amount, 0) AS Amount, CAST(0 AS DECIMAL(28,8)) AS Rate
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.ItemId, 0), i.AccountId)" + joins + @"
WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + BudgetManagementConsts.ActualBudgetType + @"
  AND ISNULL(i.CDType, @CDType) = @CDType
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter;
        }

        static string SalesArchiveSql()
        {
            return @"
SELECT MONTH(i.StartDate) AS Month, ISNULL(s.ServiceCode, N'') AS Code, ISNULL(s.ServiceName, N'') AS Name, ISNULL(c.CurrentAccountCode, N'') AS Detail, ISNULL(c.CurrentAccountName, N'') AS AccountName,
       ISNULL(i.Quantity, 0) AS Quantity, ISNULL(i.Amount, 0) AS Amount, CAST(0 AS DECIMAL(28,8)) AS Rate
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ServiceCardId
LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + BudgetManagementConsts.SalesActualBudgetType + @"
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter;
        }

        static string ForexArchiveSql()
        {
            return @"
SELECT MONTH(i.StartDate) AS Month, ISNULL(f.ForexCode, N'') AS Code, ISNULL(f.ForexName, N'') AS Name, N'' AS Detail,
       CAST(0 AS DECIMAL(28,8)) AS Quantity, CAST(0 AS DECIMAL(28,8)) AS Amount, ISNULL(i.ForexRate, 0) AS Rate
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = " + BudgetManagementConsts.ForexActualBudgetType + @"
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter;
        }

        static Dictionary<string, object> Args(int year, bool income = false)
        {
            return BudgetDb.Args(
                "CompanyId", BudgetDb.CompanyId,
                "Year", year,
                "ReceiptType", (int)BudgetSettings.InvoiceTonnageReceiptType,
                "TradingGroup", BudgetSettings.InvoiceTonnageTradingGroupId,
                "CDType", income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense);
        }
    }
}
