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
    public static class LaundryGroupEngine
    {
        public const string ShapeBudget = "Bütçe Ana Grup";
        public const string ShapePlace = "Ana Grup - Gider Çeşidi";
        public const string GrandBudget = "ANT-GRUP";
        public const string GrandPlace = "ANT GRUP FİİLİ";

        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Part
        {
            public string AccountFrom;
            public string AccountTo;
            public string[] Projects;
            public string Header;
            public string Foot;
        }

        public static readonly Part[] Parts =
        {
            new Part { AccountFrom = "770", AccountTo = "780", Projects = new[] { "6100", "6900" }, Header = "ANT-YÖNETİM BÜTÇE", Foot = "ANT-YÖNETİM" },
            new Part { AccountFrom = "740", AccountTo = "750", Projects = new[] { "6200", "6300", "6400", "6500", "6600" }, Header = "ANT-HİZMET 740 BÜTÇE", Foot = "ANT-HİZMET MALİYET TOPLAMI" },
            new Part { AccountFrom = "760", AccountTo = "770", Projects = new[] { "6700" }, Header = "ANT-SATIŞ BÜTÇE", Foot = "ANT-SATIŞ" }
        };

        public static readonly string[] ProjectOrder =
        {
            "6100", "6200", "6300", "6400", "6500", "6600", "6700", "6900"
        };

        public sealed class Line
        {
            public string ProjectCode = string.Empty;
            public string GroupCode = string.Empty;
            public string GroupName = string.Empty;
            public string CostCode = string.Empty;
            public string CostName = string.Empty;
            public string AccountCode = string.Empty;
            public string AccountName = string.Empty;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
        }

        public sealed class Slot
        {
            public string Code = string.Empty;
            public string Name = string.Empty;
            public int Order = int.MaxValue;
        }

        public sealed class DataSet
        {
            public bool PlaceShape;
            public List<Line> Lines = new List<Line>();
            public List<Line> Income = new List<Line>();
            public List<Line> ExpenseGroups = new List<Line>();
            public List<Slot> IncomeSlots = new List<Slot>();
            public List<Slot> ExpenseSlots = new List<Slot>();
            public List<Slot> MainGroups = new List<Slot>();
            public List<Line> Places = new List<Line>();
            public Dictionary<string, string> ProjectNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public sealed class Options
        {
            public bool Beside = true;
            public bool HideZeroBudget;
            public bool HideZeroActual;
            public bool HideIdle;
            public bool OmitAccount = true;
            public string Period = "Yıllık";
            public readonly bool[] MonthOn = new bool[13];
        }

        public sealed class Sheet
        {
            public string Key { get; set; } = string.Empty;
            public string Header { get; set; } = string.Empty;
            public string ToolTip { get; set; } = string.Empty;
            public DataTable Body { get; set; }
            public DataTable Foot { get; set; }
        }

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

        static Sheet Make(
            DataSet data, Options options, bool dropAccount, int[] columns, int[] window, bool windowBlank,
            string key, string header, string tip, string[] projects, string footName)
        {
            List<Line> source = projects == null
                ? data.Lines
                : data.Lines.Where(line => projects.Contains(line.ProjectCode, StringComparer.OrdinalIgnoreCase)).ToList();
            List<Line> merged = Merge(source, dropAccount).Where(line => Keep(line, options, window)).ToList();
            DataTable body = Table();
            DataTable foot = Table();
            bool beside = options.Beside;
            if (data.PlaceShape)
            {
                AppendBlock(body, data.IncomeSlots, Scope(data.Income, projects), options, columns, window, windowBlank, beside,
                    "IncomeHeader", "GELİRLER", "Income", "IncomeTotal", "GELİRLER TOPLAMI", "Grupsuz gelir", false);
                AppendBlock(body, data.ExpenseSlots, Scope(data.ExpenseGroups, projects), options, columns, window, windowBlank, beside,
                    "ExpenseHeader", "GİDER HESAPLARI", "ExpenseGroup", "ExpenseTotal", "6 GİDER HESAPLAR", null, true);
            }
            else if (ShowsIncome(key))
            {
                AppendBlock(body, IncomeSlots(data), IncomeLines(data), options, columns, window, windowBlank, beside,
                    "IncomeHeader", "GELİRLER", "Income", "IncomeTotal", "GELİRLER TOPLAMI", "Grupsuz gelir", false);
            }
            AddMoney(foot, "Grand", string.Empty, footName, string.Empty, string.Empty, Sum(merged), columns, window, windowBlank, beside, false);
            if (data.PlaceShape)
                AppendPlaces(body, data, merged, options, columns, window, windowBlank, beside);
            else
            {
                AddMoney(body, "ExpenseTotal", string.Empty, "GİDERLER TOPLAMI", string.Empty, string.Empty,
                    ExpenseMainTotal(merged), columns, window, windowBlank, beside, false);
                AppendGroups(body, merged, columns, window, windowBlank, beside);
                EnsureFinanceRows(body, merged, columns, window, windowBlank, beside, options);
            }
            if (data.PlaceShape)
                AddMoney(body, "ExpenseTotal", string.Empty, "7 GİDER HESAPLAR", string.Empty, string.Empty, Sum(merged), columns, window, windowBlank, beside, false);
            Stamp(body);
            return new Sheet { Key = key, Header = header, ToolTip = tip, Body = body, Foot = foot };
        }

        static bool ShowsIncome(string key)
        {
            return string.IsNullOrEmpty(key)
                || string.Equals(key, Parts[0].Header, StringComparison.OrdinalIgnoreCase);
        }

        static bool ExpenseCode(string code)
        {
            if (string.IsNullOrEmpty(code))
                return false;
            return code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GC", StringComparison.OrdinalIgnoreCase);
        }

        static List<Slot> IncomeSlots(DataSet data)
        {
            return data.IncomeSlots.Where(slot => !ExpenseCode(slot.Code)).ToList();
        }

        static List<Line> IncomeLines(DataSet data)
        {
            return data.Income.Where(line => !ExpenseCode(line.GroupCode)).ToList();
        }

        /// <summary>
        /// GİDERLER TOPLAMI, görünen GÇ grupları ile GD01, GD02, GD09, GD10, GD11, GD12 ve GD14 tutarıdır.
        /// GÇ33 ve GÇ34 dahildir. GG ve diğer GD kodları girmez. Masraf yeri ikinci kez eklenmez.
        /// </summary>
        static (decimal[] Budget, decimal[] Actual) ExpenseMainTotal(IEnumerable<Line> lines)
        {
            return Sum(lines.Where(line => CountsInExpenseTotal(line.GroupCode)));
        }

        static bool CountsInExpenseTotal(string code)
        {
            string key = FoldGroup(code);
            if (key.StartsWith("GC", StringComparison.Ordinal))
                return true;
            return key == "GD01" || key == "GD02" || key == "GD09" || key == "GD10"
                || key == "GD11" || key == "GD12" || key == "GD14";
        }

        static bool IsFinance(string code)
        {
            string key = FoldGroup(code);
            return key == "GC33" || key == "GC34";
        }

        static string FoldGroup(string code)
        {
            return (code ?? string.Empty).Trim().ToUpper(Tr).Replace("Ç", "C").Replace("ç", "C");
        }

        static string FinanceName(string code, string found)
        {
            if (!string.IsNullOrWhiteSpace(found))
                return found.Trim();
            return FoldGroup(code) == "GC34" ? "Kur Farkı" : "Finansman Giderleri";
        }

        static void AppendGroups(DataTable body, List<Line> lines, int[] columns, int[] window, bool windowBlank, bool beside)
        {
            foreach (IGrouping<string, Line> group in lines
                .GroupBy(line => line.GroupCode ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => string.IsNullOrWhiteSpace(group.Key) ? "zzz" : group.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                Line first = group.First();
                string title = string.IsNullOrWhiteSpace(first.GroupName)
                    ? (string.IsNullOrWhiteSpace(group.Key) ? "Grupsuz" : group.Key)
                    : first.GroupName;
                if (string.IsNullOrWhiteSpace(group.Key))
                    title = "Grupsuz";
                if (IsFinance(group.Key))
                    title = FinanceName(group.Key, first.GroupName);
                AddMoney(body, "Group", group.Key, title, string.Empty, string.Empty, Sum(group), columns, window, windowBlank, beside, false);
                foreach (Line line in group.OrderBy(item => item.CostCode, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.AccountCode, StringComparer.CurrentCultureIgnoreCase))
                {
                    if (IsHiddenAccount(line.AccountCode))
                        continue;
                    AddMoney(body, "Detail", line.CostCode, line.CostName, line.AccountCode, line.AccountName, Pair(line), columns, window, windowBlank, beside, true);
                }
            }
        }

        static void EnsureFinanceRows(DataTable body, List<Line> lines, int[] columns, int[] window, bool windowBlank, bool beside, Options options)
        {
            HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in body.Rows)
            {
                if (row["Gd"] == DBNull.Value)
                    continue;
                present.Add(FoldGroup(Convert.ToString(row["Gd"])));
            }
            foreach (string code in new[] { "GÇ33", "GÇ34" })
            {
                if (present.Contains(FoldGroup(code)))
                    continue;
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                if (!Shows(options, window, budget, actual))
                    continue;
                Line named = lines.FirstOrDefault(line => FoldGroup(line.GroupCode) == FoldGroup(code));
                AddMoney(body, "Group", code, FinanceName(code, named == null ? string.Empty : named.GroupName),
                    string.Empty, string.Empty, (budget, actual), columns, window, windowBlank, beside, false);
            }
        }

        static void ReadFinance(int companyId, int year, DataSet data)
        {
            foreach (AntBudgetLine row in AntBudgetSource.Lines(companyId, year, ProjectOrder, "780", "790"))
            {
                if (!IsFinance(row.GroupCode) || IsReflection(row.AccountCode))
                    continue;
                Add(data.Lines, row.ProjectCode, row.GroupCode, FinanceName(row.GroupCode, row.GroupName),
                    row.CostCenterCode, row.CostCenterName, row.AccountCode, row.AccountName, row.Month, row.Amount, false);
            }
            foreach (DataRow row in ActualRows(companyId, year, ProjectOrder, "780", "790"))
            {
                string group = BudgetDb.Str(row["GroupCode"]).Trim();
                string account = BudgetDb.Str(row["AccountCode"]).Trim();
                if (!IsFinance(group) || IsReflection(account))
                    continue;
                Add(data.Lines, BudgetDb.Str(row["ProjectCode"]).Trim(), group, FinanceName(group, BudgetDb.Str(row["GroupName"]).Trim()),
                    BudgetDb.Str(row["CostCode"]).Trim(), BudgetDb.Str(row["CostName"]).Trim(),
                    account, BudgetDb.Str(row["AccountName"]).Trim(),
                    BudgetDb.Int(row["Mon"]), BudgetDb.Dec(row["Amount"]), true);
            }
        }

        static bool IsReflection(string account)
        {
            string text = (account ?? string.Empty).Trim();
            string[] blocked = { "711", "721", "731", "741", "751", "761", "771", "781", "791" };
            foreach (string code in blocked)
            {
                if (text.StartsWith(code, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        static bool IsHiddenAccount(string account)
        {
            return (account ?? string.Empty).Trim().StartsWith("780", StringComparison.Ordinal);
        }

        static void AppendPlaces(DataTable body, DataSet data, List<Line> lines, Options options, int[] columns, int[] window, bool windowBlank, bool beside)
        {
            List<Slot> slots = new List<Slot>(data.MainGroups);
            HashSet<string> known = new HashSet<string>(slots.Select(s => s.Code), StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, Line> extra in lines.Concat(data.Places)
                .Where(line => line.GroupCode.Length > 0 && !known.Contains(line.GroupCode))
                .GroupBy(line => line.GroupCode, StringComparer.OrdinalIgnoreCase))
            {
                slots.Add(new Slot { Code = extra.Key, Name = extra.First().GroupName, Order = int.MaxValue });
                known.Add(extra.Key);
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Slot slot in slots.OrderBy(s => s.Order).ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase))
            {
                if (!seen.Add(slot.Code))
                    continue;
                List<Line> members = WithPlaces(lines.Where(line => line.GroupCode.Equals(slot.Code, StringComparison.OrdinalIgnoreCase)), data.Places, slot.Code);
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                foreach (Line line in members)
                {
                    for (int m = 1; m <= 12; m++)
                    {
                        budget[m] += line.Budget[m];
                        actual[m] += line.Actual[m];
                    }
                }
                if (!Shows(options, window, budget, actual))
                    continue;
                string title = string.IsNullOrWhiteSpace(slot.Name) ? slot.Code : slot.Name;
                AddMoney(body, "Group", slot.Code, title, string.Empty, string.Empty, (budget, actual), columns, window, windowBlank, beside, false);
                foreach (Line line in members.OrderBy(item => item.CostCode, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.AccountCode, StringComparer.CurrentCultureIgnoreCase))
                {
                    if (Shows(options, window, line.Budget, line.Actual))
                        AddMoney(body, "Detail", line.CostCode, line.CostName, line.AccountCode, line.AccountName, Pair(line), columns, window, windowBlank, beside, true);
                }
            }
            List<Line> loose = WithPlaces(lines.Where(line => line.GroupCode.Length == 0), data.Places, string.Empty);
            if (loose.Count == 0)
                return;
            decimal[] looseBudget = new decimal[13];
            decimal[] looseActual = new decimal[13];
            foreach (Line line in loose)
            {
                for (int m = 1; m <= 12; m++)
                {
                    looseBudget[m] += line.Budget[m];
                    looseActual[m] += line.Actual[m];
                }
            }
            if (!Shows(options, window, looseBudget, looseActual))
                return;
            AddMoney(body, "Group", string.Empty, "Grupsuz", string.Empty, string.Empty, (looseBudget, looseActual), columns, window, windowBlank, beside, false);
            foreach (Line line in loose.OrderBy(item => item.CostCode, StringComparer.CurrentCultureIgnoreCase))
            {
                if (Shows(options, window, line.Budget, line.Actual))
                    AddMoney(body, "Detail", line.CostCode, line.CostName, line.AccountCode, line.AccountName, Pair(line), columns, window, windowBlank, beside, true);
            }
        }

        static List<Line> WithPlaces(IEnumerable<Line> lines, List<Line> places, string groupCode)
        {
            List<Line> members = lines.ToList();
            HashSet<string> have = new HashSet<string>(members.Select(line => line.CostCode), StringComparer.OrdinalIgnoreCase);
            foreach (Line place in places)
            {
                if (!string.Equals(place.GroupCode, groupCode, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (place.CostCode.Length == 0 || !have.Add(place.CostCode))
                    continue;
                members.Add(place);
            }
            return members;
        }

        static void AppendBlock(
            DataTable body, List<Slot> slots, List<Line> lines, Options options, int[] columns, int[] window, bool windowBlank, bool beside,
            string headerKind, string header, string rowKind, string totalKind, string totalName, string looseTitle, bool codeOrder)
        {
            AddText(body, headerKind, header);
            List<Slot> all = new List<Slot>(slots);
            HashSet<string> known = new HashSet<string>(slots.Select(s => s.Code), StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<string, Line> extra in lines.Where(line => line.GroupCode.Length > 0 && !known.Contains(line.GroupCode)).GroupBy(line => line.GroupCode, StringComparer.OrdinalIgnoreCase))
                all.Add(new Slot { Code = extra.Key, Name = extra.First().GroupName, Order = int.MaxValue });
            decimal[] totalB = new decimal[13];
            decimal[] totalA = new decimal[13];
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IEnumerable<Slot> ordered = codeOrder
                ? all.OrderBy(CodeOrder).ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
                : all.OrderBy(s => s.Order).ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase);
            foreach (Slot slot in ordered)
            {
                if (!seen.Add(slot.Code))
                    continue;
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                foreach (Line line in lines.Where(line => line.GroupCode.Equals(slot.Code, StringComparison.OrdinalIgnoreCase)))
                {
                    for (int m = 1; m <= 12; m++)
                    {
                        budget[m] += line.Budget[m];
                        actual[m] += line.Actual[m];
                    }
                }
                AddInto(totalB, totalA, budget, actual);
                if (!Shows(options, window, budget, actual))
                    continue;
                string name = string.IsNullOrWhiteSpace(slot.Name) ? slot.Code : slot.Name;
                AddMoney(body, rowKind, slot.Code, name, string.Empty, string.Empty, (budget, actual), columns, window, windowBlank, beside, false);
            }
            if (looseTitle != null)
            {
                List<Line> loose = lines.Where(line => line.GroupCode.Length == 0).ToList();
                if (loose.Count > 0)
                {
                    decimal[] budget = new decimal[13];
                    decimal[] actual = new decimal[13];
                    foreach (Line line in loose)
                    {
                        for (int m = 1; m <= 12; m++)
                        {
                            budget[m] += line.Budget[m];
                            actual[m] += line.Actual[m];
                        }
                    }
                    AddInto(totalB, totalA, budget, actual);
                    if (Shows(options, window, budget, actual))
                        AddMoney(body, rowKind, string.Empty, looseTitle, string.Empty, string.Empty, (budget, actual), columns, window, windowBlank, beside, false);
                }
            }
            AddMoney(body, totalKind, string.Empty, totalName, string.Empty, string.Empty, (totalB, totalA), columns, window, windowBlank, beside, false);
        }

        static void AddMoney(
            DataTable table, string kind, string code, string name, string accountCode, string accountName,
            (decimal[] Budget, decimal[] Actual) pair, int[] columns, int[] window, bool windowBlank, bool beside, bool detailTone)
        {
            DataRow row = table.NewRow();
            decimal budgetTotal = windowBlank ? 0m : SumOf(pair.Budget, window);
            decimal actualTotal = windowBlank ? 0m : SumOf(pair.Actual, window);
            row["Look"] = detailTone ? Tone(budgetTotal, actualTotal) : kind;
            row["Section"] = SectionOf(kind, code, name, accountCode);
            row["Gd"] = code ?? string.Empty;
            row["Name"] = name ?? string.Empty;
            row["AccountCode"] = accountCode ?? string.Empty;
            row["AccountName"] = accountName ?? string.Empty;
            row["Prefix"] = Prefix(accountCode);
            HashSet<int> shown = new HashSet<int>(columns);
            for (int m = 1; m <= 12; m++)
            {
                if (!shown.Contains(m))
                    continue;
                row["M" + m] = pair.Budget[m];
                if (beside)
                {
                    row["A" + m] = pair.Actual[m];
                    row["D" + m] = (pair.Actual[m] - pair.Budget[m]).ToString("N2", Tr);
                    row["P" + m] = Rate(pair.Budget[m], pair.Actual[m]);
                }
            }
            if (!windowBlank)
            {
                row["TB"] = budgetTotal;
                row["TF"] = actualTotal;
                row["TD"] = (actualTotal - budgetTotal).ToString("N2", Tr);
                row["TO"] = Rate(budgetTotal, actualTotal);
            }
            table.Rows.Add(row);
            if (!beside && !windowBlank)
            {
                DataRow under = table.NewRow();
                under["Look"] = "Actual";
                under["Name"] = "Fiili";
                for (int m = 1; m <= 12; m++)
                {
                    if (shown.Contains(m))
                        under["M" + m] = pair.Actual[m];
                }
                if (columns.Length == 0 && !windowBlank)
                    under["TF"] = actualTotal;
                table.Rows.Add(under);
            }
        }

        static void AddText(DataTable table, string kind, string name)
        {
            DataRow row = table.NewRow();
            row["Look"] = kind;
            row["Section"] = SectionOf(kind, string.Empty, name, string.Empty);
            row["Name"] = name ?? string.Empty;
            table.Rows.Add(row);
        }

        static void Stamp(DataTable body)
        {
            int no = 1;
            foreach (DataRow row in body.Rows)
                row["Seq"] = (no++).ToString(CultureInfo.InvariantCulture);
        }

        static bool Keep(Line line, Options options, int[] window)
        {
            return Shows(options, window, line.Budget, line.Actual);
        }

        static bool Shows(Options options, int[] window, decimal[] budget, decimal[] actual)
        {
            decimal b = window.Length == 0 ? 0m : SumOf(budget, window);
            decimal a = window.Length == 0 ? 0m : SumOf(actual, window);
            if (options.HideIdle && b == 0m && a == 0m)
                return false;
            if (options.HideZeroBudget && b == 0m)
                return false;
            if (options.HideZeroActual && a == 0m)
                return false;
            return true;
        }

        static List<Line> Merge(IEnumerable<Line> source, bool dropAccount)
        {
            Dictionary<string, Line> map = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (Line line in source)
            {
                string key = dropAccount
                    ? line.GroupCode + "|" + line.CostCode
                    : line.GroupCode + "|" + line.CostCode + "|" + line.AccountCode;
                if (!map.TryGetValue(key, out Line merged))
                {
                    merged = new Line
                    {
                        GroupCode = line.GroupCode,
                        GroupName = line.GroupName,
                        CostCode = line.CostCode,
                        CostName = line.CostName,
                        AccountCode = dropAccount ? string.Empty : line.AccountCode,
                        AccountName = dropAccount ? string.Empty : line.AccountName
                    };
                    map[key] = merged;
                }
                else
                {
                    if (merged.GroupName.Length == 0)
                        merged.GroupName = line.GroupName;
                    if (merged.CostName.Length == 0)
                        merged.CostName = line.CostName;
                    if (merged.AccountName.Length == 0)
                        merged.AccountName = line.AccountName;
                }
                for (int m = 1; m <= 12; m++)
                {
                    merged.Budget[m] += line.Budget[m];
                    merged.Actual[m] += line.Actual[m];
                }
            }
            return map.Values.ToList();
        }

        static (decimal[] Budget, decimal[] Actual) Sum(IEnumerable<Line> lines)
        {
            decimal[] budget = new decimal[13];
            decimal[] actual = new decimal[13];
            foreach (Line line in lines)
            {
                for (int m = 1; m <= 12; m++)
                {
                    budget[m] += line.Budget[m];
                    actual[m] += line.Actual[m];
                }
            }
            return (budget, actual);
        }

        static (decimal[] Budget, decimal[] Actual) Pair(Line line)
        {
            return (line.Budget, line.Actual);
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

        static void Add(List<Line> lines, string project, string group, string groupName, string cost, string costName, string account, string accountName, int month, decimal amount, bool actual)
        {
            if (month < 1 || month > 12)
                return;
            string key = string.Join("|", project ?? string.Empty, group ?? string.Empty, cost ?? string.Empty, account ?? string.Empty);
            Line line = lines.FirstOrDefault(item => string.Equals(string.Join("|", item.ProjectCode, item.GroupCode, item.CostCode, item.AccountCode), key, StringComparison.OrdinalIgnoreCase));
            if (line == null)
            {
                line = new Line
                {
                    ProjectCode = project ?? string.Empty,
                    GroupCode = group ?? string.Empty,
                    GroupName = groupName ?? string.Empty,
                    CostCode = cost ?? string.Empty,
                    CostName = costName ?? string.Empty,
                    AccountCode = account ?? string.Empty,
                    AccountName = accountName ?? string.Empty
                };
                lines.Add(line);
            }
            else
            {
                if (line.GroupName.Length == 0)
                    line.GroupName = groupName ?? string.Empty;
                if (line.CostName.Length == 0)
                    line.CostName = costName ?? string.Empty;
                if (line.AccountName.Length == 0)
                    line.AccountName = accountName ?? string.Empty;
            }
            if (actual)
                line.Actual[month] += amount;
            else
                line.Budget[month] += amount;
        }

        static void AlignToPlace(DataSet data)
        {
            Dictionary<string, Line> byCost = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
            foreach (Line place in data.Places)
            {
                if (place.CostCode.Length == 0 || place.GroupCode.Length == 0)
                    continue;
                if (!byCost.ContainsKey(place.CostCode))
                    byCost[place.CostCode] = place;
            }
            foreach (Line line in data.Lines)
            {
                if (IsFinance(line.GroupCode))
                    continue;
                if (line.CostCode.Length == 0 || !byCost.TryGetValue(line.CostCode, out Line place))
                    continue;
                line.GroupCode = place.GroupCode;
                if (place.GroupName.Length > 0)
                    line.GroupName = place.GroupName;
            }
        }

        static List<Line> Scope(List<Line> lines, string[] projects)
        {
            if (projects == null)
                return lines;
            return lines.Where(line => line.ProjectCode.Length > 0 && projects.Contains(line.ProjectCode, StringComparer.OrdinalIgnoreCase)).ToList();
        }

        static DataRowCollection ActualRows(int companyId, int year, IReadOnlyList<string> projects, string accountFrom, string accountTo)
        {
            Dictionary<string, object> args = BudgetDb.Args(
                "CompanyId", companyId,
                "AccountFrom", accountFrom,
                "AccountTo", accountTo,
                "YearStart", new DateTime(year, 1, 1),
                "YearEnd", new DateTime(year + 1, 1, 1));
            string sql = ActualSql(args, projects);
            return BudgetDb.Query("LaundryActual", sql, args).Rows;
        }

        static string ActualSql(IDictionary<string, object> args, IReadOnlyList<string> projects)
        {
            string list = BudgetSql.Codes(args, projects, "Pc");
            return @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       ISNULL(c.CostCenterCode, N'') AS CostCode,
       ISNULL(c.CostCenterName, N'') AS CostName,
       ISNULL(a.AccountCode, N'') AS AccountCode,
       ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(r.BudgetGroupCode, N'') AS ReportCode,
       ISNULL(r.BudgetGroupName, N'') AS ReportName,
       MONTH(gli.ReceiptDate) AS Mon,
       SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) AS Amount
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK)
    ON p.RecId = NULLIF(gli.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = NULLIF(gli.CostCenterId, 0)
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = gl.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_BudgetMainGroup AS r WITH (NOLOCK)
    ON r.RecId = c.BudgetReportId AND r.CompanyId = gl.CompanyId
   AND r.BudgetType = 101 AND ISNULL(r.IsDeleted, 0) = 0 AND ISNULL(r.InUse, 1) = 1
WHERE gl.CompanyId = @CompanyId
  AND (p.ProjectCode IN (" + list + @") OR NULLIF(gli.ProjectId, 0) IS NULL)
  AND a.AccountCode >= @AccountFrom AND a.AccountCode < @AccountTo
  AND " + ReflectionExclude() + @"
  AND gli.ReceiptDate >= @YearStart AND gli.ReceiptDate < @YearEnd
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
GROUP BY p.ProjectCode, g.BudgetGroupCode, g.BudgetGroupName,
         c.CostCenterCode, c.CostCenterName, a.AccountCode, a.AccountName,
         r.BudgetGroupCode, r.BudgetGroupName, MONTH(gli.ReceiptDate)";
        }

        static void ReadLedgerGroups(int companyId, int year, List<Line> income, List<Line> expense, bool actual)
        {
            string amount = actual
                ? "SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0))"
                : "SUM(ISNULL(i.Amount, 0))";
            string month = actual ? "MONTH(gli.ReceiptDate)" : "MONTH(i.StartDate)";
            Dictionary<string, object> args = BudgetDb.Args(
                "CompanyId", companyId,
                "YearStart", new DateTime(year, 1, 1),
                "YearEnd", new DateTime(year + 1, 1, 1));
            string sql = actual ? LedgerActualSql(args, amount, month) : LedgerBudgetSql(args, amount, month);
            foreach (DataRow row in BudgetDb.Query(actual ? "LaundryLedgerActual" : "LaundryLedgerBudget", sql, args).Rows)
            {
                string group = BudgetDb.Str(row["GroupCode"]).Trim();
                bool gd = group.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
                decimal value = BudgetDb.Dec(row["Amount"]);
                if (actual && gd)
                    value = -value;
                Add(gd ? expense : income, BudgetDb.Str(row["ProjectCode"]).Trim(), group, BudgetDb.Str(row["GroupName"]).Trim(),
                    string.Empty, string.Empty, string.Empty, string.Empty, BudgetDb.Int(row["Mon"]), value, actual);
            }
        }

        static string LedgerBudgetSql(IDictionary<string, object> args, string amount, string month)
        {
            string list = BudgetSql.Codes(args, ProjectOrder, "Pc");
            return @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       " + month + @" AS Mon,
       " + amount + @" AS Amount
FROM dbo.Erp_Budget AS b WITH (NOLOCK)
INNER JOIN dbo.Erp_BudgetItem AS i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK)
    ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK)
    ON p.RecId = NULLIF(i.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = NULLIF(i.CostCenterId, 0)
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = b.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType = 2
  AND (p.ProjectCode IN (" + list + @") OR NULLIF(i.ProjectId, 0) IS NULL)
  AND i.StartDate >= @YearStart AND i.StartDate < @YearEnd
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND " + ReflectionExclude() + @"
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND (
        (ISNULL(g.BudgetType, 0) = 2 AND ISNULL(g.CDType, 1) = 0)
        OR (ISNULL(g.BudgetGroupCode, N'') = N'' AND (
            (a.AccountCode >= N'60' AND a.AccountCode < N'61')
            OR (a.AccountCode >= N'64' AND a.AccountCode < N'65')
            OR (a.AccountCode >= N'67' AND a.AccountCode < N'68')
            OR ISNULL(a.CDType, 0) = 2))
      )
GROUP BY p.ProjectCode, g.BudgetGroupCode, g.BudgetGroupName, " + month;
        }

        static string LedgerActualSql(IDictionary<string, object> args, string amount, string month)
        {
            string list = BudgetSql.Codes(args, ProjectOrder, "Pc");
            return @"
SELECT ISNULL(p.ProjectCode, N'') AS ProjectCode,
       ISNULL(g.BudgetGroupCode, N'') AS GroupCode,
       ISNULL(g.BudgetGroupName, N'') AS GroupName,
       " + month + @" AS Mon,
       " + amount + @" AS Amount
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN dbo.Erp_Project AS p WITH (NOLOCK)
    ON p.RecId = NULLIF(gli.ProjectId, 0) AND ISNULL(p.IsDeleted, 0) = 0
LEFT JOIN dbo.Erp_CostCenter AS c WITH (NOLOCK) ON c.RecId = NULLIF(gli.CostCenterId, 0)
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND g.CompanyId = gl.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
WHERE gl.CompanyId = @CompanyId
  AND (p.ProjectCode IN (" + list + @") OR NULLIF(gli.ProjectId, 0) IS NULL)
  AND gli.ReceiptDate >= @YearStart AND gli.ReceiptDate < @YearEnd
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND " + ReflectionExclude() + @"
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND (
        (ISNULL(g.BudgetType, 0) = 2 AND ISNULL(g.CDType, 1) = 0)
        OR (ISNULL(g.BudgetGroupCode, N'') = N'' AND (
            (a.AccountCode >= N'60' AND a.AccountCode < N'61')
            OR (a.AccountCode >= N'64' AND a.AccountCode < N'65')
            OR (a.AccountCode >= N'67' AND a.AccountCode < N'68')
            OR ISNULL(a.CDType, 0) = 2))
      )
GROUP BY p.ProjectCode, g.BudgetGroupCode, g.BudgetGroupName, " + month;
        }

        static List<Slot> GroupSlots(int companyId, bool income)
        {
            string sql = @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, IncomeOrderNo AS Ord
FROM dbo.Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0
  AND ISNULL(BudgetType, 0) = 2 AND ISNULL(CDType, 1) = 0
ORDER BY IncomeOrderNo, BudgetGroupCode";
            return ReadSlots(sql, companyId);
        }

        static List<Slot> MainGroups(int companyId)
        {
            string sql = @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, ExpenseOrderNo AS Ord
FROM dbo.Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND BudgetType = 101
  AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(InUse, 1) = 1
ORDER BY ExpenseOrderNo, BudgetGroupCode";
            return ReadSlots(sql, companyId);
        }

        static List<Slot> ReadSlots(string sql, int companyId)
        {
            List<Slot> list = new List<Slot>();
            foreach (DataRow row in BudgetDb.Query("LaundrySlots", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length == 0)
                    continue;
                list.Add(new Slot
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Name"]).Trim(),
                    Order = row["Ord"] == DBNull.Value ? int.MaxValue : Convert.ToInt32(row["Ord"])
                });
            }
            return list;
        }

        static List<Line> Places(int companyId)
        {
            string sql = @"
SELECT ISNULL(c.CostCenterCode, N'') AS CostCode,
       ISNULL(c.CostCenterName, N'') AS CostName,
       ISNULL(r.BudgetGroupCode, ISNULL(g.BudgetGroupCode, N'')) AS GroupCode,
       ISNULL(r.BudgetGroupName, ISNULL(g.BudgetGroupName, N'')) AS GroupName
FROM dbo.Erp_CostCenter AS c WITH (NOLOCK)
LEFT JOIN dbo.Erp_BudgetMainGroup AS r WITH (NOLOCK)
    ON r.RecId = c.BudgetReportId AND r.CompanyId = c.CompanyId
   AND r.BudgetType = 101 AND ISNULL(r.IsDeleted, 0) = 0 AND ISNULL(r.InUse, 1) = 1
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = c.BudgetGroupId AND g.CompanyId = c.CompanyId AND ISNULL(g.IsDeleted, 0) = 0
WHERE c.CompanyId = @CompanyId AND ISNULL(c.IsDeleted, 0) = 0
ORDER BY c.CostCenterCode";
            List<Line> list = new List<Line>();
            foreach (DataRow row in BudgetDb.Query("LaundryPlaces", sql, BudgetDb.Args("CompanyId", companyId)).Rows)
            {
                string code = BudgetDb.Str(row["CostCode"]).Trim();
                if (code.Length == 0)
                    continue;
                string group = BudgetDb.Str(row["GroupCode"]).Trim();
                string name = BudgetDb.Str(row["GroupName"]).Trim();
                list.Add(new Line
                {
                    CostCode = code,
                    CostName = BudgetDb.Str(row["CostName"]).Trim(),
                    GroupCode = group,
                    GroupName = name.Length == 0 ? group : name
                });
            }
            return list;
        }

        static string ReflectionExclude()
        {
            string[] accounts = { "711", "721", "731", "741", "751", "761", "771", "781", "791" };
            return "NOT (" + string.Join(" OR ", accounts.Select(code => "LTRIM(a.AccountCode) LIKE N'" + code + "%'")) + ")";
        }

        static decimal SumOf(decimal[] values, int[] months)
        {
            decimal sum = 0m;
            foreach (int month in months)
                sum += values[month];
            return sum;
        }

        static void AddInto(decimal[] budget, decimal[] actual, decimal[] addBudget, decimal[] addActual)
        {
            for (int m = 1; m <= 12; m++)
            {
                budget[m] += addBudget[m];
                actual[m] += addActual[m];
            }
        }

        static int CodeOrder(Slot slot)
        {
            string digits = new string((slot.Code ?? string.Empty).Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out int number) ? number : int.MaxValue;
        }

        static string Prefix(string accountCode)
        {
            string text = (accountCode ?? string.Empty).Trim();
            if (text.Length == 0)
                return string.Empty;
            string[] parts = text.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return parts[0] + "-" + (parts[1] == "03" ? "93" : parts[1]);
            return text.Length <= 6 ? text : text.Substring(0, 6);
        }

        static string Rate(decimal budget, decimal actual)
        {
            if (budget == 0m)
                return 0m.ToString("P1", Tr);
            return ((actual - budget) / budget).ToString("P1", Tr);
        }

        static string SectionOf(string kind, string code, string name, string account)
        {
            string paint = code ?? string.Empty;
            if (string.Equals(kind, "Detail", StringComparison.OrdinalIgnoreCase))
                paint = !string.IsNullOrEmpty(account) ? "A:" + account : "C:" + (code ?? string.Empty);
            string group = string.Equals(kind, "Detail", StringComparison.OrdinalIgnoreCase) ? null : code;
            return ReportSectionPaint.Classify(paint, kind, name, null, group) ?? string.Empty;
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
    }
}
