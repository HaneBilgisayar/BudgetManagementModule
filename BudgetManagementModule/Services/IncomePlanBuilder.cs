using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BudgetManagementModule.Services
{
    public readonly struct IncomePlanMove
    {
        public IncomePlanMove(string accountCode, int month, decimal net, string accountName)
        {
            AccountCode = accountCode ?? "";
            Month = month;
            Net = net;
            AccountName = accountName ?? "";
        }

        public string AccountCode { get; }
        public int Month { get; }
        public decimal Net { get; }
        public string AccountName { get; }
    }

    public sealed class IncomePlanRow
    {
        public string BudgetGroup { get; set; } = "";
        public string Code { get; set; } = "";
        public string MovingAccount { get; set; } = "";
        public string Name { get; set; } = "";
        public string Tone { get; set; } = "Detail";
        public string[] Cells { get; set; } = new string[52];
    }

    /// <summary>
    /// Seçilen yılın 6'lı fişlerinden gelir bütçe karşılaştırmasını ay ay kurar. Bütçe fişi yazmaz.
    /// Fark = gelir − bütçe. Oran = fark ÷ bütçe. Bütçe sıfırsa oran çizgidir.
    /// </summary>
    public static class IncomePlanBuilder
    {
        const decimal TaxRate = 0.25m;
        static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

        public static IReadOnlyList<IncomePlanRow> Build(
            IReadOnlyList<IncomePlanMove> moves,
            decimal[] salesBudget,
            IReadOnlyDictionary<string, string> groups)
        {
            decimal[] budget = salesBudget ?? new decimal[13];
            IReadOnlyDictionary<string, string> groupOf = groups ?? new Dictionary<string, string>(StringComparer.Ordinal);
            decimal[] actual600 = Sum(moves, "600");
            decimal[] sales = PlanSales(actual600, budget);
            decimal[] other = FlatAverage(Sum(moves, "602"));
            List<int> mature = MatureMonths(actual600);
            decimal[] returns = Magnitude(RateOf(Sum(moves, "610"), actual600, mature, sales));
            decimal[] discounts = Magnitude(RateOf(Sum(moves, "611"), actual600, mature, sales));
            decimal[] service = Regression(actual600, Sum(moves, "622"), sales);
            decimal[] marketing = Regression(actual600, Sum(moves, "631"), sales);
            decimal[] admin = FlatAverage(Sum(moves, "632"));
            decimal[] interest = FlatAverage(LastNonZero(Sum(moves, "642"), 3));
            decimal[] finance = FlatAverage(Sum(moves, "661030101"));
            decimal[] extraordinaryIncome = FlatAverage(Sum(moves, "679030101"));
            decimal[] extraordinaryExpense = FlatAverage(StructuralExpense(moves, MonthsWith(Sum(moves, "622"))));

            decimal[] gross = Add(sales, other);
            decimal[] net = Subtract(gross, returns, discounts);
            decimal[] grossProfit = Add(net, service);
            decimal[] operating = Add(grossProfit, marketing, admin);
            decimal[] ordinary = Add(operating, interest, finance);
            decimal[] pretax = Add(ordinary, extraordinaryIncome, extraordinaryExpense);
            decimal[] tax = YearEndTax(pretax);
            decimal[] result = Add(pretax, tax);

            decimal[] gelir600 = actual600;
            decimal[] gelir601 = Sum(moves, "601");
            decimal[] gelir602 = Sum(moves, "602");
            decimal[] gelir610 = Magnitude(Sum(moves, "610"));
            decimal[] gelir611 = Magnitude(Sum(moves, "611"));
            decimal[] gelir612 = Sum(moves, "612");
            decimal[] gelir622 = Sum(moves, "622");
            decimal[] gelir630 = Sum(moves, "630");
            decimal[] gelir631 = Sum(moves, "631");
            decimal[] gelir632 = Sum(moves, "632");
            decimal[] gelir642 = Sum(moves, "642");
            decimal[] gelir661 = Sum(moves, "661030101");
            decimal[] gelir679 = Sum(moves, "679030101");
            decimal[] gelir689 = StructuralRaw(moves);
            decimal[] gelir691 = Sum(moves, "691");
            decimal[] gelirGross = Add(gelir600, gelir602);
            decimal[] gelirNet = Subtract(gelirGross, gelir610, gelir611);
            decimal[] gelirGrossProfit = Add(gelirNet, gelir622);
            decimal[] gelirOperating = Add(gelirGrossProfit, gelir631, gelir632);
            decimal[] gelirOrdinary = Add(gelirOperating, gelir642, gelir661);
            decimal[] gelirPretax = Add(gelirOrdinary, gelir679, gelir689);
            decimal[] gelirResult = Add(gelirPretax, gelir691);

            List<IncomePlanRow> rows = new List<IncomePlanRow>();
            AddLine(rows, moves, groupOf, "600", "Yurtiçi satışlar", sales, gelir600, false, null);
            AddLine(rows, moves, groupOf, "601", "Yurtdışı satışlar", new decimal[13], gelir601, false, null);
            AddLine(rows, moves, groupOf, "602", "Diğer gelirler", other, gelir602, false, null);
            rows.Add(Total("60", "Brüt satışlar", gross, gelirGross));
            AddLine(rows, moves, groupOf, "610", "Satıştan iadeler", returns, gelir610, true, null);
            AddLine(rows, moves, groupOf, "611", "Satış iskontoları", discounts, gelir611, true, null);
            AddLine(rows, moves, groupOf, "612", "Diğer indirimler", new decimal[13], gelir612, false, null);
            rows.Add(Total("C", "Net satışlar", net, gelirNet));
            AddLine(rows, moves, groupOf, "622", "Satılan hizmet maliyeti", service, gelir622, false, null);
            rows.Add(Total("E", "Brüt satış kârı veya zararı", grossProfit, gelirGrossProfit));
            AddLine(rows, moves, groupOf, "630", "Araştırma ve geliştirme giderleri", new decimal[13], gelir630, false, null);
            AddLine(rows, moves, groupOf, "631", "Pazarlama, satış ve dağıtım giderleri", marketing, gelir631, false, null);
            AddLine(rows, moves, groupOf, "632", "Genel yönetim giderleri", admin, gelir632, false, null);
            rows.Add(Total("G", "Faaliyet kârı veya zararı", operating, gelirOperating));
            AddLine(rows, moves, groupOf, "642", "Faiz gelirleri", interest, gelir642, false, null);
            AddLine(rows, moves, groupOf, "661", "Uzun vadeli borçlanma giderleri", finance, gelir661, false, code => code.StartsWith("661030101", StringComparison.Ordinal));
            rows.Add(Total("K", "Olağan kâr veya zarar", ordinary, gelirOrdinary));
            AddLine(rows, moves, groupOf, "679", "Diğer olağandışı gelir ve kârlar", extraordinaryIncome, gelir679, false, code => code.StartsWith("679030101", StringComparison.Ordinal));
            AddLine(rows, moves, groupOf, "689", "Diğer olağandışı gider ve zararlar", extraordinaryExpense, gelir689, false, IsStructural);
            rows.Add(Total("N", "Dönem kârı veya zararı", pretax, gelirPretax));
            rows.Add(Detail("691", "Dönem kârı vergi karşılığı", tax, gelir691, ""));
            rows.Add(Total("O", "Dönem net kârı veya zararı", result, gelirResult));
            return rows;
        }

        public static IncomePlanRow Tonaj(decimal[] budgetKg, decimal[] actualKg)
        {
            decimal[] budget = Fit(budgetKg);
            decimal[] actual = Fit(actualKg);
            decimal budgetTotal = SumMonths(budget);
            decimal actualTotal = SumMonths(actual);
            string[] cells = new string[52];
            for (int month = 1; month <= 12; month++)
                WriteKg(cells, month - 1, budget[month], actual[month]);
            WriteKg(cells, 12, budgetTotal, actualTotal);
            return new IncomePlanRow
            {
                Name = "Bütçe Yıkama KG / Fiili Yıkama KG",
                Tone = "Tonaj",
                Cells = cells
            };
        }

        static decimal[] Fit(decimal[] source)
        {
            decimal[] months = new decimal[13];
            if (source == null)
                return months;
            for (int month = 1; month <= 12 && month < source.Length; month++)
                months[month] = source[month];
            return months;
        }

        static void AddLine(
            List<IncomePlanRow> rows,
            IReadOnlyList<IncomePlanMove> moves,
            IReadOnlyDictionary<string, string> groups,
            string code,
            string name,
            decimal[] plan,
            decimal[] income,
            bool absolute,
            Func<string, bool> include)
        {
            rows.Add(Detail(code, name, plan, income, GroupOf(groups, code)));
            List<Leaf> leaves = moves
                .Where(move => move.AccountCode.StartsWith(code, StringComparison.Ordinal) && move.AccountCode.Length > code.Length)
                .GroupBy(move => move.AccountCode, StringComparer.Ordinal)
                .Select(group => LeafOf(group, absolute))
                .Where(leaf => leaf.Actual != 0)
                .OrderBy(leaf => leaf.Code, StringComparer.Ordinal)
                .ToList();
            if (leaves.Count == 0)
                return;

            List<Leaf> included = leaves.Where(leaf => include == null || include(leaf.Code)).ToList();
            decimal basis = included.Sum(leaf => leaf.Actual);
            Dictionary<string, decimal[]> shares = new Dictionary<string, decimal[]>(StringComparer.Ordinal);
            for (int index = 0; index < included.Count; index++)
            {
                Leaf leaf = included[index];
                decimal[] months = new decimal[13];
                bool last = index == included.Count - 1;
                for (int month = 1; month <= 12; month++)
                {
                    if (last)
                    {
                        decimal used = 0;
                        for (int prior = 0; prior < index; prior++)
                            used += shares[included[prior].Code][month];
                        months[month] = plan[month] - used;
                    }
                    else if (basis != 0)
                        months[month] = Round(plan[month] * leaf.Actual / basis);
                }

                shares[leaf.Code] = months;
            }

            foreach (Leaf leaf in leaves)
            {
                decimal[] months = shares.ContainsKey(leaf.Code) ? shares[leaf.Code] : new decimal[13];
                string label = string.IsNullOrWhiteSpace(leaf.Name) ? FormatCode(leaf.Code) : leaf.Name;
                rows.Add(Row(code, label, "Move", months, leaf.Months, FormatCode(leaf.Code), GroupOf(groups, leaf.Code)));
            }
        }

        readonly struct Leaf
        {
            public Leaf(string code, string name, decimal actual, decimal[] months)
            {
                Code = code;
                Name = name;
                Actual = actual;
                Months = months;
            }

            public string Code { get; }
            public string Name { get; }
            public decimal Actual { get; }
            public decimal[] Months { get; }
        }

        static Leaf LeafOf(IGrouping<string, IncomePlanMove> group, bool absolute)
        {
            decimal[] months = new decimal[13];
            decimal actual = 0;
            string name = "";
            foreach (IncomePlanMove move in group)
            {
                actual += move.Net;
                if (name.Length == 0 && !string.IsNullOrWhiteSpace(move.AccountName))
                    name = move.AccountName;
                if (move.Month < 1 || move.Month > 12)
                    continue;
                months[move.Month] += absolute ? Math.Abs(move.Net) : move.Net;
            }

            return new Leaf(group.Key, name, actual, months);
        }

        static bool IsStructural(string code)
        {
            return !code.StartsWith("689030101", StringComparison.Ordinal)
                && !code.StartsWith("689030106", StringComparison.Ordinal)
                && !code.StartsWith("689030110", StringComparison.Ordinal);
        }

        static string GroupOf(IReadOnlyDictionary<string, string> groups, string code)
        {
            string group;
            return groups != null && groups.TryGetValue(code, out group) ? group : "";
        }

        static string FormatCode(string digits)
        {
            if (digits == null || digits.Length <= 3)
                return digits ?? "";
            List<string> parts = new List<string> { digits.Substring(0, 3) };
            for (int index = 3; index < digits.Length; index += 2)
                parts.Add(digits.Substring(index, Math.Min(2, digits.Length - index)));
            return string.Join(" ", parts);
        }

        static decimal[] PlanSales(decimal[] actual, decimal[] budget)
        {
            decimal actualSum = 0;
            decimal budgetSum = 0;
            for (int month = 1; month <= 12; month++)
            {
                if (actual[month] == 0 || budget[month] == 0)
                    continue;
                actualSum += actual[month];
                budgetSum += budget[month];
            }

            decimal rate = budgetSum == 0 ? 0 : actualSum / budgetSum;
            decimal[] plan = new decimal[13];
            for (int month = 1; month <= 12; month++)
            {
                if (actual[month] != 0)
                    plan[month] = Round(actual[month]);
                else if (budget[month] != 0 && rate != 0)
                    plan[month] = Round(budget[month] * rate);
            }

            return plan;
        }

        static List<int> MatureMonths(decimal[] sales)
        {
            decimal peak = 0;
            for (int month = 1; month <= 12; month++)
                peak = Math.Max(peak, sales[month]);
            List<int> months = new List<int>();
            if (peak == 0)
                return months;
            for (int month = 1; month <= 12; month++)
            {
                if (sales[month] >= peak * 0.5m)
                    months.Add(month);
            }

            return months;
        }

        static decimal[] RateOf(decimal[] actual, decimal[] sales, IReadOnlyList<int> months, decimal[] planSales)
        {
            decimal pay = 0;
            decimal baseSales = 0;
            foreach (int month in months)
            {
                pay += actual[month];
                baseSales += sales[month];
            }

            decimal rate = baseSales == 0 ? 0 : pay / baseSales;
            decimal[] plan = new decimal[13];
            for (int month = 1; month <= 12; month++)
                plan[month] = Round(planSales[month] * rate);
            return plan;
        }

        static decimal[] Regression(decimal[] sales, decimal[] cost, decimal[] planSales)
        {
            int n = 0;
            decimal sx = 0, sy = 0, sxx = 0, sxy = 0;
            for (int month = 1; month <= 12; month++)
            {
                if (sales[month] == 0 || cost[month] == 0)
                    continue;
                n++;
                sx += sales[month];
                sy += cost[month];
                sxx += sales[month] * sales[month];
                sxy += sales[month] * cost[month];
            }

            decimal denominator = n * sxx - sx * sx;
            if (n < 2 || denominator == 0)
                return FlatAverage(cost);

            decimal slope = (n * sxy - sx * sy) / denominator;
            decimal intercept = (sy - slope * sx) / n;
            decimal[] plan = new decimal[13];
            for (int month = 1; month <= 12; month++)
                plan[month] = Round(intercept + slope * planSales[month]);
            return plan;
        }

        static decimal[] FlatAverage(decimal[] source)
        {
            int count = 0;
            decimal sum = 0;
            for (int month = 1; month <= 12; month++)
            {
                if (source[month] == 0)
                    continue;
                count++;
                sum += source[month];
            }

            decimal[] plan = new decimal[13];
            if (count == 0)
                return plan;
            decimal monthAmount = Round(sum / count);
            for (int month = 1; month <= 12; month++)
                plan[month] = monthAmount;
            return plan;
        }

        static decimal[] LastNonZero(decimal[] source, int take)
        {
            List<int> picked = new List<int>();
            for (int month = 12; month >= 1 && picked.Count < take; month--)
            {
                if (source[month] != 0)
                    picked.Add(month);
            }

            decimal[] narrowed = new decimal[13];
            foreach (int month in picked)
                narrowed[month] = source[month];
            return narrowed;
        }

        static decimal[] StructuralRaw(IReadOnlyList<IncomePlanMove> moves)
        {
            decimal[] raw = new decimal[13];
            foreach (IncomePlanMove move in moves)
            {
                if (move.Month < 1 || move.Month > 12 || !move.AccountCode.StartsWith("689", StringComparison.Ordinal) || !IsStructural(move.AccountCode))
                    continue;
                raw[move.Month] += move.Net;
            }

            return raw;
        }

        static decimal[] StructuralExpense(IReadOnlyList<IncomePlanMove> moves, IReadOnlyList<int> window)
        {
            decimal[] raw = StructuralRaw(moves);
            if (window.Count == 0)
                return raw;

            decimal sum = 0;
            foreach (int month in window)
                sum += raw[month];
            decimal[] averaged = new decimal[13];
            decimal amount = sum / window.Count;
            for (int month = 1; month <= 12; month++)
                averaged[month] = amount;
            return averaged;
        }

        static List<int> MonthsWith(decimal[] source)
        {
            List<int> months = new List<int>();
            for (int month = 1; month <= 12; month++)
            {
                if (source[month] != 0)
                    months.Add(month);
            }

            return months;
        }

        static decimal[] YearEndTax(decimal[] pretax)
        {
            decimal[] tax = new decimal[13];
            decimal year = SumMonths(pretax);
            if (year <= 0)
                return tax;
            tax[12] = -Round(year * TaxRate);
            return tax;
        }

        static decimal[] Sum(IReadOnlyList<IncomePlanMove> moves, string prefix)
        {
            decimal[] months = new decimal[13];
            if (moves == null)
                return months;
            foreach (IncomePlanMove move in moves)
            {
                if (move.Month < 1 || move.Month > 12)
                    continue;
                if (move.AccountCode.StartsWith(prefix, StringComparison.Ordinal))
                    months[move.Month] += move.Net;
            }

            return months;
        }

        static decimal[] Magnitude(decimal[] source)
        {
            decimal[] months = new decimal[13];
            for (int month = 1; month <= 12; month++)
                months[month] = Math.Abs(source[month]);
            return months;
        }

        static decimal[] Subtract(decimal[] basis, params decimal[][] parts)
        {
            decimal[] total = (decimal[])basis.Clone();
            foreach (decimal[] part in parts)
            {
                for (int month = 1; month <= 12; month++)
                    total[month] -= part[month];
            }

            return total;
        }

        static decimal[] Add(params decimal[][] parts)
        {
            decimal[] total = new decimal[13];
            foreach (decimal[] part in parts)
            {
                for (int month = 1; month <= 12; month++)
                    total[month] += part[month];
            }

            return total;
        }

        static decimal SumMonths(decimal[] months)
        {
            decimal total = 0;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }

        static decimal Round(decimal value)
        {
            return decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        }

        static IncomePlanRow Detail(string code, string name, decimal[] budget, decimal[] income, string group)
        {
            return Row(code, name, "Detail", budget, income, "", group);
        }

        static IncomePlanRow Total(string code, string name, decimal[] budget, decimal[] income)
        {
            return Row(code, name, "Total", budget, income, "", "");
        }

        static IncomePlanRow Row(
            string code,
            string name,
            string tone,
            decimal[] budget,
            decimal[] income,
            string movingAccount,
            string group)
        {
            decimal total = SumMonths(budget);
            decimal incomeTotal = SumMonths(income);
            return new IncomePlanRow
            {
                BudgetGroup = group ?? "",
                Code = code ?? "",
                MovingAccount = movingAccount ?? "",
                Name = name ?? "",
                Tone = tone,
                Cells = MeasureCells(budget, total, income, incomeTotal)
            };
        }

        static string[] MeasureCells(decimal[] budget, decimal budgetTotal, decimal[] income, decimal incomeTotal)
        {
            string[] cells = new string[52];
            for (int month = 1; month <= 12; month++)
                WriteMeasure(cells, month - 1, budget[month], income[month]);
            WriteMeasure(cells, 12, budgetTotal, incomeTotal);
            return cells;
        }

        static void WriteMeasure(string[] cells, int block, decimal budget, decimal income)
        {
            int index = block * 4;
            cells[index] = Money(budget);
            cells[index + 1] = Money(income);
            cells[index + 2] = Money(income - budget);
            cells[index + 3] = Rate(budget, income);
        }

        static void WriteKg(string[] cells, int block, decimal budget, decimal actual)
        {
            int index = block * 4;
            cells[index] = Kg(budget);
            cells[index + 1] = Kg(actual);
            cells[index + 2] = Kg(actual - budget);
            cells[index + 3] = Rate(budget, actual);
        }

        static string Rate(decimal budget, decimal actual)
        {
            return budget == 0 ? "—" : ((actual - budget) / budget).ToString("P1", Turkish);
        }

        static string Money(decimal value)
        {
            return value.ToString("N2", Turkish);
        }

        static string Kg(decimal value)
        {
            return value.ToString("N3", Turkish);
        }
    }
}
