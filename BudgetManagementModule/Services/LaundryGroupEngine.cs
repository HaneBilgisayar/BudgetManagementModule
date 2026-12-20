using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Laundry Grup. Üç parçayı ayrı okur, aynı grup kodunda birleştirir.
    /// Seçenekler okunmuş satırı yeniden okumaz. Rapor kutusu yeniden okur.
    /// </summary>

    public static partial class LaundryGroupEngine
    {
        public const string ShapeBudget = "Bütçe Ana Grup";
        public const string ShapePlace = "Ana Grup - Gider Çeşidi";
        public const string GrandBudget = "ANT-GRUP";
        public const string GrandPlace = "ANT GRUP FİİLİ";

        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public static DataSet Load(int companyId, int year, bool placeShape)
        {
            DataSet data = new DataSet { PlaceShape = placeShape };
            foreach (string code in ProjectOrder)
                data.ProjectNames[code] = string.Empty;
            foreach (AntBudgetProject project in AntBudgetSource.Projects(companyId, ProjectOrder))
                data.ProjectNames[project.Code] = project.Name ?? string.Empty;

            foreach (Part part in Parts)
            {
                foreach (AntBudgetLine row in AntBudgetSource.Lines(companyId, year, part.Projects, part.AccountFrom, part.AccountTo))
                    Add(data.Lines, row.ProjectCode, row.GroupCode, row.GroupName, row.CostCenterCode, row.CostCenterName, row.AccountCode, row.AccountName, row.Month, row.Amount, false);
                foreach (DataRow row in ActualRows(companyId, year, part.Projects, part.AccountFrom, part.AccountTo))
                {
                    string reportCode = BudgetDb.Str(row["ReportCode"]).Trim();
                    string group = reportCode.Length > 0 && placeShape ? reportCode : BudgetDb.Str(row["GroupCode"]).Trim();
                    string groupName = reportCode.Length > 0 && placeShape ? BudgetDb.Str(row["ReportName"]).Trim() : BudgetDb.Str(row["GroupName"]).Trim();
                    if (groupName.Length == 0)
                        groupName = group;
                    Add(data.Lines, BudgetDb.Str(row["ProjectCode"]).Trim(), group, groupName,
                        BudgetDb.Str(row["CostCode"]).Trim(), BudgetDb.Str(row["CostName"]).Trim(),
                        BudgetDb.Str(row["AccountCode"]).Trim(), BudgetDb.Str(row["AccountName"]).Trim(),
                        BudgetDb.Int(row["Mon"]), BudgetDb.Dec(row["Amount"]), true);
                }
            }

            data.IncomeSlots = GroupSlots(companyId, income: true);
            data.ExpenseSlots = data.IncomeSlots.Where(s => s.Code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)).ToList();
            data.IncomeSlots = data.IncomeSlots.Where(s => !s.Code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)).ToList();
            ReadLedgerGroups(companyId, year, data.Income, data.ExpenseGroups, actual: false);
            ReadLedgerGroups(companyId, year, data.Income, data.ExpenseGroups, actual: true);
            ReadFinance(companyId, year, data);
            if (!placeShape)
                return data;

            data.MainGroups = MainGroups(companyId);
            data.Places = Places(companyId);
            AlignToPlace(data);
            return data;
        }

        public static List<Sheet> Present(DataSet data, Options options, out string info)
        {
            bool dropAccount = data.PlaceShape || options.OmitAccount;
            int[] columns = ColumnMonths(options);
            int[] window = WindowMonths(options);
            bool windowBlank = window.Length == 0;
            string grand = data.PlaceShape ? GrandPlace : GrandBudget;

            List<Sheet> sheets = new List<Sheet>();
            sheets.Add(Make(data, options, dropAccount, columns, window, windowBlank, string.Empty, "Toplam", string.Join(", ", ProjectOrder), null, grand));
            foreach (Part part in Parts)
            {
                string header = data.PlaceShape
                    ? part.Header.Replace(" BÜTÇE", string.Empty).Trim()
                    : part.Header;
                sheets.Add(Make(data, options, dropAccount, columns, window, windowBlank, part.Header, header, string.Join(", ", part.Projects), part.Projects, part.Foot));
            }
            foreach (string code in ProjectOrder)
            {
                string name = data.ProjectNames.TryGetValue(code, out string found) ? found : string.Empty;
                string label = string.IsNullOrWhiteSpace(name) ? code : code + " " + name;
                sheets.Add(Make(data, options, dropAccount, columns, window, windowBlank, code, label, code, new[] { code }, grand));
            }

            List<string> missing = new List<string>();
            foreach (string code in ProjectOrder)
            {
                bool hasBudget = data.Lines.Any(line =>
                    string.Equals(line.ProjectCode, code, StringComparison.OrdinalIgnoreCase)
                    && line.Budget.Skip(1).Any(v => v != 0m));
                if (hasBudget)
                    continue;
                string name = data.ProjectNames.TryGetValue(code, out string found) ? found : string.Empty;
                missing.Add(string.IsNullOrWhiteSpace(name) ? code : code + " " + name);
            }
            info = missing.Count == 0
                ? string.Empty
                : "Bütçe satırı olmayan projeler: " + string.Join(", ", missing) + ".";
            return sheets;
        }

        public static int[] ColumnMonths(Options options)
        {
            return BudgetMonthWindow.Columns(options.Period, BudgetMonthWindow.FromFlags(options.MonthOn));
        }

        public static int[] WindowMonths(Options options)
        {
            return BudgetMonthWindow.Total(options.Period, BudgetMonthWindow.FromFlags(options.MonthOn));
        }

        public static DataTable Table()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Seq", typeof(string));
            table.Columns.Add("Look", typeof(string));
            table.Columns.Add("Section", typeof(string));
            table.Columns.Add("Gd", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("Prefix", typeof(string));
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
            return table;
        }
    }
}
