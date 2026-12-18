using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>008 Ana grup geliri. Görünüm ve dönem fişi yeniden okumaz.</summary>
    public static class MainGroupRevenueEngine
    {
        public const string Menu = "Gelir Bütçe Raporu";
        public const string Band = Menu;
        public const string ValueActual = "Fiili";
        public const string ValueBudget = "Bütçe";
        public const string ValueCompare = "Bütçe Fiili Karşılaştırma";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static readonly object CacheGate = new object();
        static readonly Dictionary<string, Source> Cache = new Dictionary<string, Source>(StringComparer.Ordinal);

        public static void Forget(int companyId, int year)
        {
            lock (CacheGate)
                Cache.Remove(companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture));
        }

        public sealed class Fact
        {
            public string GroupCode;
            public string GroupName;
            public int Order = int.MaxValue;
            public string AccountCode;
            public string AccountName;
            public decimal[] Months = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public sealed class GroupDef
        {
            public string Code;
            public string Name;
            public int Order = int.MaxValue;
        }

        public sealed class ServiceKg
        {
            public string Code;
            public string Name;
            public decimal[] Months = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public sealed class Source
        {
            public int Year;
            public List<Fact> Facts = new List<Fact>();
            public List<GroupDef> Groups = new List<GroupDef>();
            public List<ServiceKg> Services = new List<ServiceKg>();
            public decimal[] Kur = new decimal[13];
            public decimal[] ActualKur = new decimal[13];
            public string Note = "";
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public double Width;
            public bool Frozen;
            public bool Amount;
        }

        public sealed class Line
        {
            public string Look;
            public Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        public sealed class Page
        {
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
            public string Note = "";
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source { Year = year };
            if (companyId <= 0)
            {
                source.Note = "Şirket seçili değil.";
                return source;
            }
            ActualStamp.Refresh(companyId, year);
            string key = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture);
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
            }
            source.Facts = ReadFacts(companyId, year);
            MergeFacts(source.Facts, ReadActualFacts(companyId, year));
            source.Groups = ReadGroups(companyId);
            source.Services = ReadServices(companyId, year);
            MergeServices(source.Services, ReadActualServices(companyId, year));
            source.Kur = ReadEur(companyId, year);
            source.ActualKur = ReadActualEur(companyId, year);
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
                Cache[key] = source;
            }
            return source;
        }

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

        static List<Fact> ReadFacts(int companyId, int year)
        {
            string sql = @"
SELECT ISNULL(g.BudgetGroupCode, N'') GrupKod,
       ISNULL(g.BudgetGroupName, N'') GrupAd,
       g.IncomeOrderNo SiraNo,
       ISNULL(a.AccountCode, N'') HesapKod,
       ISNULL(a.AccountName, N'') HesapAd,
       MONTH(i.StartDate) Ay,
       SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK)
    ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId
   AND ISNULL(g.IsDeleted, 0) = 0
   AND ISNULL(g.CDType, 1) = 0
WHERE b.CompanyId = @C
  AND b.BudgetType = 2
  AND " + LedgerBudgetSide.IncomeSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
  AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(a.IsDeleted, 0) = 0
