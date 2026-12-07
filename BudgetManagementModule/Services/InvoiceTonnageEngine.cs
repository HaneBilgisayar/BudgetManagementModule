using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Fatura Tonaj. Kesilmiş satış faturasını cariye döker. Satış bütçesi girmez.
    /// Dönem ve kutular fişi yeniden okumaz. Tarih kutusu kendiliğinden okumaz.
    /// </summary>
    public static class InvoiceTonnageEngine
    {
        public const string Menu = "Fatura Tonaj";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Fact
        {
            public string Code = "";
            public string Name = "";
            public int Year;
            public int Month;
            public decimal ToplamTonaj;
            public decimal TemizTonaj;
            public decimal SozlesmeGeregi;
            public decimal SozlesmeDisi;
            public decimal LekeliTonaj;
            public decimal BrutGelir;
            public decimal Iskonto;
            public decimal TemizIskonto;
            public decimal LekeliIskonto;
            public decimal BedelsizIskonto;
            public decimal Kdv;
            public decimal TevkifatKdv;
            public decimal TevkifatBeyan;
            public decimal GenelToplam;
            public decimal NetGelir { get { return BrutGelir - Iskonto; } }
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public bool Amount;
            public bool Frozen;
            public double Width;
        }

        public sealed class Line
        {
            public string Look = "";
            public Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        public sealed class Page
        {
            public string Note = "";
            public bool Yearly = true;
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public static List<Fact> Read(int companyId, DateTime from, DateTime to)
        {
            if (companyId <= 0 || to.Date < from.Date)
                return new List<Fact>();
            string kilo = Num("UD_Kilo");
            string bedelsiz = Num("UD_Bedelsiz");
            string subTotal = Num("SubTotal");
            string discount = Num("DiscountsTotal");
            string vat = Num("VatAmount");
            string withhold1 = Num("WithholdingAmount1");
            string withhold2 = Num("WithholdingAmount2");
            string grand = Num("GrandTotal");
            string beyan = HasColumn("UD_Beyan")
                ? "CASE WHEN LTRIM(RTRIM(ISNULL(INV.UD_Beyan, N''))) IN (N'', N'Temiz') THEN N'Temiz' ELSE LTRIM(RTRIM(INV.UD_Beyan)) END"
                : "N'Temiz'";
            DataTable table = BudgetDb.Query("InvoiceTonnage", @"
SELECT C.CurrentAccountCode Kod, MAX(C.CurrentAccountName) Ad,
       YEAR(INV.ReceiptDate) Yil, MONTH(INV.ReceiptDate) Ay,
       CAST(SUM(" + kilo + @") AS decimal(18,3)) ToplamTonaj,
       CAST(SUM(CASE WHEN K.Beyan IN (N'Temiz', N'SözleşmeGereğiBedelsiz', N'SözleşmeDışıBedelsiz')
            THEN " + kilo + @"
               - CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
               - CASE WHEN K.Beyan = N'SözleşmeDışıBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
            ELSE 0 END) AS decimal(18,3)) TemizTonaj,
       CAST(SUM(CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + bedelsiz + @" ELSE 0 END) AS decimal(18,3)) SozlesmeGeregi,
       CAST(SUM(CASE WHEN K.Beyan = N'SözleşmeDışıBedelsiz' THEN " + bedelsiz + @" ELSE 0 END) AS decimal(18,3)) SozlesmeDisi,
       CAST(SUM(CASE WHEN K.Beyan = N'Lekeli İade' THEN " + kilo + @" ELSE 0 END) AS decimal(18,3)) LekeliTonaj,
       CAST(SUM(" + subTotal + @") AS decimal(18,2)) BrutGelir,
       CAST(SUM(" + discount + @") AS decimal(18,2)) Iskonto,
       CAST(SUM(CASE WHEN K.Beyan IN (N'Temiz', N'SözleşmeDışıBedelsiz') THEN " + discount + @" ELSE 0 END) AS decimal(18,2)) TemizIskonto,
       CAST(SUM(CASE WHEN K.Beyan = N'Lekeli İade' THEN " + discount + @" ELSE 0 END) AS decimal(18,2)) LekeliIskonto,
       CAST(SUM(CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + discount + @" ELSE 0 END) AS decimal(18,2)) BedelsizIskonto,
       CAST(SUM(" + vat + @") AS decimal(18,2)) Kdv,
       CAST(SUM(" + withhold1 + @") AS decimal(18,2)) TevkifatKdv,
       CAST(SUM(" + withhold2 + @") AS decimal(18,2)) TevkifatBeyan,
       CAST(SUM(" + grand + @") AS decimal(18,2)) GenelToplam
FROM " + BudgetSql.InvoiceActual + @" INV
INNER JOIN Erp_CurrentAccount C WITH (NOLOCK) ON C.RecId = INV.CurrentAccountId
CROSS APPLY (SELECT " + beyan + @" AS Beyan) K
WHERE INV.CompanyId = @C AND C.CompanyId = @C
  AND INV.ReceiptType = @R AND ISNULL(C.TradingGroupId, 0) = @G
  AND ISNULL(INV.IsApproved, 0) = 1 AND ISNULL(INV.IsCancelled, 0) = 0 AND ISNULL(INV.IsDeleted, 0) = 0
  AND INV.ReceiptDate >= @From AND INV.ReceiptDate < @To
  AND LTRIM(RTRIM(ISNULL(C.CurrentAccountCode, N''))) <> N''
GROUP BY C.CurrentAccountCode, YEAR(INV.ReceiptDate), MONTH(INV.ReceiptDate)",
                BudgetDb.Args(
                    "C", companyId,
                    "R", (int)BudgetSettings.InvoiceTonnageReceiptType,
                    "G", BudgetSettings.InvoiceTonnageTradingGroupId,
                    "From", from.Date,
                    "To", to.Date.AddDays(1)));
            List<Fact> list = new List<Fact>();
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Kod"]).Trim();
                if (code.Length == 0)
                    continue;
                list.Add(new Fact
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Ad"]).Trim(),
                    Year = BudgetDb.Int(row["Yil"]),
                    Month = BudgetDb.Int(row["Ay"]),
                    ToplamTonaj = BudgetDb.Dec(row["ToplamTonaj"]),
                    TemizTonaj = BudgetDb.Dec(row["TemizTonaj"]),
                    SozlesmeGeregi = BudgetDb.Dec(row["SozlesmeGeregi"]),
                    SozlesmeDisi = BudgetDb.Dec(row["SozlesmeDisi"]),
                    LekeliTonaj = BudgetDb.Dec(row["LekeliTonaj"]),
                    BrutGelir = BudgetDb.Dec(row["BrutGelir"]),
                    Iskonto = BudgetDb.Dec(row["Iskonto"]),
                    TemizIskonto = BudgetDb.Dec(row["TemizIskonto"]),
                    LekeliIskonto = BudgetDb.Dec(row["LekeliIskonto"]),
                    BedelsizIskonto = BudgetDb.Dec(row["BedelsizIskonto"]),
                    Kdv = BudgetDb.Dec(row["Kdv"]),
                    TevkifatKdv = BudgetDb.Dec(row["TevkifatKdv"]),
                    TevkifatBeyan = BudgetDb.Dec(row["TevkifatBeyan"]),
                    GenelToplam = BudgetDb.Dec(row["GenelToplam"])
                });
            }
            return list;
        }

        public static Page Present(IReadOnlyList<Fact> facts, DateTime from, DateTime to, string period, IReadOnlyCollection<int> checkedMonths, bool hideBudget, bool hideActual, bool hideIdle)
        {
            Page page = new Page();
            page.Yearly = period != "Aylık" && period != "Dönemsel";
            if (to.Date < from.Date)
            {
                page.Note = "Bitiş tarihi başlangıçtan önce olamaz.";
                return page;
            }
            List<Fact> source = facts == null ? new List<Fact>() : facts.ToList();
            if (page.Yearly)
                return Yearly(page, source, from, to, hideBudget, hideActual, hideIdle);
            return Monthly(page, source, from, to, period == "Dönemsel", checkedMonths, hideBudget, hideActual, hideIdle);
        }

        static Page Yearly(Page page, List<Fact> facts, DateTime from, DateTime to, bool hideBudget, bool hideActual, bool hideIdle)
        {
            page.Columns = YearColumns();
            List<List<Fact>> kept = new List<List<Fact>>();
            foreach (IGrouping<string, Fact> group in facts.GroupBy(fact => fact.Code, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                List<Fact> rows = group.ToList();
                if (!Keep(rows, hideBudget, hideActual, hideIdle))
                    continue;
                kept.Add(rows);
                page.Lines.Add(YearLine(page.Lines.Count + 1, group.Key, NameOf(rows), false, rows));
            }
            if (page.Lines.Count > 0)
                page.Lines.Add(YearLine(page.Lines.Count + 1, "", "Genel Toplam", true, kept.SelectMany(row => row).ToList()));
            page.Note = Range(from, to) + " · " + kept.Count.ToString(CultureInfo.InvariantCulture) + " cari";
            return page;
        }

        static Page Monthly(Page page, List<Fact> facts, DateTime from, DateTime to, bool seasonal, IReadOnlyCollection<int> checkedMonths, bool hideBudget, bool hideActual, bool hideIdle)
        {
            List<int> selected = (checkedMonths ?? new int[0]).Where(month => month >= 1 && month <= 12).Distinct().ToList();
            if (seasonal && selected.Count == 0)
            {
                page.Note = "Dönemsel · ay seçilmedi";
                page.Columns = MonthColumns(new List<Slot>());
                return page;
            }
            int last = seasonal ? selected.Max() : 12;
            List<Slot> slots = new List<Slot>();
            List<Slot> window = new List<Slot>();
            DateTime cursor = new DateTime(from.Year, from.Month, 1);
            DateTime end = new DateTime(to.Year, to.Month, 1);
            while (cursor <= end && slots.Count < 240)
            {
                bool inColumn = !seasonal || selected.Contains(cursor.Month);
                bool inTotal = !seasonal || cursor.Month <= last;
                Slot slot = new Slot { Year = cursor.Year, Month = cursor.Month };
                if (inTotal)
                    window.Add(slot);
                if (inColumn)
                    slots.Add(slot);
                cursor = cursor.AddMonths(1);
            }
            if (slots.Count > 36)
            {
                page.Note = "Aylık tablo en fazla 36 ay gösterir. Tarih aralığını daraltın.";
                page.Columns = MonthColumns(new List<Slot>());
                return page;
            }
            bool singleYear = slots.Select(slot => slot.Year).Distinct().Count() <= 1;
            page.Columns = MonthColumns(slots, singleYear);
            List<List<Fact>> kept = new List<List<Fact>>();
            foreach (IGrouping<string, Fact> group in facts.GroupBy(fact => fact.Code, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                List<Fact> rows = group.ToList();
                if (!Keep(rows.Where(fact => window.Any(slot => slot.Year == fact.Year && slot.Month == fact.Month)).ToList(), hideBudget, hideActual, hideIdle))
                    continue;
                kept.Add(rows);
                AddMeasures(page, group.Key, NameOf(rows), false, rows, slots, window);
            }
            if (kept.Count > 0)
                AddMeasures(page, "", "Genel Toplam", true, kept.SelectMany(row => row).ToList(), slots, window);
            page.Note = (seasonal ? "Dönemsel · " : "Aylık · ") + Range(from, to) + " · " + kept.Count.ToString(CultureInfo.InvariantCulture) + " cari";
            return page;
        }

        static void AddMeasures(Page page, string code, string name, bool total, List<Fact> facts, List<Slot> slots, List<Slot> window)
        {
            Measure(page, code, name, total, "Toplam Yıkama KG", "Qty", facts, slots, window, fact => fact.ToplamTonaj, false, false);
            Measure(page, code, name, total, "Temiz Yıkama KG", "Qty", facts, slots, window, fact => fact.TemizTonaj, false, false);
            Measure(page, code, name, total, "Sözleşme Gereği Bedelsiz", "Qty", facts, slots, window, fact => fact.SozlesmeGeregi, false, false);
            Measure(page, code, name, total, "Sözleşme Dışı Bedelsiz", "Qty", facts, slots, window, fact => fact.SozlesmeDisi, false, false);
            Measure(page, code, name, total, "Lekeli İade Yıkama KG", "Qty", facts, slots, window, fact => fact.LekeliTonaj, false, false);
            Measure(page, code, name, total, "Brüt Gelir", "Money", facts, slots, window, fact => fact.BrutGelir, false, false);
            Measure(page, code, name, total, "Brüt Kg Fiyat", "Price", facts, slots, window, fact => 0, true, false);
            Measure(page, code, name, total, "KDV", "Money", facts, slots, window, fact => fact.Kdv, false, false);
            Measure(page, code, name, total, "Tevkifat KDV", "Money", facts, slots, window, fact => fact.TevkifatKdv, false, false);
            Measure(page, code, name, total, "Tevkifat Beyan KDV", "Money", facts, slots, window, fact => fact.TevkifatBeyan, false, false);
            Measure(page, code, name, total, "Toplam İskonto", "Money", facts, slots, window, fact => fact.Iskonto, false, false);
            Measure(page, code, name, total, "Genel Toplam", "Money", facts, slots, window, fact => fact.GenelToplam, false, false);
            Measure(page, code, name, total, "Net Gelir", "Money", facts, slots, window, fact => fact.NetGelir, false, false);
            Measure(page, code, name, total, "Net Kg Fiyat", "Price", facts, slots, window, fact => 0, false, true);
        }

        static void Measure(Page page, string code, string name, bool total, string measure, string format, List<Fact> facts, List<Slot> slots, List<Slot> window, Func<Fact, decimal> pick, bool brutPrice, bool netPrice)
        {
            Line line = new Line { Look = total ? "Total" : format == "Price" ? "Price" : "Detail" };
            line.Values["Sira"] = (page.Lines.Count + 1).ToString(CultureInfo.InvariantCulture);
            line.Values["Code"] = code ?? "";
            line.Values["Name"] = name ?? "";
            line.Values["Kalem"] = measure;
            for (int index = 0; index < slots.Count; index++)
            {
                decimal tonaj = Sum(facts, slots[index], fact => fact.ToplamTonaj);
                decimal brut = Sum(facts, slots[index], fact => fact.BrutGelir);
                decimal net = Sum(facts, slots[index], fact => fact.NetGelir);
                decimal value = brutPrice ? Price(tonaj, brut) : netPrice ? Price(tonaj, net) : Sum(facts, slots[index], pick);
                line.Values["M" + index.ToString(CultureInfo.InvariantCulture)] = Text(format, value);
            }
            decimal windowTonaj = window.Sum(slot => Sum(facts, slot, fact => fact.ToplamTonaj));
            decimal windowBrut = window.Sum(slot => Sum(facts, slot, fact => fact.BrutGelir));
            decimal windowNet = window.Sum(slot => Sum(facts, slot, fact => fact.NetGelir));
            decimal totalValue = brutPrice ? Price(windowTonaj, windowBrut) : netPrice ? Price(windowTonaj, windowNet) : window.Sum(slot => Sum(facts, slot, pick));
            line.Values["Total"] = Text(format, totalValue);
            page.Lines.Add(line);
        }

        static decimal Sum(List<Fact> facts, Slot slot, Func<Fact, decimal> pick)
        {
            decimal sum = 0;
            foreach (Fact fact in facts)
            {
                if (fact.Year == slot.Year && fact.Month == slot.Month)
                    sum += pick(fact);
            }
            return sum;
        }

        sealed class Slot
        {
            public int Year;
            public int Month;
        }

        static List<Column> YearColumns()
        {
            return new List<Column>
            {
                Col("Sira", "Sıra", false, true, 56),
                Col("Code", "Cari Hesap Kodu", false, true, 140),
                Col("Name", "Cari Hesap Adı", false, true, 220),
                Col("ToplamTonaj", "Toplam Yıkama KG", true, false, 120),
                Col("TemizTonaj", "Temiz Yıkama KG", true, false, 120),
                Col("SozlesmeGeregi", "Sözleşme Gereği Bedelsiz", true, false, 170),
                Col("SozlesmeDisi", "Sözleşme Dışı Bedelsiz", true, false, 160),
                Col("LekeliTonaj", "Lekeli İade Yıkama KG", true, false, 140),
                Col("BrutGelir", "Brüt Gelir", true, false, 120),
                Col("BrutKgFiyat", "Brüt Kg Fiyat", true, false, 120),
                Col("Kdv", "KDV", true, false, 110),
                Col("TevkifatKdv", "Tevkifat KDV", true, false, 120),
                Col("TevkifatBeyan", "Tevkifat Beyan KDV", true, false, 150),
                Col("Iskonto", "Toplam İskonto", true, false, 130),
                Col("TemizIskonto", "Temiz İskonto", true, false, 130),
                Col("LekeliIskonto", "Lekeli İade İskonto", true, false, 150),
                Col("BedelsizIskonto", "Bedelsiz İskonto", true, false, 140),
                Col("GenelToplam", "Genel Toplam", true, false, 130),
                Col("NetGelir", "Net Gelir", true, false, 120),
                Col("NetKgFiyat", "Net Kg Fiyat", true, false, 120)
            };
        }

        static List<Column> MonthColumns(List<Slot> slots, bool singleYear = true)
        {
            List<Column> columns = new List<Column>
            {
                Col("Sira", "Sıra", false, true, 56),
                Col("Code", "Cari Hesap Kodu", false, true, 130),
                Col("Name", "Cari Hesap Adı", false, true, 200),
                Col("Kalem", "Kalem", false, true, 180)
            };
            for (int index = 0; index < slots.Count; index++)
            {
                string title = singleYear
                    ? BudgetManagementConsts.MonthName(slots[index].Month)
                    : BudgetManagementConsts.MonthName(slots[index].Month) + " " + slots[index].Year.ToString(CultureInfo.InvariantCulture);
                columns.Add(Col("M" + index.ToString(CultureInfo.InvariantCulture), title, true, false, 110));
            }
            columns.Add(Col("Total", "Toplam", true, false, 120));
            return columns;
        }

        static Line YearLine(int sira, string code, string name, bool total, IList<Fact> facts)
        {
            decimal tonaj = facts.Sum(fact => fact.ToplamTonaj);
            decimal brut = facts.Sum(fact => fact.BrutGelir);
            decimal iskonto = facts.Sum(fact => fact.Iskonto);
            decimal net = brut - iskonto;
            Line line = new Line { Look = total ? "Total" : "Detail" };
            line.Values["Sira"] = sira.ToString(CultureInfo.InvariantCulture);
            line.Values["Code"] = code ?? "";
            line.Values["Name"] = name ?? "";
            line.Values["ToplamTonaj"] = Qty(tonaj);
            line.Values["TemizTonaj"] = Qty(facts.Sum(fact => fact.TemizTonaj));
            line.Values["SozlesmeGeregi"] = Qty(facts.Sum(fact => fact.SozlesmeGeregi));
            line.Values["SozlesmeDisi"] = Qty(facts.Sum(fact => fact.SozlesmeDisi));
            line.Values["LekeliTonaj"] = Qty(facts.Sum(fact => fact.LekeliTonaj));
            line.Values["BrutGelir"] = Money(brut);
            line.Values["BrutKgFiyat"] = Money(Price(tonaj, brut));
            line.Values["Kdv"] = Money(facts.Sum(fact => fact.Kdv));
            line.Values["TevkifatKdv"] = Money(facts.Sum(fact => fact.TevkifatKdv));
            line.Values["TevkifatBeyan"] = Money(facts.Sum(fact => fact.TevkifatBeyan));
            line.Values["Iskonto"] = Money(iskonto);
            line.Values["TemizIskonto"] = Money(facts.Sum(fact => fact.TemizIskonto));
            line.Values["LekeliIskonto"] = Money(facts.Sum(fact => fact.LekeliIskonto));
            line.Values["BedelsizIskonto"] = Money(facts.Sum(fact => fact.BedelsizIskonto));
            line.Values["GenelToplam"] = Money(facts.Sum(fact => fact.GenelToplam));
            line.Values["NetGelir"] = Money(net);
            line.Values["NetKgFiyat"] = Money(Price(tonaj, net));
            return line;
        }

        static bool Keep(IReadOnlyList<Fact> facts, bool hideBudget, bool hideActual, bool hideIdle)
        {
            decimal tonaj = facts.Sum(fact => fact.ToplamTonaj);
            decimal gelir = facts.Sum(fact => fact.NetGelir);
            decimal amount = tonaj != 0 ? tonaj : gelir;
            return (!hideIdle || amount != 0m) && (!hideBudget || amount != 0m) && (!hideActual || amount != 0m);
        }

        static string NameOf(IList<Fact> facts)
        {
            Fact named = facts.OrderByDescending(fact => fact.Year * 100 + fact.Month).FirstOrDefault(fact => !string.IsNullOrWhiteSpace(fact.Name));
            return named == null ? "" : named.Name.Trim();
        }

        static string Range(DateTime from, DateTime to)
        {
            return from.ToString("dd.MM.yyyy", Tr) + " – " + to.ToString("dd.MM.yyyy", Tr);
        }

        static decimal Price(decimal tonaj, decimal amount)
        {
            return tonaj == 0 ? 0 : decimal.Round(amount / tonaj, 2, MidpointRounding.AwayFromZero);
        }

        static string Qty(decimal value) { return value.ToString("N3", Tr); }
        static string Money(decimal value) { return value.ToString("N2", Tr); }
        static string Text(string format, decimal value) { return format == "Qty" ? Qty(value) : Money(value); }
        static Column Col(string field, string caption, bool amount, bool frozen, double width)
        {
            return new Column { Field = field, Caption = caption, Amount = amount, Frozen = frozen, Width = width };
        }

        static bool HasColumn(string column)
        {
            return InvoiceColumns.Exists(column);
        }

        static string Num(string column)
        {
            return HasColumn(column) ? "ISNULL(INV." + column + ", 0)" : "0";
        }
    }
}
