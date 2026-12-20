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
            ActualStamp.Refresh(companyId, year);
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

    }
}
