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
    }
}
