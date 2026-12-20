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
    /// Gelir Tablosu Aylık Bütçe. Satır kataloğu koddur; Erp_BudgetReport satırı değildir.
    /// Değer, dönem ve hareketsiz kutu fişi yeniden okumaz.
    /// </summary>

    public static partial class MonthlyIncomeStatementEngine
    {
        static void Zero(List<Line> lines, bool budget)
        {
            foreach (Line line in lines)
            {
                decimal[] target = budget ? line.Budget : line.Actual;
                Array.Clear(target, 0, target.Length);
                if (budget)
                    line.BudgetTotal = 0m;
                else
                    line.ActualTotal = 0m;
            }
        }

        static List<Column> Columns(Options options, List<int> shown)
        {
            List<Column> list = new List<Column>
            {
                new Column { Field = "Account", Caption = "Hesap", Text = true, Frozen = true, Width = 70 },
                new Column { Field = "Item", Caption = "Kalem", Text = true, Frozen = true, Width = 70 },
                new Column { Field = "Name", Caption = "Açıklama", Text = true, Frozen = true, Width = 360 }
            };
            if (options.Page == "Hesaplama")
                list.Add(new Column { Field = "Field", Caption = "Alan", Text = true, Width = 180 });
            bool budget = options.Values != "Fiili";
            bool actual = options.Values != "Bütçe";
            if (options.Period != "Yıllık")
            {
                foreach (int month in shown)
                {
                    string title = BudgetManagementConsts.MonthName(month);
                    if (budget)
                        list.Add(new Column { Field = "B" + month, Caption = title + " Bütçe" });
                    if (actual)
                        list.Add(new Column { Field = "F" + month, Caption = title + " Fiili" });
                }
            }
            if (budget)
                list.Add(new Column { Field = "BT", Caption = "Toplam Bütçe", Width = 120 });
            if (actual)
                list.Add(new Column { Field = "FT", Caption = "Toplam Fiili", Width = 120 });
            if (options.Page == "Hesaplama")
                list.Add(new Column { Field = "Formula", Caption = "Formül", Text = true, Width = 420 });
            return list;
        }

        static List<int> Shown(Options options)
        {
            return BudgetMonthWindow.Columns(options.Period, BudgetMonthWindow.FromFlags(options.Months)).ToList();
        }

        static List<int> Window(Options options)
        {
            return BudgetMonthWindow.Total(options.Period, BudgetMonthWindow.FromFlags(options.Months)).ToList();
        }

        static bool Idle(Line line, List<int> window)
        {
            foreach (int month in window)
            {
                if (line.Budget[month] != 0m || line.Actual[month] != 0m)
                    return false;
            }
            return true;
        }

        static Dictionary<string, decimal[]> Fill(Bag bag)
        {
            Dictionary<string, decimal[]> months = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (IncomeBudgetLine line in IncomeBudgetCatalog.Lines)
                months[line.Code] = new decimal[13];
            Copy(months["A1"], bag.Domestic);
            Copy(months["B1"], Negate(bag.Returns));
            Copy(months["B2"], Negate(bag.Discounts));
            Copy(months["B3"], Negate(bag.OtherDeductions));
            Copy(months["D3"], Negate(bag.Service));
            Copy(months["F2"], Negate(bag.Marketing));
            Copy(months["F3"], Negate(bag.Admin));
            Copy(months["H9"], bag.OtherOrdinary);
            Copy(months["J1"], Negate(bag.Finance));
            Copy(months["J2"], Negate(bag.LongFinance));
            Copy(months["FX"], Negate(bag.FxLoan));
            Copy(months["AM"], bag.Depreciation);
            IncomeBudgetCatalog.Compute(months);
            return months;
        }

        static Line FromCatalog(IncomeBudgetLine line, Dictionary<string, decimal[]> budget, Dictionary<string, decimal[]> actual, List<int> window)
        {
            Line row = new Line
            {
                Look = line.Kind == "Group" || line.Kind == "Total" || line.Kind == "Ratio" ? line.Kind : "Detail",
                Account = line.Account,
                Item = line.Item,
                Name = line.Name,
                Field = FieldOf(line),
                Formula = FormulaOf(line.Code),
                Format = line.Kind == "Ratio" ? "Rate" : "Money",
                BudgetTotal = IncomeBudgetCatalog.TotalOf(line, budget, window),
                ActualTotal = IncomeBudgetCatalog.TotalOf(line, actual, window)
            };
            for (int month = 1; month <= 12; month++)
            {
                row.Budget[month] = budget[line.Code][month];
                row.Actual[month] = actual[line.Code][month];
            }
            return row;
        }

        static string FieldOf(IncomeBudgetLine line)
        {
            string field = NoteField(line.Code);
            if (field == line.Code && line.Account != null && line.Account.Length > 0)
                return line.Account;
            return field;
        }

        static string FormulaOf(string code)
        {
            switch (code)
            {
                case "A": return "Yurtiçi satış, yurtdışı satış ve diğer gelir toplanır.";
                case "A1": return "Yıkama, kuru temizleme ve özel yıkama geliridir. Fiili, aynı grupların gerçekleşen tutarıdır.";
                case "A2": return "Yurtdışı satışa tutar yazılmaz.";
                case "A3": return "Diğer gelire tutar yazılmaz.";
                case "B": return "İade, iskonto ve diğer indirim toplanır. Üçü eksi yazılır.";
                case "B1": return "Bütçe, gelir bütçesindeki 610 satıştan iadedir. Fiili, GD01 grubunun gerçekleşen tutarıdır. İkisi eksi yazılır.";
                case "B2": return "Bütçe, gelir bütçesindeki 611 satış iskontosudur. Fiili, GD02 grubunun gerçekleşen tutarıdır. İkisi eksi yazılır.";
                case "B3": return "Bütçe, gelir bütçesindeki 612 diğer indirimdir. Tutar eksi yazılır.";
                case "C": return "Net satış, brüt satış ile satış indiriminin toplamıdır.";
                case "D": return "Dört maliyet satırı toplanır.";
                case "D1": return "Satılan mamul maliyetine tutar yazılmaz.";
                case "D2": return "Satılan ticari mal maliyetine tutar yazılmaz.";
                case "D3": return "Satılan hizmet, bu projelerin 740 hesabıdır. Fiili aynı proje ve hesabın fiş tutarıdır. Tutar eksi yazılır.";
                case "D4": return "Diğer satış maliyetine tutar yazılmaz.";
                case "E": return "Brüt satış karı, net satış ile satışların maliyetinin toplamıdır.";
                case "ER": return "Brüt satış karı net satışa bölünür. Fiili oran, fiili karı fiili net satışa böler. Net satış sıfırsa oran sıfırdır. Yıl hücresi yıl tutarlarının bölümüdür.";
                case "F": return "Üç faaliyet gideri toplanır.";
                case "F1": return "Araştırma giderine tutar yazılmaz.";
                case "F2": return "Pazarlama, 6700 projesinin 760 hesabıdır. Tutar eksi yazılır.";
                case "F3": return "Yönetim, 6100 ve 6900 projelerinin 770 hesabıdır. Tutar eksi yazılır.";
                case "G": return "Faaliyet karı, brüt satış karı ile faaliyet giderinin toplamıdır.";
                case "GR": return "Faaliyet karı net satışa bölünür. Net satış sıfırsa oran sıfırdır.";
                case "H": return "Diğer olağan gelir satırları toplanır.";
                case "H9": return "64 ve 67 diğer faaliyet geliridir.";
                case "I": return "Diğer olağan gider satırları toplanır.";
                case "J": return "İki finansman satırı toplanır.";
                case "J1": return "660 hesabıdır. Kısa vadeli borçlanma gideri. Kur farkı bu satıra girmez. Tutar eksi yazılır.";
                case "J2": return "661 hesabıdır. Uzun vadeli borçlanma gideri. Tutar eksi yazılır.";
                case "K": return "Olağan kar, faaliyet karı, diğer olağan gelir, diğer olağan gider ve finansmanın toplamıdır.";
                case "L": return "Olağandışı gelir satırları toplanır.";
                case "M": return "Olağandışı gider satırları toplanır.";
                case "N": return "Dönem karı, olağan kar, olağandışı gelir ve olağandışı giderin toplamıdır.";
                case "N1": return "Vergi karşılığına tutar yazılmaz.";
                case "O": return "Dönem net, dönem karı ile vergi karşılığının toplamıdır. Kur farkı bu satıra girmez.";
                case "OR": return "Kur farkı hariç dönem net, net satışa bölünür.";
                case "FX": return "Adında kur farkı geçen bütçe grubudur. Tutar eksi yazılır.";
                case "NFX": return "Kur farkı dahil dönem net, kur farkı hariç döneme kur farkını ekler.";
                case "NFXR": return "Kur farkı dahil dönem net, net satışa bölünür.";
                case "AMH": return "Amortisman satırı, amortisman giderinin aynı tutarıdır.";
                case "AM": return "Amortisman, GÇ32 grubudur. Finansman ve kur farkı bu tutara girmez.";
                case "EBITDA": return "EBITDA, faaliyet karına amortismanı ekler.";
                case "EBITDAR": return "EBITDA net satışa bölünür. Bölen dönem neti değildir.";
                default: return "Bu satıra tutar yazılmaz.";
            }
        }

        static string NoteField(string code)
        {
            switch (code)
            {
                case "A": return "A1 + A2 + A3";
                case "A1": return "GL01 + GL02 + GL07";
                case "A2": return "601";
                case "A3": return "602";
                case "B": return "B1 + B2 + B3";
                case "B1": return "610";
                case "B2": return "611";
                case "B3": return "612";
                case "C": return "A + B";
                case "D": return "D1 + D2 + D3 + D4";
                case "D1": return "620";
                case "D2": return "621";
                case "D3": return "740 · 6200 6300 6400 6500 6600";
                case "D4": return "623";
                case "E": return "C + D";
                case "ER": return "E / C";
                case "F": return "F1 + F2 + F3";
                case "F1": return "630";
                case "F2": return "760 · 6700";
                case "F3": return "770 · 6100 6900";
                case "G": return "E + F";
                case "GR": return "G / C";
                case "H": return "H1 + … + H9";
                case "H9": return "GL13";
                case "I": return "I1 + … + I7";
                case "J": return "J1 + J2";
                case "J1": return "660";
                case "J2": return "661";
                case "K": return "G + H + I + J";
                case "L": return "L1 + L2";
                case "M": return "M1 + M2 + M3";
                case "N": return "K + L + M";
                case "N1": return "690";
                case "O": return "N + N1";
                case "OR": return "O / C";
                case "FX": return "Kur farkı grubu";
                case "NFX": return "O + FX";
                case "NFXR": return "NFX / C";
                case "AMH": return "AM";
                case "AM": return "GÇ32";
                case "EBITDA": return "G + AM";
                case "EBITDAR": return "EBITDA / C";
                default: return code;
            }
        }

        static Line Measure(string name, string look, string field, decimal[] budget, decimal[] actual, List<int> window, bool average)
        {
            return new Line
            {
                Look = look,
                Name = name,
                Field = field,
                Formula = look == "Kur"
                    ? "Kur, EUR aylık kurudur. Bütçe plan kurudur. Fiili, gerçekleşen aylık ortalamadır. Toplam, dolu ayların ortalamasıdır."
                    : "Aylık Yıkama KG, satış kilosudur. Bütçe, satış bütçesinin kilosudur. Fiili, satış faturasının kilosudur. Toplam, ayların toplamıdır.",
                Format = look == "Kur" ? "Kur" : "Qty",
                Budget = CopyOf(budget),
                Actual = CopyOf(actual),
                BudgetTotal = Aggregate(budget, window, average),
                ActualTotal = Aggregate(actual, window, average)
            };
        }

        static IEnumerable<Line> Footer(Dictionary<string, decimal[]> budget, Dictionary<string, decimal[]> actual, List<int> window, Source source)
        {
            decimal[] gelirB = Signed(budget, "A", "H", "L");
            decimal[] gelirA = Signed(actual, "A", "H", "L");
            decimal[] satisB = Minus(gelirB, Signed(budget, "H9"));
            decimal[] satisA = Minus(gelirA, Signed(actual, "H9"));
            decimal[] netB = Minus(satisB, Magnitude(budget, "B1"), Magnitude(budget, "B2"));
            decimal[] netA = Minus(satisA, Magnitude(actual, "B1"), Magnitude(actual, "B2"));
            decimal[] giderB = Magnitude(budget, "B", "D", "F", "I", "J", "M", "FX", "AM");
            decimal[] giderA = Magnitude(actual, "B", "D", "F", "I", "J", "M", "FX", "AM");
            decimal[] amortB = Magnitude(budget, "AM");
            decimal[] amortA = Magnitude(actual, "AM");
            decimal[] finansB = Magnitude(budget, "J", "FX");
            decimal[] finansA = Magnitude(actual, "J", "FX");
            yield return Kg("BRÜT GELİR KG", "(A + H + L) / Yıkama KG",
                "Brüt gelir, brüt satış, diğer olağan gelir ve olağandışı gelirin toplamıdır. Kg, bu tutarın aylık tonaja bölümüdür. Toplam, dönem tutarının dönem tonajına bölümüdür.",
                gelirB, gelirA, source.TonajBudget, source.TonajActual, window);
            yield return Kg("SATIŞ FİYAT KG", "(A + H + L − H9) / Yıkama KG",
                "Satış fiyatı, brüt gelirden GL13 diğer faaliyet gelirini düşer. Kg, kalan tutarın tonaja bölümüdür.",
                satisB, satisA, source.TonajBudget, source.TonajActual, window);
            yield return Kg("NET GELİR KG", "(A + H + L − H9 − B1 − B2) / Yıkama KG",
                "Net gelir, satış fiyatının payından iade ve iskontoyu düşer. Kg, kalan tutarın tonaja bölümüdür.",
                netB, netA, source.TonajBudget, source.TonajActual, window);
            yield return Fx("DÖVİZ GELİR", "Satış Fiyat Kg / EUR",
                "Döviz gelir, satış fiyat kg değerinin EUR kuruna bölümüdür. Toplam, dönem satış fiyatının dolu kur ortalamasına bölümüdür.",
                satisB, satisA, source, window);
            yield return Kg("KG BAŞINA GENEL MALİYET", "Gider / Yıkama KG",
                "Gider; indirim, satış maliyeti, faaliyet gideri, diğer olağan gider, olağandışı gider, finansman, kur farkı ve amortismanın toplamıdır. Kg, bu tutarın tonaja bölümüdür.",
                giderB, giderA, source.TonajBudget, source.TonajActual, window);
            yield return Kg("AMORTİSMAN HARİÇ KG MAL.", "(Gider − AM) / Yıkama KG",
                "Amortisman hariç maliyet, giderden amortismanı düşer. Kg, kalan tutarın tonaja bölümüdür.",
                Minus(giderB, amortB), Minus(giderA, amortA), source.TonajBudget, source.TonajActual, window);
            yield return Kg("E BİTDA KG MALİYET", "(Gider − AM − J − FX) / Yıkama KG",
                "E Bitda kg maliyet, giderden amortismanı, finansmanı ve kur farkını düşer. Kg, kalan tutarın tonaja bölümüdür.",
                Minus(giderB, amortB, finansB), Minus(giderA, amortA, finansA), source.TonajBudget, source.TonajActual, window);
        }

        static Line Kg(string name, string field, string formula, decimal[] payB, decimal[] payA, decimal[] tonajB, decimal[] tonajA, List<int> window)
        {
            return Priced(name, "Kg", field, formula, Divide(payB, tonajB), Divide(payA, tonajA),
                Div(Sum(payB, window), Sum(tonajB, window)), Div(Sum(payA, window), Sum(tonajA, window)));
        }

        static Line Fx(string name, string field, string formula, decimal[] payB, decimal[] payA, Source source, List<int> window)
        {
            decimal[] priceB = Divide(payB, source.TonajBudget);
            decimal[] priceA = Divide(payA, source.TonajActual);
            return Priced(name, "Fx", field, formula, Divide(priceB, source.KurBudget), Divide(priceA, source.KurActual),
                Div(Div(Sum(payB, window), Sum(source.TonajBudget, window)), Average(source.KurBudget, window)),
                Div(Div(Sum(payA, window), Sum(source.TonajActual, window)), Average(source.KurActual, window)));
        }

        static Line Priced(string name, string look, string field, string formula, decimal[] budget, decimal[] actual, decimal totalB, decimal totalA)
        {
            return new Line
            {
                Look = look,
                Name = name,
                Field = field,
                Formula = formula,
                Format = "Money",
                Budget = budget,
                Actual = actual,
                BudgetTotal = totalB,
                ActualTotal = totalA
            };
        }

        sealed class GroupAmount
        {
            public string Code = "";
            public string Name = "";
            public decimal[] Months = new decimal[13];
        }

        sealed class AccountAmount
        {
            public string Main = "";
            public decimal[] Months = new decimal[13];
        }
    }
}
