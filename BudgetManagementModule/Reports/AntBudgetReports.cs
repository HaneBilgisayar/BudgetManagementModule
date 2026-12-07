using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.Reports
{
    /// <summary>ANT bütçe raporları: kitap sayfasıyla aynı kaynak ve satır hiyerarşisi.</summary>
    public abstract class AntBudgetRprBase : BudgetReportBase
    {
        readonly AntBudgetKind _kind;

        protected AntBudgetRprBase(IContainerExtension container, string name, string title, AntBudgetKind kind)
            : base(container, name, title)
        {
            _kind = kind;
        }

        string[] ProjectCodes
        {
            get
            {
                AntBudgetDefs.Range(_kind, out string[] projects, out _, out _);
                return projects;
            }
        }

        string HeadLabel
        {
            get
            {
                switch (_kind)
                {
                    case AntBudgetKind.Grup:
                        return "ANT-GRUP";
                    case AntBudgetKind.Yonetim:
                        return "ANT-YÖNETİM";
                    case AntBudgetKind.Hizmet740:
                        return "ANT-HİZMET MALİYET TOPLAMI";
                    default:
                        return "ANT-SATIŞ";
                }
            }
        }

        protected override void LoadExtraOptions()
        {
            LoadWorkbookOptions(WorkbookFeatures.Layout | WorkbookFeatures.RowFilters);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(false);
        }

        protected override string BuildSql()
        {
            if (ReportNoMonthSelected)
            {
                return "CREATE TABLE " + ResultTable + " (SortKey INT, RowKind NVARCHAR(20), ProjectCode NVARCHAR(50), Gd NVARCHAR(50), ExpenseKind NVARCHAR(200), AccountCode NVARCHAR(50), AccountName NVARCHAR(200), AccountPrefix NVARCHAR(20), " + MonthDdl("M", "DECIMAL(28,4)") + ", Total DECIMAL(28,4));";
            }

            bool[] use = ReportTotalMonths;
            List<AntBudgetLine> lines = AntBudgetSource.LinesForKind(ActiveCompanyId, Year, _kind);
            List<string> values = new List<string>();
            int order = 0;
            AppendTab(values, ref order, lines, string.Empty, HeadLabel, use);

            foreach (AntBudgetProject project in AntBudgetSource.Projects(ActiveCompanyId, ProjectCodes))
            {
                List<AntBudgetLine> tab = lines
                    .Where(l => string.Equals(l.ProjectCode, project.Code, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                AppendTab(values, ref order, tab, project.Code, project.Title, use);
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey INT, RowKind NVARCHAR(20), ProjectCode NVARCHAR(50), Gd NVARCHAR(50), ExpenseKind NVARCHAR(200), AccountCode NVARCHAR(50), AccountName NVARCHAR(200), AccountPrefix NVARCHAR(20), " + MonthDdl("M", "DECIMAL(28,4)") + ", Total DECIMAL(28,4));");
            if (values.Count > 0)
                sb.AppendLine(InsertValues("SortKey, RowKind, ProjectCode, Gd, ExpenseKind, AccountCode, AccountName, AccountPrefix, " + MonthList("M") + ", Total", values));
            return sb.ToString();
        }

        void AppendTab(List<string> values, ref int order, List<AntBudgetLine> lines, string projectCode, string headLabel, bool[] use)
        {
            Dictionary<string, decimal[]> details = new Dictionary<string, decimal[]>(StringComparer.Ordinal);
            Dictionary<string, string[]> meta = new Dictionary<string, string[]>(StringComparer.Ordinal);

            foreach (AntBudgetLine line in lines)
            {
                if (line.Month < 1 || line.Month > 12 || !use[line.Month])
                    continue;
                string key = line.GroupCode + "|" + line.GroupName + "|" + line.CostCenterCode + "|" + line.AccountCode;
                if (!details.TryGetValue(key, out decimal[] months))
                {
                    months = new decimal[13];
                    details.Add(key, months);
                    meta.Add(key, new[]
                    {
                        line.GroupCode,
                        line.GroupName.Length == 0 ? Caption("Grupsuz") : line.GroupName,
                        (line.GroupCode.Length == 0 ? "zzz" : line.GroupCode) + "|" + line.GroupName,
                        line.CostCenterCode,
                        line.CostCenterName,
                        line.AccountCode,
                        line.AccountName
                    });
                }
                months[line.Month] += line.Amount;
            }

            if (ReportHideZeroBudget)
            {
                foreach (string key in details.Keys.Where(k => WorkbookMath.Sum(details[k], use) == 0m).ToList())
                {
                    details.Remove(key);
                    meta.Remove(key);
                }
            }

            decimal[] head = new decimal[13];
            foreach (decimal[] m in details.Values)
                WorkbookMath.Add(head, m);
            values.Add(Row(++order, "Grand", projectCode, string.Empty, headLabel, string.Empty, string.Empty, string.Empty, head, use));

            foreach (IGrouping<string, KeyValuePair<string, string[]>> group in meta
                .OrderBy(m => m.Value[2], StringComparer.OrdinalIgnoreCase)
                .GroupBy(m => m.Value[2]))
            {
                decimal[] groupSum = new decimal[13];
                string[] first = group.First().Value;
                foreach (KeyValuePair<string, string[]> item in group)
                    WorkbookMath.Add(groupSum, details[item.Key]);
                values.Add(Row(++order, "Group", projectCode, first[0], first[1], string.Empty, string.Empty, string.Empty, groupSum, use));

                foreach (KeyValuePair<string, string[]> item in group
                    .OrderBy(i => i.Value[3], StringComparer.OrdinalIgnoreCase)
                    .ThenBy(i => i.Value[5], StringComparer.OrdinalIgnoreCase))
                {
                    string[] m = item.Value;
                    string kind = m[4].Length == 0 ? m[1] : m[4];
                    values.Add(Row(++order, "Detail", projectCode, m[3], kind, m[5], m[6], PlacePage.AccountPrefix(m[5]), details[item.Key], use));
                }
            }
        }

        string Row(int order, string rowKind, string projectCode, string gd, string expenseKind, string accountCode, string accountName, string prefix, decimal[] months, bool[] use)
        {
            List<int> columns = ReportColumnMonths.ToList();
            StringBuilder sb = new StringBuilder();
            sb.Append('(').Append(order);
            sb.Append(", ").Append(Text(rowKind));
            sb.Append(", ").Append(Text(projectCode));
            sb.Append(", ").Append(Text(gd));
            sb.Append(", ").Append(Text(expenseKind));
            sb.Append(", ").Append(Text(accountCode));
            sb.Append(", ").Append(Text(accountName));
            sb.Append(", ").Append(Text(prefix));
            for (int m = 1; m <= 12; m++)
            {
                if (ReportSpan == WorkbookSpan.Yearly || (columns.Count > 0 && !columns.Contains(m)))
                    sb.Append(", NULL");
                else
                    sb.Append(", ").Append(Lit(decimal.Round(months[m], 4, MidpointRounding.AwayFromZero)));
            }
            sb.Append(", ").Append(Lit(decimal.Round(WorkbookMath.Sum(months, use), 4, MidpointRounding.AwayFromZero)));
            sb.Append(')');
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "ProjectCode", "Proje");
            AddText(statement, "Gd", "GD");
            AddText(statement, "ExpenseKind", "Gider çeşidi");
            AddText(statement, "AccountCode", "Muhasebe hesap kodu");
            AddText(statement, "AccountName", "Hesap adı");
            AddText(statement, "AccountPrefix", "Hesap kodu");
            AddText(statement, "RowKind", "Satır", false);
            if (ReportSpan == WorkbookSpan.Yearly)
                AddNumber(statement, "Total", "Toplam");
            else
            {
                foreach (int m in ReportColumnMonths)
                    statement.AddCol(Col("M", m), Alias, Caption(BudgetManagementConsts.MonthName(m)), 0, SqlAggregationFunction.None, true, false, FieldUsage.Amount);
                AddNumber(statement, "Total", "Toplam");
            }
        }
    }

    public sealed class AntGroupRpr : AntBudgetRprBase
    {
        public const string ReportName = "AntGroupRpr";

        public AntGroupRpr(IContainerExtension container)
            : base(container, ReportName, "ANT-GRUP BÜTÇE", AntBudgetKind.Grup)
        {
        }
    }

    public sealed class AntManagementRpr : AntBudgetRprBase
    {
        public const string ReportName = "AntManagementRpr";

        public AntManagementRpr(IContainerExtension container)
            : base(container, ReportName, "ANT-YÖNETİM BÜTÇE", AntBudgetKind.Yonetim)
        {
        }
    }

    public sealed class AntService740Rpr : AntBudgetRprBase
    {
        public const string ReportName = "AntService740Rpr";

        public AntService740Rpr(IContainerExtension container)
            : base(container, ReportName, "ANT-HİZMET 740 BÜTÇE", AntBudgetKind.Hizmet740)
        {
        }
    }

    public sealed class AntSalesRpr : AntBudgetRprBase
    {
        public const string ReportName = "AntSalesRpr";

        public AntSalesRpr(IContainerExtension container)
            : base(container, ReportName, "ANT-SATIŞ BÜTÇE", AntBudgetKind.Satis)
        {
        }
    }
}
