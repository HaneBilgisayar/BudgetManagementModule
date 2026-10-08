using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BudgetManagementModule.Services.Workbook
{
    public enum ExpenseView
    {
        Group,
        CostCenter,
        Project,
        Account
    }

    /// <summary>
    /// Bütçe Raporu Grup / Masraf Yeri / Proje / Gider (Hesap). Kaynak 6 dışı hesaplardır.
    /// Masraf yeri, proje ve gider hesap raporlarında proje alt sekmeleri vardır; ilk sekme proje raporunda "Tümü", diğerlerinde "Toplam".
    /// Ara toplam ve toplam satırları filtreden sonra görünen satırlardan hesaplanır.
    /// </summary>
    public sealed class ExpensePage : IWorkbookPage
    {
        const string GroupField = "GroupLabel";
        const string CostCenterField = "CostCenterLabel";
        const string ProjectField = "ProjectLabel";
        const string AccountField = "AccountLabel";

        readonly ExpenseView _view;

        public ExpensePage(ExpenseView view)
        {
            _view = view;
        }

        public string Key
        {
            get
            {
                switch (_view)
                {
                    case ExpenseView.Group:
                        return "expensegroupreport";
                    case ExpenseView.CostCenter:
                        return "expensecostreport";
                    case ExpenseView.Project:
                        return "expenseprojectreport";
                    default:
                        return "expenseaccountreport";
                }
            }
        }

        public string Title
        {
            get
            {
                switch (_view)
                {
                    case ExpenseView.Group:
                        return WorkbookMath.T("Bütçe Raporu Grup");
                    case ExpenseView.CostCenter:
                        return WorkbookMath.T("Bütçe Raporu Masraf Yeri");
                    case ExpenseView.Project:
                        return WorkbookMath.T("Bütçe Raporu Proje");
                    default:
                        return WorkbookMath.T("Bütçe Raporu Gider (Hesap)");
                }
            }
        }

        public WorkbookSpan DefaultSpan => WorkbookSpan.Yearly;

        public WorkbookFeatures Features
        {
            get
            {
                WorkbookFeatures features = WorkbookFeatures.Layout | WorkbookFeatures.RowFilters | WorkbookFeatures.BalanceFilter | WorkbookFeatures.AccountMenu;
                if (_view == ExpenseView.Account)
                    features |= WorkbookFeatures.ExpenseEntry | WorkbookFeatures.AccountToggles;
                return features;
            }
        }

        public WorkbookTheme Theme => WorkbookTheme.Variance;

        sealed class Agg
        {
            public string Sort = string.Empty;
            public string GroupKey = string.Empty;
            public string GroupSort = string.Empty;
            public string Group = string.Empty;
            public string CostCenter = string.Empty;
            public string Project = string.Empty;
            public string Account = string.Empty;
            public string AccountSort = string.Empty;
            public int AccountId;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
        }

        static string OrDash(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? WorkbookFormats.Dash : text;
        }

        static string GroupSortKey(BudgetLine line)
        {
            return line.GroupOrder.ToString("000000", CultureInfo.InvariantCulture) + "|" + line.GroupCode + "|" + line.GroupName;
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                total += months[m];
            return total;
        }

        static decimal[] SumOf(IEnumerable<Agg> rows, Func<Agg, decimal[]> pick)
        {
            decimal[] total = new decimal[13];
            foreach (Agg row in rows)
                WorkbookMath.Add(total, pick(row));
            return total;
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            List<BudgetLine> lines = BudgetLineSource.Expense(context).Where(l => use[l.Month]).ToList();
            WorkbookTable t = new WorkbookTable(this);

            string selected = string.Empty;
            if (_view != ExpenseView.Group)
            {
                t.Result.SubTabs.Add(new WorkbookSubTab(string.Empty, WorkbookMath.T(_view == ExpenseView.Project ? "Tümü" : "Toplam")));
                var projects = lines.GroupBy(l => l.ProjectId)
                    .Select(g => new { Id = g.Key, Code = g.First().ProjectCode, Display = OrDash(g.First().ProjectDisplay), Budget = g.Sum(l => l.Budget), Actual = g.Sum(l => l.Actual) })
                    .Where(p => state.Keep(p.Budget, p.Actual))
                    .OrderBy(p => p.Code, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Display, StringComparer.OrdinalIgnoreCase);
                foreach (var project in projects)
                    t.Result.SubTabs.Add(new WorkbookSubTab(project.Id.ToString(CultureInfo.InvariantCulture), project.Display));
                if (!string.IsNullOrEmpty(state.SubTab) && t.Result.SubTabs.Any(s => s.Key == state.SubTab))
                    selected = state.SubTab;
                t.Result.SubTab = selected;
                if (selected.Length > 0)
                {
                    int projectId = int.Parse(selected, CultureInfo.InvariantCulture);
                    lines = lines.Where(l => l.ProjectId == projectId).ToList();
                }
            }

            bool projectDetail = _view == ExpenseView.Project && selected.Length > 0;
            bool withGroup = _view == ExpenseView.Group || (_view == ExpenseView.Account && state.ShowMainGroup);
            bool withCostCenter = _view == ExpenseView.CostCenter || (_view == ExpenseView.Account && state.ShowCostCenter);
            bool withProject = _view == ExpenseView.Project && !projectDetail;
            bool withAccount = _view == ExpenseView.Account || projectDetail;

            if (withGroup)
                t.Text(GroupField, "Ana Grup", 200);
            if (withCostCenter)
                t.Text(CostCenterField, "Masraf Yeri", 200);
            if (withProject)
                t.Text(ProjectField, "Proje", 220);
            if (withAccount)
                t.Text(AccountField, "Hesap", 260);
            string reelField = withAccount ? AccountField : withProject ? ProjectField : withCostCenter ? CostCenterField : GroupField;
            string firstField = withGroup ? GroupField : withCostCenter ? CostCenterField : withProject ? ProjectField : AccountField;

            Dictionary<string, Agg> aggregates = new Dictionary<string, Agg>(StringComparer.Ordinal);
            foreach (BudgetLine line in lines)
            {
                string key;
                switch (_view)
                {
                    case ExpenseView.Group:
                        key = OrDash(line.GroupDisplay);
                        break;
                    case ExpenseView.CostCenter:
                        key = OrDash(line.CostCenterDisplay);
                        break;
                    case ExpenseView.Project:
                        key = projectDetail ? line.AccountId.ToString(CultureInfo.InvariantCulture) : OrDash(line.ProjectDisplay);
                        break;
                    default:
                        key = (state.ShowMainGroup ? line.GroupId.ToString(CultureInfo.InvariantCulture) : string.Empty) + "|"
                            + (state.ShowCostCenter ? line.CostCenterId.ToString(CultureInfo.InvariantCulture) : string.Empty) + "|"
                            + line.AccountId.ToString(CultureInfo.InvariantCulture);
                        break;
                }
                if (!aggregates.TryGetValue(key, out Agg agg))
                {
                    agg = new Agg
                    {
                        GroupKey = OrDash(line.GroupDisplay),
                        GroupSort = GroupSortKey(line),
                        Group = OrDash(line.GroupDisplay),
                        CostCenter = OrDash(line.CostCenterDisplay),
                        Project = OrDash(line.ProjectDisplay),
                        Account = line.AccountDisplay,
                        AccountSort = line.AccountCode,
                        AccountId = withAccount ? line.AccountId : 0
                    };
                    switch (_view)
                    {
                        case ExpenseView.Group:
                            agg.Sort = agg.GroupSort;
                            break;
                        case ExpenseView.CostCenter:
                            agg.Sort = line.CostCenterCode + "|" + agg.CostCenter;
                            break;
                        case ExpenseView.Project:
                            agg.Sort = projectDetail ? line.AccountCode : line.ProjectCode + "|" + agg.Project;
                            break;
                        default:
                            agg.Sort = (state.ShowCostCenter ? agg.CostCenter : string.Empty) + "|" + agg.Account;
                            break;
                    }
                    aggregates.Add(key, agg);
                }
                agg.Budget[line.Month] += line.Budget;
                agg.Actual[line.Month] += line.Actual;
            }

            List<Agg> visible = aggregates.Values.Where(a => state.Keep(Sum(a.Budget), Sum(a.Actual))).ToList();
            VarianceWriter writer = new VarianceWriter(t, state, true, reelField);
            writer.Columns();

            Action<System.Data.DataRow, Agg> detailLabels = (row, agg) =>
            {
                if (withGroup && _view == ExpenseView.Group)
                    row[GroupField] = agg.Group;
                if (withCostCenter)
                    row[CostCenterField] = agg.CostCenter;
                if (withProject)
                    row[ProjectField] = agg.Project;
                if (withAccount)
                    row[AccountField] = agg.Account;
            };

            if (_view == ExpenseView.Project)
            {
                string label = WorkbookMath.T(projectDetail ? "Toplam" : "Tüm projeler");
                writer.Write(WorkbookKinds.Total, r => r[projectDetail ? AccountField : ProjectField] = label,
                    SumOf(visible, a => a.Budget), SumOf(visible, a => a.Actual), 0, "total", false);
            }

            if (_view == ExpenseView.Account && state.ShowMainGroup)
            {
                foreach (IGrouping<string, Agg> group in visible.GroupBy(a => a.GroupKey).OrderBy(g => g.First().GroupSort, StringComparer.OrdinalIgnoreCase))
                {
                    writer.Write(WorkbookKinds.Total, r => r[GroupField] = group.Key,
                        SumOf(group, a => a.Budget), SumOf(group, a => a.Actual), 0, "group:" + group.Key, false);
                    foreach (Agg agg in group.OrderBy(a => a.Sort, StringComparer.OrdinalIgnoreCase))
                        writer.Write(WorkbookKinds.Detail, r => detailLabels(r, agg), agg.Budget, agg.Actual, agg.AccountId);
                }
            }
            else
            {
                foreach (Agg agg in visible.OrderBy(a => a.Sort, StringComparer.OrdinalIgnoreCase))
                    writer.Write(WorkbookKinds.Detail, r => detailLabels(r, agg), agg.Budget, agg.Actual, agg.AccountId);
            }

            if (_view != ExpenseView.Project && visible.Count > 0)
                writer.Write(WorkbookKinds.Total, r => r[firstField] = WorkbookMath.T("TOPLAM"),
                    SumOf(visible, a => a.Budget), SumOf(visible, a => a.Actual), 0, "total", false);
            return t.Result;
        }
    }
}
