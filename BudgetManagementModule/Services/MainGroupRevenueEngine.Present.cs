using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>008 Ana grup geliri. Görünüm ve dönem fişi yeniden okumaz.</summary>

    public static partial class MainGroupRevenueEngine
    {
        public static Page Present(Source source, bool detail, string period, IReadOnlyCollection<int> checkedMonths, string valueMode)
        {
            Page page = new Page();
            if (source == null)
                source = new Source();
            string mode = valueMode == ValueBudget || valueMode == ValueCompare ? valueMode : ValueActual;
            int[] window = Window(period, checkedMonths);
            int[] columns = ColumnMonths(period, checkedMonths);
            page.Columns = Headers(detail, columns, mode);
            List<Measure> rows = new List<Measure>();
            decimal[] tonajBudget = new decimal[13];
            decimal[] tonajActual = new decimal[13];
            foreach (ServiceKg service in source.Services ?? new List<ServiceKg>())
            {
                Add(tonajBudget, service.Months);
                Add(tonajActual, service.Actual);
                if (!VisibleSide(service.Months, service.Actual, mode))
                    continue;
                string name = (service.Name ?? "").Trim();
                rows.Add(MeasureOf("Tonaj", service.Code, name.Length == 0 ? "Aylık Yıkama KG" : name, "", "", service.Months, service.Actual, 3, false, 0m, 0m));
            }
            rows.Add(MeasureOf("TonajTotal", "", "Aylık Yıkama KG", "", "", tonajBudget, tonajActual, 3, false, 0m, 0m));

            List<GroupBlock> groups = (source.Facts ?? new List<Fact>())
                .GroupBy(line => line.GroupCode ?? "", StringComparer.OrdinalIgnoreCase)
                .Select(group => new GroupBlock(
                    group.Key,
                    group.First().GroupName,
                    group.Min(line => line.Order),
                    group.OrderBy(line => line.AccountCode, StringComparer.OrdinalIgnoreCase).ToList()))
                .ToList();
            EnsureGroups(groups, source.Groups);
            groups = groups
                .OrderBy(group => CodeNumber(group.Code))
                .ThenBy(group => group.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

            decimal[] incomeBudget = new decimal[13];
            decimal[] incomeActual = new decimal[13];
            decimal[] expenseBudget = new decimal[13];
            decimal[] expenseActual = new decimal[13];
            int accounts = 0;
            accounts += WriteGroups(rows, groups.Where(group => IsGl(group.Code)), incomeBudget, incomeActual, mode, detail);
            rows.Add(MeasureOf("Total", "", "Gelir (GL) Toplam", "", "", incomeBudget, incomeActual, 2, false, 0m, 0m));
            accounts += WriteGroups(rows, groups.Where(group => !IsGl(group.Code) && !IsGd(group.Code)), null, null, mode, detail);
            accounts += WriteGroups(rows, groups.Where(group => IsGd(group.Code)), expenseBudget, expenseActual, mode, detail, true);
            rows.Add(MeasureOf("Total", "", "Gider (GD) Toplam", "", "", expenseBudget, expenseActual, 2, false, 0m, 0m));
            WriteRatios(rows, source, tonajBudget, tonajActual, window);

            List<Line> lines = new List<Line>();
            int sıra = 1;
            foreach (Measure row in rows)
            {
                Line line = Render(row, mode, window, columns);
                line.Values["Sira"] = sıra.ToString(CultureInfo.InvariantCulture);
                sıra++;
                lines.Add(line);
            }
            page.Lines = lines;

            int incomeGroups = groups.Count(group => IsGl(group.Code));
            int expenseGroups = groups.Count(group => IsGd(group.Code));
            string accountsText = detail ? ", " + accounts.ToString(CultureInfo.InvariantCulture) + " hesap" : "";
            string empty = EmptyNote(source, mode);
            string lead = incomeGroups.ToString(CultureInfo.InvariantCulture) + " gelir grubu, "
                + expenseGroups.ToString(CultureInfo.InvariantCulture) + " gider grubu" + accountsText + "."
                + empty
                + " " + ValueNote(mode)
                + " Tanımlı bütün GL grupları GL01, GL02 sırasında, GD grupları GD01, GD02 sırasında listelenir; tutarı olmayan grup sıfır görünür. Alt satırlar gelirin kiloya ve EUR kura bölümüdür.";
            page.Note = string.IsNullOrEmpty(source.Note) ? lead : source.Note;
            return page;
        }

        static string ValueNote(string mode)
        {
            if (mode == ValueCompare)
                return "Bütçe ve fiili yan yanadır. Fark, fiili eksi bütçedir. Sapma, farkın bütçeye bölümüdür. Bütçe sıfırsa sapma çizgidir.";
            if (mode == ValueBudget)
                return "Tutar, 6 ile başlayan onaylı gelir bütçesinin ay toplamıdır. Yıkama KG, satış bütçesinin kilosudur.";
            return "Tutar, fiili kümedeki 6 ile başlayan gelirin ay toplamıdır. Yıkama KG, fatura kilosudur.";
        }

        static string EmptyNote(Source source, string mode)
        {
            bool budget = HasAmount(source.Facts, false) || HasService(source.Services, false);
            bool actual = HasAmount(source.Facts, true) || HasService(source.Services, true);
            if (mode == ValueBudget && !budget)
                return " " + source.Year.ToString(CultureInfo.InvariantCulture) + " yılında 6 ile başlayan gelir bütçe satırı yok.";
            if (mode == ValueActual && !actual)
                return " Fiili kümesi yok.";
            if (mode == ValueCompare && !actual)
                return " Fiili kümesi yok. Fiili sütunu sıfırdır.";
            return "";
        }

        static bool HasAmount(List<Fact> facts, bool actual)
        {
            if (facts == null)
                return false;
            foreach (Fact line in facts)
            {
                if (SumAll(actual ? line.Actual : line.Months) != 0m)
                    return true;
            }
            return false;
        }

        static bool HasService(List<ServiceKg> services, bool actual)
        {
            if (services == null)
                return false;
            foreach (ServiceKg line in services)
            {
                if (SumAll(actual ? line.Actual : line.Months) != 0m)
                    return true;
            }
            return false;
        }

        static bool VisibleSide(decimal[] budget, decimal[] actual, string mode)
        {
            if (mode == ValueCompare)
                return SumAll(budget) != 0m || SumAll(actual) != 0m;
            if (mode == ValueActual)
                return SumAll(actual) != 0m;
            return SumAll(budget) != 0m;
        }

        static void WriteRatios(List<Measure> lines, Source source, decimal[] tonajBudget, decimal[] tonajActual, int[] window)
        {
            decimal[] gelirB = new decimal[13];
            decimal[] gelirA = new decimal[13];
            decimal[] digerB = new decimal[13];
            decimal[] digerA = new decimal[13];
            decimal[] iadeB = new decimal[13];
            decimal[] iadeA = new decimal[13];
            decimal[] iskontoB = new decimal[13];
            decimal[] iskontoA = new decimal[13];
            foreach (Fact line in source.Facts ?? new List<Fact>())
            {
                string digits = BudgetCdTypeRules.Digits(line.AccountCode);
                if (digits.StartsWith("610", StringComparison.Ordinal))
                {
                    Add(iadeB, line.Months);
                    Add(iadeA, line.Actual);
                    continue;
                }
                if (digits.StartsWith("611", StringComparison.Ordinal))
                {
                    Add(iskontoB, line.Months);
                    Add(iskontoA, line.Actual);
                    continue;
                }
                if (!IsGl(line.GroupCode))
                    continue;
                Add(gelirB, line.Months);
                Add(gelirA, line.Actual);
                if (!digits.StartsWith("60", StringComparison.Ordinal))
                {
                    Add(digerB, line.Months);
                    Add(digerA, line.Actual);
                }
            }

            decimal[] kurB = source.Kur ?? new decimal[13];
            decimal[] kurA = source.ActualKur ?? new decimal[13];
            decimal[] brutB = new decimal[13];
            decimal[] brutA = new decimal[13];
            decimal[] satisB = new decimal[13];
            decimal[] satisA = new decimal[13];
            decimal[] netB = new decimal[13];
            decimal[] netA = new decimal[13];
            decimal[] fxB = new decimal[13];
            decimal[] fxA = new decimal[13];
            decimal[] payB = new decimal[13];
            decimal[] payA = new decimal[13];
            decimal[] netPayB = new decimal[13];
            decimal[] netPayA = new decimal[13];
            for (int month = 1; month <= 12; month++)
            {
                payB[month] = gelirB[month] - digerB[month];
                payA[month] = gelirA[month] - digerA[month];
                netPayB[month] = payB[month] - Math.Abs(iadeB[month]) - Math.Abs(iskontoB[month]);
                netPayA[month] = payA[month] - Math.Abs(iadeA[month]) - Math.Abs(iskontoA[month]);
                brutB[month] = Divide(gelirB[month], tonajBudget[month]);
                brutA[month] = Divide(gelirA[month], tonajActual[month]);
                satisB[month] = Divide(payB[month], tonajBudget[month]);
                satisA[month] = Divide(payA[month], tonajActual[month]);
                netB[month] = Divide(netPayB[month], tonajBudget[month]);
                netA[month] = Divide(netPayA[month], tonajActual[month]);
                fxB[month] = Divide(satisB[month], kurB[month]);
                fxA[month] = Divide(satisA[month], kurA[month]);
            }

            decimal satisYearB = Divide(Sum(payB, window), Sum(tonajBudget, window));
            decimal satisYearA = Divide(Sum(payA, window), Sum(tonajActual, window));
            lines.Add(MeasureOf("Ratio", "", "Brüt Gelir Kg", "", "", brutB, brutA, 2, true,
                Divide(Sum(gelirB, window), Sum(tonajBudget, window)),
                Divide(Sum(gelirA, window), Sum(tonajActual, window))));
            lines.Add(MeasureOf("Ratio", "", "Satış Fiyat Kg", "", "", satisB, satisA, 2, true, satisYearB, satisYearA));
            lines.Add(MeasureOf("Ratio", "", "Net Gelir Kg (iade iskonto düşülmüş)", "", "", netB, netA, 2, true,
                Divide(Sum(netPayB, window), Sum(tonajBudget, window)),
                Divide(Sum(netPayA, window), Sum(tonajActual, window))));
            lines.Add(MeasureOf("Ratio", "", "Döviz Gelir", "", "", fxB, fxA, 3, true,
                Divide(satisYearB, AverageNonZero(kurB, window)),
                Divide(satisYearA, AverageNonZero(kurA, window))));
        }

        static int WriteGroups(List<Measure> lines, IEnumerable<GroupBlock> groups, decimal[] bucketBudget, decimal[] bucketActual, string mode, bool detail, bool flipActual = false)
        {
            int accounts = 0;
            foreach (GroupBlock group in groups)
            {
                decimal[] sumBudget = new decimal[13];
                decimal[] sumActual = new decimal[13];
                foreach (Fact line in group.Lines)
                {
                    Add(sumBudget, line.Months);
                    Add(sumActual, flipActual ? Negate(line.Actual) : line.Actual);
                }
                if (bucketBudget != null)
                {
                    Add(bucketBudget, sumBudget);
                    Add(bucketActual, sumActual);
                }
                lines.Add(MeasureOf(detail ? "Group" : "Line", group.Code, group.Name, "", "", sumBudget, sumActual, 2, false, 0m, 0m));
                if (!detail)
                    continue;
                foreach (Fact line in group.Lines)
                {
                    decimal[] actual = flipActual ? Negate(line.Actual) : line.Actual;
                    if (!VisibleSide(line.Months, actual, mode))
                        continue;
                    accounts++;
                    lines.Add(MeasureOf("Detail", group.Code, group.Name, line.AccountCode, line.AccountName, line.Months, actual, 2, false, 0m, 0m));
                }
            }
            return accounts;
        }

        /// <summary>Gelir Bütçe Raporunda GD fiili ters işaretle yazılır. Kaynak dizi değişmez.</summary>
        static decimal[] Negate(decimal[] source)
        {
            decimal[] copy = new decimal[13];
            if (source == null)
                return copy;
            int count = Math.Min(copy.Length, source.Length);
            for (int i = 0; i < count; i++)
                copy[i] = -source[i];
            return copy;
        }

        static Measure MeasureOf(string look, string groupCode, string groupName, string accountCode, string accountName, decimal[] budget, decimal[] actual, int decimals, bool ratio, decimal budgetTotal, decimal actualTotal)
        {
            return new Measure
            {
                Look = look,
                GroupCode = groupCode ?? "",
                GroupName = groupName ?? "",
                AccountCode = accountCode ?? "",
                AccountName = accountName ?? "",
                Budget = budget ?? new decimal[13],
                Actual = actual ?? new decimal[13],
                Decimals = decimals,
                Ratio = ratio,
                BudgetTotal = budgetTotal,
                ActualTotal = actualTotal
            };
        }

        static Line Render(Measure row, string mode, int[] window, int[] columns)
        {
            Line line = new Line { Look = row.Look };
            line.Values["GrupKodu"] = row.GroupCode ?? "";
            line.Values["GrupAdi"] = row.GroupName ?? "";
            line.Values["HesapKodu"] = row.AccountCode ?? "";
            line.Values["HesapAdi"] = row.AccountName ?? "";
            if (mode != ValueCompare)
            {
                bool actual = mode == ValueActual;
                decimal[] months = actual ? row.Actual : row.Budget;
                foreach (int month in columns)
                    line.Values["M" + month.ToString(CultureInfo.InvariantCulture)] = Text(months[month], row.Decimals);
                decimal total = row.Ratio
                    ? (actual ? row.ActualTotal : row.BudgetTotal)
                    : Sum(months, window);
                line.Values["Toplam"] = Text(total, row.Decimals);
                return line;
            }
            foreach (int month in columns)
            {
                string suffix = month.ToString(CultureInfo.InvariantCulture);
                decimal budget = row.Budget[month];
                decimal actual = row.Actual[month];
                line.Values["B" + suffix] = Text(budget, row.Decimals);
                line.Values["A" + suffix] = Text(actual, row.Decimals);
                line.Values["D" + suffix] = Text(actual - budget, row.Decimals);
                line.Values["S" + suffix] = SapmaText(budget, actual);
            }
            decimal totalBudget = row.Ratio ? row.BudgetTotal : Sum(row.Budget, window);
            decimal totalActual = row.Ratio ? row.ActualTotal : Sum(row.Actual, window);
            line.Values["TB"] = Text(totalBudget, row.Decimals);
            line.Values["TA"] = Text(totalActual, row.Decimals);
            line.Values["TD"] = Text(totalActual - totalBudget, row.Decimals);
            line.Values["TS"] = SapmaText(totalBudget, totalActual);
            return line;
        }

        static string SapmaText(decimal budget, decimal actual)
        {
            if (budget == 0m)
                return "—";
            return ((actual - budget) / budget * 100m).ToString("N2", Tr);
        }

        static List<Column> Headers(bool detail, int[] months, string mode)
        {
            List<Column> columns = new List<Column>
            {
                new Column { Field = "Sira", Caption = "Sıra", Width = 56, Frozen = true },
                new Column { Field = "GrupKodu", Caption = "Grup Kodu", Width = 110, Frozen = true },
                new Column { Field = "GrupAdi", Caption = "Grup Adı", Width = 240, Frozen = true }
            };
            if (detail)
            {
                columns.Add(new Column { Field = "HesapKodu", Caption = "Hesap Kodu", Width = 140, Frozen = true });
                columns.Add(new Column { Field = "HesapAdi", Caption = "Hesap Adı", Width = 240, Frozen = true });
            }
            if (mode == ValueCompare)
            {
                foreach (int month in months)
                {
                    string name = BudgetManagementConsts.MonthName(month);
                    string suffix = month.ToString(CultureInfo.InvariantCulture);
                    columns.Add(new Column { Field = "B" + suffix, Caption = name + " Bütçe", Width = 118, Amount = true });
                    columns.Add(new Column { Field = "A" + suffix, Caption = name + " Fiili", Width = 118, Amount = true });
                    columns.Add(new Column { Field = "D" + suffix, Caption = name + " Fark", Width = 110, Amount = true });
                    columns.Add(new Column { Field = "S" + suffix, Caption = name + " Sapma", Width = 100, Amount = true });
                }
                columns.Add(new Column { Field = "TB", Caption = "Toplam Bütçe", Width = 130, Amount = true });
                columns.Add(new Column { Field = "TA", Caption = "Toplam Fiili", Width = 130, Amount = true });
                columns.Add(new Column { Field = "TD", Caption = "Toplam Fark", Width = 120, Amount = true });
                columns.Add(new Column { Field = "TS", Caption = "Toplam Sapma", Width = 110, Amount = true });
                return columns;
            }
            foreach (int month in months)
                columns.Add(new Column { Field = "M" + month.ToString(CultureInfo.InvariantCulture), Caption = BudgetManagementConsts.MonthName(month), Width = 118, Amount = true });
            columns.Add(new Column { Field = "Toplam", Caption = "Toplam", Width = 130, Amount = true });
            return columns;
        }

        static int[] ColumnMonths(string period, IReadOnlyCollection<int> checkedMonths)
        {
            return BudgetMonthWindow.Columns(period, checkedMonths);
        }

        static int[] Window(string period, IReadOnlyCollection<int> checkedMonths)
        {
            return BudgetMonthWindow.Total(period, checkedMonths);
        }
    }
}
