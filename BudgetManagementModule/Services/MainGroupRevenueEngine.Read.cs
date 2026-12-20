using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>008 Ana grup geliri. Görünüm ve dönem fişi yeniden okumaz.</summary>

    public static partial class MainGroupRevenueEngine
    {
        static List<Fact> ReadFacts(int companyId, int year)
        {
            string sql = @"
SELECT ISNULL(g.BudgetGroupCode, N'') GrupKod,
       ISNULL(g.BudgetGroupName, N'') GrupAd,
       g.IncomeOrderNo SiraNo,
       ISNULL(a.AccountCode, N'') HesapKod,
       ISNULL(a.AccountName, N'') HesapAd,
       MONTH(i.StartDate) Ay,
       SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK)
    ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId
   AND ISNULL(g.IsDeleted, 0) = 0
   AND ISNULL(g.CDType, 1) = 0
WHERE b.CompanyId = @C
  AND b.BudgetType = 2
  AND " + LedgerBudgetSide.IncomeSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
  AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(a.IsDeleted, 0) = 0
GROUP BY ISNULL(g.BudgetGroupCode, N''), ISNULL(g.BudgetGroupName, N''), g.IncomeOrderNo,
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), MONTH(i.StartDate)";
            DataTable table = BudgetDb.Query("MainGroupRevenue", sql, BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string groupCode = BudgetDb.Str(row["GrupKod"]).Trim();
                string accountCode = BudgetDb.Str(row["HesapKod"]).Trim();
                string key = groupCode + "\u001f" + accountCode;
                Fact line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Fact
                    {
                        GroupCode = groupCode,
                        GroupName = groupCode.Length == 0 ? "Grupsuz" : BudgetDb.Str(row["GrupAd"]).Trim(),
                        Order = row["SiraNo"] == DBNull.Value ? int.MaxValue : Convert.ToInt32(row["SiraNo"]),
                        AccountCode = accountCode,
                        AccountName = BudgetDb.Str(row["HesapAd"]).Trim()
                    };
                    map[key] = line;
                }
                else if (line.Order == int.MaxValue && row["SiraNo"] != DBNull.Value)
                {
                    line.Order = Convert.ToInt32(row["SiraNo"]);
                }
                line.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return map.Values
                .Where(line => SumAll(line.Months) != 0m)
                .OrderBy(line => line.Order)
                .ThenBy(line => line.GroupCode, StringComparer.OrdinalIgnoreCase)
                .ThenBy(line => line.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static List<Fact> ReadActualFacts(int companyId, int year)
        {
            string sql = @"
SELECT ISNULL(g.BudgetGroupCode, N'') GrupKod,
       ISNULL(g.BudgetGroupName, N'') GrupAd,
       g.IncomeOrderNo SiraNo,
       ISNULL(a.AccountCode, N'') HesapKod,
       ISNULL(a.AccountName, N'') HesapAd,
       i.FiscalMonth Ay,
       SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) Tutar
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId
   AND ISNULL(g.IsDeleted, 0) = 0
   AND ISNULL(g.CDType, 1) = 0
WHERE h.CompanyId = @C
  AND h.FiscalYear = @Y
  AND i.ItemType = " + BudgetManagementConsts.ActualItemIncome + @"
  AND i.FiscalMonth BETWEEN 1 AND 12
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(h.IsDeleted, 0) = 0
  AND ISNULL(h.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(a.IsDeleted, 0) = 0
GROUP BY ISNULL(g.BudgetGroupCode, N''), ISNULL(g.BudgetGroupName, N''), g.IncomeOrderNo,
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), i.FiscalMonth";
            DataTable table = BudgetDb.Query("MainGroupRevenueActual", sql, BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string groupCode = BudgetDb.Str(row["GrupKod"]).Trim();
                string accountCode = BudgetDb.Str(row["HesapKod"]).Trim();
                string key = groupCode + "\u001f" + accountCode;
                Fact line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Fact
                    {
                        GroupCode = groupCode,
                        GroupName = groupCode.Length == 0 ? "Grupsuz" : BudgetDb.Str(row["GrupAd"]).Trim(),
                        Order = row["SiraNo"] == DBNull.Value ? int.MaxValue : Convert.ToInt32(row["SiraNo"]),
                        AccountCode = accountCode,
                        AccountName = BudgetDb.Str(row["HesapAd"]).Trim()
                    };
                    map[key] = line;
                }
                line.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return map.Values.Where(line => SumAll(line.Months) != 0m).ToList();
        }

        static void MergeFacts(List<Fact> budget, List<Fact> actual)
        {
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (Fact line in budget)
                map[line.GroupCode + "\u001f" + line.AccountCode] = line;
            foreach (Fact line in actual ?? new List<Fact>())
            {
                string key = line.GroupCode + "\u001f" + line.AccountCode;
                Fact current;
                if (!map.TryGetValue(key, out current))
                {
                    current = new Fact
                    {
                        GroupCode = line.GroupCode,
                        GroupName = line.GroupName,
                        Order = line.Order,
                        AccountCode = line.AccountCode,
                        AccountName = line.AccountName
                    };
                    budget.Add(current);
                    map[key] = current;
                }
                Add(current.Actual, line.Months);
            }
        }

        static List<GroupDef> ReadGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("AnaGrupKart", @"
SELECT LTRIM(RTRIM(BudgetGroupCode)) Code,
       LTRIM(RTRIM(ISNULL(BudgetGroupName, N''))) Name,
       IncomeOrderNo, ExpenseOrderNo, ISNULL(CDType, 1) CDType
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C
  AND ISNULL(IsDeleted, 0) = 0
  AND (BudgetGroupCode LIKE N'GL%' OR BudgetGroupCode LIKE N'GD%')",
                BudgetDb.Args("C", companyId));
            Dictionary<string, GroupDef> map = new Dictionary<string, GroupDef>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length == 0)
                    continue;
                bool income = IsGl(code);
                int side = BudgetDb.Int(row["CDType"]);
                int score = income ? (side == BudgetManagementConsts.CDTypeIncome ? 0 : 1) : (side == BudgetManagementConsts.CDTypeExpense ? 0 : 1);
                int order = OrderOf(row, income);
                GroupDef current;
                int currentScore;
                if (map.TryGetValue(code, out current) && rank.TryGetValue(code, out currentScore) && currentScore <= score)
                    continue;
                map[code] = new GroupDef
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Name"]).Trim(),
                    Order = order
                };
                rank[code] = score;
            }
            return map.Values
                .OrderBy(group => group.Order)
                .ThenBy(group => group.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static int OrderOf(DataRow row, bool income)
        {
            string column = income ? "IncomeOrderNo" : "ExpenseOrderNo";
            if (row[column] != DBNull.Value)
                return Convert.ToInt32(row[column]);
            if (row["IncomeOrderNo"] != DBNull.Value)
                return Convert.ToInt32(row["IncomeOrderNo"]);
            return int.MaxValue;
        }

        static void EnsureGroups(List<GroupBlock> groups, List<GroupDef> defined)
        {
            if (defined == null)
                return;
            foreach (GroupDef def in defined)
            {
                if (string.IsNullOrWhiteSpace(def.Code))
                    continue;
                int index = groups.FindIndex(group => string.Equals(group.Code, def.Code, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    groups.Add(new GroupBlock(def.Code, def.Name ?? "", def.Order, new List<Fact>()));
                    continue;
                }
                GroupBlock current = groups[index];
                int order = current.Order == int.MaxValue ? def.Order : current.Order;
                string name = string.IsNullOrWhiteSpace(current.Name) ? def.Name ?? "" : current.Name;
                if (order == current.Order && string.Equals(name, current.Name, StringComparison.Ordinal))
                    continue;
                groups[index] = new GroupBlock(current.Code, name, order, current.Lines);
            }
        }

        static List<ServiceKg> ReadServices(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("AnaGrupTonaj", @"
SELECT ISNULL(s.ServiceCode, N'') Kod,
       ISNULL(s.ServiceName, N'') Ad,
       x.Ay,
       CAST(SUM(x.Kg) AS decimal(18,3)) Kg
FROM (
    SELECT ISNULL(i.ServiceCardId, 0) AS ServiceId,
           MONTH(i.StartDate) AS Ay,
           CAST(SUM(ISNULL(i.Quantity, 0)) AS decimal(18,3)) AS Kg
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1
      AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(i.IsApproved, 0) = 1
      AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(i.CurrentAccountId, 0) <> 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
    GROUP BY ISNULL(i.ServiceCardId, 0), MONTH(i.StartDate)
    UNION ALL
    SELECT ISNULL(i.ServiceCardId, 0),
           MONTH(i.StartDate),
           CAST(SUM(ISNULL(i.Quantity, 0)) AS decimal(18,3))
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1
      AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(i.IsApproved, 0) = 1
      AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(i.CurrentAccountId, 0) = 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
      AND NOT EXISTS (
            SELECT 1
            FROM Erp_BudgetItem c WITH (NOLOCK)
            WHERE c.BudgetId = i.BudgetId
              AND ISNULL(c.ServiceCardId, 0) = ISNULL(i.ServiceCardId, 0)
              AND ISNULL(c.IsDeleted, 0) = 0
              AND ISNULL(c.IsCancelled, 0) = 0
              AND ISNULL(c.CurrentAccountId, 0) <> 0)
    GROUP BY ISNULL(i.ServiceCardId, 0), MONTH(i.StartDate)
) x
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = x.ServiceId
GROUP BY ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N''), x.Ay
ORDER BY ISNULL(s.ServiceCode, N''), x.Ay",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            Dictionary<string, ServiceKg> map = new Dictionary<string, ServiceKg>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string code = BudgetDb.Str(row["Kod"]).Trim();
                string name = BudgetDb.Str(row["Ad"]).Trim();
                string key = code.Length > 0 ? code : name;
                ServiceKg line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new ServiceKg { Code = code, Name = name };
                    map[key] = line;
                }
                if (string.IsNullOrEmpty(line.Name))
                    line.Name = name;
                line.Months[month] += BudgetDb.Dec(row["Kg"]);
            }
            return map.Values
                .OrderBy(line => line.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(line => line.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static List<ServiceKg> ReadActualServices(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("AnaGrupTonajFiili", @"
SELECT ISNULL(i.ServiceCode, N'') Kod,
       ISNULL(i.ServiceName, N'') Ad,
       i.FiscalMonth Ay,
       SUM(ISNULL(i.Quantity, 0)) Kg
FROM " + BudgetSql.TonnageActual + @" i
WHERE i.CompanyId = @C
  AND i.FiscalYear = @Y
  AND i.FiscalMonth BETWEEN 1 AND 12
GROUP BY ISNULL(i.ServiceCode, N''), ISNULL(i.ServiceName, N''), i.FiscalMonth",
                BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, ServiceKg> map = new Dictionary<string, ServiceKg>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string code = BudgetDb.Str(row["Kod"]).Trim();
                string name = BudgetDb.Str(row["Ad"]).Trim();
                string key = code.Length > 0 ? code : name;
                ServiceKg line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new ServiceKg { Code = code, Name = name };
                    map[key] = line;
                }
                line.Months[month] += BudgetDb.Dec(row["Kg"]);
            }
            return map.Values.ToList();
        }

        static void MergeServices(List<ServiceKg> budget, List<ServiceKg> actual)
        {
            Dictionary<string, ServiceKg> map = new Dictionary<string, ServiceKg>(StringComparer.OrdinalIgnoreCase);
            foreach (ServiceKg line in budget)
            {
                string key = line.Code.Length > 0 ? line.Code : line.Name ?? "";
                map[key] = line;
            }
            foreach (ServiceKg line in actual ?? new List<ServiceKg>())
            {
                string key = line.Code.Length > 0 ? line.Code : line.Name ?? "";
                ServiceKg current;
                if (!map.TryGetValue(key, out current))
                {
                    current = new ServiceKg { Code = line.Code, Name = line.Name };
                    budget.Add(current);
                    map[key] = current;
                }
                if (string.IsNullOrEmpty(current.Name))
                    current.Name = line.Name;
                Add(current.Actual, line.Months);
            }
        }

        static decimal[] ReadEur(int companyId, int year)
        {
            decimal[] kur = new decimal[13];
            DataTable table = BudgetDb.Query("AnaGrupKur", @"
SELECT MONTH(b.StartDate) Ay, ISNULL(f.ForexCode, N'') Kod, ISNULL(i.ForexRate, 0) Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C
  AND b.BudgetType = @T
  AND b.BudgetNo LIKE CONVERT(NCHAR(4), @Y) + N'%'
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(f.IsDeleted, 0) = 0
  AND ISNULL(f.BudgetInUse, 0) = 1
ORDER BY f.RecId, MONTH(b.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.ForexBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                if (BudgetDb.Str(row["Kod"]).IndexOf("EUR", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                kur[month] = BudgetDb.Dec(row["Kur"]);
            }
            return kur;
        }

        static decimal[] ReadActualEur(int companyId, int year)
        {
            decimal[] kur = new decimal[13];
            DataTable table = BudgetDb.Query("AnaGrupKurFiili", @"
SELECT i.FiscalMonth Ay, AVG(CAST(i.ForexRate AS decimal(28, 8))) Kur
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE a.CompanyId = @C
  AND a.FiscalYear = @Y
  AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND i.FiscalMonth BETWEEN 1 AND 12
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(a.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(i.ForexRate, 0) <> 0
  AND ISNULL(f.IsDeleted, 0) = 0
  AND f.ForexCode LIKE N'%EUR%'
GROUP BY i.FiscalMonth",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    kur[month] = BudgetDb.Dec(row["Kur"]);
            }
            return kur;
        }
    }
}
