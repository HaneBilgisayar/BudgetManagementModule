using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public enum ExpenseSummaryTabKind
    {
        Total,
        AntManagement,
        AntService740,
        AntSales,
        Project,
        NoProject
    }

    public sealed class ExpenseSummaryTab
    {
        public string Key { get; set; }
        public string Title { get; set; }
        public ExpenseSummaryTabKind Kind { get; set; }
        public HashSet<int> ProjectIds { get; set; }
        public bool OnlyNoProject { get; set; }
    }

    public sealed class ExpenseSummaryRow
    {
        public string Kind { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public int GroupId { get; set; }
        public int CostCenterId { get; set; }
        public decimal MonthBudget { get; set; }
        public decimal MonthActual { get; set; }
        public decimal PeriodBudget { get; set; }
        public decimal PeriodActual { get; set; }
        public decimal MonthDiff => MonthActual - MonthBudget;
        public decimal PeriodDiff => PeriodActual - PeriodBudget;
        public int MonthPct { get; set; }
        public int PeriodPct { get; set; }
        public string Tone { get; set; }
        public string BackColor { get; set; }
        public bool IsBold { get; set; }
        public bool HasAmounts { get; set; }
    }

    public sealed class ExpenseSummarySnapshot
    {
        public int Year;
        public int Month;
        public List<ExpenseSummaryTab> Tabs = new List<ExpenseSummaryTab>();
        public List<ExpenseSummaryRow> Skeleton = new List<ExpenseSummaryRow>();
        public Dictionary<string, List<ExpenseSummaryRow>> RowsByTab = new Dictionary<string, List<ExpenseSummaryRow>>(StringComparer.Ordinal);
        public decimal ExtraBudget;
        public decimal ExtraActual;
        public int CostCenterCount;
        public string StatusNote;
    }

    /// <summary>
    /// Genel Giderler İcmali Bütçe/Fiili: şablon (grup+masraf yeri), GD01 bütçe, yevmiye fiili (borç−alacak).
    /// Kabul (IE-BMM-2026-013): K1 iskelet boş tutar; K2 başlık Getir sonrası; K3 ay/dönem blokları;
    /// K4 sapma fiili−bütçe, fiili borç−alacak; K5 % AwayFromZero; K6–K11 sekmeler; K12 renk seçilen ay;
    /// K13 şablon dışı durum satırı; K14–K16 onay/GD01/6xx; K17–K20 Excel; K21 Fiili Raporlar menü.
    /// Canlı doğrulama: Eylül 2026 Toplam + bir ANT + bir proje sekmesi + Excel para/% hücre tipi.
    /// </summary>
    public static class ExpenseSummaryCompareService
    {
        public const string ReportTitle = "Genel Gider İcmali";
        public const string ToneNone = "";
        public const string ToneYellow = "Yellow";
        public const string ToneGreen = "Green";
        public const string ToneRed = "Red";
        public const string ToneBlue = "Blue";
        public const string ColorYellow = "#FEF3C7";
        public const string ColorGreen = "#DCFCE7";
        public const string ColorRed = "#FEE2E2";
        public const string ColorBlue = "#DBEAFE";

        static readonly string[] AntManagementCodes = { "6100", "6900" };
        static readonly string[] AntServiceCodes = { "6200", "6300", "6400", "6500", "6600" };
        static readonly string[] AntSalesCodes = { "6700" };

        public static List<ExpenseSummaryRow> LoadSkeleton(int companyId)
        {
            if (companyId <= 0)
                return new List<ExpenseSummaryRow>();

            const string sql = @"
SELECT g.RecId AS GroupId,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       g.ExpenseOrderNo,
       c.RecId AS CostCenterId,
       ISNULL(c.CostCenterCode, N'') AS CostCenterCode,
       ISNULL(c.CostCenterName, N'') AS CostCenterName
FROM dbo.Erp_CostCenter AS c WITH (NOLOCK)
INNER JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = c.BudgetGroupId
   AND g.CompanyId = c.CompanyId
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE c.CompanyId = @CompanyId
  AND ISNULL(c.IsDeleted, 0) = 0
  AND ISNULL(g.InUse, 1) = 1
  AND ISNULL(g.CDType, 1) = 1";

            DataTable table = BudgetDb.Query("ExpenseSummarySkeleton", sql, BudgetDb.Args("CompanyId", companyId));
            Dictionary<int, SkeletonGroup> groupsById = new Dictionary<int, SkeletonGroup>();
            List<SkeletonGroup> groups = new List<SkeletonGroup>();
            foreach (DataRow row in table.Rows)
            {
                int groupId = BudgetDb.Int(row["GroupId"]);
                SkeletonGroup group;
                if (!groupsById.TryGetValue(groupId, out group))
                {
                    group = new SkeletonGroup
                    {
                        GroupId = groupId,
                        Code = BudgetDb.Str(row["GroupCode"]).Trim(),
                        Name = BudgetDb.Str(row["GroupName"]).Trim(),
                        Order = row["ExpenseOrderNo"] == DBNull.Value ? int.MaxValue : BudgetDb.Int(row["ExpenseOrderNo"])
                    };
                    groupsById[groupId] = group;
                    groups.Add(group);
                }
                group.Items.Add(new SkeletonItem
                {
                    Id = BudgetDb.Int(row["CostCenterId"]),
                    Code = BudgetDb.Str(row["CostCenterCode"]).Trim(),
                    Name = BudgetDb.Str(row["CostCenterName"]).Trim()
                });
            }

            groups.Sort((left, right) =>
            {
                int order = left.Order.CompareTo(right.Order);
                if (order != 0)
                    return order;
                order = CodeSort(left.Code).CompareTo(CodeSort(right.Code));
                if (order != 0)
                    return order;
                return string.Compare(left.Code, right.Code, StringComparison.OrdinalIgnoreCase);
            });

            int rowCount = 1;
            foreach (SkeletonGroup group in groups)
                rowCount += 1 + group.Items.Count;
            List<ExpenseSummaryRow> rows = new List<ExpenseSummaryRow>(rowCount)
            {
                new ExpenseSummaryRow
                {
                    Kind = "Total",
                    Code = string.Empty,
                    Name = "Giderler Toplamı",
                    IsBold = true
                }
            };

            foreach (SkeletonGroup group in groups)
            {
                rows.Add(new ExpenseSummaryRow
                {
                    Kind = "Group",
                    Code = group.Code,
                    Name = group.Name,
                    GroupId = group.GroupId,
                    IsBold = true
                });
                group.Items.Sort((left, right) =>
                {
                    int order = CodeSort(left.Code).CompareTo(CodeSort(right.Code));
                    if (order != 0)
                        return order;
                    return string.Compare(left.Code, right.Code, StringComparison.OrdinalIgnoreCase);
                });
                foreach (SkeletonItem cc in group.Items)
                {
                    rows.Add(new ExpenseSummaryRow
                    {
                        Kind = "Detail",
                        Code = cc.Code,
                        Name = cc.Name,
                        GroupId = group.GroupId,
                        CostCenterId = cc.Id
                    });
                }
            }
            return rows;
        }

        public static ExpenseSummarySnapshot Getir(int companyId, int year, int month)
        {
            ExpenseSummarySnapshot snap = new ExpenseSummarySnapshot { Year = year, Month = month };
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

            List<ExpenseSummaryRow> skeleton = LoadSkeleton(companyId);
            snap.Skeleton = skeleton;
            snap.CostCenterCount = skeleton.Count(r => r.Kind == "Detail");
            if (snap.CostCenterCount == 0)
            {
                snap.StatusNote = "Gider bütçe grubuna bağlı masraf yeri yok.";
                return snap;
            }

            HashSet<int> templateCc = new HashSet<int>();
            foreach (ExpenseSummaryRow row in skeleton)
            {
                if (row.CostCenterId > 0)
                    templateCc.Add(row.CostCenterId);
            }
            DateTime start = new DateTime(year, 1, 1);
            DateTime end = new DateTime(year + 1, 1, 1);

            List<AmountKey> budget = ReadBudget(companyId, start, end);
            List<AmountKey> actual = ReadActual(companyId, start, end);
            Dictionary<int, ProjectInfo> projects = ReadProjects(companyId);

            AccumulateExtra(budget, actual, templateCc, month, out snap.ExtraBudget, out snap.ExtraActual);

            snap.Tabs = BuildTabs(budget, actual, projects, month);
            foreach (ExpenseSummaryTab tab in snap.Tabs)
                snap.RowsByTab[tab.Key] = BuildRows(skeleton, budget, actual, tab, month);

            string period = month == 1
                ? BudgetManagementConsts.MonthName(1)
                : BudgetManagementConsts.MonthName(1) + "–" + BudgetManagementConsts.MonthName(month);
            snap.StatusNote = string.Format(CultureInfo.GetCultureInfo("tr-TR"),
                "{0} {1} - dönem {2} - {3} masraf yeri - {4} proje sekmesi. Fiili, borç − alacak. Sapma = fiili − bütçe. Renk seçilen aya göredir.",
                BudgetManagementConsts.MonthName(month), year, period, snap.CostCenterCount, Math.Max(0, snap.Tabs.Count - 1));
            if (snap.ExtraBudget != 0m || snap.ExtraActual != 0m)
            {
                snap.StatusNote += string.Format(CultureInfo.GetCultureInfo("tr-TR"),
                    " Şablonda olmayan masraf yeri: bütçe {0:N2}, fiili {1:N2}.",
                    snap.ExtraBudget, snap.ExtraActual);
            }
            return snap;
        }

        public static DataTable ToTable(IList<ExpenseSummaryRow> rows, int year, int month, bool filled)
        {
            string monthName = BudgetManagementConsts.MonthName(month);
            string period = month == 1
                ? monthName
                : BudgetManagementConsts.MonthName(1) + "–" + monthName;

            DataTable table = new DataTable("ExpenseSummaryCompare");
            table.Columns.Add("Kind", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("MonthBudget", typeof(decimal));
            table.Columns.Add("MonthActual", typeof(decimal));
            table.Columns.Add("MonthDiff", typeof(decimal));
            table.Columns.Add("MonthPct", typeof(int));
            table.Columns.Add("PeriodBudget", typeof(decimal));
            table.Columns.Add("PeriodActual", typeof(decimal));
            table.Columns.Add("PeriodDiff", typeof(decimal));
            table.Columns.Add("PeriodPct", typeof(int));
            table.Columns.Add("Tone", typeof(string));
            table.Columns.Add("BackColor", typeof(string));
            table.Columns.Add("IsBold", typeof(bool));
            table.Columns.Add("HasAmounts", typeof(bool));
            table.ExtendedProperties["MonthCaption"] = monthName;
            table.ExtendedProperties["PeriodCaption"] = period;
            table.ExtendedProperties["Year"] = year;

            if (rows == null)
                return table;

            foreach (ExpenseSummaryRow row in rows)
            {
                DataRow dr = table.NewRow();
                dr["Kind"] = row.Kind ?? string.Empty;
                dr["Code"] = row.Code ?? string.Empty;
                dr["Name"] = row.Name ?? string.Empty;
                dr["IsBold"] = row.IsBold;
                dr["HasAmounts"] = filled && row.HasAmounts;
                dr["Tone"] = filled ? (row.Tone ?? string.Empty) : string.Empty;
                dr["BackColor"] = filled ? (row.BackColor ?? string.Empty) : string.Empty;
                if (filled && row.HasAmounts)
                {
                    dr["MonthBudget"] = row.MonthBudget;
                    dr["MonthActual"] = row.MonthActual;
                    dr["MonthDiff"] = row.MonthDiff;
                    dr["MonthPct"] = row.MonthPct;
                    dr["PeriodBudget"] = row.PeriodBudget;
                    dr["PeriodActual"] = row.PeriodActual;
                    dr["PeriodDiff"] = row.PeriodDiff;
                    dr["PeriodPct"] = row.PeriodPct;
                }
                else
                {
                    dr["MonthBudget"] = DBNull.Value;
                    dr["MonthActual"] = DBNull.Value;
                    dr["MonthDiff"] = DBNull.Value;
                    dr["MonthPct"] = DBNull.Value;
                    dr["PeriodBudget"] = DBNull.Value;
                    dr["PeriodActual"] = DBNull.Value;
                    dr["PeriodDiff"] = DBNull.Value;
                    dr["PeriodPct"] = DBNull.Value;
                }
                table.Rows.Add(dr);
            }
            return table;
        }

        public static int Pct(decimal budget, decimal actual)
        {
            if (budget == 0m)
                return 0;
            return (int)decimal.Round(((actual - budget) / budget) * 100m, 0, MidpointRounding.AwayFromZero);
        }

        public static void ApplyTone(ExpenseSummaryRow row)
        {
            if (row.MonthBudget == 0m)
            {
                row.Tone = ToneYellow;
                row.BackColor = ColorYellow;
                return;
            }
            if (row.MonthBudget > row.MonthActual)
            {
                row.Tone = ToneGreen;
                row.BackColor = ColorGreen;
                return;
            }
            if (row.MonthActual > row.MonthBudget)
            {
                row.Tone = ToneRed;
                row.BackColor = ColorRed;
                return;
            }
            row.Tone = ToneBlue;
            row.BackColor = ColorBlue;
        }

        static List<ExpenseSummaryRow> BuildRows(
            List<ExpenseSummaryRow> skeleton,
            List<AmountKey> budget,
            List<AmountKey> actual,
            ExpenseSummaryTab tab,
            int month)
        {
            Dictionary<int, decimal[]> bud = SumByCostCenter(budget, tab, month);
            Dictionary<int, decimal[]> act = SumByCostCenter(actual, tab, month);

            List<ExpenseSummaryRow> result = new List<ExpenseSummaryRow>(skeleton.Count);
            ExpenseSummaryRow total = Clone(skeleton[0]);
            total.HasAmounts = true;

            ExpenseSummaryRow currentGroup = null;
            List<ExpenseSummaryRow> groupDetails = new List<ExpenseSummaryRow>();

            Action flushGroup = () =>
            {
                if (currentGroup == null)
                    return;
                currentGroup.HasAmounts = true;
                currentGroup.MonthBudget = groupDetails.Sum(d => d.MonthBudget);
                currentGroup.MonthActual = groupDetails.Sum(d => d.MonthActual);
                currentGroup.PeriodBudget = groupDetails.Sum(d => d.PeriodBudget);
                currentGroup.PeriodActual = groupDetails.Sum(d => d.PeriodActual);
                currentGroup.MonthPct = Pct(currentGroup.MonthBudget, currentGroup.MonthActual);
                currentGroup.PeriodPct = Pct(currentGroup.PeriodBudget, currentGroup.PeriodActual);
                ApplyTone(currentGroup);
                result.Add(currentGroup);
                result.AddRange(groupDetails);
                total.MonthBudget += currentGroup.MonthBudget;
                total.MonthActual += currentGroup.MonthActual;
                total.PeriodBudget += currentGroup.PeriodBudget;
                total.PeriodActual += currentGroup.PeriodActual;
                currentGroup = null;
                groupDetails = new List<ExpenseSummaryRow>();
            };

            foreach (ExpenseSummaryRow src in skeleton.Skip(1))
            {
                if (src.Kind == "Group")
                {
                    flushGroup();
                    currentGroup = Clone(src);
                    continue;
                }

                ExpenseSummaryRow detail = Clone(src);
                detail.HasAmounts = true;
                if (bud.TryGetValue(detail.CostCenterId, out decimal[] b))
                {
                    detail.MonthBudget = b[0];
                    detail.PeriodBudget = b[1];
                }
                if (act.TryGetValue(detail.CostCenterId, out decimal[] a))
                {
                    detail.MonthActual = a[0];
                    detail.PeriodActual = a[1];
                }
                detail.MonthPct = Pct(detail.MonthBudget, detail.MonthActual);
                detail.PeriodPct = Pct(detail.PeriodBudget, detail.PeriodActual);
                ApplyTone(detail);
                groupDetails.Add(detail);
            }
            flushGroup();

            total.MonthPct = Pct(total.MonthBudget, total.MonthActual);
            total.PeriodPct = Pct(total.PeriodBudget, total.PeriodActual);
            ApplyTone(total);
            result.Insert(0, total);
            return result;
        }

        static Dictionary<int, decimal[]> SumByCostCenter(List<AmountKey> keys, ExpenseSummaryTab tab, int month)
        {
            Dictionary<int, decimal[]> map = new Dictionary<int, decimal[]>();
            foreach (AmountKey key in keys)
            {
                if (key.Month < 1 || key.Month > month)
                    continue;
                if (!MatchesTab(key.ProjectId, tab))
                    continue;
                if (!map.TryGetValue(key.CostCenterId, out decimal[] vals))
                {
                    vals = new decimal[2];
                    map[key.CostCenterId] = vals;
                }
                if (key.Month == month)
                    vals[0] += key.Amount;
                vals[1] += key.Amount;
            }
            return map;
        }

        static bool MatchesTab(int projectId, ExpenseSummaryTab tab)
        {
            if (tab.Kind == ExpenseSummaryTabKind.Total)
                return true;
            if (tab.OnlyNoProject || tab.Kind == ExpenseSummaryTabKind.NoProject)
                return projectId == 0;
            return tab.ProjectIds != null && tab.ProjectIds.Contains(projectId);
        }

        static List<ExpenseSummaryTab> BuildTabs(List<AmountKey> budget, List<AmountKey> actual, Dictionary<int, ProjectInfo> projects, int month)
        {
            List<ExpenseSummaryTab> tabs = new List<ExpenseSummaryTab>
            {
                new ExpenseSummaryTab { Key = "total", Title = "Toplam", Kind = ExpenseSummaryTabKind.Total },
                AntTab("ant-yonetim", "ANT-YÖNETİM", ExpenseSummaryTabKind.AntManagement, AntManagementCodes, projects),
                AntTab("ant-hizmet-740", "ANT-HİZMET 740", ExpenseSummaryTabKind.AntService740, AntServiceCodes, projects),
                AntTab("ant-satis", "ANT-SATIŞ", ExpenseSummaryTabKind.AntSales, AntSalesCodes, projects)
            };

            HashSet<int> withBalance = new HashSet<int>();
            foreach (AmountKey key in budget.Concat(actual))
            {
                if (key.ProjectId <= 0 || key.Month < 1 || key.Month > month || key.Amount == 0m)
                    continue;
                withBalance.Add(key.ProjectId);
            }

            foreach (int id in withBalance
                .OrderBy(id => projects.TryGetValue(id, out ProjectInfo p) ? p.Name : string.Empty, StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), false))
                .ThenBy(id => projects.TryGetValue(id, out ProjectInfo p) ? p.Code : id.ToString(CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase))
            {
                ProjectInfo info = projects.TryGetValue(id, out ProjectInfo p)
                    ? p
                    : new ProjectInfo { Id = id, Code = id.ToString(CultureInfo.InvariantCulture), Name = string.Empty };
                tabs.Add(new ExpenseSummaryTab
                {
                    Key = "p:" + id.ToString(CultureInfo.InvariantCulture),
                    Title = TabLabel(info),
                    Kind = ExpenseSummaryTabKind.Project,
                    ProjectIds = new HashSet<int> { id }
                });
            }

            bool hasNoProject = budget.Concat(actual).Any(k => k.ProjectId == 0 && k.Month >= 1 && k.Month <= month && k.Amount != 0m);
            if (hasNoProject)
            {
                tabs.Add(new ExpenseSummaryTab
                {
                    Key = "noproject",
                    Title = "Projesiz",
                    Kind = ExpenseSummaryTabKind.NoProject,
                    OnlyNoProject = true
                });
            }
            return tabs;
        }

        static ExpenseSummaryTab AntTab(string key, string title, ExpenseSummaryTabKind kind, string[] codes, Dictionary<int, ProjectInfo> projects)
        {
            HashSet<int> ids = new HashSet<int>();
            HashSet<string> codeSet = new HashSet<string>(codes, StringComparer.OrdinalIgnoreCase);
            foreach (ProjectInfo p in projects.Values)
            {
                if (codeSet.Contains(p.Code))
                    ids.Add(p.Id);
            }
            return new ExpenseSummaryTab
            {
                Key = key,
                Title = title,
                Kind = kind,
                ProjectIds = ids
            };
        }

        static string TabLabel(ProjectInfo info)
        {
            if (string.IsNullOrWhiteSpace(info.Name) || string.Equals(info.Code, info.Name, StringComparison.OrdinalIgnoreCase))
                return info.Code;
            return info.Code + " · " + info.Name;
        }

        static void AccumulateExtra(List<AmountKey> budget, List<AmountKey> actual, HashSet<int> template, int month, out decimal extraBudget, out decimal extraActual)
        {
            extraBudget = budget.Where(k => k.Month >= 1 && k.Month <= month && !template.Contains(k.CostCenterId)).Sum(k => k.Amount);
            extraActual = actual.Where(k => k.Month >= 1 && k.Month <= month && !template.Contains(k.CostCenterId)).Sum(k => k.Amount);
        }

        static List<AmountKey> ReadBudget(int companyId, DateTime start, DateTime end)
        {
            string sql = @"
SELECT MONTH(i.StartDate) AS Mon,
       ISNULL(i.CostCenterId, 0) AS CostCenterId,
       ISNULL(i.ProjectId, 0) AS ProjectId,
       SUM(ISNULL(i.Amount, 0)) AS Amount
FROM dbo.Erp_Budget AS b WITH (NOLOCK)
INNER JOIN dbo.Erp_BudgetItem AS i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK)
    ON a.RecId = COALESCE(i.ItemId, i.AccountId)
WHERE b.CompanyId = @CompanyId
  AND b.BudgetType = @BudgetType
  AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= @Start AND i.StartDate < @End
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(i.IsCancelled, 0) = 0
  AND " + BudgetSql.ExpenseAccountBand + @"
GROUP BY MONTH(i.StartDate), ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0)";

            DataTable table = BudgetDb.Query("ExpenseSummaryBudget", sql, BudgetDb.Args(
                    "CompanyId", companyId,
                    "BudgetType", BudgetManagementConsts.GLAccountBudgetType,
                    "Start", start,
                    "End", end));
            List<AmountKey> keys = new List<AmountKey>(table.Rows.Count);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                keys.Add(new AmountKey
                {
                    Month = month,
                    CostCenterId = BudgetDb.Int(row["CostCenterId"]),
                    ProjectId = BudgetDb.Int(row["ProjectId"]),
                    Amount = BudgetDb.Dec(row["Amount"])
                });
            }
            return keys;
        }

        static List<AmountKey> ReadActual(int companyId, DateTime start, DateTime end)
        {
            const string sql = @"
SELECT MONTH(gli.ReceiptDate) AS Mon,
       ISNULL(gli.CostCenterId, 0) AS CostCenterId,
       ISNULL(gli.ProjectId, 0) AS ProjectId,
       SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) AS Amount
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN " + BudgetSql.ActualHeader + @" gl ON gl.RecId = gli.GLReceiptId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
WHERE gl.CompanyId = @CompanyId
  AND gli.ReceiptDate >= @Start AND gli.ReceiptDate < @End
  AND ISNULL(gl.IsDeleted, 0) = 0
  AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gli.IsApproved, 0) = 1
  AND " + BudgetSql.ExpenseAccountBand + @"
