using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public enum PlaceActualTabKind
    {
        Group03,
        AntYonetim,
        AntHizmet740,
        AntSatis,
        Project,
        NoProject
    }

    public sealed class PlaceActualTab
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public PlaceActualTabKind Kind { get; set; }
        public HashSet<int> ProjectIds { get; set; }
        public bool OnlyNoProject { get; set; }
    }

    public sealed class PlaceActualRow
    {
        public string Kind { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public bool IsBold { get; set; }
        public readonly decimal?[] Months = new decimal?[13];
        public decimal Total { get; set; }
    }

    public sealed class PlaceActualSnapshot
    {
        public int Year;
        public int Month;
        public List<PlaceActualTab> Tabs = new List<PlaceActualTab>();
        public Dictionary<string, List<PlaceActualRow>> RowsByTab = new Dictionary<string, List<PlaceActualRow>>(StringComparer.Ordinal);
        public string StatusNote;
    }

    /// <summary>
    /// Gider Yerleri Bazında Genel Giderler Tablosu (Fiili). Yalnız yevmiye borç−alacak; bütçe yok.
    /// </summary>
    public static class PlaceActualService
    {
        public const string ReportTitle = "Gider Yerleri Bazında Genel Giderler Tablosu (Fiili)";
        public const string TabGroup03 = "03 GRUP";

        static readonly HashSet<string> ExpensePrefixes = new HashSet<string>(StringComparer.Ordinal)
        {
            "710", "720", "730", "740", "750", "760", "770", "780", "790"
        };

        static readonly string[] AntYonetimCodes = { "6100", "6900" };
        static readonly string[] AntHizmetCodes = { "6200", "6300", "6400", "6500", "6600" };
        static readonly string[] AntSatisCodes = { "6700" };

        public static PlaceActualSnapshot Getir(int companyId, int year, int month)
        {
            PlaceActualSnapshot snap = new PlaceActualSnapshot { Year = year, Month = month };
            if (companyId <= 0)
            {
                snap.StatusNote = "Şirket seçili değil.";
                return snap;
            }
            if (month < 1 || month > 12)
            {
                snap.StatusNote = "Ay seçilmedi.";
                return snap;
            }

            DateTime start = new DateTime(year, 1, 1);
            DateTime end = new DateTime(year + 1, 1, 1);
            List<FactLine> facts = ReadFacts(companyId, start, end);
            Dictionary<int, ProjectInfo> projects = ReadProjects(companyId);

            snap.Tabs = BuildTabs(facts, projects, month);
            foreach (PlaceActualTab tab in snap.Tabs)
                snap.RowsByTab[tab.Key] = BuildRows(facts, tab, month);

            snap.StatusNote = string.Format(CultureInfo.GetCultureInfo("tr-TR"),
                "{0} yılı, seçilen ay {1}. Fiili borç − alacak. {2} sekme.",
                year, BudgetManagementConsts.MonthName(month), snap.Tabs.Count);
            return snap;
        }

        public static DataTable ToTable(IList<PlaceActualRow> rows, int year, int month)
        {
            DataTable table = new DataTable("PlaceActual");
            table.Columns.Add("Kind", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("IsBold", typeof(bool));
            for (int m = 1; m <= 12; m++)
                table.Columns.Add("M" + m.ToString("00", CultureInfo.InvariantCulture), typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            table.ExtendedProperties["Year"] = year;
            table.ExtendedProperties["Month"] = month;

            if (rows == null)
                return table;

            foreach (PlaceActualRow row in rows)
            {
                DataRow dr = table.NewRow();
                dr["Kind"] = row.Kind ?? string.Empty;
                dr["Code"] = row.Code ?? string.Empty;
                dr["Name"] = row.Name ?? string.Empty;
                dr["IsBold"] = row.IsBold;
                for (int m = 1; m <= month; m++)
                {
                    decimal? v = row.Months[m];
                    if (v.HasValue && v.Value != 0m)
                        dr["M" + m.ToString("00", CultureInfo.InvariantCulture)] = v.Value;
                    else
                        dr["M" + m.ToString("00", CultureInfo.InvariantCulture)] = DBNull.Value;
                }
                for (int m = month + 1; m <= 12; m++)
                    dr["M" + m.ToString("00", CultureInfo.InvariantCulture)] = DBNull.Value;
                if (row.Total != 0m)
                    dr["Total"] = row.Total;
                else
                    dr["Total"] = DBNull.Value;
                table.Rows.Add(dr);
            }
            return table;
        }

        static List<PlaceActualRow> BuildRows(List<FactLine> facts, PlaceActualTab tab, int month)
        {
            List<FactLine> filtered = facts.Where(f => MatchesTab(f, tab) && f.Month >= 1 && f.Month <= month).ToList();

            var details = filtered
                .GroupBy(f => DetailKey(f))
                .Select(g =>
                {
                    FactLine first = g.First();
                    PlaceActualRow row = new PlaceActualRow
                    {
                        Kind = "Detail",
                        Code = ItemCode(first),
                        Name = ItemName(first),
                        IsBold = false
                    };
                    foreach (FactLine f in g)
                        row.Months[f.Month] = (row.Months[f.Month] ?? 0m) + f.Amount;
                    for (int m = 1; m <= month; m++)
                        if (row.Months[m].HasValue)
                            row.Total += row.Months[m].Value;
                    return new
                    {
                        Row = row,
                        GroupId = first.GroupId,
                        GroupCode = first.GroupCode,
                        GroupName = string.IsNullOrWhiteSpace(first.GroupName) ? "Grupsuz" : first.GroupName.Trim(),
                        Order = first.ExpenseOrderNo ?? int.MaxValue
                    };
                })
                .Where(x => x.Row.Total != 0m || x.Row.Months.Any(v => v.HasValue && v.Value != 0m))
                .ToList();

            var groups = details
                .GroupBy(d => d.GroupId + "|" + d.GroupCode + "|" + d.GroupName)
                .Select(g =>
                {
                    var first = g.First();
                    return new
                    {
                        first.GroupCode,
                        first.GroupName,
                        first.Order,
                        Items = g.Select(x => x.Row).OrderBy(r => CodeSort(r.Code)).ThenBy(r => r.Code, StringComparer.OrdinalIgnoreCase).ToList()
                    };
                })
                .OrderBy(g => g.Order)
                .ThenBy(g => CodeSort(g.GroupCode))
                .ThenBy(g => g.GroupCode, StringComparer.OrdinalIgnoreCase)
                .ToList();

            List<PlaceActualRow> result = new List<PlaceActualRow>();
            PlaceActualRow total = new PlaceActualRow
            {
                Kind = "Total",
                Code = string.Empty,
                Name = "GİDERLER TOPLAMI",
                IsBold = true
            };

            foreach (var group in groups)
            {
                PlaceActualRow groupRow = new PlaceActualRow
                {
                    Kind = "Group",
                    Code = group.GroupCode,
                    Name = group.GroupName,
                    IsBold = true
                };
                foreach (PlaceActualRow item in group.Items)
                {
                    for (int m = 1; m <= month; m++)
                    {
                        if (!item.Months[m].HasValue)
                            continue;
                        groupRow.Months[m] = (groupRow.Months[m] ?? 0m) + item.Months[m].Value;
                        total.Months[m] = (total.Months[m] ?? 0m) + item.Months[m].Value;
                    }
                    groupRow.Total += item.Total;
                    total.Total += item.Total;
                }
                result.Add(groupRow);
                result.AddRange(group.Items);
            }

            result.Insert(0, total);
            return result;
        }

        static bool MatchesTab(FactLine f, PlaceActualTab tab)
        {
            switch (tab.Kind)
            {
                case PlaceActualTabKind.Group03:
                    if (f.ProjectId == 0)
                        return IsExpensePrefix(f.AccountCode);
                    return true;
                case PlaceActualTabKind.NoProject:
                    return f.ProjectId == 0 && IsExpensePrefix(f.AccountCode);
                case PlaceActualTabKind.AntYonetim:
                case PlaceActualTabKind.AntHizmet740:
                case PlaceActualTabKind.AntSatis:
                case PlaceActualTabKind.Project:
                    return tab.ProjectIds != null && tab.ProjectIds.Contains(f.ProjectId);
                default:
                    return false;
            }
        }

        static List<PlaceActualTab> BuildTabs(List<FactLine> facts, Dictionary<int, ProjectInfo> projects, int month)
        {
            List<PlaceActualTab> tabs = new List<PlaceActualTab>
            {
                new PlaceActualTab { Key = "03grup", Title = TabGroup03, Kind = PlaceActualTabKind.Group03 },
                AntTab("ant-yonetim", "ANT-YÖNETİM", PlaceActualTabKind.AntYonetim, AntYonetimCodes, projects),
                AntTab("ant-hizmet-740", "ANT-HİZMET 740", PlaceActualTabKind.AntHizmet740, AntHizmetCodes, projects),
                AntTab("ant-satis", "ANT-SATIŞ", PlaceActualTabKind.AntSatis, AntSatisCodes, projects)
            };

            HashSet<int> withBalance = new HashSet<int>();
            foreach (FactLine f in facts)
            {
                if (f.ProjectId <= 0 || f.Month < 1 || f.Month > month || f.Amount == 0m)
                    continue;
                withBalance.Add(f.ProjectId);
            }

            CultureInfo tr = CultureInfo.GetCultureInfo("tr-TR");
            foreach (int id in withBalance
                .OrderBy(id => projects.TryGetValue(id, out ProjectInfo p) ? p.Name : string.Empty, StringComparer.Create(tr, false))
                .ThenBy(id => projects.TryGetValue(id, out ProjectInfo p) ? p.Code : id.ToString(CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase))
            {
                ProjectInfo info = projects.TryGetValue(id, out ProjectInfo p)
                    ? p
                    : new ProjectInfo { Id = id, Code = id.ToString(CultureInfo.InvariantCulture), Name = string.Empty };
                tabs.Add(new PlaceActualTab
                {
                    Key = "p:" + id.ToString(CultureInfo.InvariantCulture),
                    Title = TabLabel(info),
                    Kind = PlaceActualTabKind.Project,
                    ProjectIds = new HashSet<int> { id }
                });
            }

            bool hasNoProject = facts.Any(f => f.ProjectId == 0 && f.Month >= 1 && f.Month <= month && f.Amount != 0m && IsExpensePrefix(f.AccountCode));
            if (hasNoProject)
            {
                tabs.Add(new PlaceActualTab
                {
                    Key = "noproject",
                    Title = "Projesiz",
                    Kind = PlaceActualTabKind.NoProject,
                    OnlyNoProject = true
                });
            }
            return tabs;
        }

        static PlaceActualTab AntTab(string key, string title, PlaceActualTabKind kind, string[] codes, Dictionary<int, ProjectInfo> projects)
        {
            HashSet<int> ids = new HashSet<int>();
            HashSet<string> codeSet = new HashSet<string>(codes, StringComparer.OrdinalIgnoreCase);
            foreach (ProjectInfo p in projects.Values)
            {
                if (codeSet.Contains(p.Code))
                    ids.Add(p.Id);
            }
            return new PlaceActualTab { Key = key, Title = title, Kind = kind, ProjectIds = ids };
        }

        static string TabLabel(ProjectInfo info)
        {
            if (string.IsNullOrWhiteSpace(info.Name) || string.Equals(info.Code, info.Name, StringComparison.OrdinalIgnoreCase))
                return info.Code;
            return info.Code + " · " + info.Name;
        }

        static string DetailKey(FactLine f)
        {
            return f.GroupId + "|" + f.GroupCode + "|" + f.CostCenterCode + "|" + f.AccountCode;
        }

        static string ItemCode(FactLine f)
        {
            return string.IsNullOrWhiteSpace(f.CostCenterCode) ? f.AccountCode : f.CostCenterCode;
        }

        static string ItemName(FactLine f)
        {
            string cc = (f.CostCenterName ?? string.Empty).Trim();
            string ac = (f.AccountName ?? string.Empty).Trim();
            if (cc.Length > 0 && ac.Length > 0 && !string.Equals(cc, ac, StringComparison.OrdinalIgnoreCase))
                return cc + " — " + ac;
            if (cc.Length > 0)
                return cc;
            return ac;
        }

        public static bool IsExpensePrefix(string accountCode)
        {
            return ExpensePrefixes.Contains(AccountPrefix3(accountCode));
        }

        public static string AccountPrefix3(string code)
        {
            code = (code ?? string.Empty).Trim();
            if (code.Length == 0)
                return string.Empty;
            string first = code.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[0];
            string digits = new string(first.Where(char.IsDigit).ToArray());
            if (digits.Length >= 3)
                return digits.Substring(0, 3);
            return first.Length >= 3 ? first.Substring(0, 3) : first;
        }

        static long CodeSort(string code)
        {
            string digits = new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
            return long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : long.MaxValue;
        }

        static List<FactLine> ReadFacts(int companyId, DateTime start, DateTime end)
        {
            const string sql = @"
SELECT MONTH(gli.ReceiptDate) AS Mon,
       ISNULL(gli.ProjectId, 0) AS ProjectId,
       ISNULL(g.RecId, 0) AS GroupId,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       g.ExpenseOrderNo,
       ISNULL(a.AccountCode, N'') AS AccountCode,
       ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(c.CostCenterCode, N'') AS CostCenterCode,
       ISNULL(c.CostCenterName, N'') AS CostCenterName,
       SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) AS Amount
FROM dbo.Erp_GLReceiptItem AS gli WITH (NOLOCK)
INNER JOIN dbo.Erp_GLReceipt AS gl WITH (NOLOCK) ON gl.RecId = gli.GLReceiptId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = gli.CostCenterId
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = gl.CompanyId
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE gl.CompanyId = @CompanyId
  AND gli.ReceiptDate >= @Start AND gli.ReceiptDate < @End
  AND ISNULL(gl.IsDeleted, 0) = 0
  AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gli.IsApproved, 0) = 1
  AND (a.AccountCode < N'6' OR a.AccountCode >= N'7')
GROUP BY MONTH(gli.ReceiptDate),
         ISNULL(gli.ProjectId, 0),
         ISNULL(g.RecId, 0),
         ISNULL(g.BudgetGroupCode, N''),
         ISNULL(g.BudgetGroupName, N''),
         g.ExpenseOrderNo,
         ISNULL(a.AccountCode, N''),
         ISNULL(a.AccountName, N''),
         ISNULL(c.CostCenterCode, N''),
         ISNULL(c.CostCenterName, N'')";

            return BudgetDb.Query("PlaceActualFacts", sql, BudgetDb.Args("CompanyId", companyId, "Start", start, "End", end))
                .Rows.Cast<DataRow>()
                .Select(r => new FactLine
                {
                    Month = BudgetDb.Int(r["Mon"]),
                    ProjectId = BudgetDb.Int(r["ProjectId"]),
                    GroupId = BudgetDb.Int(r["GroupId"]),
                    GroupCode = BudgetDb.Str(r["GroupCode"]).Trim(),
                    GroupName = BudgetDb.Str(r["GroupName"]).Trim(),
                    ExpenseOrderNo = r["ExpenseOrderNo"] == DBNull.Value ? (int?)null : BudgetDb.Int(r["ExpenseOrderNo"]),
                    AccountCode = BudgetDb.Str(r["AccountCode"]).Trim(),
                    AccountName = BudgetDb.Str(r["AccountName"]).Trim(),
                    CostCenterCode = BudgetDb.Str(r["CostCenterCode"]).Trim(),
                    CostCenterName = BudgetDb.Str(r["CostCenterName"]).Trim(),
                    Amount = BudgetDb.Dec(r["Amount"])
                })
                .Where(f => f.Month >= 1 && f.Month <= 12)
                .ToList();
        }

        static Dictionary<int, ProjectInfo> ReadProjects(int companyId)
        {
            const string sql = @"
SELECT RecId, ISNULL(ProjectCode, N'') AS ProjectCode, ISNULL(ProjectName, N'') AS ProjectName
FROM dbo.Erp_Project WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0";

            return BudgetDb.Query("PlaceActualProjects", sql, BudgetDb.Args("CompanyId", companyId))
                .Rows.Cast<DataRow>()
                .Select(r => new ProjectInfo
                {
                    Id = BudgetDb.Int(r["RecId"]),
                    Code = BudgetDb.Str(r["ProjectCode"]).Trim(),
                    Name = BudgetDb.Str(r["ProjectName"]).Trim()
                })
                .Where(p => p.Id > 0)
                .ToDictionary(p => p.Id);
        }

        sealed class FactLine
        {
            public int Month;
            public int ProjectId;
            public int GroupId;
            public string GroupCode;
            public string GroupName;
            public int? ExpenseOrderNo;
            public string AccountCode;
            public string AccountName;
            public string CostCenterCode;
            public string CostCenterName;
            public decimal Amount;
        }

        sealed class ProjectInfo
        {
            public int Id;
            public string Code;
            public string Name;
        }
    }
}
