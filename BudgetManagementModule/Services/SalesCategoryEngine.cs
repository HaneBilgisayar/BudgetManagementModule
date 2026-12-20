using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Satış kategori (irsaliye). Satır kategori ve cari hesaptır.
    /// Seçilen yılın fiilisi, karşılaştırma yılının fiilisi ile yan yana durur.
    /// İkisi de onaylı irsaliye kümesidir (tür 5).
    /// </summary>
    public static class SalesCategoryEngine
    {
        public const string Menu = "Satış Kategori (İrsaliye)";
        public const string ShapeDetail = "Kategori Karşılaştırma";
        public const string ShapeRollup = "Satış kategori bütçe";

        public static List<SalesTonnageEngine.Fact> Load(int companyId, int year, int compareYear)
        {
            List<SalesTonnageEngine.Fact> facts = new List<SalesTonnageEngine.Fact>();
            if (companyId <= 0 || year < 2000 || year > 2100)
                return facts;
            bool code = Has("Erp_Category", "CategoryCode");
            string codeSql = code ? "ISNULL(cat.CategoryCode, N'')" : "ISNULL(cat.CategoryName, N'')";
            string nameSql = "ISNULL(cat.CategoryName, N'')";
            string sql = ActualSql(codeSql, nameSql);
            Read(facts, "SalesCategoryFiili", sql, companyId, year, true);
            if (compareYear >= 2000 && compareYear <= 2100)
                Read(facts, "SalesCategoryKiyas", sql, companyId, compareYear, false);
            return facts;
        }

        static string ActualSql(string codeSql, string nameSql)
        {
            return @"
SELECT " + codeSql + @" Code,
       MAX(" + nameSql + @") Name,
       ISNULL(c.CurrentAccountCode, N'') AccountCode,
       MAX(ISNULL(c.CurrentAccountName, N'')) AccountName,
       MAX(c.ContractStartDate) ContractStart,
       MAX(c.ContractEndDate) ContractEnd,
       " + AccountReportStatus.SelectSql("c") + @",
       i.FiscalMonth Mon,
       SUM(ISNULL(i.Quantity, 0)) Qty,
       SUM(ISNULL(i.Amount, 0)) Amt
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
LEFT JOIN Erp_Category cat WITH (NOLOCK) ON cat.RecId = i.CategoryId AND ISNULL(cat.IsDeleted, 0) = 0
LEFT JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
WHERE a.CompanyId = @C AND a.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemSalesCategory + @"
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
GROUP BY " + codeSql + ", ISNULL(c.CurrentAccountCode, N''), i.FiscalMonth";
        }

        static void Read(List<SalesTonnageEngine.Fact> facts, string name, string sql, int companyId, int year, bool selectedYear)
        {
            DataTable table = BudgetDb.Query(name, sql, BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                string title = BudgetDb.Str(row["Name"]).Trim();
                string account = BudgetDb.Str(row["AccountCode"]).Trim();
                string accountName = BudgetDb.Str(row["AccountName"]).Trim();
                if (code.Length == 0)
                {
                    code = "(yok)";
                    if (title.Length == 0)
                        title = "Kategorisiz";
                }
                if (account.Length == 0)
                {
                    account = "(yok)";
                    if (accountName.Length == 0)
                        accountName = "Carisiz";
                }
                facts.Add(new SalesTonnageEngine.Fact
                {
                    Code = code,
                    Name = title,
                    AccountCode = account,
                    AccountName = accountName,
                    Month = BudgetDb.Int(row["Mon"]),
                    Qty = BudgetDb.Dec(row["Qty"]),
                    Amount = BudgetDb.Dec(row["Amt"]),
                    ContractStart = DateOf(row, "ContractStart"),
                    ContractEnd = DateOf(row, "ContractEnd"),
                    ContractStatus = StatusOf(row),
                    Actual = true,
                    YearPair = true,
                    SelectedYear = selectedYear
                });
            }
        }

        static int StatusOf(DataRow row)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains("ContractStatus") || row.IsNull("ContractStatus"))
                return AccountReportStatus.All;
            return BudgetDb.Int(row["ContractStatus"]);
        }

        static DateTime? DateOf(DataRow row, string column)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return null;
            if (row[column] is DateTime date)
                return date;
            DateTime parsed;
            return DateTime.TryParse(Convert.ToString(row[column]), CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)
                ? parsed
                : (DateTime?)null;
        }

        static bool Has(string table, string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'" + table.Replace("'", "") + "', N'" + column.Replace("'", "") + "')");
            return value != null && value != System.DBNull.Value;
        }
    }
}