GROUP BY MONTH(gli.ReceiptDate), ISNULL(gli.CostCenterId, 0), ISNULL(gli.ProjectId, 0)";

            DataTable table = BudgetDb.Query("ExpenseSummaryActual", sql, BudgetDb.Args(
                    "CompanyId", companyId,
                    "Start", start,
                    "End", end));
            List<AmountKey> keys = new List<AmountKey>(table.Rows.Count);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                keys.Add(new AmountKey
                {
                    Month = month,
                    CostCenterId = BudgetDb.Int(row["CostCenterId"]),
                    ProjectId = BudgetDb.Int(row["ProjectId"]),
                    Amount = BudgetDb.Dec(row["Amount"])
                });
            }
            return keys;
        }

        static Dictionary<int, ProjectInfo> ReadProjects(int companyId)
        {
            const string sql = @"
SELECT RecId, ISNULL(ProjectCode, N'') AS ProjectCode, ISNULL(ProjectName, N'') AS ProjectName
FROM dbo.Erp_Project WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0";

            DataTable table = BudgetDb.Query("ExpenseSummaryProjects", sql, BudgetDb.Args("CompanyId", companyId));
            Dictionary<int, ProjectInfo> projects = new Dictionary<int, ProjectInfo>(table.Rows.Count);
            foreach (DataRow row in table.Rows)
            {
                int id = BudgetDb.Int(row["RecId"]);
                if (id <= 0 || projects.ContainsKey(id))
                    continue;
                projects[id] = new ProjectInfo
                {
                    Id = id,
                    Code = BudgetDb.Str(row["ProjectCode"]).Trim(),
                    Name = BudgetDb.Str(row["ProjectName"]).Trim()
                };
            }
            return projects;
        }

        static ExpenseSummaryRow Clone(ExpenseSummaryRow src)
        {
            return new ExpenseSummaryRow
            {
                Kind = src.Kind,
                Code = src.Code,
                Name = src.Name,
                GroupId = src.GroupId,
                CostCenterId = src.CostCenterId,
                IsBold = src.IsBold
            };
        }

        static long CodeSort(string code)
        {
            string digits = new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
            return long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : long.MaxValue;
        }

        sealed class SkeletonGroup
        {
            public int GroupId;
            public string Code;
            public string Name;
            public int Order;
            public List<SkeletonItem> Items = new List<SkeletonItem>();
        }

        sealed class SkeletonItem
        {
            public int Id;
            public string Code;
            public string Name;
        }

        sealed class AmountKey
        {
            public int Month;
            public int CostCenterId;
            public int ProjectId;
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
