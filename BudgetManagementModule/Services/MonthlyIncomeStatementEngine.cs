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
    public static class MonthlyIncomeStatementEngine
    {
        public const string ScreenKey = "geliraylik";
        public const string Menu = "Gelir Tablosu Aylık Bütçe";
        public const string BannerTitle = "GELİR TABLOSU AYLIK BÜTÇE";
        static readonly object CacheGate = new object();
        static readonly Dictionary<string, Source> Cache = new Dictionary<string, Source>(StringComparer.Ordinal);

        public static void Forget(int companyId, int year)
        {
            lock (CacheGate)
                Cache.Remove(companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture));
        }

        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Bag
        {
            public decimal[] Domestic = new decimal[13];
            public decimal[] Returns = new decimal[13];
            public decimal[] Discounts = new decimal[13];
            public decimal[] OtherDeductions = new decimal[13];
            public decimal[] Service = new decimal[13];
            public decimal[] Marketing = new decimal[13];
            public decimal[] Admin = new decimal[13];
            public decimal[] OtherOrdinary = new decimal[13];
            public decimal[] Finance = new decimal[13];
            public decimal[] LongFinance = new decimal[13];
            public decimal[] FxLoan = new decimal[13];
            public decimal[] Depreciation = new decimal[13];
        }

        public sealed class Source
        {
            public Bag Budget = new Bag();
            public Bag Actual = new Bag();
            public decimal[] TonajBudget = new decimal[13];
            public decimal[] TonajActual = new decimal[13];
            public decimal[] KurBudget = new decimal[13];
            public decimal[] KurActual = new decimal[13];
            public string SideNote = "";
        }

        public sealed class Options
        {
            public string Values = "Bütçe / Fiili";
            public string Period = "Aylık";
            public bool[] Months = new bool[13];
            public bool ShowIdle = true;
            public string Page = "Tutar";
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public bool Text;
            public bool Frozen;
            public double Width = 110;
        }

        public sealed class Line
        {
            public string Look = "Detail";
            public string Account = "";
            public string Item = "";
            public string Name = "";
            public string Field = "";
            public string Formula = "";
            public string Format = "Money";
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
            public decimal BudgetTotal;
            public decimal ActualTotal;
        }

        public sealed class Page
        {
            public string Info = "";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source();
            if (companyId <= 0 || year < 2000 || year > 2100)
                return source;
            string key = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture);
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
            }
            try
            {
                List<GroupAmount> budgetGroups = ReadGroups(companyId, year, false);
                List<GroupAmount> actualGroups = ReadGroups(companyId, year, true);
                List<AccountAmount> income = ReadIncomeAccounts(companyId, year);
                Copy(source.Budget.Domestic, ByCode(budgetGroups, "GL01", "GL02", "GL07"));
                Copy(source.Actual.Domestic, ByCode(actualGroups, "GL01", "GL02", "GL07"));
                Copy(source.Budget.Returns, FirstFilled(ByPrefix(income, "610"), ByCode(budgetGroups, "GD01")));
                Copy(source.Actual.Returns, ByCode(actualGroups, "GD01"));
                Copy(source.Budget.Discounts, FirstFilled(ByPrefix(income, "611"), ByCode(budgetGroups, "GD02")));
                Copy(source.Actual.Discounts, ByCode(actualGroups, "GD02"));
                Copy(source.Budget.OtherDeductions, ByPrefix(income, "612"));
                Copy(source.Budget.OtherOrdinary, ByCode(budgetGroups, "GL13"));
                Copy(source.Actual.OtherOrdinary, ByCode(actualGroups, "GL13"));
                Copy(source.Budget.Finance, MainAccount(companyId, year, "660", false));
                Copy(source.Actual.Finance, MainAccount(companyId, year, "660", true));
                Copy(source.Budget.LongFinance, MainAccount(companyId, year, "661", false));
                Copy(source.Actual.LongFinance, MainAccount(companyId, year, "661", true));
                Copy(source.Budget.FxLoan, Named(budgetGroups, FxLoan));
                Copy(source.Actual.FxLoan, Named(actualGroups, FxLoan));
                Copy(source.Budget.Depreciation, Amortisman(budgetGroups));
                Copy(source.Actual.Depreciation, Amortisman(actualGroups));
                Copy(source.Budget.Service, Sheet(companyId, year, AntBudgetDefs.HizmetProjects, "740", "750", false, null));
                Copy(source.Actual.Service, Sheet(companyId, year, AntBudgetDefs.HizmetProjects, "740", "750", true, "GelirAylikHizmetFiili"));
                Copy(source.Budget.Marketing, Sheet(companyId, year, AntBudgetDefs.SatisProjects, "760", "770", false, null));
                Copy(source.Actual.Marketing, Sheet(companyId, year, AntBudgetDefs.SatisProjects, "760", "770", true, "GelirAylikPazarlamaFiili"));
                Copy(source.Budget.Admin, Sheet(companyId, year, AntBudgetDefs.YonetimProjects, "770", "780", false, null));
                Copy(source.Actual.Admin, Sheet(companyId, year, AntBudgetDefs.YonetimProjects, "770", "780", true, "GelirAylikYonetimFiili"));
            }
            catch (Exception ex)
            {
                source.SideNote = ex.Message;
            }
            try
            {
                ReadTonaj(companyId, year, source.TonajBudget, source.TonajActual);
                ReadKur(companyId, year, source.KurBudget, source.KurActual);
            }
            catch (Exception ex)
            {
                source.SideNote = JoinNote(source.SideNote, "Tonaj ve kur okunamadı: " + ex.Message);
            }
            if (!string.IsNullOrEmpty(source.SideNote))
                return source;
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
                Cache[key] = source;
            }
            return source;
        }

        public static Page Present(Source source, Options options, int year)
        {
            source = source ?? new Source();
            options = options ?? new Options();
            List<int> shown = Shown(options);
            List<int> window = Window(options);
            Page page = new Page();
            page.Columns = Columns(options, shown);
            bool both = options.Values == "Bütçe / Fiili";
            bool budgetOn = both || options.Values == "Bütçe";
            bool actualOn = both || options.Values == "Fiili";
            if (options.Page != "Açıklama")
            {
                page.Lines.Add(Measure("Aylık Yıkama KG", "Tonaj", "Kg", source.TonajBudget, source.TonajActual, window, false));
                page.Lines.Add(Measure("KUR", "Kur", "EUR", source.KurBudget, source.KurActual, window, true));
            }
            Dictionary<string, decimal[]> budget = Fill(source.Budget);
            Dictionary<string, decimal[]> actual = Fill(source.Actual);
            foreach (IncomeBudgetLine line in IncomeBudgetCatalog.Lines)
            {
                Line row = FromCatalog(line, budget, actual, window);
                if (!options.ShowIdle && row.Look == "Detail" && Idle(row, window))
                    continue;
                page.Lines.Add(row);
            }
            page.Lines.AddRange(Footer(budget, actual, window, source));
            page.Info = year.ToString(CultureInfo.InvariantCulture)
                + " gelir tablosu. Üstte aylık yıkama kg ve EUR kuru, altta kg ve döviz toplamları durur. Veri değerleri "
                + ValueCaption(options.Values)
                + ", Dönem " + (string.IsNullOrEmpty(options.Period) ? "Aylık" : options.Period) + " ile açılır.";
            if (!string.IsNullOrEmpty(source.SideNote))
                page.Info += " " + source.SideNote;
            if (!budgetOn)
                Zero(page.Lines, true);
            if (!actualOn)
                Zero(page.Lines, false);
            return page;
        }

        static string ValueCaption(string values)
        {
            if (values == "Bütçe")
                return "Bütçe Değerler";
            if (values == "Fiili")
                return "Fiili Değerler";
            return "Fiili - Bütçe";
        }

        public static string Show(Line line, decimal value)
        {
            if (line == null)
                return "";
            if (line.Format == "Rate")
                return (value * 100m).ToString("N2", Tr) + " %";
            if (line.Format == "Qty")
                return value.ToString("N3", Tr);
            if (line.Format == "Kur")
                return value.ToString("N2", Tr);
            return value.ToString("N2", Tr) + " ₺";
        }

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

        static List<GroupAmount> ReadGroups(int companyId, int year, bool actual)
        {
            Dictionary<string, GroupAmount> map = new Dictionary<string, GroupAmount>(StringComparer.OrdinalIgnoreCase);
            string sql = actual ? ActualGroupSql() : BudgetGroupSql();
            DataTable table = BudgetDb.Query(actual ? "GelirAylikFiiliGrup" : "GelirAylikButceGrup", sql, YearArgs(companyId, year));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Kod"]).Trim();
                if (!GroupCode(code))
                    continue;
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                if (!map.TryGetValue(code, out GroupAmount group))
                {
                    group = new GroupAmount { Code = code, Name = BudgetDb.Str(row["Ad"]).Trim() };
                    map[code] = group;
                }
                group.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            foreach (GroupAmount group in map.Values)
            {
                if (AbsGroup(group))
                {
                    for (int month = 1; month <= 12; month++)
                        group.Months[month] = Math.Abs(group.Months[month]);
                }
            }
            return map.Values.ToList();
        }

        static bool GroupCode(string code)
        {
            return code.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GC", StringComparison.OrdinalIgnoreCase);
        }

        static bool AbsGroup(GroupAmount group)
        {
            string code = (group.Code ?? string.Empty).Trim().ToUpper(BudgetManagementConsts.Turkish).Replace("Ç", "C");
            if (code.StartsWith("GL", StringComparison.Ordinal) || code.StartsWith("GD", StringComparison.Ordinal) || code.StartsWith("GC", StringComparison.Ordinal))
                return false;
            return group.Name.IndexOf("iade", StringComparison.OrdinalIgnoreCase) >= 0
                || group.Name.IndexOf("iskonto", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string AccountJoin
        {
            get { return "COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))"; }
        }

        static string BudgetGroupSql()
        {
            return @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) Kod,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) Ad,
       MONTH(i.StartDate) Ay,
       SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + AccountJoin + @"
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
INNER JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = 2
  AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= @S AND i.StartDate < @E
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         MONTH(i.StartDate)";
        }

        static string ActualGroupSql()
        {
            return @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) Kod,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) Ad,
       MONTH(gli.ReceiptDate) Ay,
       SUM(CASE WHEN REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N'')))), N'Ç', N'C'), N'ç', N'c') LIKE N'GD%'
                  OR REPLACE(REPLACE(UPPER(LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N'')))), N'Ç', N'C'), N'ç', N'c') LIKE N'GC%'
                  OR ISNULL(g.CDType, 0) = 1
                THEN ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)
                ELSE ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0) END) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
