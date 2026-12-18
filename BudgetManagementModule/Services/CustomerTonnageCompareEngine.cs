using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Cari hesap tonaj karşılaştırması. İki yıl da hazır fiili kümenin fatura satırından okunur.
    /// Dönem ve kutular fişi yeniden okumaz.
    /// </summary>
    public static class CustomerTonnageCompareEngine
    {
        public const string Menu = "Cari Hesap Tonaj Karşılaştırma Raporu";
        public const string Path = "Karşılaştırma \\ Geçmiş yıl Karşılaştırma Raporları";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Fact
        {
            public string Code;
            public string Name;
            public int Month;
            public decimal Quantity;
            public decimal Amount;
            public bool Current;
        }

        public sealed class Source
        {
            public int Year;
            public int PriorYear;
            public bool Archive;
            public List<Fact> Facts = new List<Fact>();
        }

        public sealed class Options
        {
            public string Period = "Aylık";
            public bool[] Months;
            public bool Tonaj = true;
            public bool Amount;
            public bool Price;
            public bool Matched = true;
            public bool PriorOnly = true;
            public bool CurrentOnly = true;
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public string Tone;
            public bool Frozen;
            public double Width;
        }

        public sealed class Line
        {
            public string Look;
            public Dictionary<string, string> Values = new Dictionary<string, string>();
            public Dictionary<string, decimal?> Numbers = new Dictionary<string, decimal?>();
        }

        public sealed class Page
        {
            public string Info;
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source { Year = year, PriorYear = year - 1 };
            if (companyId <= 0 || year <= 0)
                return source;
            source.Archive = ActualSnapshot.HasData(companyId, source.PriorYear);
            if (!source.Archive)
                return source;
            ReadInvoice(source, companyId, year, true);
            ReadInvoice(source, companyId, source.PriorYear, false);
            return source;
        }

        public static Page Present(Source source, Options options)
        {
            Page page = new Page();
            options = options ?? new Options();
            int year = source == null ? BudgetSettings.WorkingYear : source.Year;
            int prior = source == null ? year - 1 : source.PriorYear;
            page.Columns = Columns(year, prior, options);
            if (source == null || !source.Archive)
            {
                page.Info = prior.ToString(CultureInfo.InvariantCulture) + " fiili kümesi yok.";
                return page;
            }
            if (!options.Tonaj && !options.Amount && !options.Price)
            {
                page.Info = "Yıkama KG, tutar veya fiyat seçin.";
                return page;
            }

            Dictionary<string, Bucket> qty = new Dictionary<string, Bucket>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Bucket> amt = new Dictionary<string, Bucket>(StringComparer.OrdinalIgnoreCase);
            foreach (Fact fact in source.Facts)
            {
                if (fact == null || fact.Month < 1 || fact.Month > 12)
                    continue;
                if (fact.Quantity != 0m)
                    Put(qty, fact.Code, fact.Name, fact.Month, fact.Quantity, fact.Current);
                if (fact.Amount != 0m)
                    Put(amt, fact.Code, fact.Name, fact.Month, fact.Amount, fact.Current);
            }

            int[] window = Window(options);
            List<Bucket> matched = new List<Bucket>();
            List<Bucket> priorOnly = new List<Bucket>();
            List<Bucket> currentOnly = new List<Bucket>();
            Split(qty.Values, window, matched, priorOnly, currentOnly);
            List<Bucket> matchedAmt = new List<Bucket>();
            List<Bucket> priorAmt = new List<Bucket>();
            List<Bucket> currentAmt = new List<Bucket>();
            Split(amt.Values, window, matchedAmt, priorAmt, currentAmt);

            int[] shown = Shown(options);
            if (options.Matched)
                AddBlock(page, matched, matchedAmt, null, options, shown, window);
            if (options.PriorOnly)
                AddBlock(page, priorOnly, priorAmt, prior + " yılında çalışılan, " + year + " yılında çalışılmayan cariler", options, shown, window);
            if (options.CurrentOnly)
                AddBlock(page, currentOnly, currentAmt, year + " yılında çalışılan, " + prior + " yılında çalışılmayan cariler", options, shown, window);

            List<Bucket> visibleQty = Visible(matched, priorOnly, currentOnly, options);
            List<Bucket> visibleAmt = Visible(matchedAmt, priorAmt, currentAmt, options);
            if (options.Tonaj && visibleQty.Count > 0)
                page.Lines.Add(MeasureRow(Sum(visibleQty), "Tonaj", "N3", "Genel Toplam", shown, window));
            if (options.Amount && visibleAmt.Count > 0)
                page.Lines.Add(MeasureRow(Sum(visibleAmt), "Tutar", "N2", "Genel Toplam", shown, window));
            if (options.Price && (visibleQty.Count > 0 || visibleAmt.Count > 0))
                page.Lines.Add(PriceRow(Sum(visibleQty), Sum(visibleAmt), "Genel Toplam", shown, window));

            page.Info = year + " · " + prior + " · " + matched.Count + " iki yıl · " + priorOnly.Count + " yalnız " + prior + " · " + currentOnly.Count + " yalnız " + year;
            return page;
        }

        static void AddBlock(Page page, List<Bucket> qty, List<Bucket> amt, string title, Options options, int[] shown, int[] window)
        {
            if (title == null && !options.Matched)
                return;
            List<string> codes = qty.Select(item => item.Code).Union(amt.Select(item => item.Code), StringComparer.OrdinalIgnoreCase)
                .OrderBy(code => code, StringComparer.OrdinalIgnoreCase).ToList();
            if (codes.Count == 0)
                return;
            if (title != null)
                page.Lines.Add(new Line { Look = "Section", Values = { { "Ad", title } } });
            foreach (string code in codes)
            {
                Bucket q = qty.FirstOrDefault(item => item.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
                Bucket a = amt.FirstOrDefault(item => item.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
                if (options.Tonaj && q != null)
                    page.Lines.Add(MeasureRow(q, "Tonaj", "N3", null, shown, window));
                if (options.Amount && a != null)
                    page.Lines.Add(MeasureRow(a, "Tutar", "N2", null, shown, window));
                if (options.Price && (q != null || a != null))
                    page.Lines.Add(PriceRow(q, a, null, shown, window));
            }
            string totalName = title == null ? "İki yılda çalışanlar" : "Bölüm toplamı";
            if (options.Tonaj && qty.Count > 0)
                page.Lines.Add(MeasureRow(Sum(qty), "Tonaj", "N3", totalName, shown, window));
            if (options.Amount && amt.Count > 0)
                page.Lines.Add(MeasureRow(Sum(amt), "Tutar", "N2", totalName, shown, window));
            if (options.Price && (qty.Count > 0 || amt.Count > 0))
                page.Lines.Add(PriceRow(Sum(qty), Sum(amt), totalName, shown, window));
        }

        static Line MeasureRow(Bucket bucket, string measure, string format, string totalName, int[] shown, int[] window)
        {
            string name = totalName ?? bucket.Name;
            Line line = new Line { Look = totalName == null ? measure : "Total" + measure };
            line.Values["Kod"] = totalName == null ? bucket.Code : "";
            line.Values["Ad"] = name ?? "";
            line.Values["Deger"] = string.Equals(measure, "Tonaj", StringComparison.Ordinal) ? "Yıkama KG" : measure;
            foreach (int month in shown)
                Write(line, "M" + month, bucket.Current[month], bucket.Prior[month], format);
            decimal current = Sum(bucket.Current, window);
            decimal prior = Sum(bucket.Prior, window);
            Write(line, "T", current, prior, format);
            return line;
        }

        static Line PriceRow(Bucket qty, Bucket amt, string totalName, int[] shown, int[] window)
        {
            string name = totalName ?? (qty != null ? qty.Name : amt != null ? amt.Name : "");
            Line line = new Line { Look = totalName == null ? "Fiyat" : "TotalFiyat" };
            line.Values["Kod"] = totalName == null ? (qty != null ? qty.Code : amt.Code) : "";
            line.Values["Ad"] = name ?? "";
            line.Values["Deger"] = "Fiyat";
            foreach (int month in shown)
                WritePrice(line, "M" + month, Unit(amt, qty, month, true), Unit(amt, qty, month, false));
            WritePrice(line, "T",
                Unit(Sum(amt == null ? null : amt.Current, window), Sum(qty == null ? null : qty.Current, window)),
                Unit(Sum(amt == null ? null : amt.Prior, window), Sum(qty == null ? null : qty.Prior, window)));
            return line;
        }

        static void Write(Line line, string prefix, decimal current, decimal prior, string format)
        {
            Put(line, prefix + "C", current, Text(current, format));
            Put(line, prefix + "P", prior, Text(prior, format));
            decimal diff = current - prior;
            Put(line, prefix + "D", diff, Text(diff, format));
            if (prior == 0m)
                Put(line, prefix + "R", null, "—");
            else
                Put(line, prefix + "R", diff / prior, (diff / prior).ToString("P2", Tr));
        }

        static void WritePrice(Line line, string prefix, decimal? current, decimal? prior)
        {
            Put(line, prefix + "C", current, PriceText(current));
            Put(line, prefix + "P", prior, PriceText(prior));
            if (current == null || prior == null)
            {
                Put(line, prefix + "D", null, "—");
                Put(line, prefix + "R", null, "—");
                return;
            }
            decimal diff = current.Value - prior.Value;
            Put(line, prefix + "D", diff, PriceText(diff));
            if (prior.Value == 0m)
                Put(line, prefix + "R", null, "—");
            else
                Put(line, prefix + "R", diff / prior.Value, (diff / prior.Value).ToString("P2", Tr));
        }

        static void Put(Line line, string field, decimal? number, string text)
        {
            line.Values[field] = text;
            line.Numbers[field] = number;
        }

        static decimal? Unit(Bucket amount, Bucket quantity, int month, bool current)
        {
            decimal[] amounts = current ? amount?.Current : amount?.Prior;
            decimal[] quantities = current ? quantity?.Current : quantity?.Prior;
            return Unit(amounts == null ? 0m : amounts[month], quantities == null ? 0m : quantities[month]);
        }

        static decimal? Unit(decimal amount, decimal quantity)
        {
            if (quantity == 0m)
                return null;
            return decimal.Round(amount / quantity, 4, MidpointRounding.AwayFromZero);
        }

        static string Text(decimal value, string format)
        {
            if (format == "N3")
                return value.ToString("N3", Tr);
            if (format == "N4")
                return value.ToString("N4", Tr);
            return value.ToString("N2", Tr);
        }

        static string PriceText(decimal? value)
        {
            return value == null ? "—" : value.Value.ToString("N4", Tr);
        }

        static List<Column> Columns(int year, int prior, Options options)
        {
            List<Column> list = new List<Column>
            {
                Col("Kod", "Kod", "Identity", true, 110),
                Col("Ad", "Ad", "Identity", true, 280),
                Col("Deger", "Değer", "Identity", true, 80)
            };
            foreach (int month in Shown(options))
                Quad(list, "M" + month, BudgetManagementConsts.MonthName(month), year, prior);
            Quad(list, "T", "Toplam", year, prior);
            return list;
        }

        static void Quad(List<Column> list, string prefix, string caption, int year, int prior)
        {
            list.Add(Col(prefix + "C", caption + " " + year, "Current", false, 110));
            list.Add(Col(prefix + "P", caption + " " + prior, "Prior", false, 110));
            list.Add(Col(prefix + "D", caption + " Fark", "Diff", false, 110));
            list.Add(Col(prefix + "R", caption + " %", "Rate", false, 90));
        }

        static Column Col(string field, string caption, string tone, bool frozen, double width)
        {
            return new Column { Field = field, Caption = caption, Tone = tone, Frozen = frozen, Width = width };
        }

        static int[] Shown(Options options)
        {
            IEnumerable<int> selected = options.Months == null
                ? Enumerable.Range(1, 12)
                : BudgetMonthWindow.FromFlags(options.Months);
            return BudgetMonthWindow.Columns(options.Period, selected);
        }

        static int[] Window(Options options)
        {
            IEnumerable<int> selected = options.Months == null
                ? Enumerable.Range(1, 12)
                : BudgetMonthWindow.FromFlags(options.Months);
            return BudgetMonthWindow.Total(options.Period, selected);
        }

        static decimal Sum(decimal[] values, int[] months)
        {
            decimal sum = 0m;
            if (values == null)
                return sum;
            if (months == null)
            {
                for (int month = 1; month <= 12; month++)
                    sum += values[month];
                return sum;
            }
            foreach (int month in months)
            {
                if (month >= 1 && month <= 12)
                    sum += values[month];
            }
            return sum;
        }

        static void Split(IEnumerable<Bucket> source, int[] window, List<Bucket> matched, List<Bucket> priorOnly, List<Bucket> currentOnly)
        {
            foreach (Bucket bucket in source.OrderBy(item => item.Code, StringComparer.OrdinalIgnoreCase))
            {
                decimal current = Sum(bucket.Current, window);
                decimal prior = Sum(bucket.Prior, window);
                if (current != 0m && prior != 0m)
                    matched.Add(bucket);
                else if (prior != 0m)
                    priorOnly.Add(bucket);
                else if (current != 0m)
                    currentOnly.Add(bucket);
            }
        }

        static List<Bucket> Visible(List<Bucket> matched, List<Bucket> priorOnly, List<Bucket> currentOnly, Options options)
        {
            List<Bucket> list = new List<Bucket>();
            if (options.Matched)
                list.AddRange(matched);
            if (options.PriorOnly)
                list.AddRange(priorOnly);
            if (options.CurrentOnly)
                list.AddRange(currentOnly);
            return list;
        }

        static Bucket Sum(IEnumerable<Bucket> buckets)
        {
            Bucket total = new Bucket("", "");
            foreach (Bucket bucket in buckets)
            {
                for (int month = 1; month <= 12; month++)
                {
                    total.Current[month] += bucket.Current[month];
                    total.Prior[month] += bucket.Prior[month];
                }
            }
            return total;
        }

        static void Put(Dictionary<string, Bucket> map, string code, string name, int month, decimal value, bool current)
        {
            code = (code ?? "").Trim();
            if (code.Length == 0 || value == 0m)
                return;
            Bucket bucket;
            if (!map.TryGetValue(code, out bucket))
            {
                bucket = new Bucket(code, (name ?? "").Trim());
                map[code] = bucket;
            }
            else if (bucket.Name.Length == 0 && !string.IsNullOrEmpty(name))
                bucket.Name = name.Trim();
            if (current)
                bucket.Current[month] += value;
            else
                bucket.Prior[month] += value;
        }

        static void ReadInvoice(Source source, int companyId, int year, bool current)
        {
            string kilo = HasColumn("UD_Kilo") ? "ISNULL(INV.UD_Kilo, 0)" : "0";
            DataTable table = BudgetDb.Query("CustomerTonnageFatura", @"
SELECT C.CurrentAccountCode Kod, MAX(C.CurrentAccountName) Ad, MONTH(INV.ReceiptDate) Ay,
       CAST(SUM(" + kilo + @") AS decimal(18,3)) Qty,
       CAST(SUM(ISNULL(INV.SubTotal, 0)) AS decimal(18,2)) Amt
FROM " + BudgetSql.InvoiceActual + @" INV
INNER JOIN Erp_CurrentAccount C WITH (NOLOCK) ON C.RecId = INV.CurrentAccountId
WHERE INV.CompanyId = @C AND C.CompanyId = @C
  AND INV.ReceiptType = @R AND C.TradingGroupId = @G
  AND ISNULL(INV.IsApproved, 0) = 1 AND ISNULL(INV.IsCancelled, 0) = 0 AND ISNULL(INV.IsDeleted, 0) = 0
  AND INV.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND INV.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)
GROUP BY C.CurrentAccountCode, MONTH(INV.ReceiptDate)",
                BudgetDb.Args(
                    "C", companyId,
                    "Y", year,
                    "R", (int)BudgetSettings.InvoiceTonnageReceiptType,
                    "G", BudgetSettings.InvoiceTonnageTradingGroupId));
            foreach (DataRow row in table.Rows)
                Add(source, row, current);
        }

        static void Add(Source source, DataRow row, bool current)
        {
            int month = BudgetDb.Int(row["Ay"]);
            decimal qty = BudgetDb.Dec(row["Qty"]);
            decimal amount = BudgetDb.Dec(row["Amt"]);
            string code = BudgetDb.Str(row["Kod"]).Trim();
            if (month < 1 || month > 12 || code.Length == 0 || (qty == 0m && amount == 0m))
                return;
            source.Facts.Add(new Fact
            {
                Code = code.Length > 50 ? code.Substring(0, 50) : code,
                Name = BudgetDb.Str(row["Ad"]).Trim(),
                Month = month,
                Quantity = qty,
                Amount = amount,
                Current = current
            });
        }

        static bool HasColumn(string column)
        {
            return InvoiceColumns.Exists(column);
        }

        sealed class Bucket
        {
            public readonly string Code;
            public string Name;
            public readonly decimal[] Current = new decimal[13];
            public readonly decimal[] Prior = new decimal[13];

            public Bucket(string code, string name)
            {
                Code = code ?? "";
                Name = name ?? "";
            }
        }
    }
}
