using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace BudgetManagementModule.Services.Workbook
{
    public enum AntBudgetKind
    {
        Grup,
        Yonetim,
        Hizmet740,
        Satis
    }

    /// <summary>
    /// ANT-GRUP / ANT-YÖNETİM / ANT-HİZMET 740 / ANT-SATIŞ salt okunur bütçe sayfaları.
    /// Ortak ızgara; yalnız proje listesi, hesap aralığı ve üst satır metni değişir. Fiili yok.
    /// </summary>
    public sealed class AntBudgetPage : IWorkbookPage
    {
        const string GdField = "Gd";
        const string KindField = "ExpenseKind";
        const string AccountCodeField = "AccountCode";
        const string AccountNameField = "AccountName";
        const string PrefixField = "AccountPrefix";

        readonly AntBudgetKind _kind;

        public AntBudgetPage(AntBudgetKind kind)
        {
            _kind = kind;
        }

        public string Key
        {
            get
            {
                switch (_kind)
                {
                    case AntBudgetKind.Grup:
                        return "ant-grup";
                    case AntBudgetKind.Yonetim:
                        return "ant-yonetim";
                    case AntBudgetKind.Hizmet740:
                        return "ant-hizmet-740";
                    default:
                        return "ant-satis";
                }
            }
        }

        public string Title
        {
            get
            {
                switch (_kind)
                {
                    case AntBudgetKind.Grup:
                        return "ANT-GRUP BÜTÇE";
                    case AntBudgetKind.Yonetim:
                        return "ANT-YÖNETİM BÜTÇE";
                    case AntBudgetKind.Hizmet740:
                        return "ANT-HİZMET 740 BÜTÇE";
                    default:
                        return "ANT-SATIŞ BÜTÇE";
                }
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

        string[] ProjectCodes
        {
            get
            {
                AntBudgetDefs.Range(_kind, out string[] projects, out _, out _);
                return projects;
            }
        }

        string ExcelBaseName
        {
            get
            {
                switch (_kind)
                {
                    case AntBudgetKind.Grup:
                        return "ANT-Grup-Butce";
                    case AntBudgetKind.Yonetim:
                        return "ANT-Yonetim-Butce";
                    case AntBudgetKind.Hizmet740:
                        return "ANT-Hizmet-740-Butce";
                    default:
                        return "ANT-Satis-Butce";
                }
            }
        }

        public WorkbookSpan DefaultSpan => WorkbookSpan.Monthly;

        public WorkbookFeatures Features => WorkbookFeatures.Layout | WorkbookFeatures.RowFilters;

        public WorkbookTheme Theme => WorkbookTheme.Place;

        sealed class Detail
        {
            public string GroupCode;
            public string GroupName;
            public string GroupSort;
            public string CostCenterCode;
            public string CostCenterName;
            public string AccountCode;
            public string AccountName;
            public readonly decimal[] Budget = new decimal[13];
        }

        static decimal Sum(decimal[] months, bool[] use)
        {
            return WorkbookMath.Sum(months, use);
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            string cacheKey = "ant.lines." + Key;
            List<AntBudgetLine> lines = context.Cached(cacheKey, () =>
                AntBudgetSource.LinesForKind(context.CompanyId, context.Year, _kind));
            List<AntBudgetProject> projects = context.Cached("ant.projects." + Key, () =>
                AntBudgetSource.Projects(context.CompanyId, ProjectCodes));

            string selected = !string.IsNullOrEmpty(state.SubTab) && projects.Any(p => p.Code == state.SubTab)
                ? state.SubTab
                : string.Empty;
            AntBudgetProject project = projects.FirstOrDefault(p => p.Code == selected);
            List<AntBudgetLine> tabLines = project == null
                ? lines
                : lines.Where(l => string.Equals(l.ProjectCode, project.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            string headLabel = project == null ? HeadLabel : project.Title;
            string headKind = project == null ? WorkbookKinds.Grand : WorkbookKinds.Place;

            WorkbookResult result = BuildTab(tabLines, Title + (project == null ? string.Empty : " - " + project.Code), headKind, headLabel, context);

            if (projects.Count == 0)
                result.Note = WorkbookMath.T("Kapalı proje listesinde tanımlı proje bulunamadı.");

            result.SubTabs.Add(new WorkbookSubTab(string.Empty, WorkbookMath.T("Toplam")));
            foreach (AntBudgetProject p in projects)
                result.SubTabs.Add(new WorkbookSubTab(p.Code, p.Code.Length == 0 ? p.Name : p.Code));
            result.SubTab = selected;

            result.ExcelName = ExcelBaseName + ".xlsx";
            result.ExcelSkipReel = true;
            result.ExcelSheets = new List<WorkbookResult>
            {
                BuildTab(lines, WorkbookMath.T("Toplam"), WorkbookKinds.Grand, HeadLabel, context)
            };
            foreach (AntBudgetProject p in projects)
            {
                List<AntBudgetLine> sheetLines = lines
                    .Where(l => string.Equals(l.ProjectCode, p.Code, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                result.ExcelSheets.Add(BuildTab(sheetLines, p.Code, WorkbookKinds.Place, p.Title, context));
            }
            foreach (WorkbookResult sheet in result.ExcelSheets)
                sheet.ExcelSkipReel = true;
            return result;
        }

        /// <summary>Toplam sekmesinde ana grup + gider yeri + hesap birleşimi; proje sekmesinde aynı anahtar proje içinde.</summary>
        static List<Detail> Details(IEnumerable<AntBudgetLine> lines, WorkbookState state, bool[] use)
        {
            Dictionary<string, Detail> map = new Dictionary<string, Detail>(StringComparer.Ordinal);
            foreach (AntBudgetLine line in lines)
            {
                if (!use[line.Month])
                    continue;
                string key = line.GroupCode + "|" + line.GroupName + "|" + line.CostCenterCode + "|" + line.AccountCode;
                if (!map.TryGetValue(key, out Detail detail))
                {
                    detail = new Detail
                    {
                        GroupCode = line.GroupCode,
                        GroupName = line.GroupName.Length == 0 ? WorkbookMath.T("Grupsuz") : line.GroupName,
                        GroupSort = (line.GroupCode.Length == 0 ? "zzz" : line.GroupCode) + "|" + line.GroupName,
                        CostCenterCode = line.CostCenterCode,
                        CostCenterName = line.CostCenterName,
                        AccountCode = line.AccountCode,
                        AccountName = line.AccountName
                    };
                    map.Add(key, detail);
                }
                detail.Budget[line.Month] += line.Amount;
            }

            List<Detail> list = map.Values.ToList();
            if (state.HideZeroBudget)
                list = list.Where(d => Sum(d.Budget, use) != 0m).ToList();
            return list;
        }

        WorkbookResult BuildTab(List<AntBudgetLine> lines, string title, string headKind, string headLabel, WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            int[] months = state.ColumnMonths.ToArray();

            WorkbookTable t = new WorkbookTable(this, title);
            t.Text(GdField, "GD", 70);
            t.Text(KindField, "Gider çeşidi", 220);
            t.Text(AccountCodeField, "Muhasebe hesap kodu", 130);
            t.Text(AccountNameField, "Hesap adı", 240);
            t.Text(PrefixField, "Hesap kodu", 90);
            foreach (int m in months)
                t.Number("B" + WorkbookMath.Mm(m), WorkbookMath.ShortMonth(context.Year, m), WorkbookFormats.Money2);
            t.Number("BT", WorkbookMath.T("Toplam"), WorkbookFormats.Money2, 120).Bold = true;

            List<Detail> details = Details(lines, state, use);
            Action<DataRow, decimal[]> amounts = (row, budget) =>
            {
                foreach (int m in months)
                    row["B" + WorkbookMath.Mm(m)] = budget[m];
                row["BT"] = Sum(budget, use);
            };
            Func<IEnumerable<Detail>, decimal[]> total = rows =>
            {
                decimal[] sum = new decimal[13];
                foreach (Detail d in rows)
                    WorkbookMath.Add(sum, d.Budget);
                return sum;
            };

            DataRow head = t.Add(headKind, WorkbookFormats.Money2, null, "head");
            head[KindField] = headLabel;
            amounts(head, total(details));

            foreach (IGrouping<string, Detail> group in details.GroupBy(d => d.GroupSort).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                Detail first = group.First();
                DataRow groupRow = t.Add(WorkbookKinds.Group, WorkbookFormats.Money2, null, "group:" + group.Key);
                groupRow[GdField] = first.GroupCode;
                groupRow[KindField] = first.GroupName;
                amounts(groupRow, total(group));

                foreach (Detail detail in group
                    .OrderBy(d => d.CostCenterCode, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.AccountCode, StringComparer.OrdinalIgnoreCase))
                {
                    DataRow row = t.Add(WorkbookKinds.Detail, WorkbookFormats.Money2, null, null);
                    row[GdField] = detail.CostCenterCode;
                    row[KindField] = detail.CostCenterName.Length == 0 ? detail.GroupName : detail.CostCenterName;
                    row[AccountCodeField] = detail.AccountCode;
                    row[AccountNameField] = detail.AccountName;
                    row[PrefixField] = PlacePage.AccountPrefix(detail.AccountCode);
                    amounts(row, detail.Budget);
                }
            }
            return t.Result;
        }
    }
}
