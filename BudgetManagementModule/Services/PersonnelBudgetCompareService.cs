using System.Collections.Generic;
using System.Data;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Personel bütçe karşılaştırması. Bütçe kişi sayısı tip 5 fişindedir.
    /// Fiili kişi Erp_BudgetActualItem tür 7 satırının Pax kolonudur. Fark fiili eksi bütçedir.
    /// Departman girişinde kişi sayıları departmanın projesine toplanır.
    /// </summary>
    public static class PersonnelBudgetCompareService
    {
        public const string Menu = "Personel Bütçe Karşılaştırma";

        public sealed class Line
        {
            public string Code = string.Empty;
            public string Name = string.Empty;
            public bool Total;
            public int[] Budget = new int[13];
            public int[] Actual = new int[13];
        }

        public sealed class Page
        {
            public bool ByProject;
            public List<Line> Lines = new List<Line>();
        }

        public static Page Load(int year)
        {
            bool byProject = BudgetSettings.PersonnelEntryByProject;
            Dictionary<int, int[]> budget = byProject ? ReadProjectBudget(year) : ReadDepartmentBudget(year);
            Dictionary<int, int[]> actual = ReadActual(year);
            Dictionary<int, DataRow> projects = BudgetLookupData.ById(BudgetLookupData.Projects());

            List<int> ids = new List<int>();
            foreach (int id in projects.Keys)
            {
                if (HasPeople(budget, id) || HasPeople(actual, id))
                    ids.Add(id);
            }
            ids.Sort((left, right) => string.Compare(CodeOf(projects, left), CodeOf(projects, right), System.StringComparison.OrdinalIgnoreCase));

            Page page = new Page { ByProject = byProject };
            Line total = new Line { Name = SLanguage.GetString("TOPLAM"), Total = true };
            foreach (int id in ids)
            {
                Line line = new Line
                {
                    Code = CodeOf(projects, id),
                    Name = projects.TryGetValue(id, out DataRow project) ? BudgetDb.Str(project["ProjectName"]) : id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Budget = Months(budget, id),
                    Actual = Months(actual, id)
                };
                page.Lines.Add(line);
                Add(total, line);
            }
            if (HasPeople(budget, 0) || HasPeople(actual, 0))
            {
                Line loose = new Line
                {
                    Name = SLanguage.GetString("Projesiz"),
                    Budget = Months(budget, 0),
                    Actual = Months(actual, 0)
                };
                page.Lines.Add(loose);
                Add(total, loose);
            }
            if (page.Lines.Count > 0)
                page.Lines.Add(total);
            return page;
        }

        static Dictionary<int, int[]> ReadProjectBudget(int year)
        {
            Dictionary<int, int[]> map = new Dictionary<int, int[]>();
            foreach (DataRow row in PersonnelBudgetEntryService.Read(year, true).Rows)
                Put(map, BudgetDb.Int(row["LineId"]), BudgetDb.Int(row["Mon"]), BudgetDb.Int(row["Pax"]), false);
            return map;
        }

        static Dictionary<int, int[]> ReadDepartmentBudget(int year)
        {
            Dictionary<int, int> projectOf = new Dictionary<int, int>();
            HashSet<int> summary = new HashSet<int>();
            foreach (DataRow row in BudgetLookupData.Departments().Rows)
            {
                int departmentId = BudgetDb.Int(row["RecId"]);
                if (IsSummary(row))
                {
                    summary.Add(departmentId);
                    continue;
                }
                projectOf[departmentId] = BudgetDb.Int(row["ProjectId"]);
            }
            Dictionary<int, int[]> map = new Dictionary<int, int[]>();
            foreach (DataRow row in PersonnelBudgetEntryService.Read(year, false).Rows)
            {
                int departmentId = BudgetDb.Int(row["LineId"]);
                if (summary.Contains(departmentId))
                    continue;
                int projectId = projectOf.TryGetValue(departmentId, out int found) ? found : 0;
                Put(map, projectId, BudgetDb.Int(row["Mon"]), BudgetDb.Int(row["Pax"]), true);
            }
            return map;
        }

        static Dictionary<int, int[]> ReadActual(int year)
        {
            Dictionary<int, int[]> map = new Dictionary<int, int[]>();
            DataTable table = BudgetDb.Query("PersonnelCompareActual", @"
SELECT ISNULL(i.ProjectId, 0) AS ProjectId, i.FiscalMonth AS Mon, MAX(ISNULL(i.Pax, 0)) AS Pax
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
WHERE a.CompanyId = @C AND a.FiscalYear = @Y
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND i.ItemType = " + BudgetManagementConsts.ActualItemPersonnel + @"
  AND i.FiscalMonth BETWEEN 1 AND 12
GROUP BY ISNULL(i.ProjectId, 0), i.FiscalMonth",
                BudgetDb.Args("C", BudgetDb.CompanyId, "Y", year));
            foreach (DataRow row in table.Rows)
                Put(map, BudgetDb.Int(row["ProjectId"]), BudgetDb.Int(row["Mon"]), BudgetDb.Int(row["Pax"]), false);
            return map;
        }

        static void Put(Dictionary<int, int[]> map, int id, int month, int value, bool sum)
        {
            if (month < 1 || month > 12)
                return;
            if (!map.TryGetValue(id, out int[] months))
            {
                months = new int[13];
                map[id] = months;
            }
            if (sum)
                months[month] += value;
            else
                months[month] = value;
        }

        static int[] Months(Dictionary<int, int[]> map, int id)
        {
            if (map.TryGetValue(id, out int[] months))
                return months;
            return new int[13];
        }

        static bool HasPeople(Dictionary<int, int[]> map, int id)
        {
            if (!map.TryGetValue(id, out int[] months))
                return false;
            for (int month = 1; month <= 12; month++)
            {
                if (months[month] != 0)
                    return true;
            }
            return false;
        }

        static string CodeOf(Dictionary<int, DataRow> projects, int id)
        {
            return projects.TryGetValue(id, out DataRow project) ? BudgetDb.Str(project["ProjectCode"]) : string.Empty;
        }

        static void Add(Line total, Line line)
        {
            for (int month = 1; month <= 12; month++)
            {
                total.Budget[month] += line.Budget[month];
                total.Actual[month] += line.Actual[month];
            }
        }

        static bool IsSummary(DataRow department)
        {
            string code = BudgetDb.Str(department["DepartmentCode"]);
            string name = BudgetDb.Str(department["DepartmentName"]);
            return string.Equals(code, "DEP.019", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "TOPLAM", System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