LEFT JOIN Erp_CostCenter cc WITH (NOLOCK) ON cc.RecId = gli.CostCenterId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
WHERE gl.CompanyId = @C
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         MONTH(gli.ReceiptDate)";
        }

        static decimal[] MainAccount(int companyId, int year, string prefix, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual ? ActualMainSql() : BudgetMainSql();
            Dictionary<string, object> args = YearArgs(companyId, year);
            args["P"] = prefix;
            DataTable table = BudgetDb.Query(actual ? "GelirAylikFiili" + prefix : "GelirAylikButce" + prefix, sql, args);
            AddMonths(months, table);
            return months;
        }

        static string BudgetMainSql()
        {
            return @"
SELECT MONTH(i.StartDate) Ay, SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + AccountJoin + @"
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND a.CompanyId = @C AND b.BudgetType = 2
  AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND i.StartDate >= @S AND i.StartDate < @E
  AND LEFT(LTRIM(a.AccountCode), 3) = @P
GROUP BY MONTH(i.StartDate)";
        }

        static string ActualMainSql()
        {
            return @"
SELECT MONTH(gli.ReceiptDate) Ay, SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE gl.CompanyId = @C AND a.CompanyId = @C
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
  AND LEFT(LTRIM(a.AccountCode), 3) = @P
GROUP BY MONTH(gli.ReceiptDate)";
        }

        static List<AccountAmount> ReadIncomeAccounts(int companyId, int year)
        {
            Dictionary<string, AccountAmount> map = new Dictionary<string, AccountAmount>(StringComparer.Ordinal);
            DataTable table = BudgetDb.Query("GelirAylikHesap", @"
SELECT LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) Kod, MONTH(i.StartDate) Ay, SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = " + AccountJoin + @"
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND a.CompanyId = @C AND b.BudgetType = 2
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND " + LedgerBudgetSide.IncomeSql("b") + @"
  AND ISNULL(a.IsDeleted, 0) = 0
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= @S AND i.StartDate < @E
  AND LEFT(LTRIM(a.AccountCode), 1) = N'6'
  AND (
        (LEFT(LTRIM(a.AccountCode), 3) >= N'600' AND LEFT(LTRIM(a.AccountCode), 3) < N'610')
     OR (LEFT(LTRIM(a.AccountCode), 3) >= N'610' AND LEFT(LTRIM(a.AccountCode), 3) < N'612')
     OR (LEFT(LTRIM(a.AccountCode), 3) >= N'640' AND LEFT(LTRIM(a.AccountCode), 3) < N'650')
     OR (LEFT(LTRIM(a.AccountCode), 3) >= N'670' AND LEFT(LTRIM(a.AccountCode), 3) < N'680')
     OR ISNULL(a.CDType, 0) = 2
  )
GROUP BY LTRIM(RTRIM(ISNULL(a.AccountCode, N''))), MONTH(i.StartDate)", YearArgs(companyId, year));
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Kod"]).Trim();
                string main = code.Length >= 3 ? code.Substring(0, 3) : code;
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12 || main.Length == 0)
                    continue;
                if (!map.TryGetValue(main, out AccountAmount item))
                {
                    item = new AccountAmount { Main = main };
                    map[main] = item;
                }
                item.Months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return map.Values.ToList();
        }

        static decimal[] Sheet(int companyId, int year, IReadOnlyList<string> projects, string from, string to, bool actual, string queryName)
        {
            decimal[] months = new decimal[13];
            if (!actual)
            {
                foreach (AntBudgetLine line in AntBudgetSource.Lines(companyId, year, projects, from, to))
                {
                    if (line.Month >= 1 && line.Month <= 12)
                        months[line.Month] += line.Amount;
                }
                return months;
            }
            Dictionary<string, object> args = BudgetDb.Args(
                "C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1), "From", from, "To", to);
            string list = BudgetSql.Codes(args, projects, "Pc");
            DataTable table = BudgetDb.Query(queryName, @"
SELECT MONTH(gli.ReceiptDate) Ay, SUM(ISNULL(gli.Debit, 0) - ISNULL(gli.Credit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE gl.CompanyId = @C
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gli.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
  AND a.AccountCode >= @From AND a.AccountCode < @To
  AND LEFT(LTRIM(a.AccountCode), 3) NOT IN (N'711', N'721', N'731', N'741', N'751', N'761', N'771', N'781', N'791')
  AND (p.ProjectCode IN (" + list + @") OR gli.ProjectId IS NULL OR ISNULL(p.ProjectCode, N'') = N'')
GROUP BY MONTH(gli.ReceiptDate)",
                args);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Tutar"]);
            }
            return months;
        }

        static void ReadTonaj(int companyId, int year, decimal[] budget, decimal[] actual)
        {
            DataTable budgetTable = BudgetDb.Query("GelirAylikTonaj", @"
WITH Satir AS (
    SELECT MONTH(i.StartDate) Ay, SUM(ISNULL(i.Quantity, 0)) Deger
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND ISNULL(i.CurrentAccountId, 0) <> 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= @S AND i.StartDate < @E
    GROUP BY MONTH(i.StartDate)
    UNION ALL
    SELECT MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0))
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND ISNULL(i.CurrentAccountId, 0) = 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= @S AND i.StartDate < @E
      AND NOT EXISTS (
            SELECT 1 FROM Erp_BudgetItem c WITH (NOLOCK)
            WHERE c.BudgetId = i.BudgetId
              AND ISNULL(c.ServiceCardId, 0) = ISNULL(i.ServiceCardId, 0)
              AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0
              AND ISNULL(c.CurrentAccountId, 0) <> 0)
    GROUP BY MONTH(i.StartDate)
)
SELECT Ay, SUM(Deger) Tutar FROM Satir GROUP BY Ay",
                BudgetDb.Args("C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1), "T", (int)BudgetManagementConsts.SalesBudgetType));
            AddMonths(budget, budgetTable);
            string kilo = InvoiceNum("UD_Kilo");
            string bedelsiz = InvoiceNum("UD_Bedelsiz");
            string beyan = InvoiceColumn("UD_Beyan")
                ? "CASE WHEN LTRIM(RTRIM(ISNULL(INV.UD_Beyan, N''))) IN (N'', N'Temiz') THEN N'Temiz' ELSE LTRIM(RTRIM(INV.UD_Beyan)) END"
                : "N'Temiz'";
            DataTable actualTable = BudgetDb.Query("GelirAylikKg", @"
SELECT MONTH(INV.ReceiptDate) Ay,
       CAST(SUM(CASE
            WHEN K.Beyan IN (N'Temiz', N'SözleşmeGereğiBedelsiz', N'SözleşmeDışıBedelsiz')
                THEN " + kilo + @"
                   - CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
                   - CASE WHEN K.Beyan = N'SözleşmeDışıBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
            ELSE 0 END) AS decimal(18, 3)) Tutar
FROM " + BudgetSql.InvoiceActual + @" INV
INNER JOIN Erp_CurrentAccount C WITH (NOLOCK) ON C.RecId = INV.CurrentAccountId
CROSS APPLY (SELECT " + beyan + @" AS Beyan) K
WHERE INV.CompanyId = @C AND C.CompanyId = @C AND INV.ReceiptType = @R
  AND ISNULL(C.TradingGroupId, 0) = @G
  AND ISNULL(INV.IsApproved, 0) = 1 AND ISNULL(INV.IsCancelled, 0) = 0 AND ISNULL(INV.IsDeleted, 0) = 0
  AND INV.ReceiptDate >= @S AND INV.ReceiptDate < @E
GROUP BY MONTH(INV.ReceiptDate)",
                BudgetDb.Args("C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1),
                    "R", (int)BudgetSettings.InvoiceTonnageReceiptType, "G", BudgetSettings.InvoiceTonnageTradingGroupId));
            AddMonths(actual, actualTable);
        }

        static bool InvoiceColumn(string column)
        {
            return InvoiceColumns.Exists(column);
        }

        static string InvoiceNum(string column)
        {
            return InvoiceColumn(column) ? "ISNULL(INV." + column + ", 0)" : "0";
        }

        static void ReadKur(int companyId, int year, decimal[] budget, decimal[] actual)
        {
            DataTable cells = BudgetDb.Query("GelirAylikKur", @"
SELECT MONTH(b.StartDate) Ay, f.RecId ForexId, ISNULL(f.ForexCode, N'') Kod, ISNULL(i.ForexRate, 0) Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = 10
  AND b.BudgetNo LIKE CONVERT(NCHAR(4), @Y) + N'%'
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(f.IsDeleted, 0) = 0 AND ISNULL(f.BudgetInUse, 0) = 1
  AND b.StartDate >= @S AND b.StartDate < @E
ORDER BY f.RecId, MONTH(b.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1)));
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
                bool take = eur
                    ? BudgetDb.Str(row["Kod"]).IndexOf("EUR", StringComparison.OrdinalIgnoreCase) >= 0
                    : BudgetDb.Int(row["ForexId"]) == chosen;
                if (!take)
                    continue;
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    budget[month] = BudgetDb.Dec(row["Kur"]);
            }
            DataTable rates = BudgetDb.Query("GelirAylikKurFiili", @"
SELECT MONTH(r.RateDate) Ay, AVG(CAST(r.Price AS decimal(18, 6))) Kur
FROM " + BudgetSql.ForexRates + @" r
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = r.ForexId
WHERE ISNULL(r.IsDeleted, 0) = 0 AND f.ForexCode = N'EUR'
  AND r.RateDate >= @S AND r.RateDate < @E
GROUP BY MONTH(r.RateDate)",
                BudgetDb.Args("S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1)));
            foreach (DataRow row in rates.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    actual[month] = BudgetDb.Dec(row["Kur"]);
            }
        }

        static string JoinNote(string current, string next)
        {
            if (string.IsNullOrEmpty(current))
                return next;
            if (string.IsNullOrEmpty(next))
                return current;
            return current + " " + next;
        }

        static Dictionary<string, object> YearArgs(int companyId, int year)
        {
            return BudgetDb.Args("C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1));
        }

        static void AddMonths(decimal[] target, DataTable table)
        {
            if (table == null)
                return;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    target[month] += BudgetDb.Dec(row["Tutar"]);
            }
        }

        static decimal[] ByCode(List<GroupAmount> groups, params string[] codes)
        {
            decimal[] total = new decimal[13];
            foreach (GroupAmount group in groups)
            {
                foreach (string code in codes)
                {
                    if (group.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                        Add(total, group.Months);
                }
            }
            return total;
        }

        static decimal[] ByPrefix(List<AccountAmount> lines, string prefix)
        {
            decimal[] total = new decimal[13];
            foreach (AccountAmount line in lines)
            {
                if (line.Main.Equals(prefix, StringComparison.Ordinal))
                    Add(total, line.Months);
            }
            return total;
        }

        static decimal[] FirstFilled(decimal[] primary, decimal[] fallback)
        {
            return HasAmount(primary) ? primary : fallback;
        }

        static bool HasAmount(decimal[] values)
        {
            for (int month = 1; month <= 12; month++)
            {
                if (values[month] != 0m)
                    return true;
            }
            return false;
        }

        static decimal[] Named(List<GroupAmount> groups, Func<GroupAmount, bool> match)
        {
            decimal[] total = new decimal[13];
            foreach (GroupAmount group in groups)
            {
                if (match(group))
                    Add(total, group.Months);
            }
            return total;
        }

        static decimal[] Amortisman(List<GroupAmount> groups)
        {
            List<GroupAmount> coded = groups.Where(group => IsAmortCode(group.Code) && !Finance(group) && !FxLoan(group)).ToList();
            if (coded.Count > 0)
                return Named(coded, group => true);
            return Named(groups, group => group.Name.IndexOf("AMORT", StringComparison.OrdinalIgnoreCase) >= 0 && !Finance(group) && !FxLoan(group));
        }

        static bool IsAmortCode(string code)
        {
            return code.Equals("GÇ32", StringComparison.OrdinalIgnoreCase) || code.Equals("GC32", StringComparison.OrdinalIgnoreCase);
        }

        static bool Finance(GroupAmount group)
        {
            return (group.Name.IndexOf("FİNANSMAN", StringComparison.OrdinalIgnoreCase) >= 0
                    || group.Name.IndexOf("FINANSMAN", StringComparison.OrdinalIgnoreCase) >= 0)
                && !FxLoan(group);
        }

        static bool FxLoan(GroupAmount group)
        {
            return group.Name.IndexOf("KUR FARK", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static decimal[] Negate(decimal[] values)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = -Math.Abs(values[month]);
            return result;
        }

        static decimal[] Signed(IReadOnlyDictionary<string, decimal[]> months, params string[] codes)
        {
            decimal[] result = new decimal[13];
            foreach (string code in codes)
                Add(result, months[code]);
            return result;
        }

        static decimal[] Magnitude(IReadOnlyDictionary<string, decimal[]> months, params string[] codes)
        {
            decimal[] result = new decimal[13];
            foreach (string code in codes)
            {
                decimal[] source = months[code];
                for (int month = 1; month <= 12; month++)
                    result[month] += Math.Abs(source[month]);
            }
            return result;
        }

        static decimal[] Minus(decimal[] left, params decimal[][] rights)
        {
            decimal[] result = (decimal[])left.Clone();
            foreach (decimal[] right in rights)
            {
                for (int month = 1; month <= 12; month++)
                    result[month] -= right[month];
            }
            return result;
        }

        static decimal[] Divide(decimal[] amount, decimal[] quantity)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = Div(amount[month], quantity[month]);
            return result;
        }

        static decimal Sum(decimal[] values, IReadOnlyList<int> window)
        {
            decimal total = 0m;
            foreach (int month in window)
            {
                if (month >= 1 && month <= 12)
                    total += values[month];
            }
            return total;
        }

        static decimal Average(decimal[] values, IReadOnlyList<int> window)
        {
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (month < 1 || month > 12 || values[month] == 0m)
                    continue;
                total += values[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static decimal Aggregate(decimal[] values, IReadOnlyList<int> window, bool average)
        {
            return average ? Average(values, window) : Sum(values, window);
        }

        static decimal Div(decimal numerator, decimal denominator)
        {
            return denominator == 0m ? 0m : numerator / denominator;
        }

        static void Copy(decimal[] target, decimal[] source)
        {
            if (source == null)
                return;
            for (int month = 1; month <= 12 && month < source.Length; month++)
                target[month] = source[month];
        }

        static decimal[] CopyOf(decimal[] source)
        {
            decimal[] target = new decimal[13];
            Copy(target, source);
            return target;
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12 && month < source.Length; month++)
                target[month] += source[month];
        }
    }
}
