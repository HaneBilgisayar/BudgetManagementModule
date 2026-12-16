using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak alan eşlemesinin önizlemesi. Kayıt yazılmaz.
    /// Seçilen tarafta alan boşsa o satır hesaba girmez. Aynı alandaki masraf yerleri toplanır.
    /// </summary>
    public static class CoverFieldPreview
    {
        static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        public static string MonthCaption(int month)
        {
            return month >= 1 && month <= 12 ? MonthNames[month] : "";
        }

        public static DataTable Build(int companyId, int year, bool actual, IList<CoverRowXml.Row> lines, IList<CoverFieldMap.Row> map, out string note)
        {
            note = (actual ? "Fiili" : "Bütçe") + " " + year.ToString(CultureInfo.InvariantCulture)
                + ". Seçilen kapak alanı doldurulur. Alan boşsa o tarafın hesabına girmez. Aynı alandaki masraf yerleri toplanır. Kayıt yazılmaz.";
            DataTable table = Grid();
            List<CoverRowXml.Row> ordered = new List<CoverRowXml.Row>();
            if (lines != null)
            {
                foreach (CoverRowXml.Row line in lines)
                {
                    if (line != null)
                        ordered.Add(line);
                }
            }
            ordered.Sort((left, right) => left.Sort.CompareTo(right.Sort));
            if (ordered.Count == 0)
            {
                note += " Kapak satırı yok.";
                return table;
            }

            Dictionary<string, decimal>[] costs = LoadCosts(companyId, year, actual);
            Dictionary<string, decimal>[] income = LoadIncome(companyId, year, actual);
            decimal[] tonnage = LoadTonnage(companyId, year, actual);
            decimal[] rate = LoadRate(companyId, year, actual);
            if (actual && Quiet(costs) && Quiet(income) && Quiet(tonnage))
                note += " Fiili kümesi boş.";

            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase);
            List<Slot> slots = new List<Slot>();
            foreach (CoverRowXml.Row line in ordered)
            {
                if (!line.InUse || line.Code.Length == 0)
                    continue;
                CoverLine value = new CoverLine { Code = line.Code, Label = line.Name, Kind = line.Kind };
                values[line.Code] = value;
                slots.Add(new Slot { Line = line, Value = value });
            }

            for (int month = 1; month <= 12; month++)
            {
                foreach (KeyValuePair<string, decimal> pair in CoverFieldMap.Sum(map, actual, costs[month]))
                {
                    if (values.TryGetValue(pair.Key, out CoverLine line))
                        line.Months[month] += pair.Value;
                }
                PlaceCode(map, actual, values, month, income[month]);
                PlaceMarker(map, actual, values, month, "Hizmet", tonnage[month], false);
                PlaceMarker(map, actual, values, month, "Döviz", rate[month], true);
            }

            Func<string, int, decimal> section = SectionSum(slots);
            for (int pass = 0; pass < 12; pass++)
            {
                foreach (Slot slot in slots)
                {
                    if (!IsFormula(slot.Line))
                        continue;
                    for (int month = 1; month <= 12; month++)
                        slot.Value.Months[month] = CoverFormulaEngine.EvalMonth(slot.Line.Formula, month, values, RoleSum, section);
                }
            }
            foreach (Slot slot in slots)
            {
                if (IsFormula(slot.Line) && Same(slot.Line.Year, BudgetReportYearRules.Recompute))
                    continue;
                slot.Value.Total = Same(slot.Line.Year, BudgetReportYearRules.AverageNonZero)
                    ? Average(slot.Value.Months)
                    : SumMonths(slot.Value.Months);
            }
            for (int pass = 0; pass < 12; pass++)
            {
                foreach (Slot slot in slots)
                {
                    if (!IsFormula(slot.Line) || !Same(slot.Line.Year, BudgetReportYearRules.Recompute))
                        continue;
                    slot.Value.Total = CoverFormulaEngine.EvalYear(slot.Line.Formula, values, RoleSum, section, code =>
                    {
                        CoverLine line;
                        return values.TryGetValue(code, out line) ? line.Total : 0m;
                    });
                }
            }

            foreach (CoverRowXml.Row line in ordered)
            {
                DataRow row = table.NewRow();
                row["Sira"] = line.Sort;
                row["Kod"] = line.Code;
                row["Kalem"] = line.Name;
                bool blank = Same(line.Kind, BudgetReportLineKinds.Header) || !line.InUse || line.Code.Length == 0;
                CoverLine value;
                values.TryGetValue(line.Code, out value);
                for (int month = 1; month <= 12; month++)
                    row["M" + month.ToString(CultureInfo.InvariantCulture)] = blank || value == null ? (object)DBNull.Value : value.Months[month];
                row["Total"] = blank || value == null ? (object)DBNull.Value : value.Total;
                string kind = ValueKind(line);
                string tone = ReportSectionPaint.Classify(line.Code, line.Kind, line.Name, kind) ?? "";
                if (tone.Length == 0 && Same(line.Kind, BudgetReportLineKinds.Header))
                    tone = BudgetGridTone.Section;
                else if (tone.Length == 0 && Same(line.Kind, BudgetReportLineKinds.Formula))
                    tone = BudgetGridTone.Total;
                else if (tone.Length == 0)
                    tone = BudgetGridTone.Detail;
                BudgetGridTone.Paint(row, tone, NumberFormat(kind));
                table.Rows.Add(row);
            }
            return table;
        }

        static void PlaceCode(IList<CoverFieldMap.Row> map, bool actual, Dictionary<string, CoverLine> values, int month, Dictionary<string, decimal> amounts)
        {
            if (map == null || amounts == null)
                return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || row.CostCenter || Same(row.Marker, "Hizmet") || Same(row.Marker, "Döviz"))
                    continue;
                string code = (row.Code ?? "").Trim();
                string field = Field(row, actual);
                if (code.Length == 0 || field.Length == 0 || !seen.Add(field + "|" + code))
                    continue;
                decimal amount;
                if (!amounts.TryGetValue(code, out amount) || amount == 0m)
                    continue;
                if (values.TryGetValue(field, out CoverLine line))
                    line.Months[month] += amount;
            }
        }

        static void PlaceMarker(IList<CoverFieldMap.Row> map, bool actual, Dictionary<string, CoverLine> values, int month, string marker, decimal amount, bool replace)
        {
            if (map == null || amount == 0m)
                return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || !Same(row.Marker, marker))
                    continue;
                string field = Field(row, actual);
                if (field.Length == 0 || !seen.Add(field))
                    continue;
                if (!values.TryGetValue(field, out CoverLine line))
                    continue;
                if (replace)
                    line.Months[month] = amount;
                else
                    line.Months[month] += amount;
            }
        }

        static string Field(CoverFieldMap.Row row, bool actual)
        {
            return ((actual ? row.ActualField : row.BudgetField) ?? "").Trim();
        }

        static Func<string, int, decimal> SectionSum(List<Slot> slots)
        {
            return (token, month) =>
            {
                string section = Same(token, "GELIR") ? BudgetReportSections.Gelir : Same(token, "GIDER") ? BudgetReportSections.Gider : "";
                if (section.Length == 0)
                    return 0m;
                decimal total = 0m;
                foreach (Slot slot in slots)
                {
                    if (!slot.Line.Include || !slot.Line.InUse || IsFormula(slot.Line) || Same(slot.Line.Kind, BudgetReportLineKinds.Header))
                        continue;
                    if (!Same(slot.Line.Section, section))
                        continue;
                    total += slot.Value.Months[month];
                }
                return total;
            };
        }

        static decimal RoleSum(string role, int month)
        {
            return string.IsNullOrEmpty(role) || month < 1 ? 0m : 0m;
        }

        static Dictionary<string, decimal>[] LoadCosts(int companyId, int year, bool actual)
        {
            Dictionary<string, decimal>[] bags = Bags();
            string sql = actual
                ? @"
SELECT LTRIM(RTRIM(ISNULL(i.CostCenterCode, N''))) AS Code, i.FiscalMonth AS Ay,
       SUM(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'7'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'8'
  AND ISNULL(i.ProjectCode, N'') <> @K AND ISNULL(p.ProjectCode, N'') <> @K
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) NOT LIKE @Kp
GROUP BY LTRIM(RTRIM(ISNULL(i.CostCenterCode, N''))), i.FiscalMonth"
                : @"
SELECT LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))) AS Code, MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))), MONTH(i.StartDate)";
            Fill(bags, actual ? "CoverFieldActualCost" : "CoverFieldBudgetCost", sql, Args(companyId, year, actual ? 0 : BudgetManagementConsts.GLAccountBudgetType));
            return bags;
        }

        static Dictionary<string, decimal>[] LoadIncome(int companyId, int year, bool actual)
        {
            Dictionary<string, decimal>[] bags = Bags();
            string sql = actual
                ? @"
SELECT LTRIM(RTRIM(ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')))) AS Code,
       i.FiscalMonth AS Ay, SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'6'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'7'
  AND ISNULL(i.ProjectCode, N'') <> @K AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')))), i.FiscalMonth"
                : @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS Code, MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))), MONTH(i.StartDate)";
            Fill(bags, actual ? "CoverFieldActualIncome" : "CoverFieldBudgetIncome", sql, Args(companyId, year, BudgetManagementConsts.GLAccountBudgetType));
            return bags;
        }

        static decimal[] LoadTonnage(int companyId, int year, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
GROUP BY i.FiscalMonth"
                : @"
SELECT l.Ay, SUM(l.Kg) AS Amt
FROM (
    SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.Quantity, 0) AS Kg, i.BudgetId,
           ISNULL(i.ServiceCardId, 0) AS ServiceCardId,
           CASE WHEN ISNULL(i.CurrentAccountId, 0) <> 0 THEN 1 ELSE 0 END AS HasAccount
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
) l
LEFT JOIN (
    SELECT DISTINCT c.BudgetId, ISNULL(c.ServiceCardId, 0) AS ServiceCardId
    FROM Erp_BudgetItem c WITH (NOLOCK)
    INNER JOIN Erp_Budget hb WITH (NOLOCK) ON hb.RecId = c.BudgetId
    WHERE hb.CompanyId = @C AND hb.BudgetType = @T
      AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0
      AND ISNULL(c.CurrentAccountId, 0) <> 0
) k ON k.BudgetId = l.BudgetId AND k.ServiceCardId = l.ServiceCardId
WHERE l.HasAccount = 1 OR k.BudgetId IS NULL
GROUP BY l.Ay";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualTon" : "CoverFieldBudgetTon", sql,
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Amt"]);
            }
            return months;
        }

        static decimal[] LoadRate(int companyId, int year, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, ISNULL(i.ForexRate, 0) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'"
                : @"
SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.ForexRate, 0) AS Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualRate" : "CoverFieldBudgetRate", sql,
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.ForexBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                decimal value = BudgetDb.Dec(row["Amt"]);
                if (month >= 1 && month <= 12 && value != 0m)
                    months[month] = value;
            }
            return months;
        }

        static void Fill(Dictionary<string, decimal>[] bags, string name, string sql, Dictionary<string, object> args)
        {
            DataTable table = BudgetDb.Query(name, sql, args);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (month < 1 || month > 12 || code.Length == 0)
                    continue;
                decimal current;
                bags[month].TryGetValue(code, out current);
                bags[month][code] = current + BudgetDb.Dec(row["Amt"]);
            }
        }

        static Dictionary<string, object> Args(int companyId, int year, int budgetType)
        {
            Dictionary<string, object> args = BudgetDb.Args(
                "C", companyId,
                "Y", year,
                "K", BudgetManagementConsts.CanteenProjectCode,
                "Kp", BudgetManagementConsts.CanteenProjectCode + "%");
            if (budgetType > 0)
                args["T"] = budgetType;
            return args;
        }

        static Dictionary<string, decimal>[] Bags()
        {
            Dictionary<string, decimal>[] bags = new Dictionary<string, decimal>[13];
            for (int month = 1; month <= 12; month++)
                bags[month] = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            return bags;
        }

        static DataTable Grid()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("Kod", typeof(string));
            table.Columns.Add("Kalem", typeof(string));
            for (int month = 1; month <= 12; month++)
                table.Columns.Add("M" + month.ToString(CultureInfo.InvariantCulture), typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            BudgetGridTone.Ensure(table);
            return table;
        }

        static string ValueKind(CoverRowXml.Row line)
        {
            if (line == null)
                return "";
            if (Same(line.Section, BudgetReportSections.Tonaj))
                return "Qty";
            if (Same(line.Section, BudgetReportSections.Kur))
                return "Rate";
            return "";
        }

        static string NumberFormat(string kind)
        {
            if (kind == "Qty")
                return BudgetGridTone.Qty;
            if (kind == "Rate")
                return BudgetGridTone.Rate;
            return BudgetGridTone.Money;
        }

        static bool Quiet(Dictionary<string, decimal>[] bags)
        {
            if (bags == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (bags[month] != null && bags[month].Count > 0)
                    return false;
            }
            return true;
        }

        static bool Quiet(decimal[] values)
        {
            if (values == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (values[month] != 0m)
                    return false;
            }
            return true;
        }

        static decimal SumMonths(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }

        static decimal Average(decimal[] months)
        {
            decimal total = 0m;
            int count = 0;
            for (int month = 1; month <= 12; month++)
            {
                if (months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static bool IsFormula(CoverRowXml.Row line)
        {
            return line != null && Same(line.Kind, BudgetReportLineKinds.Formula);
        }

        static bool Same(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        sealed class Slot
        {
            public CoverRowXml.Row Line;
            public CoverLine Value;
        }
    }
}