GROUP BY ISNULL(g.BudgetGroupCode, N''), ISNULL(g.BudgetGroupName, N''), g.IncomeOrderNo,
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), MONTH(i.StartDate)";
            DataTable table = BudgetDb.Query("MainGroupRevenue", sql, BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string groupCode = BudgetDb.Str(row["GrupKod"]).Trim();
                string accountCode = BudgetDb.Str(row["HesapKod"]).Trim();
                string key = groupCode + "\u001f" + accountCode;
                Fact line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Fact
                    {
                        GroupCode = groupCode,
                        GroupName = groupCode.Length == 0 ? "Grupsuz" : BudgetDb.Str(row["GrupAd"]).Trim(),
                        Order = row["SiraNo"] == DBNull.Value ? int.MaxValue : Convert.ToInt32(row["SiraNo"]),
                        AccountCode = accountCode,
                        AccountName = BudgetDb.Str(row["HesapAd"]).Trim()
                    };
                    map[key] = line;
                }
                else if (line.Order == int.MaxValue && row["SiraNo"] != DBNull.Value)
                {
                    line.Order = Convert.ToInt32(row["SiraNo"]);
                }
                line.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return map.Values
                .Where(line => SumAll(line.Months) != 0m)
                .OrderBy(line => line.Order)
                .ThenBy(line => line.GroupCode, StringComparer.OrdinalIgnoreCase)
                .ThenBy(line => line.AccountCode, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static List<Fact> ReadActualFacts(int companyId, int year)
        {
            string sql = @"
SELECT ISNULL(g.BudgetGroupCode, N'') GrupKod,
       ISNULL(g.BudgetGroupName, N'') GrupAd,
       g.IncomeOrderNo SiraNo,
       ISNULL(a.AccountCode, N'') HesapKod,
       ISNULL(a.AccountName, N'') HesapAd,
       i.FiscalMonth Ay,
       SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) Tutar
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId
   AND ISNULL(g.IsDeleted, 0) = 0
   AND ISNULL(g.CDType, 1) = 0
WHERE h.CompanyId = @C
  AND h.FiscalYear = @Y
  AND i.ItemType = " + BudgetManagementConsts.ActualItemIncome + @"
  AND i.FiscalMonth BETWEEN 1 AND 12
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(h.IsDeleted, 0) = 0
  AND ISNULL(h.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(a.IsDeleted, 0) = 0
GROUP BY ISNULL(g.BudgetGroupCode, N''), ISNULL(g.BudgetGroupName, N''), g.IncomeOrderNo,
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), i.FiscalMonth";
            DataTable table = BudgetDb.Query("MainGroupRevenueActual", sql, BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string groupCode = BudgetDb.Str(row["GrupKod"]).Trim();
                string accountCode = BudgetDb.Str(row["HesapKod"]).Trim();
                string key = groupCode + "\u001f" + accountCode;
                Fact line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new Fact
                    {
                        GroupCode = groupCode,
                        GroupName = groupCode.Length == 0 ? "Grupsuz" : BudgetDb.Str(row["GrupAd"]).Trim(),
                        Order = row["SiraNo"] == DBNull.Value ? int.MaxValue : Convert.ToInt32(row["SiraNo"]),
                        AccountCode = accountCode,
                        AccountName = BudgetDb.Str(row["HesapAd"]).Trim()
                    };
                    map[key] = line;
                }
                line.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return map.Values.Where(line => SumAll(line.Months) != 0m).ToList();
        }

        static void MergeFacts(List<Fact> budget, List<Fact> actual)
        {
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (Fact line in budget)
                map[line.GroupCode + "\u001f" + line.AccountCode] = line;
            foreach (Fact line in actual ?? new List<Fact>())
            {
                string key = line.GroupCode + "\u001f" + line.AccountCode;
                Fact current;
                if (!map.TryGetValue(key, out current))
                {
                    current = new Fact
                    {
                        GroupCode = line.GroupCode,
                        GroupName = line.GroupName,
                        Order = line.Order,
                        AccountCode = line.AccountCode,
                        AccountName = line.AccountName
                    };
                    budget.Add(current);
                    map[key] = current;
                }
                Add(current.Actual, line.Months);
            }
        }

        static List<GroupDef> ReadGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("AnaGrupKart", @"
SELECT LTRIM(RTRIM(BudgetGroupCode)) Code,
       LTRIM(RTRIM(ISNULL(BudgetGroupName, N''))) Name,
       IncomeOrderNo, ExpenseOrderNo, ISNULL(CDType, 1) CDType
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C
  AND ISNULL(IsDeleted, 0) = 0
  AND (BudgetGroupCode LIKE N'GL%' OR BudgetGroupCode LIKE N'GD%')",
                BudgetDb.Args("C", companyId));
            Dictionary<string, GroupDef> map = new Dictionary<string, GroupDef>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length == 0)
                    continue;
                bool income = IsGl(code);
                int side = BudgetDb.Int(row["CDType"]);
                int score = income ? (side == BudgetManagementConsts.CDTypeIncome ? 0 : 1) : (side == BudgetManagementConsts.CDTypeExpense ? 0 : 1);
                int order = OrderOf(row, income);
                GroupDef current;
                int currentScore;
                if (map.TryGetValue(code, out current) && rank.TryGetValue(code, out currentScore) && currentScore <= score)
                    continue;
                map[code] = new GroupDef
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Name"]).Trim(),
                    Order = order
                };
                rank[code] = score;
            }
            return map.Values
                .OrderBy(group => group.Order)
                .ThenBy(group => group.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static int OrderOf(DataRow row, bool income)
        {
            string column = income ? "IncomeOrderNo" : "ExpenseOrderNo";
            if (row[column] != DBNull.Value)
                return Convert.ToInt32(row[column]);
            if (row["IncomeOrderNo"] != DBNull.Value)
                return Convert.ToInt32(row["IncomeOrderNo"]);
            return int.MaxValue;
        }

        static void EnsureGroups(List<GroupBlock> groups, List<GroupDef> defined)
        {
            if (defined == null)
                return;
            foreach (GroupDef def in defined)
            {
                if (string.IsNullOrWhiteSpace(def.Code))
                    continue;
                int index = groups.FindIndex(group => string.Equals(group.Code, def.Code, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    groups.Add(new GroupBlock(def.Code, def.Name ?? "", def.Order, new List<Fact>()));
                    continue;
                }
                GroupBlock current = groups[index];
                int order = current.Order == int.MaxValue ? def.Order : current.Order;
                string name = string.IsNullOrWhiteSpace(current.Name) ? def.Name ?? "" : current.Name;
                if (order == current.Order && string.Equals(name, current.Name, StringComparison.Ordinal))
                    continue;
                groups[index] = new GroupBlock(current.Code, name, order, current.Lines);
            }
        }

        static List<ServiceKg> ReadServices(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("AnaGrupTonaj", @"
SELECT ISNULL(s.ServiceCode, N'') Kod,
       ISNULL(s.ServiceName, N'') Ad,
       x.Ay,
       CAST(SUM(x.Kg) AS decimal(18,3)) Kg
FROM (
    SELECT ISNULL(i.ServiceCardId, 0) AS ServiceId,
           MONTH(i.StartDate) AS Ay,
           CAST(SUM(ISNULL(i.Quantity, 0)) AS decimal(18,3)) AS Kg
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1
      AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(i.IsApproved, 0) = 1
      AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(i.CurrentAccountId, 0) <> 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
    GROUP BY ISNULL(i.ServiceCardId, 0), MONTH(i.StartDate)
    UNION ALL
    SELECT ISNULL(i.ServiceCardId, 0),
           MONTH(i.StartDate),
           CAST(SUM(ISNULL(i.Quantity, 0)) AS decimal(18,3))
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1
      AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(i.IsApproved, 0) = 1
      AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(i.CurrentAccountId, 0) = 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
      AND NOT EXISTS (
            SELECT 1
            FROM Erp_BudgetItem c WITH (NOLOCK)
            WHERE c.BudgetId = i.BudgetId
              AND ISNULL(c.ServiceCardId, 0) = ISNULL(i.ServiceCardId, 0)
              AND ISNULL(c.IsDeleted, 0) = 0
              AND ISNULL(c.IsCancelled, 0) = 0
              AND ISNULL(c.CurrentAccountId, 0) <> 0)
    GROUP BY ISNULL(i.ServiceCardId, 0), MONTH(i.StartDate)
) x
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = x.ServiceId
GROUP BY ISNULL(s.ServiceCode, N''), ISNULL(s.ServiceName, N''), x.Ay
ORDER BY ISNULL(s.ServiceCode, N''), x.Ay",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            Dictionary<string, ServiceKg> map = new Dictionary<string, ServiceKg>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string code = BudgetDb.Str(row["Kod"]).Trim();
                string name = BudgetDb.Str(row["Ad"]).Trim();
                string key = code.Length > 0 ? code : name;
                ServiceKg line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new ServiceKg { Code = code, Name = name };
                    map[key] = line;
                }
                if (string.IsNullOrEmpty(line.Name))
                    line.Name = name;
                line.Months[month] += BudgetDb.Dec(row["Kg"]);
            }
            return map.Values
                .OrderBy(line => line.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(line => line.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        static List<ServiceKg> ReadActualServices(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("AnaGrupTonajFiili", @"
SELECT ISNULL(i.ServiceCode, N'') Kod,
       ISNULL(i.ServiceName, N'') Ad,
       i.FiscalMonth Ay,
       SUM(ISNULL(i.Quantity, 0)) Kg
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
WHERE a.CompanyId = @C
  AND a.FiscalYear = @Y
  AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
  AND i.FiscalMonth BETWEEN 1 AND 12
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(a.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
GROUP BY ISNULL(i.ServiceCode, N''), ISNULL(i.ServiceName, N''), i.FiscalMonth",
                BudgetDb.Args("C", companyId, "Y", year));
            Dictionary<string, ServiceKg> map = new Dictionary<string, ServiceKg>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                string code = BudgetDb.Str(row["Kod"]).Trim();
                string name = BudgetDb.Str(row["Ad"]).Trim();
                string key = code.Length > 0 ? code : name;
                ServiceKg line;
                if (!map.TryGetValue(key, out line))
                {
                    line = new ServiceKg { Code = code, Name = name };
                    map[key] = line;
                }
                line.Months[month] += BudgetDb.Dec(row["Kg"]);
            }
            return map.Values.ToList();
        }

        static void MergeServices(List<ServiceKg> budget, List<ServiceKg> actual)
        {
            Dictionary<string, ServiceKg> map = new Dictionary<string, ServiceKg>(StringComparer.OrdinalIgnoreCase);
            foreach (ServiceKg line in budget)
            {
                string key = line.Code.Length > 0 ? line.Code : line.Name ?? "";
                map[key] = line;
            }
            foreach (ServiceKg line in actual ?? new List<ServiceKg>())
            {
                string key = line.Code.Length > 0 ? line.Code : line.Name ?? "";
                ServiceKg current;
                if (!map.TryGetValue(key, out current))
                {
                    current = new ServiceKg { Code = line.Code, Name = line.Name };
                    budget.Add(current);
                    map[key] = current;
                }
                if (string.IsNullOrEmpty(current.Name))
                    current.Name = line.Name;
                Add(current.Actual, line.Months);
            }
        }

        static decimal[] ReadEur(int companyId, int year)
        {
            decimal[] kur = new decimal[13];
            DataTable table = BudgetDb.Query("AnaGrupKur", @"
SELECT MONTH(b.StartDate) Ay, ISNULL(f.ForexCode, N'') Kod, ISNULL(i.ForexRate, 0) Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C
  AND b.BudgetType = @T
  AND b.BudgetNo LIKE CONVERT(NCHAR(4), @Y) + N'%'
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(f.IsDeleted, 0) = 0
  AND ISNULL(f.BudgetInUse, 0) = 1
ORDER BY f.RecId, MONTH(b.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.ForexBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                if (BudgetDb.Str(row["Kod"]).IndexOf("EUR", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                kur[month] = BudgetDb.Dec(row["Kur"]);
            }
            return kur;
        }

        static decimal[] ReadActualEur(int companyId, int year)
        {
            decimal[] kur = new decimal[13];
            DataTable table = BudgetDb.Query("AnaGrupKurFiili", @"
SELECT i.FiscalMonth Ay, AVG(CAST(i.ForexRate AS decimal(28, 8))) Kur
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE a.CompanyId = @C
  AND a.FiscalYear = @Y
  AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND i.FiscalMonth BETWEEN 1 AND 12
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(a.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(i.ForexRate, 0) <> 0
  AND ISNULL(f.IsDeleted, 0) = 0
  AND f.ForexCode LIKE N'%EUR%'
GROUP BY i.FiscalMonth",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    kur[month] = BudgetDb.Dec(row["Kur"]);
            }
            return kur;
        }

        static int CodeNumber(string code)
        {
            if (string.IsNullOrEmpty(code))
                return int.MaxValue;
            int start = 0;
            while (start < code.Length && !char.IsDigit(code[start]))
                start++;
            int end = start;
            while (end < code.Length && char.IsDigit(code[end]))
                end++;
            int value;
            if (end == start || !int.TryParse(code.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                return int.MaxValue;
            return value;
        }

        static bool IsGl(string code)
        {
            return (code ?? "").StartsWith("GL", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsGd(string code)
        {
            return (code ?? "").StartsWith("GD", StringComparison.OrdinalIgnoreCase);
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12; month++)
                target[month] += source[month];
        }

        static decimal Sum(decimal[] months, int[] window)
        {
            decimal total = 0m;
            foreach (int month in window)
                total += months[month];
            return total;
        }

        static decimal SumAll(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }

        static decimal Divide(decimal numerator, decimal denominator)
        {
            return denominator == 0m ? 0m : numerator / denominator;
        }

        static decimal AverageNonZero(decimal[] months, int[] window)
        {
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static string Text(decimal value, int decimals)
        {
            return value.ToString("N" + decimals.ToString(CultureInfo.InvariantCulture), Tr);
        }

        sealed class Measure
        {
            public string Look;
            public string GroupCode;
            public string GroupName;
            public string AccountCode;
            public string AccountName;
            public decimal[] Budget;
            public decimal[] Actual;
            public int Decimals;
            public bool Ratio;
            public decimal BudgetTotal;
            public decimal ActualTotal;
        }

        sealed class GroupBlock
        {
            public readonly string Code;
            public readonly string Name;
            public readonly int Order;
            public readonly List<Fact> Lines;
            public GroupBlock(string code, string name, int order, List<Fact> lines)
            {
                Code = code;
                Name = name;
                Order = order;
                Lines = lines;
            }
        }
    }
}
