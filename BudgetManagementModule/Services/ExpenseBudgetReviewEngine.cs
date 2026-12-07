using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gider bütçesinin dört alt raporu. Aynı okumayı paylaşır. Seçenek ve rapor kutusu fişi yeniden okumaz.
    /// </summary>
    public static class ExpenseBudgetReviewEngine
    {
        public const string Menu = "Gider Bütçe Raporu";
        public const string ShapeGroup = "a) Ana grup";
        public const string ShapeCost = "b) Masraf yeri";
        public const string ShapeProject = "c) Proje";
        public const string ShapeAccount = "d) Gider hesap";
        public const string Cafeteria = BudgetManagementConsts.CanteenProjectCode;

        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        const string Dash = "—";

        public enum Level
        {
            Cost,
            Project,
            Account,
            Group
        }

        public sealed class Fact
        {
            public string ProjectCode = string.Empty;
            public string ProjectName = string.Empty;
            public int ProjectId;
            public string CostCode = string.Empty;
            public string CostName = string.Empty;
            public int CostId;
            public string AccountCode = string.Empty;
            public string AccountName = string.Empty;
            public int AccountId;
            public string GroupCode = string.Empty;
            public string GroupName = string.Empty;
            public int GroupId;
            public string FisNo = string.Empty;
            public DateTime Tarih;
            public int Month;
            public decimal Budget;
            public decimal Actual;
            public string ProjectText => Label(ProjectCode, ProjectName);
            public string CostText => Label(CostCode, CostName);
            public string AccountText => Label(AccountCode, AccountName);
            public string GroupText => Label(GroupCode, GroupName);
        }

        public sealed class Options
        {
            public Level Level = Level.Group;
            public bool Beside = true;
            public bool HideZeroBudget;
            public bool HideZeroActual;
            public bool HideIdle;
            public bool HideZeroBalance;
            public bool AnaGrup = true;
            public bool MasrafYeri = true;
            public string Period = "Yıllık";
            public readonly bool[] MonthOn = new bool[13];
            public string TabKey = string.Empty;
        }

        public sealed class Tab
        {
            public string Key { get; set; } = string.Empty;
            public string Header { get; set; } = string.Empty;
            public string ToolTip { get; set; } = string.Empty;
            public bool IsTotal { get; set; }
        }

        public sealed class Page
        {
            public DataTable Body;
            public DataTable Foot;
            public string Status = string.Empty;
            public string Info = string.Empty;
        }

        public static List<Fact> Load(int companyId, int year)
        {
            string budgetSql = @"
SELECT ISNULL(b.BudgetNo, N'') AS FisNo,
       ISNULL(p.ProjectCode, N'') AS ProjectCode, ISNULL(p.ProjectName, N'') AS ProjectName, ISNULL(i.ProjectId, 0) AS ProjectId,
       ISNULL(c.CostCenterCode, N'') AS CostCode, ISNULL(c.CostCenterName, N'') AS CostName, ISNULL(i.CostCenterId, 0) AS CostId,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(COALESCE(i.ItemId, i.AccountId), 0) AS AccountId,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode, ISNULL(g.BudgetGroupName, N'') AS GroupName, ISNULL(g.RecId, 0) AS GroupId,
       MONTH(i.StartDate) AS Mon, ISNULL(i.Amount, 0) AS Amount, i.StartDate AS Tarih
FROM dbo.Erp_Budget AS b WITH (NOLOCK)
INNER JOIN dbo.Erp_BudgetItem AS i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = COALESCE(i.ItemId, i.AccountId)
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK) ON p.RecId = i.ProjectId
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId
  AND b.BudgetType = 2
  AND i.StartDate >= @YearStart AND i.StartDate < @YearEnd
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'";

            List<Fact> list = new List<Fact>();
            Dictionary<string, Fact> first = new Dictionary<string, Fact>(StringComparer.Ordinal);
            foreach (DataRow row in BudgetDb.Query("ExpenseBudgetReview", budgetSql, YearArgs(companyId, year)).Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                Fact fact = new Fact
                {
                    FisNo = BudgetDb.Str(row["FisNo"]).Trim(),
                    ProjectCode = BudgetDb.Str(row["ProjectCode"]).Trim(),
                    ProjectName = BudgetDb.Str(row["ProjectName"]).Trim(),
                    ProjectId = BudgetDb.Int(row["ProjectId"]),
                    CostCode = BudgetDb.Str(row["CostCode"]).Trim(),
                    CostName = BudgetDb.Str(row["CostName"]).Trim(),
                    CostId = BudgetDb.Int(row["CostId"]),
                    AccountCode = BudgetDb.Str(row["AccountCode"]).Trim(),
                    AccountName = BudgetDb.Str(row["AccountName"]).Trim(),
                    AccountId = BudgetDb.Int(row["AccountId"]),
                    GroupCode = BudgetDb.Str(row["GroupCode"]).Trim(),
                    GroupName = BudgetDb.Str(row["GroupName"]).Trim(),
                    GroupId = BudgetDb.Int(row["GroupId"]),
                    Tarih = row["Tarih"] == DBNull.Value ? default : Convert.ToDateTime(row["Tarih"]),
                    Month = month,
                    Budget = BudgetDb.Dec(row["Amount"])
                };
                list.Add(fact);
                string key = fact.Month + "|" + fact.AccountId + "|" + fact.CostId + "|" + fact.ProjectId;
                if (!first.ContainsKey(key))
                    first[key] = fact;
            }

            string actualSql = @"
SELECT MONTH(gli.ReceiptDate) AS Mon, gli.AccountId AS AccountId,
       ISNULL(gli.CostCenterId, 0) AS CostId, ISNULL(gli.ProjectId, 0) AS ProjectId,
       SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) AS Amount
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
WHERE gl.CompanyId = @CompanyId
  AND gli.ReceiptDate >= @YearStart AND gli.ReceiptDate < @YearEnd
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
GROUP BY MONTH(gli.ReceiptDate), gli.AccountId, ISNULL(gli.CostCenterId, 0), ISNULL(gli.ProjectId, 0)";
            foreach (DataRow row in BudgetDb.Query("GiderFiili", actualSql, YearArgs(companyId, year)).Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                string key = month + "|" + BudgetDb.Int(row["AccountId"]) + "|" + BudgetDb.Int(row["CostId"]) + "|" + BudgetDb.Int(row["ProjectId"]);
                if (first.TryGetValue(key, out Fact fact))
                    fact.Actual += BudgetDb.Dec(row["Amount"]);
            }
            return list;
        }

        public static List<Tab> Tabs(IReadOnlyList<Fact> facts, Options options)
        {
            int[] window = Window(options);
            List<Tab> tabs = new List<Tab>();
            bool projectShape = options.Level == Level.Project;
            tabs.Add(new Tab
            {
                Key = string.Empty,
                Header = projectShape ? "Tümü" : "Toplam",
                ToolTip = projectShape ? "Tümü" : Cafeteria + " Yemekhane hesaplanmaz",
                IsTotal = true
            });
            if (window.Length == 0)
                return tabs;

            foreach (IGrouping<string, Fact> group in facts
                .Where(fact => window.Contains(fact.Month))
                .GroupBy(fact => fact.ProjectCode ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                decimal budget = group.Sum(fact => fact.Budget);
                decimal actual = group.Sum(fact => fact.Actual);
                if (!Keep(options, budget, actual))
                    continue;
                Fact sample = group.First();
                string code = sample.ProjectCode;
                string name = sample.ProjectName;
                tabs.Add(new Tab
                {
                    Key = code,
                    Header = code.Length == 0 ? (name.Length == 0 ? Dash : name) : (name.Length == 0 ? code : code + " " + name),
                    ToolTip = code.Length == 0 ? (name.Length == 0 ? Dash : name) : (name.Length == 0 ? code : code + " " + name)
                });
            }
            return tabs;
        }

        public static Page Build(IReadOnlyList<Fact> facts, Options options, Tab tab)
        {
            Page page = new Page { Body = Table(), Foot = Table() };
            int[] window = Window(options);
            int[] columns = ColumnMonths(options);
            string pageName = tab == null ? "Toplam" : tab.Header;
            if (window.Length == 0)
            {
                page.Info = "Ay seçilmedi";
                page.Status = options.Period + " · " + pageName + " · 0 satır";
                return page;
            }

            bool total = tab == null || tab.IsTotal;
            IEnumerable<Fact> scope = facts.Where(fact => window.Contains(fact.Month));
            if (total)
                scope = scope.Where(fact => !IsCafeteria(fact.ProjectCode));
            else
                scope = scope.Where(fact => string.Equals(fact.ProjectCode, tab.Key, StringComparison.OrdinalIgnoreCase));

            bool projectDetail = options.Level == Level.Project && !total;
            List<Bucket> buckets = Buckets(scope.ToList(), options, projectDetail);
            bool yearly = IsYearly(options);
            bool beside = options.Beside;
            if (options.Level == Level.Account && options.AnaGrup && yearly)
                WriteYearlyAccounts(page.Body, buckets, options, columns, beside);
            else if (!beside && !yearly)
                WriteMonthRows(page.Body, buckets, columns, options, projectDetail);
            else
                WritePivot(page.Body, buckets, columns, beside && !yearly, options, projectDetail);

            WriteFoot(page.Foot, buckets, columns, beside && !yearly, options, projectDetail);
            Stamp(page.Body);
            page.Status = options.Period + " · " + pageName + " · " + page.Body.Rows.Count.ToString("N0", Tr) + " satır";
            page.Info = total && options.Level != Level.Project ? Cafeteria + " Yemekhane hesaplanmaz" : string.Empty;
            return page;
        }

        sealed class Bucket
        {
            public Fact Sample;
            public string Key = string.Empty;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
            public decimal BudgetSum;
            public decimal ActualSum;
        }

        static List<Bucket> Buckets(List<Fact> facts, Options options, bool projectDetail)
        {
            Dictionary<string, Bucket> map = new Dictionary<string, Bucket>(StringComparer.OrdinalIgnoreCase);
            foreach (Fact fact in facts)
            {
                string key = KeyOf(fact, options, projectDetail);
                if (!map.TryGetValue(key, out Bucket bucket))
                {
                    bucket = new Bucket { Sample = fact, Key = key };
                    map[key] = bucket;
                }
                bucket.Budget[fact.Month] += fact.Budget;
                bucket.Actual[fact.Month] += fact.Actual;
            }
            List<Bucket> list = new List<Bucket>();
            foreach (Bucket bucket in map.Values)
            {
                for (int m = 1; m <= 12; m++)
                {
                    bucket.BudgetSum += bucket.Budget[m];
                    bucket.ActualSum += bucket.Actual[m];
                }
                if (Keep(options, bucket.BudgetSum, bucket.ActualSum))
                    list.Add(bucket);
            }
            return list.OrderBy(item => SortOf(item, options, projectDetail), StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void WritePivot(DataTable body, List<Bucket> buckets, int[] columns, bool monthCells, Options options, bool projectDetail)
        {
            foreach (Bucket bucket in buckets)
            {
                DataRow row = FillIdentity(body, bucket, options, projectDetail, false, string.Empty);
                if (monthCells)
                {
                    foreach (int month in columns)
                        FillMonth(row, month, bucket.Budget[month], bucket.Actual[month], true);
                }
                FillTotal(row, bucket.BudgetSum, bucket.ActualSum);
                body.Rows.Add(row);
                if (!options.Beside && bucket.ActualSum != 0m)
                    body.Rows.Add(Reel(body, row, bucket, columns, false));
            }
        }

        static void WriteMonthRows(DataTable body, List<Bucket> buckets, int[] columns, Options options, bool projectDetail)
        {
            HashSet<int> shown = new HashSet<int>(columns);
            foreach (Bucket bucket in buckets)
            {
                for (int month = 1; month <= 12; month++)
                {
                    if (!shown.Contains(month))
                        continue;
                    if (bucket.Budget[month] == 0m && bucket.Actual[month] == 0m)
                        continue;
                    DataRow row = FillIdentity(body, bucket, options, projectDetail, true, MonthName(month));
                    FillTotal(row, bucket.Budget[month], bucket.Actual[month]);
                    row["Look"] = Tone(bucket.BudgetSum, bucket.ActualSum);
                    body.Rows.Add(row);
                    if (bucket.Actual[month] != 0m)
                        body.Rows.Add(Reel(body, row, bucket, new[] { month }, true));
                }
            }
        }

        static void WriteYearlyAccounts(DataTable body, List<Bucket> buckets, Options options, int[] columns, bool beside)
        {
            foreach (IGrouping<string, Bucket> group in buckets.GroupBy(bucket => Mark(bucket.Sample.GroupText), StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(item => item.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                decimal budget = group.Sum(item => item.BudgetSum);
                decimal actual = group.Sum(item => item.ActualSum);
                DataRow head = body.NewRow();
                head["Look"] = "Group";
                head["Section"] = ReportSectionPaint.Classify(group.First().Sample.GroupCode, "Group", group.Key, null) ?? "GD_SATIR";
                head["Group"] = group.Key;
                FillTotal(head, budget, actual);
                CopyIds(head, group.First().Sample);
                body.Rows.Add(head);
                foreach (Bucket bucket in group.OrderBy(item => item.Sample.CostText, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Sample.AccountText, StringComparer.CurrentCultureIgnoreCase))
                {
                    DataRow row = FillIdentity(body, bucket, options, false, false, string.Empty);
                    row["Group"] = string.Empty;
                    if (beside)
                    {
                        foreach (int month in columns)
                            FillMonth(row, month, bucket.Budget[month], bucket.Actual[month], true);
                    }
                    FillTotal(row, bucket.BudgetSum, bucket.ActualSum);
                    body.Rows.Add(row);
                    if (!beside && bucket.ActualSum != 0m)
                        body.Rows.Add(Reel(body, row, bucket, columns, false));
                }
            }
        }

        static void WriteFoot(DataTable foot, List<Bucket> buckets, int[] columns, bool monthCells, Options options, bool projectDetail)
        {
            decimal budget = buckets.Sum(item => item.BudgetSum);
            decimal actual = buckets.Sum(item => item.ActualSum);
            DataRow row = foot.NewRow();
            row["Look"] = "Grand";
            row["Section"] = "GIDER_TOPLAM";
            string caption = options.Level == Level.Project && !projectDetail ? "Tüm projeler" : "Toplam";
            if (options.Level == Level.Account)
            {
                if (options.AnaGrup)
                    row["Group"] = caption;
                else if (options.MasrafYeri)
                    row["Cost"] = caption;
                else
                    row["Account"] = caption;
            }
            else
                row["Label"] = caption;
            decimal[] budgetMonths = new decimal[13];
            decimal[] actualMonths = new decimal[13];
            foreach (Bucket bucket in buckets)
            {
                for (int m = 1; m <= 12; m++)
                {
                    budgetMonths[m] += bucket.Budget[m];
                    actualMonths[m] += bucket.Actual[m];
                }
            }
            if (monthCells)
            {
                foreach (int month in columns)
                    FillMonth(row, month, budgetMonths[month], actualMonths[month], true);
            }
            FillTotal(row, budget, actual);
            foot.Rows.Add(row);
        }

        static DataRow FillIdentity(DataTable table, Bucket bucket, Options options, bool projectDetail, bool monthRow, string ay)
        {
            DataRow row = table.NewRow();
            Fact fact = bucket.Sample;
            row["Look"] = Tone(bucket.BudgetSum, bucket.ActualSum);
            row["Section"] = ReportSectionPaint.Classify(
                string.IsNullOrEmpty(fact.AccountCode) ? "C:" + fact.CostCode : "A:" + fact.AccountCode,
                "Detail", fact.AccountName, null) ?? string.Empty;
            row["Group"] = Mark(fact.GroupText);
            row["Cost"] = Mark(fact.CostText);
            row["Project"] = Mark(fact.ProjectText);
            row["Account"] = Mark(fact.AccountText);
            row["Label"] = Identity(fact, options, projectDetail);
            if (monthRow)
            {
                row["Fis"] = fact.FisNo;
                row["Tarih"] = fact.Tarih == default ? string.Empty : fact.Tarih.ToString("dd.MM.yyyy");
                row["Ay"] = ay;
            }
            CopyIds(row, fact);
            return row;
        }

        static DataRow Reel(DataTable table, DataRow source, Bucket bucket, int[] months, bool oneMonth)
        {
            DataRow row = table.NewRow();
            row["Look"] = "Actual";
            row["Label"] = "Fiili";
            if (oneMonth)
            {
                int month = months.Length == 0 ? 0 : months[0];
                if (month >= 1)
                    row["TB"] = bucket.Actual[month];
            }
            else
            {
                foreach (int month in months)
                    row["M" + month] = bucket.Actual[month];
                row["TF"] = bucket.ActualSum;
            }
            row["AccountId"] = source["AccountId"];
            row["ProjectId"] = source["ProjectId"];
            row["CostId"] = source["CostId"];
            row["GroupId"] = source["GroupId"];
            return row;
        }

        static string Identity(Fact fact, Options options, bool projectDetail)
        {
            switch (options.Level)
            {
                case Level.Cost:
                    return Mark(fact.CostText);
                case Level.Project:
                    return projectDetail ? Mark(fact.AccountText) : Mark(fact.ProjectText);
                case Level.Group:
                    return Mark(fact.GroupText);
                default:
                    return Mark(fact.AccountText);
            }
        }

        static string KeyOf(Fact fact, Options options, bool projectDetail)
        {
            switch (options.Level)
            {
                case Level.Cost:
                    return Mark(fact.CostText);
                case Level.Project:
                    return projectDetail ? Mark(fact.AccountText) : (fact.ProjectCode ?? string.Empty);
                case Level.Group:
                    return Mark(fact.GroupText);
                default:
                    List<string> parts = new List<string>();
                    if (options.AnaGrup)
                        parts.Add(fact.GroupText ?? string.Empty);
                    if (options.MasrafYeri)
                        parts.Add(fact.CostText ?? string.Empty);
                    parts.Add(fact.AccountText ?? string.Empty);
                    return string.Join("|", parts);
            }
        }

        static string SortOf(Bucket bucket, Options options, bool projectDetail)
        {
            if (options.Level == Level.Account && !options.AnaGrup)
                return bucket.Sample.CostText + " " + bucket.Sample.AccountText;
            if (options.Level == Level.Project && !projectDetail)
                return bucket.Sample.ProjectCode + " " + bucket.Sample.ProjectName;
            return Identity(bucket.Sample, options, projectDetail);
        }

        static void CopyIds(DataRow row, Fact fact)
        {
            row["AccountId"] = fact.AccountId;
            row["ProjectId"] = fact.ProjectId;
            row["CostId"] = fact.CostId;
            row["GroupId"] = fact.GroupId;
        }

        static void FillMonth(DataRow row, int month, decimal budget, decimal actual, bool quartet)
        {
            row["M" + month] = budget;
            if (!quartet)
                return;
            row["A" + month] = actual;
            row["D" + month] = (actual - budget).ToString("N2", Tr);
            row["P" + month] = Rate(budget, actual);
        }

        static void FillTotal(DataRow row, decimal budget, decimal actual)
        {
            row["TB"] = budget;
            row["TF"] = actual;
            row["TD"] = (actual - budget).ToString("N2", Tr);
            row["TO"] = Rate(budget, actual);
        }

        static void Stamp(DataTable body)
        {
            int no = 1;
            foreach (DataRow row in body.Rows)
                row["Seq"] = (no++).ToString(CultureInfo.InvariantCulture);
        }

        public static bool IsYearly(Options options)
        {
            return BudgetMonthWindow.IsYearly(options.Period);
        }

        public static int[] ColumnMonths(Options options)
        {
            return BudgetMonthWindow.Columns(options.Period, BudgetMonthWindow.FromFlags(options.MonthOn));
        }

        public static int[] Window(Options options)
        {
            return BudgetMonthWindow.Total(options.Period, BudgetMonthWindow.FromFlags(options.MonthOn));
        }

        public static string MonthName(int month)
        {
            string[] names = { "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık" };
            return month >= 1 && month <= 12 ? names[month] : string.Empty;
        }

        static bool Keep(Options options, decimal budget, decimal actual)
        {
            if ((options.HideIdle || options.HideZeroBalance) && budget == 0m && actual == 0m)
                return false;
            if (options.HideZeroBudget && budget == 0m)
                return false;
            if (options.HideZeroActual && actual == 0m)
                return false;
            return true;
        }

        static bool IsCafeteria(string code)
        {
            return string.Equals((code ?? string.Empty).Trim(), Cafeteria, StringComparison.OrdinalIgnoreCase);
        }

        static string Label(string code, string name)
        {
            code = (code ?? string.Empty).Trim();
            name = (name ?? string.Empty).Trim();
            if (code.Length == 0)
                return name;
            if (name.Length == 0)
                return code;
            return code + "  " + name;
        }

        static string Mark(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? Dash : value.Trim();
        }

        static string Rate(decimal budget, decimal actual)
        {
            if (budget == 0m)
                return 0m.ToString("P1", Tr);
            return ((actual - budget) / budget).ToString("P1", Tr);
        }

        static string Tone(decimal budget, decimal actual)
        {
            if (budget == 0m && actual == 0m)
                return "Zero";
            if (budget == 0m)
                return "Unbudgeted";
            if (actual > budget)
                return "Over";
            if (actual < budget)
                return "Under";
            return "Equal";
        }

        public static DataTable Table()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Seq", typeof(string));
            table.Columns.Add("Look", typeof(string));
            table.Columns.Add("Section", typeof(string));
            table.Columns.Add("Label", typeof(string));
            table.Columns.Add("Group", typeof(string));
            table.Columns.Add("Cost", typeof(string));
            table.Columns.Add("Project", typeof(string));
            table.Columns.Add("Account", typeof(string));
            table.Columns.Add("Fis", typeof(string));
            table.Columns.Add("Tarih", typeof(string));
            table.Columns.Add("Ay", typeof(string));
            for (int m = 1; m <= 12; m++)
            {
                table.Columns.Add("M" + m, typeof(decimal));
                table.Columns.Add("A" + m, typeof(decimal));
                table.Columns.Add("D" + m, typeof(string));
                table.Columns.Add("P" + m, typeof(string));
            }
            table.Columns.Add("TB", typeof(decimal));
            table.Columns.Add("TF", typeof(decimal));
            table.Columns.Add("TD", typeof(string));
            table.Columns.Add("TO", typeof(string));
            table.Columns.Add("AccountId", typeof(int));
            table.Columns.Add("ProjectId", typeof(int));
            table.Columns.Add("CostId", typeof(int));
            table.Columns.Add("GroupId", typeof(int));
            return table;
        }

        static Dictionary<string, object> YearArgs(int companyId, int year)
        {
            return BudgetDb.Args(
                "CompanyId", companyId,
                "YearStart", new DateTime(year, 1, 1),
                "YearEnd", new DateTime(year + 1, 1, 1));
        }
    }
}
