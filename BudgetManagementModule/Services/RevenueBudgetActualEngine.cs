using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gelir Tablosu Bütçe Fiili. Satır, fark ve kg formülü kaynak raporla aynıdır.
    /// Dönem ve gösterim fişi yeniden okumaz.
    /// </summary>
    public static class RevenueBudgetActualEngine
    {
        public const string Menu = "Gelir Tablosu Bütçe Fiili";
        public const string BannerTitle = "GELİR TABLOSU BÜTÇE FİİLİ";
        public const string Path = "Gelecek Dönem Bütçe Çalışmaları";

        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static readonly string[] IncomeMains = { "600", "602", "642", "643", "644", "645", "646", "647", "648", "649", "671", "679" };
        static readonly string[] ExpenseMains = { "610", "611", "612", "620", "621", "622", "623", "630", "631", "632", "653", "654", "656", "660", "661", "680", "681", "689" };
        const string Accounts = "N'600', N'602', N'642', N'643', N'644', N'645', N'646', N'647', N'648', N'649', N'671', N'679', N'610', N'611', N'612', N'620', N'621', N'622', N'623', N'630', N'631', N'632', N'653', N'654', N'656', N'660', N'661', N'680', N'681', N'689'";

        public sealed class Fact
        {
            public bool Expense;
            public string GroupCode = "";
            public string GroupName = "";
            public string AccountCode = "";
            public string AccountName = "";
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public sealed class Source
        {
            public List<Fact> Facts = new List<Fact>();
            public decimal[] TonajBudget = new decimal[13];
            public decimal[] TonajActual = new decimal[13];
            public decimal[] KurBudget = new decimal[13];
            public decimal[] KurActual = new decimal[13];
            public string SideNote = "";
            public string Note = "";
        }

        public sealed class Options
        {
            public string Period = "Yıllık";
            public bool[] Months = new bool[13];
            public bool HideIdle = true;
            public bool ByGroup = true;
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public bool Text;
            public bool Frozen;
            public double Width;
        }

        public sealed class Line
        {
            public string Look = "";
            public bool Bold;
            public string Format = "Money";
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public Dictionary<string, decimal> Numbers = new Dictionary<string, decimal>();
        }

        public sealed class Page
        {
            public string Info = "";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
            public int LineCount;
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source();
            if (companyId <= 0)
            {
                source.Note = "Şirket seçili değil.";
                return source;
            }
            if (year < 2000 || year > 2100)
            {
                source.Note = "Bütçe yılı geçersiz.";
                return source;
            }

            source.Facts = ReadFacts(companyId, year);
            try
            {
                ReadTonaj(companyId, year, source.TonajBudget, source.TonajActual);
                ReadKur(companyId, year, source.KurBudget, source.KurActual);
            }
            catch (Exception ex)
            {
                source.SideNote = "Yıkama KG ve kur okunamadı: " + ex.Message;
            }
            return source;
        }

        public static Page Present(Source source, Options options, int year)
        {
            Page page = new Page();
            if (source == null)
                return page;
            options = options ?? new Options();
            int[] selected = options.Months == null
                ? Enumerable.Range(1, 12).ToArray()
                : BudgetMonthWindow.FromFlags(options.Months);
            List<int> window = BudgetMonthWindow.Total(options.Period, selected).ToList();
            List<int> shown = BudgetMonthWindow.Columns(options.Period, selected).ToList();

            List<Fact> income = Select(source.Facts, false, window, options.HideIdle);
            List<Fact> expense = Select(source.Facts, true, window, options.HideIdle);
            List<Fact> incomeLines = options.ByGroup ? ByGroup(income) : income;
            List<Fact> expenseLines = options.ByGroup ? ByGroup(expense) : expense;
            decimal[] incomeBudget = Sum(income, false);
            decimal[] incomeActual = Sum(income, true);
            decimal[] expenseBudget = Sum(expense, false);
            decimal[] expenseActual = Sum(expense, true);
            decimal[] profitBudget = Subtract(incomeBudget, expenseBudget);
            decimal[] profitActual = Subtract(incomeActual, expenseActual);

            page.Columns.Add(TextColumn("GrupKodu", "Ana Grup Kodu", 120));
            page.Columns.Add(TextColumn("GrupAdi", "Ana Grup Adı", 160));
            page.Columns.Add(TextColumn("HesapKodu", "Hesap Kodu", 120));
            page.Columns.Add(TextColumn("HesapAdi", "Hesap Adı", 240));
            foreach (int month in shown)
            {
                string name = BudgetManagementConsts.MonthName(month);
                string prefix = "M" + month.ToString("00", CultureInfo.InvariantCulture);
                page.Columns.Add(AmountColumn(prefix + "B", name + " Bütçe"));
                page.Columns.Add(AmountColumn(prefix + "F", name + " Fiili"));
                page.Columns.Add(AmountColumn(prefix + "D", name + " Fark"));
            }
            page.Columns.Add(AmountColumn("TB", "Toplam Bütçe"));
            page.Columns.Add(AmountColumn("TF", "Toplam Fiili"));
            page.Columns.Add(AmountColumn("TD", "Fark"));
            page.Columns.Add(AmountColumn("TS", "Sapma"));

            page.Lines.Add(Measure("Aylık Yıkama KG", source.TonajBudget, source.TonajActual, window, shown, "Qty", true));
            page.Lines.Add(Measure("KUR", source.KurBudget, source.KurActual, window, shown, "Rate", true));
            page.Lines.Add(Heading("HeaderIncome", "GELİRLER"));
            foreach (Fact fact in incomeLines)
                page.Lines.Add(AccountLine(fact, window, shown, "LineIncome"));
            page.Lines.Add(MoneyLine("TotalIncome", "", "", "", "Gelirler toplamı", incomeBudget, incomeActual, window, shown, "Money", false, null, null));
            page.Lines.Add(Heading("HeaderExpense", "GİDERLER"));
            foreach (Fact fact in expenseLines)
                page.Lines.Add(AccountLine(fact, window, shown, "LineExpense"));
            page.Lines.Add(MoneyLine("TotalExpense", "", "", "", "Giderler toplamı", expenseBudget, expenseActual, window, shown, "Money", false, null, null));
            page.Lines.Add(MoneyLine("Profit", "", "", "", "Kar / zarar", profitBudget, profitActual, window, shown, "Money", false, null, null));
            AddPrices(page, income, expense, incomeBudget, incomeActual, source, window, shown);
            page.Lines.Add(PriceLine("Kg Başına Genel Maliyet", expenseBudget, expenseActual, source.TonajBudget, source.TonajActual, window, shown));

            page.LineCount = page.Lines.Count(line => line.Look == "LineIncome" || line.Look == "LineExpense");
            string unit = options.ByGroup ? "grup" : "hesap";
            string lead = page.LineCount == 0
                ? year.ToString(CultureInfo.InvariantCulture) + " yılında bu hesaplarda tutar yok."
                : page.LineCount.ToString(CultureInfo.InvariantCulture) + " " + unit + ". Gelir fiili alacaktır. Gider fiili borçtur. Fark, fiili eksi bütçedir.";
            if (!string.IsNullOrEmpty(source.Note))
                lead = source.Note;
            page.Info = string.IsNullOrEmpty(source.SideNote) ? lead : lead + " " + source.SideNote;
            return page;
        }

        static void AddPrices(Page page, List<Fact> income, List<Fact> expense, decimal[] incomeBudget, decimal[] incomeActual, Source source, List<int> window, List<int> shown)
        {
            decimal[] otherBudget = Sum(income.Where(OtherIncome), false);
            decimal[] otherActual = Sum(income.Where(OtherIncome), true);
            decimal[] returnBudget = Abs(Sum(expense.Where(ReturnOrDiscount), false));
            decimal[] returnActual = Abs(Sum(expense.Where(ReturnOrDiscount), true));
            decimal[] salesBudget = Subtract(incomeBudget, otherBudget);
            decimal[] salesActual = Subtract(incomeActual, otherActual);
            decimal[] netBudget = Subtract(salesBudget, returnBudget);
            decimal[] netActual = Subtract(salesActual, returnActual);
            page.Lines.Add(PriceLine("Brüt Gelir Kg", incomeBudget, incomeActual, source.TonajBudget, source.TonajActual, window, shown));
            page.Lines.Add(PriceLine("Satış Fiyat Kg", salesBudget, salesActual, source.TonajBudget, source.TonajActual, window, shown));
            page.Lines.Add(PriceLine("Net Gelir Kg (iade iskonto düşülmüş)", netBudget, netActual, source.TonajBudget, source.TonajActual, window, shown));
            decimal[] priceBudget = Divide(salesBudget, source.TonajBudget);
            decimal[] priceActual = Divide(salesActual, source.TonajActual);
            page.Lines.Add(MoneyLine("Price", "", "", "", "Döviz Gelir", Divide(priceBudget, source.KurBudget), Divide(priceActual, source.KurActual), window, shown, "Fx", false,
                Div(DivideTotal(salesBudget, source.TonajBudget, window), FilledAverage(source.KurBudget, window)),
                Div(DivideTotal(salesActual, source.TonajActual, window), FilledAverage(source.KurActual, window))));
        }

        static List<Fact> Select(IEnumerable<Fact> facts, bool expense, List<int> window, bool hideIdle)
        {
            string[] mains = expense ? ExpenseMains : IncomeMains;
            return (facts ?? new List<Fact>())
                .Where(fact => fact.Expense == expense && fact.AccountCode.Length > 0)
                .Where(fact => IndexOf(mains, MainOf(fact.AccountCode)) >= 0)
                .Where(fact => !hideIdle || !Idle(fact, window))
                .OrderBy(fact => IndexOf(mains, MainOf(fact.AccountCode)))
                .ThenBy(fact => fact.AccountCode, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        static List<Fact> ByGroup(List<Fact> facts)
        {
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (Fact fact in facts)
            {
                string code = (fact.GroupCode ?? "").Trim();
                if (!map.TryGetValue(code, out Fact row))
                {
                    string name = code.Length == 0 ? "Grupsuz" : fact.GroupName;
                    row = new Fact
                    {
                        Expense = fact.Expense,
                        GroupCode = code,
                        GroupName = name,
                        AccountName = name
                    };
                    map[code] = row;
                }
                for (int month = 1; month <= 12; month++)
                {
                    row.Budget[month] += fact.Budget[month];
                    row.Actual[month] += fact.Actual[month];
                }
            }
            return map.Values
                .OrderBy(row => row.GroupCode.Length == 0 ? 1 : 0)
                .ThenBy(row => row.GroupCode, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        static bool Idle(Fact fact, List<int> window)
        {
            foreach (int month in window)
            {
                if (fact.Budget[month] != 0m || fact.Actual[month] != 0m)
                    return false;
            }
            return true;
        }

        static decimal[] Sum(IEnumerable<Fact> facts, bool actual)
        {
            decimal[] total = new decimal[13];
            foreach (Fact fact in facts)
            {
                decimal[] source = actual ? fact.Actual : fact.Budget;
                for (int month = 1; month <= 12; month++)
                    total[month] += source[month];
            }
            return total;
        }

        static decimal[] Subtract(decimal[] left, decimal[] right)
        {
            decimal[] total = new decimal[13];
            for (int month = 1; month <= 12; month++)
                total[month] = left[month] - right[month];
            return total;
        }

        static decimal[] Abs(decimal[] values)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = Math.Abs(values[month]);
            return result;
        }

        static decimal[] Divide(decimal[] amount, decimal[] quantity)
        {
            decimal[] qty = quantity ?? new decimal[13];
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = qty[month] == 0m ? 0m : amount[month] / qty[month];
            return result;
        }

        static decimal DivideTotal(decimal[] amount, decimal[] quantity, List<int> window)
        {
            decimal[] qty = quantity ?? new decimal[13];
            decimal cost = 0m;
            decimal kilo = 0m;
            foreach (int month in window)
            {
                cost += amount[month];
                kilo += qty[month];
            }
            return kilo == 0m ? 0m : cost / kilo;
        }

        static decimal FilledAverage(decimal[] values, List<int> window)
        {
            decimal[] source = values ?? new decimal[13];
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (source[month] == 0m)
                    continue;
                total += source[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static decimal Div(decimal amount, decimal quantity)
        {
            return quantity == 0m ? 0m : amount / quantity;
        }

        static bool OtherIncome(Fact fact)
        {
            string main = MainOf(fact.AccountCode);
            return main.StartsWith("64", StringComparison.Ordinal) || main.StartsWith("67", StringComparison.Ordinal);
        }

        static bool ReturnOrDiscount(Fact fact)
        {
            string main = MainOf(fact.AccountCode);
            return main == "610" || main == "611";
        }

        static int IndexOf(string[] list, string value)
        {
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == value)
                    return i;
            }
            return -1;
        }

        public static string MainOf(string accountCode)
        {
            string text = (accountCode ?? "").TrimStart();
            return text.Length >= 3 ? text.Substring(0, 3) : text;
        }

        static Column TextColumn(string field, string caption, double width)
        {
            return new Column { Field = field, Caption = caption, Text = true, Frozen = true, Width = width };
        }

        static Column AmountColumn(string field, string caption)
        {
            return new Column { Field = field, Caption = caption, Width = 110 };
        }

        static Line Heading(string look, string name)
        {
            Line line = new Line { Look = look, Bold = true };
            line.Values["HesapAdi"] = name;
            return line;
        }

        static Line Measure(string name, decimal[] budget, decimal[] actual, List<int> window, List<int> shown, string format, bool average)
        {
            Line line = MoneyLine("Meta", "", "", "", name, budget, actual, window, shown, format, average, null, null);
            decimal budgetTotal = Total(budget ?? new decimal[13], window, average);
            decimal actualTotal = Total(actual ?? new decimal[13], window, average);
            if (actualTotal > budgetTotal)
                line.Look = "MetaOver";
            return line;
        }

        static Line AccountLine(Fact fact, List<int> window, List<int> shown, string look)
        {
            return MoneyLine(look, fact.GroupCode, fact.GroupName, fact.AccountCode, fact.AccountName, fact.Budget, fact.Actual, window, shown, "Money", false, null, null);
        }

        static Line PriceLine(string name, decimal[] payBudget, decimal[] payActual, decimal[] tonajBudget, decimal[] tonajActual, List<int> window, List<int> shown)
        {
            return MoneyLine("Price", "", "", "", name, Divide(payBudget, tonajBudget), Divide(payActual, tonajActual), window, shown, "Money", false,
                DivideTotal(payBudget, tonajBudget, window), DivideTotal(payActual, tonajActual, window));
        }

        static Line MoneyLine(string look, string groupCode, string groupName, string accountCode, string accountName, decimal[] budget, decimal[] actual, List<int> window, List<int> shown, string format, bool average, decimal? budgetTotalOverride, decimal? actualTotalOverride)
        {
            decimal[] budgetValues = budget ?? new decimal[13];
            decimal[] actualValues = actual ?? new decimal[13];
            decimal budgetTotal = budgetTotalOverride ?? Total(budgetValues, window, average);
            decimal actualTotal = actualTotalOverride ?? Total(actualValues, window, average);
            Line line = new Line
            {
                Look = look,
                Format = format ?? "Money",
                Bold = look != "LineIncome" && look != "LineExpense" && look != "Meta" && look != "MetaOver"
            };
            line.Values["GrupKodu"] = groupCode ?? "";
            line.Values["GrupAdi"] = groupName ?? "";
            line.Values["HesapKodu"] = accountCode ?? "";
            line.Values["HesapAdi"] = accountName ?? "";
            foreach (int month in shown)
            {
                string prefix = "M" + month.ToString("00", CultureInfo.InvariantCulture);
                Put(line, prefix + "B", budgetValues[month], format);
                Put(line, prefix + "F", actualValues[month], format);
                Put(line, prefix + "D", actualValues[month] - budgetValues[month], format);
            }
            Put(line, "TB", budgetTotal, format);
            Put(line, "TF", actualTotal, format);
            Put(line, "TD", actualTotal - budgetTotal, format);
            if (budgetTotal == 0m)
                line.Values["TS"] = "—";
            else
                Put(line, "TS", (actualTotal - budgetTotal) / budgetTotal, "Rate");
            return line;
        }

        static void Put(Line line, string field, decimal value, string format)
        {
            line.Values[field] = field == "TS" ? value.ToString("P1", Tr) : Show(value, format);
            line.Numbers[field] = value;
        }

        static decimal Total(decimal[] values, List<int> window, bool average)
        {
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (average && values[month] == 0m)
                    continue;
                total += values[month];
                count++;
            }
            return average && count > 0 ? total / count : total;
        }

        static string Show(decimal value, string format)
        {
            if (format == "Qty" || format == "Fx")
                return value.ToString("N3", Tr);
            if (format == "Rate")
                return value.ToString("N2", Tr);
            return value.ToString("N2", Tr) + " ₺";
        }

        static string Gap(decimal budget, decimal actual, string format)
        {
            return Show(actual - budget, format);
        }

        static List<Fact> ReadFacts(int companyId, int year)
        {
            DateTime start = new DateTime(year, 1, 1);
            DateTime end = start.AddYears(1);
            Dictionary<string, object> args = BudgetDb.Args("C", companyId, "S", start, "E", end);
            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            ReadSide(map, false, BudgetDb.Query("RevenueBudgetActualButce", @"
SELECT LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) Kod,
       LTRIM(RTRIM(ISNULL(a.AccountName, N''))) Ad,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) GrupKod,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) GrupAd,
       MONTH(i.StartDate) Ay,
       SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @C
  AND a.CompanyId = @C
  AND ISNULL(a.IsDeleted, 0) = 0
  AND b.BudgetType = 2
  AND i.Pax IS NULL
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= @S AND i.StartDate < @E
  AND LEFT(LTRIM(a.AccountCode), 3) IN (" + Accounts + @")
GROUP BY LTRIM(RTRIM(ISNULL(a.AccountCode, N''))),
         LTRIM(RTRIM(ISNULL(a.AccountName, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         MONTH(i.StartDate)", args));
            ReadSide(map, true, BudgetDb.Query("RevenueBudgetActualFiili", @"
SELECT LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) Kod,
       LTRIM(RTRIM(ISNULL(a.AccountName, N''))) Ad,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) GrupKod,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) GrupAd,
       MONTH(gli.ReceiptDate) Ay,
       SUM(CASE
             WHEN LEFT(LTRIM(a.AccountCode), 3) IN (N'600', N'602', N'642', N'643', N'644', N'645', N'646', N'647', N'648', N'649', N'671', N'679')
             THEN ISNULL(gli.Credit, 0)
             ELSE ISNULL(gli.Debit, 0)
           END) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
WHERE a.CompanyId = @C
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(gl.IsDeleted, 0) = 0
  AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.TfrsUfrsType, 0) <> 6
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
  AND LEFT(LTRIM(a.AccountCode), 3) IN (" + Accounts + @")
GROUP BY LTRIM(RTRIM(ISNULL(a.AccountCode, N''))),
         LTRIM(RTRIM(ISNULL(a.AccountName, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         MONTH(gli.ReceiptDate)", args));
            return map.Values.ToList();
        }

        static void ReadSide(Dictionary<string, Fact> map, bool actual, DataTable table)
        {
            if (table == null)
                return;
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Kod"]);
                string main = MainOf(code);
                bool expense = IndexOf(ExpenseMains, main) >= 0;
                if (!expense && IndexOf(IncomeMains, main) < 0)
                    continue;
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                if (!map.TryGetValue(code, out Fact fact))
                {
                    fact = new Fact
                    {
                        Expense = expense,
                        AccountCode = code,
                        AccountName = BudgetDb.Str(row["Ad"]),
                        GroupCode = BudgetDb.Str(row["GrupKod"]),
                        GroupName = BudgetDb.Str(row["GrupAd"])
                    };
                    map[code] = fact;
                }
                decimal[] bucket = actual ? fact.Actual : fact.Budget;
                bucket[month] += BudgetDb.Dec(row["Tutar"]);
            }
        }

        static void ReadTonaj(int companyId, int year, decimal[] budget, decimal[] actual)
        {
            DataTable budgetTable = BudgetDb.Query("RevenueBudgetActualTonaj", @"
WITH Satir AS (
    SELECT MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Deger
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(i.CurrentAccountId, 0) <> 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
    GROUP BY MONTH(i.StartDate)
    UNION ALL
    SELECT MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0))
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(i.CurrentAccountId, 0) = 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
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
    GROUP BY MONTH(i.StartDate)
)
SELECT Ay, SUM(Deger) Tutar
FROM Satir
GROUP BY Ay",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            AddMonths(budget, budgetTable);

            string kilo = InvoiceNum("UD_Kilo");
            string bedelsiz = InvoiceNum("UD_Bedelsiz");
            string beyan = InvoiceColumn("UD_Beyan")
                ? "CASE WHEN LTRIM(RTRIM(ISNULL(INV.UD_Beyan, N''))) IN (N'', N'Temiz') THEN N'Temiz' ELSE LTRIM(RTRIM(INV.UD_Beyan)) END"
                : "N'Temiz'";
            DataTable actualTable = BudgetDb.Query("RevenueBudgetActualKg", @"
SELECT MONTH(INV.ReceiptDate) Ay,
       CAST(SUM(CASE
            WHEN K.Beyan IN (N'Temiz', N'SözleşmeGereğiBedelsiz', N'SözleşmeDışıBedelsiz')
                THEN " + kilo + @"
                   - CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
                   - CASE WHEN K.Beyan = N'SözleşmeDışıBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
            ELSE 0
        END) AS decimal(18, 3)) Tutar
FROM " + BudgetSql.InvoiceActual + @" INV
INNER JOIN Erp_CurrentAccount C WITH (NOLOCK) ON C.RecId = INV.CurrentAccountId
CROSS APPLY (SELECT " + beyan + @" AS Beyan) K
WHERE INV.CompanyId = @C
  AND C.CompanyId = @C
  AND INV.ReceiptType = @R
  AND ISNULL(C.TradingGroupId, 0) = @G
  AND ISNULL(INV.IsApproved, 0) = 1
  AND ISNULL(INV.IsCancelled, 0) = 0
  AND ISNULL(INV.IsDeleted, 0) = 0
  AND INV.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1)
  AND INV.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)
GROUP BY MONTH(INV.ReceiptDate)",
                BudgetDb.Args(
                    "C", companyId,
                    "Y", year,
                    "R", (int)BudgetSettings.InvoiceTonnageReceiptType,
                    "G", BudgetSettings.InvoiceTonnageTradingGroupId));
            AddMonths(actual, actualTable);
        }

        static void ReadKur(int companyId, int year, decimal[] budget, decimal[] actual)
        {
            DataTable cells = BudgetDb.Query("RevenueBudgetActualKur", @"
SELECT MONTH(b.StartDate) Ay, f.RecId ForexId, ISNULL(f.ForexCode, N'') Kod, ISNULL(i.ForexRate, 0) Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C
  AND b.BudgetType = 10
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
                BudgetDb.Args("C", companyId, "Y", year));
            int chosen = 0;
            bool eur = false;
            foreach (DataRow row in cells.Rows)
            {
                if (BudgetDb.Str(row["Kod"]).IndexOf("EUR", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    eur = true;
                    break;
                }
            }
            if (!eur && cells.Rows.Count > 0)
                chosen = BudgetDb.Int(cells.Rows[0]["ForexId"]);
            foreach (DataRow row in cells.Rows)
            {
                int forexId = BudgetDb.Int(row["ForexId"]);
                string code = BudgetDb.Str(row["Kod"]);
                bool take = eur
                    ? code.IndexOf("EUR", StringComparison.OrdinalIgnoreCase) >= 0
                    : forexId == chosen;
                if (!take)
                    continue;
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    budget[month] = BudgetDb.Dec(row["Kur"]);
            }

            DataTable reel = BudgetDb.Query("RevenueBudgetActualKurFiili", @"
SELECT MONTH(r.RateDate) Ay, AVG(CAST(r.Price AS decimal(18, 6))) Kur
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId
WHERE ISNULL(r.IsDeleted, 0) = 0
  AND r.RateDate >= DATEFROMPARTS(@Y, 1, 1)
  AND r.RateDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND f.ForexCode = N'EUR'
GROUP BY MONTH(r.RateDate)",
                BudgetDb.Args("Y", year));
            AddMonths(actual, reel);
        }

        static void AddMonths(decimal[] target, DataTable table)
        {
            if (table == null)
                return;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    target[month] += BudgetDb.Dec(row[table.Columns.Count > 1 ? table.Columns[1].ColumnName : "Tutar"]);
            }
        }

        static bool InvoiceColumn(string column)
        {
            return InvoiceColumns.Exists(column);
        }

        static string InvoiceNum(string column)
        {
            return InvoiceColumn(column) ? "ISNULL(INV." + column + ", 0)" : "0";
        }
    }
}
