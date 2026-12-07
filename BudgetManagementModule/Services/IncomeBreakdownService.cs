using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kayıtlı gelir tablosunun hesap aralıklarını okur. Kalem durur; altında 3 haneli alt hesap ve daha uzun detay hesap vardır.
    /// Formül satırları hesaba açılmaz, alt kalemlerin toplamıdır.
    /// </summary>
    public static class IncomeBreakdownService
    {
        const int ProfitLossTableType = 2;

        public static DataTable Tables()
        {
            return BudgetDb.Query("IncomeTables", @"
SELECT RecId, ISNULL(TableNo, N'') AS TableNo, ISNULL(TableName, N'') AS TableName, StartDate, EndDate
FROM Erp_FinancialTable WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND TableType = @TableType AND ISNULL(IsDeleted, 0) = 0
ORDER BY TableNo", BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "TableType", ProfitLossTableType));
        }

        public static DataTable Build(long tableId)
        {
            DataTable result = new DataTable("IncomeBreakdown");
            result.Columns.Add("Kind", typeof(string));
            result.Columns.Add("Code", typeof(string));
            result.Columns.Add("Name", typeof(string));
            result.Columns.Add("Amount", typeof(decimal));

            DataTable header = BudgetDb.Query("IncomeTable", @"
SELECT StartDate, EndDate FROM Erp_FinancialTable WITH (NOLOCK) WHERE RecId = @TableId",
                BudgetDb.Args("TableId", tableId));
            if (header.Rows.Count == 0)
                return result;

            DateTime start = header.Rows[0]["StartDate"] == DBNull.Value ? new DateTime(BudgetSettings.WorkingYear, 1, 1) : Convert.ToDateTime(header.Rows[0]["StartDate"], CultureInfo.InvariantCulture);
            DateTime end = header.Rows[0]["EndDate"] == DBNull.Value ? new DateTime(BudgetSettings.WorkingYear, 12, 31) : Convert.ToDateTime(header.Rows[0]["EndDate"], CultureInfo.InvariantCulture);

            DataTable items = BudgetDb.Query("IncomeItems", @"
SELECT i.RecId, ISNULL(i.ParentItemId, 0) AS ParentItemId, ISNULL(i.ItemOrderNo, 0) AS ItemOrderNo,
       ISNULL(i.ItemCode, N'') AS ItemCode, ISNULL(i.Explanation, N'') AS Explanation, ISNULL(i.Formula, N'') AS Formula,
       ISNULL(i.StartAccountId, 0) AS StartAccountId, ISNULL(i.EndAccountId, 0) AS EndAccountId, ISNULL(i.ReverseBalance, 1) AS ReverseBalance,
       ISNULL(sa.AccountCode, N'') AS StartCode, ISNULL(ea.AccountCode, ISNULL(sa.AccountCode, N'')) AS EndCode
FROM Erp_FinancialTableItem i WITH (NOLOCK)
LEFT JOIN Erp_GLAccount sa WITH (NOLOCK) ON sa.RecId = i.StartAccountId
LEFT JOIN Erp_GLAccount ea WITH (NOLOCK) ON ea.RecId = i.EndAccountId
WHERE i.FinancialTableId = @TableId AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.ItemType, 1) <> 10
ORDER BY i.ItemOrderNo, i.RecId", BudgetDb.Args("TableId", tableId));

            Dictionary<string, AccountBalance> balances = LoadBalances(start, end);
            List<Line> lines = new List<Line>();
            foreach (DataRow row in items.Rows)
            {
                string startCode = BudgetDb.Str(row["StartCode"]).Trim();
                bool formula = startCode.Length == 0 || startCode == "_FORMULA_" || startCode == "FooterNote";
                Line line = new Line
                {
                    Id = Convert.ToInt64(row["RecId"], CultureInfo.InvariantCulture),
                    ParentId = Convert.ToInt64(row["ParentItemId"], CultureInfo.InvariantCulture),
                    Code = BudgetDb.Str(row["ItemCode"]),
                    Name = BudgetDb.Str(row["Explanation"]),
                    Formula = formula,
                    StartCode = BudgetDb.Str(row["StartCode"]).Trim(),
                    EndCode = BudgetDb.Str(row["EndCode"]).Trim(),
                    Reverse = BudgetDb.Int(row["ReverseBalance"]) != 0
                };
                if (!line.Formula)
                    line.Amount = FillAccounts(result, line, balances);
                lines.Add(line);
            }

            bool pending = true;
            int guard = lines.Count + 1;
            while (pending && guard-- > 0)
            {
                pending = false;
                foreach (Line line in lines.Where(l => l.Formula && !l.Ready))
                {
                    List<Line> children = lines.Where(c => c.ParentId == line.Id).ToList();
                    if (children.Count == 0)
                    {
                        line.Ready = true;
                        continue;
                    }
                    if (children.Any(c => c.Formula && !c.Ready))
                    {
                        pending = true;
                        continue;
                    }
                    line.Amount = children.Sum(c => c.Amount);
                    line.Ready = true;
                }
            }

            foreach (Line line in lines)
            {
                DataRow row = result.NewRow();
                row["Kind"] = line.Formula ? "Formül" : "Kalem";
                row["Code"] = line.Code;
                row["Name"] = line.Name;
                row["Amount"] = BudgetManagementConsts.Round2(line.Amount);
                result.Rows.Add(row);
                foreach (DataRow child in line.Children)
                    result.Rows.Add(child.ItemArray);
            }
            return result;
        }

        static decimal FillAccounts(DataTable result, Line line, Dictionary<string, AccountBalance> balances)
        {
            if (string.IsNullOrEmpty(line.StartCode))
                return 0m;
            string end = string.IsNullOrEmpty(line.EndCode) ? line.StartCode : line.EndCode;
            string upper = end + new string('9', 12);
            List<AccountBalance> range = balances.Values
                .Where(a => string.Compare(a.Code, line.StartCode, StringComparison.Ordinal) >= 0
                    && string.Compare(a.Code, upper, StringComparison.Ordinal) <= 0)
                .OrderBy(a => a.Code, StringComparer.Ordinal)
                .ToList();
            List<AccountBalance> leaves = range.Where(a => !range.Any(o => o.Code.Length > a.Code.Length && o.Code.StartsWith(a.Code, StringComparison.Ordinal))).ToList();

            var groups = leaves.GroupBy(a => a.Code.Length >= 3 ? a.Code.Substring(0, 3) : a.Code).OrderBy(g => g.Key, StringComparer.Ordinal);
            foreach (var group in groups)
            {
                AccountBalance alt = range.FirstOrDefault(a => a.Code == group.Key);
                DataRow altRow = result.NewRow();
                altRow["Kind"] = group.Key.Length == 3 ? "Alt Hesap" : "Detay Hesap";
                altRow["Code"] = group.Key;
                altRow["Name"] = alt != null ? alt.Name : group.Key;
                altRow["Amount"] = BudgetManagementConsts.Round2(group.Sum(a => Signed(a, line.Reverse)));
                line.Children.Add(altRow);

                foreach (AccountBalance detail in group.Where(a => a.Code.Length > 3))
                {
                    DataRow detailRow = result.NewRow();
                    detailRow["Kind"] = "Detay Hesap";
                    detailRow["Code"] = detail.Code;
                    detailRow["Name"] = detail.Name;
                    detailRow["Amount"] = BudgetManagementConsts.Round2(Signed(detail, line.Reverse));
                    line.Children.Add(detailRow);
                }
            }
            return leaves.Sum(a => Signed(a, line.Reverse));
        }

        static decimal Signed(AccountBalance account, bool reverse)
        {
            return reverse ? account.Credit - account.Debit : account.Debit - account.Credit;
        }

        static Dictionary<string, AccountBalance> LoadBalances(DateTime start, DateTime end)
        {
            DataTable table = BudgetDb.Query("IncomeBalances", @"
SELECT a.AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       SUM(ISNULL(gi.Debit, 0)) AS Debit, SUM(ISNULL(gi.Credit, 0)) AS Credit
FROM " + BudgetSql.ApprovedActual + @" gi
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) g ON g.RecId = gi.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gi.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(gi.ProjectId, 0)
WHERE g.CompanyId = @CompanyId
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gi.ReceiptDate >= @StartDate AND gi.ReceiptDate < DATEADD(DAY, 1, @EndDate)" + BudgetActualService.ReceiptFilter + @"
GROUP BY a.AccountCode, ISNULL(a.AccountName, N'')",
                BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "StartDate", start.Date, "EndDate", end.Date));

            Dictionary<string, AccountBalance> map = new Dictionary<string, AccountBalance>(StringComparer.Ordinal);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["AccountCode"]).Trim();
                if (code.Length == 0)
                    continue;
                map[code] = new AccountBalance
                {
                    Code = code,
                    Name = BudgetDb.Str(row["AccountName"]),
                    Debit = BudgetDb.Dec(row["Debit"]),
                    Credit = BudgetDb.Dec(row["Credit"])
                };
            }
            return map;
        }

        sealed class Line
        {
            public long Id;
            public long ParentId;
            public string Code;
            public string Name;
            public bool Formula;
            public bool Ready;
            public string StartCode;
            public string EndCode;
            public bool Reverse;
            public decimal Amount;
            public List<DataRow> Children = new List<DataRow>();
        }

        sealed class AccountBalance
        {
            public string Code;
            public string Name;
            public decimal Debit;
            public decimal Credit;
        }
    }
}
