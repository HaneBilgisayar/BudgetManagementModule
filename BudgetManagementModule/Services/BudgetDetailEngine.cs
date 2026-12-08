using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe Detay Raporu. Üç şekil aynı satır iskeletini kullanır.
    /// GDTOP ve GÇTOP, parametredeki toplam formüllerinden gelir.
    /// Kullanımdaki her GL, GD ve GÇ kartı satırdır. İşlem yoksa tutar sıfır yazılır.
    /// GL ve GD yalnız 6 ile başlayan hesaplardan gelir. GÇ yalnız 7 ile başlayan hesaplardan gelir.
    /// Fiili GÇ ve GD, borç eksi alacaktır. Eksi net eksi yazılır. Mutlak değer alınmaz.
    /// 6800 Yemekhane şirket toplamına girmez. Seçili proje sekmesi kendi satırını okur.
    /// E Bitda Kg, (GÇTOP − GÇ32 − GÇ33) / Aylık Yıkama KG. Finansman GÇ33, kur farkı GÇ34'tür.
    /// </summary>
    public static class BudgetDetailEngine
    {
        public const string ShapeGroup = "Bütçe Ana Grup";
        public const string ShapeCost = "Masraf Merkezi";
        public const string ShapeAccount = "Muhasebe Hesap";
        public const string ViewActual = "Fiili";
        public const string ViewBudget = "Bütçe";
        public const string ViewBoth = "Bütçe-Fiili";

        static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };
        static readonly string[] GdInTotal =
        {
            BudgetManagementConsts.GroupGd01,
            BudgetManagementConsts.GroupGd02,
            BudgetManagementConsts.GroupGd03,
            BudgetManagementConsts.GroupGd09
        };
        const int BookCap = 4;
        static readonly object BookGate = new object();
        static readonly List<HeldBook> HeldBooks = new List<HeldBook>();
        static readonly List<CompanyCore> HeldCores = new List<CompanyCore>();
        static int BookStamp;

        sealed class HeldBook
        {
            public int CompanyId;
            public int Year;
            public bool ActualReady;
            public bool SignedGc;
            public string Projects;
            public Book Book;
        }

        /// <summary>Kart, tonaj, kur ve gelir. Gider proje anahtarına bağlıdır, burada yoktur.</summary>
        sealed class CompanyCore
        {
            public int CompanyId;
            public int Year;
            public bool ActualReady;
            public bool Signed;
            public Book Core;
        }

        public sealed class Options
        {
            public string Shape = ShapeGroup;
            public string ValueMode = ViewActual;
            public string Period = "Aylık";
            public bool HideZero = true;
            public bool[] Months;

            public Options()
            {
                Months = new bool[13];
                for (int month = 1; month <= 12; month++)
                    Months[month] = true;
            }
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public double Width;
            public bool Amount;
            public bool Sapma;
            public bool Frozen;
        }

        public sealed class CalcRow
        {
            public int No;
            public string Code;
            public string Label;
            public string Text;
        }

        public sealed class Page
        {
            public DataTable Grid;
            public List<Column> Columns = new List<Column>();
            public List<CalcRow> Calculation = new List<CalcRow>();
            public string Status = "";
        }

        public sealed class Book
        {
            public int Year;
            public bool ActualReady;
            public decimal[] TonajBudget = new decimal[13];
            public decimal[] TonajActual = new decimal[13];
            public decimal[] KurBudget = new decimal[13];
            public decimal[] KurActual = new decimal[13];
            internal List<Card> Cards = new List<Card>();
            internal List<Fact> Income = new List<Fact>();
            internal List<Fact> Expense = new List<Fact>();
            internal List<Fact> Contra = new List<Fact>();
            internal Dictionary<string, decimal[]> GdBudget = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            internal Dictionary<string, decimal[]> GdActual = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            internal Dictionary<string, string> GdName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        internal sealed class Card
        {
            public string Code;
            public string Name;
            public int ExpenseOrder;
        }

        internal sealed class Fact
        {
            public string Group = "";
            public string GroupName = "";
            public string Account = "";
            public string AccountName = "";
            public string Cost = "";
            public string CostName = "";
            public int Order = int.MaxValue;
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        sealed class Line
        {
            public string LineCode = "";
            public string Marker = "";
            public string Code = "";
            public string Label = "";
            public string Account = "";
            public string Kind = "";
            public string Format = "Money";
            public bool Skeleton;
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public static Book Load(int companyId, int year, bool actualReady)
        {
            return Load(companyId, year, actualReady, null, false);
        }

        /// <summary>Bütçe Detay Raporu. Fiili GÇ tutarı borç eksi alacaktır, eksi net durur.</summary>
        public static Book LoadDetail(int companyId, int year, bool actualReady)
        {
            return Load(companyId, year, actualReady, null, true);
        }

        /// <summary>Bu şirket ve yılın bütün kitaplarını düşürür. Yenile ve Veri Al bunu çağırır.</summary>
        public static void Forget(int companyId, int year)
        {
            lock (BookGate)
            {
                BookStamp++;
                HeldBooks.RemoveAll(held => held.CompanyId == companyId && held.Year == year);
                HeldCores.RemoveAll(core => core.CompanyId == companyId && core.Year == year);
            }
            BudgetReportEngine.Forget(companyId, year);
            MainGroupRevenueEngine.Forget(companyId, year);
            MonthlyIncomeStatementEngine.Forget(companyId, year);
            BudgetCoverService.Forget(companyId, year);
        }

        /// <summary>
        /// Bütçe Detay ana grup iskeleti. expenseProjects doluysa yalnız gider o projelere iner.
        /// Gelir, tonaj ve kur şirket toplamıdır.
        /// </summary>
        public static List<BudgetReportResultRow> ReportRows(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects)
        {
            return ReportRows(companyId, year, actualReady, expenseProjects, ShapeGroup, false);
        }

        /// <summary>
        /// Aylık karşılaştırma. shape, ana grup, masraf yeri veya muhasebe hesabıdır.
        /// Satırda bütçe grup kodu MainGroupCode alanındadır.
        /// </summary>
        public static List<BudgetReportResultRow> ReportRows(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, string shape)
        {
            return ReportRows(companyId, year, actualReady, expenseProjects, shape, true);
        }

        static List<BudgetReportResultRow> ReportRows(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, string shape, bool compare)
        {
            return Finish(Load(companyId, year, actualReady, expenseProjects), shape, compare);
        }

        /// <summary>
        /// Seçilen kapanışın fiili satırlarından rapor iskeleti. ActualMonths kapanış fiilisidir.
        /// Canlı kümenin önbelleğine yazılmaz.
        /// </summary>
        public static List<BudgetReportResultRow> CloseActualRows(int companyId, int year, long closeId)
        {
            return Finish(LoadClose(companyId, year, closeId), ShapeGroup, false);
        }

        static List<BudgetReportResultRow> Finish(Book book, string shape, bool compare)
        {
            List<Line> lines = BuildLines(book, NormalizeShape(shape));
            ApplyFormulas(lines);
            lines = lines.Where(line => !IsHiddenDetail(line)).ToList();
            int[] window = All();
            LineMath math = new LineMath(lines);
            List<BudgetReportResultRow> rows = new List<BudgetReportResultRow>();
            int no = 1;
            foreach (Line line in lines)
                rows.Add(compare ? ToCompareRow(line, no++, lines, window, math) : ToCoverRow(line, no++, lines, window, math));
            return rows;
        }

        /// <summary>Bütçe iskeleti canlı fişten, fiili taraf seçilen kapanış kopyasından okunur.</summary>
        static Book LoadClose(int companyId, int year, long closeId)
        {
            Book created = new Book { Year = year, ActualReady = true };
            if (companyId <= 0 || year <= 0 || closeId <= 0)
                return created;
            ReadCards(created, companyId);
            ReadTonaj(created, companyId, year, false);
            ReadKur(created, companyId, year, false);
            ReadIncome(created, companyId, year, false);
            ReadTonaj(created, companyId, year, true, closeId);
            ReadKur(created, companyId, year, true, closeId);
            ReadIncome(created, companyId, year, true, closeId);
            ReadExpense(created, companyId, year, false, null, false);
            ReadExpense(created, companyId, year, true, null, false, closeId);
            return created;
        }

        public static string[] ExpenseProjectCodes(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return new string[0];
            DataTable table = BudgetDb.Query("DetailProjects", @"
SELECT DISTINCT Code FROM (
    SELECT LTRIM(RTRIM(ISNULL(p.ProjectCode, N''))) AS Code
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
    WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
    UNION
    SELECT LTRIM(RTRIM(ISNULL(i.ProjectCode, N'')))
    FROM Erp_BudgetActualItem i WITH (NOLOCK)
    INNER JOIN Erp_BudgetActual h WITH (NOLOCK) ON h.RecId = i.BudgetActualId
    WHERE h.CompanyId = @C AND h.FiscalYear = @Y AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
      AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
) x WHERE Code <> N''", BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.GLAccountBudgetType));
            List<string> codes = new List<string>();
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (code.Length > 0)
                    codes.Add(code);
            }
            return codes.ToArray();
        }

        static Book Load(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, bool signedGc = false)
        {
            if (companyId <= 0 || year <= 0)
                return new Book { Year = year, ActualReady = actualReady };
            string projects = ProjectKey(expenseProjects);
            int stamp;
            lock (BookGate)
            {
                Book hit = FindBook(companyId, year, actualReady, projects, signedGc);
                if (hit != null)
                    return hit;
                stamp = BookStamp;
            }
            Book created = Assemble(companyId, year, actualReady, expenseProjects, projects, stamp, signedGc);
            lock (BookGate)
            {
                if (stamp != BookStamp)
                    return created;
                Book hit = FindBook(companyId, year, actualReady, projects, signedGc);
                if (hit != null)
                    return hit;
                Hold(companyId, year, actualReady, projects, signedGc, created);
                return created;
            }
        }

        static Book Assemble(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, string projects, int stamp, bool signedGc)
        {
            Book budgetSeed = null;
            Book coreSeed = null;
            bool budgetCore = false;
            lock (BookGate)
            {
                if (actualReady)
                {
                    Book budget = FindBook(companyId, year, false, projects, false);
                    if (budget != null)
                        budgetSeed = CopyBook(budget);
                }
                if (budgetSeed == null)
                {
                    Book core = FindCore(companyId, year, actualReady, signedGc);
                    if (core != null)
                        coreSeed = CopyBook(core);
                    else if (actualReady)
                    {
                        Book prior = FindCore(companyId, year, false, false);
                        if (prior != null)
                        {
                            coreSeed = CopyBook(prior);
                            budgetCore = true;
                        }
                    }
                }
            }
            if (budgetSeed != null)
            {
                budgetSeed.ActualReady = true;
                ReadActual(budgetSeed, companyId, year, expenseProjects, signedGc);
                StoreCore(companyId, year, true, budgetSeed, stamp, signedGc);
                return budgetSeed;
            }
            if (coreSeed != null && !budgetCore)
            {
                ReadExpense(coreSeed, companyId, year, false, expenseProjects, false);
                if (actualReady)
                    ReadExpense(coreSeed, companyId, year, true, expenseProjects, signedGc);
                return coreSeed;
            }
            if (coreSeed != null)
            {
                coreSeed.ActualReady = true;
                ReadTonaj(coreSeed, companyId, year, true);
                ReadKur(coreSeed, companyId, year, true);
                ReadIncome(coreSeed, companyId, year, true, 0, signedGc);
                StoreCore(companyId, year, true, coreSeed, stamp, signedGc);
                ReadExpense(coreSeed, companyId, year, false, expenseProjects, false);
                if (actualReady)
                    ReadExpense(coreSeed, companyId, year, true, expenseProjects, signedGc);
                return coreSeed;
            }
            Book created = new Book { Year = year, ActualReady = actualReady };
            ReadCards(created, companyId);
            ReadTonaj(created, companyId, year, false);
            ReadKur(created, companyId, year, false);
            ReadIncome(created, companyId, year, false);
            if (actualReady)
            {
                ReadTonaj(created, companyId, year, true);
                ReadKur(created, companyId, year, true);
                ReadIncome(created, companyId, year, true, 0, signedGc);
            }
            StoreCore(companyId, year, actualReady, created, stamp, signedGc);
            ReadExpense(created, companyId, year, false, expenseProjects, false);
            if (actualReady)
                ReadExpense(created, companyId, year, true, expenseProjects, signedGc);
            return created;
        }

        static void ReadActual(Book book, int companyId, int year, IReadOnlyCollection<string> expenseProjects, bool signedGc)
        {
            ReadTonaj(book, companyId, year, true);
            ReadKur(book, companyId, year, true);
            ReadIncome(book, companyId, year, true, 0, signedGc);
            ReadExpense(book, companyId, year, true, expenseProjects, signedGc);
        }

        static Book FindBook(int companyId, int year, bool actualReady, string projects, bool signedGc)
        {
            foreach (HeldBook held in HeldBooks)
            {
                if (held.CompanyId == companyId && held.Year == year && held.ActualReady == actualReady && held.Projects == projects
                    && (!actualReady || held.SignedGc == signedGc))
                    return held.Book;
            }
            return null;
        }

        static void Hold(int companyId, int year, bool actualReady, string projects, bool signedGc, Book book)
        {
            if (FindBook(companyId, year, actualReady, projects, signedGc) != null)
                return;
            HeldBooks.Add(new HeldBook
            {
                CompanyId = companyId,
                Year = year,
                ActualReady = actualReady,
                SignedGc = signedGc,
                Projects = projects,
                Book = book
            });
            while (HeldBooks.Count > BookCap)
            {
                int index = 0;
                while (index < HeldBooks.Count && HeldBooks[index].Book == book)
                    index++;
                if (index >= HeldBooks.Count)
                    break;
                HeldBooks.RemoveAt(index);
            }
        }

        static Book FindCore(int companyId, int year, bool actualReady, bool signed)
        {
            foreach (CompanyCore core in HeldCores)
            {
                if (core.CompanyId == companyId && core.Year == year && core.ActualReady == actualReady
                    && (!actualReady || core.Signed == signed))
                    return core.Core;
            }
            return null;
        }

        static void StoreCore(int companyId, int year, bool actualReady, Book source, int stamp, bool signed)
        {
            Book copy = CopyBook(source);
            copy.Expense = new List<Fact>();
            lock (BookGate)
            {
                if (stamp != BookStamp || FindCore(companyId, year, actualReady, signed) != null)
                    return;
                HeldCores.Add(new CompanyCore
                {
                    CompanyId = companyId,
                    Year = year,
                    ActualReady = actualReady,
                    Signed = actualReady && signed,
                    Core = copy
                });
                while (HeldCores.Count > BookCap)
                    HeldCores.RemoveAt(0);
            }
        }

        static string ProjectKey(IReadOnlyCollection<string> projects)
        {
            if (projects == null)
                return "*";
            List<string> codes = new List<string>();
            foreach (string project in projects)
            {
                string code = (project ?? "").Trim();
                if (code.Length > 0)
                    codes.Add(code);
            }
            codes.Sort(StringComparer.OrdinalIgnoreCase);
            return codes.Count == 0 ? "-" : string.Join("|", codes);
        }

        static Book CopyBook(Book source)
        {
            Book copy = new Book { Year = source.Year, ActualReady = source.ActualReady };
            copy.TonajBudget = (decimal[])source.TonajBudget.Clone();
            copy.TonajActual = (decimal[])source.TonajActual.Clone();
            copy.KurBudget = (decimal[])source.KurBudget.Clone();
            copy.KurActual = (decimal[])source.KurActual.Clone();
            foreach (Card card in source.Cards)
            {
                copy.Cards.Add(new Card
                {
                    Code = card.Code,
                    Name = card.Name,
                    ExpenseOrder = card.ExpenseOrder
                });
            }
            copy.Income = CopyFacts(source.Income);
            copy.Expense = CopyFacts(source.Expense);
            copy.Contra = CopyFacts(source.Contra);
            copy.GdBudget = CopyBags(source.GdBudget);
            copy.GdActual = CopyBags(source.GdActual);
            foreach (KeyValuePair<string, string> pair in source.GdName)
                copy.GdName[pair.Key] = pair.Value;
            return copy;
        }

        static List<Fact> CopyFacts(List<Fact> source)
        {
            List<Fact> copy = new List<Fact>();
            foreach (Fact fact in source)
            {
                copy.Add(new Fact
                {
                    Group = fact.Group,
                    GroupName = fact.GroupName,
                    Account = fact.Account,
                    AccountName = fact.AccountName,
                    Cost = fact.Cost,
                    CostName = fact.CostName,
                    Order = fact.Order,
                    Budget = (decimal[])fact.Budget.Clone(),
                    Actual = (decimal[])fact.Actual.Clone()
                });
            }
            return copy;
        }

        static Dictionary<string, decimal[]> CopyBags(Dictionary<string, decimal[]> source)
        {
            Dictionary<string, decimal[]> copy = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, decimal[]> pair in source)
                copy[pair.Key] = (decimal[])pair.Value.Clone();
            return copy;
        }

        public static DataTable FormulaPreview(int companyId, int year, List<BudgetReportFormulas.Spec> specs, out string note)
        {
            note = "";
            DataTable table = new DataTable();
            table.Columns.Add("Sira");
            table.Columns.Add("Kod");
            table.Columns.Add("Kalem");
            table.Columns.Add("Formul");
            table.Columns.Add("Butce");
            table.Columns.Add("Fiili");
            if (companyId <= 0 || year <= 0 || specs == null || specs.Count == 0)
            {
                note = "Önizlenecek formül yok.";
                return table;
            }
            bool actual = ActualSnapshot.HasData(companyId, year);
            if (!actual)
                note = year.ToString(CultureInfo.InvariantCulture) + " fiili kümesi yok. Fiili sütunu sıfırdır.";
            Book book = Load(companyId, year, actual);
            List<Line> lines = BuildLines(book, ShapeGroup);
            List<BudgetReportFormulas.Slot> slots = new List<BudgetReportFormulas.Slot>();
            foreach (Line line in lines)
            {
                slots.Add(new BudgetReportFormulas.Slot
                {
                    LineCode = line.LineCode,
                    Code = FormulaToken(line),
                    Kind = line.Kind,
                    Format = line.Format,
                    Budget = line.Budget,
                    Actual = line.Actual
                });
            }
            List<BudgetReportFormulas.Outcome> outcomes = BudgetReportFormulas.Apply(slots, specs);
            Dictionary<string, BudgetReportFormulas.Outcome> byCode = new Dictionary<string, BudgetReportFormulas.Outcome>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportFormulas.Outcome outcome in outcomes)
                byCode[outcome.Code] = outcome;
            int no = 1;
            foreach (BudgetReportFormulas.Spec spec in specs)
            {
                BudgetReportFormulas.Outcome outcome;
                byCode.TryGetValue(spec.Code, out outcome);
                DataRow row = table.NewRow();
                row["Sira"] = no.ToString(CultureInfo.InvariantCulture);
                row["Kod"] = spec.Code;
                row["Kalem"] = spec.Name.Length == 0 ? spec.LineCode : spec.Name;
                row["Formul"] = spec.Formula;
                bool percent = spec.Code.Equals("EBORAN", StringComparison.OrdinalIgnoreCase)
                    || spec.LineCode.Equals("EBITDA_PCT", StringComparison.OrdinalIgnoreCase);
                string pattern = percent ? "#,##0.00'%'" : "N2";
                row["Butce"] = (outcome == null ? 0m : outcome.Budget).ToString(pattern, BudgetManagementConsts.Turkish);
                row["Fiili"] = (outcome == null ? 0m : outcome.Actual).ToString(pattern, BudgetManagementConsts.Turkish);
                table.Rows.Add(row);
                no++;
            }
            if (note.Length == 0)
                note = year.ToString(CultureInfo.InvariantCulture) + " yıl toplamı. Bütçe ve fiili aynı formülle hesaplandı.";
            return table;
        }

        public static Page Present(Book book, Options options)
        {
            if (book == null)
                book = new Book();
            if (options == null)
                options = new Options();
            string shape = NormalizeShape(options.Shape);
            int[] columns = ColumnMonths(options);
            int[] window = WindowMonths(options);
            Page page = new Page();
            if (options.Period == "Dönemsel" && window.Length == 0)
            {
                page.Grid = new DataTable("BudgetDetail");
                page.Status = "Ay seçilmedi.";
                return page;
            }

            List<Line> lines = BuildLines(book, shape);
            ApplyFormulas(lines);
            if (options.HideZero)
                lines = lines.Where(line => !IsHiddenDetail(line)).ToList();
            page.Calculation = Calculation(lines);
            page.Columns = ColumnsOf(shape, options, columns);
            page.Grid = Grid(lines, page.Columns, options, columns, window);
            string actualNote = book.ActualReady ? "" : " Onaylı fiili küme yok. Gelir ve gider fiili sıfır.";
            page.Status = book.Year + " " + shape + " · " + options.ValueMode + " · " + options.Period
                + " · " + lines.Count.ToString(CultureInfo.InvariantCulture) + " satır." + actualNote;
            return page;
        }

        static List<Line> BuildLines(Book book, string shape)
        {
            bool ana = shape == ShapeGroup;
            bool hesap = shape == ShapeAccount;
            List<Line> rows = new List<Line>();
            rows.Add(TonajLine(book, ana));
            rows.Add(KurLine(book, ana));
            rows.Add(Header("GELIR_HDR", "GELİRLER"));
            WriteIncome(rows, book, !hesap);
            rows.Add(Money("GELIR_TOP", "GGTOP", "GELİRLER TOPLAMI", SumIncome(book, false), SumIncome(book, true)));
            rows.Add(Formula("BRUT_KG", "GGKG", "Brüt Gelir Kg", "PerKg"));
            rows.Add(Formula("SATIS_KG", "SFKG", "Satış Fiyat Kg", "PerKg"));
            rows.Add(Formula("NET_KG", "NETKG", "Net Gelir Kg", "PerKg"));
            rows.Add(Formula("FX_GELIR", "DVKG", "Döviz Gelir", "Fx"));
            rows.Add(Header("GIDER_HDR", "GİDERLER"));
            WriteGd(rows, book, ana);
            WriteContra(rows, book);
            rows.Add(Formula("GIDER_TOP", "GDTOP", "GD-GİDERLER TOPLAMI", "Money"));
            WriteGc(rows, book, shape, ana);
            rows.Add(Formula("GIDER_TOP_ALT", "GÇTOP", "GİDERLER TOPLAMI", "Money"));
            rows.Add(Formula("GIDER_KG", "GÇKG", "Kg başına genel maliyet", "PerKg"));
            rows.Add(Formula("AMORT_HARIC_KG", "AHKG", "Amortisman hariç kg", "PerKg"));
            rows.Add(Formula("EBITDA_KG", "EBKG", "E Bitda Kg", "PerKg"));
            rows.Add(Formula("FX_GIDER_KG", "DGKG", "Döviz Gider/Kg Başına", "Fx"));
            rows.Add(Formula("KAR", "KAR", "Kar", "Money"));
            rows.Add(Formula("KAR_AMORT", "AHKAR", "Amortisman Hariç Kar-Zarar", "Money"));
            rows.Add(Formula("EBITDA", "EBITDA", "E Bitda", "Money"));
            rows.Add(Formula("EBITDA_EUR", "EBDVZ", "E Bitda Döviz", "Fx"));
            rows.Add(Formula("EBITDA_PCT", "EBORAN", "E Bitda Oran", "Percent"));
            foreach (Line line in rows)
                line.Label = TitleLabel(line.Label);
            return rows;
        }

        static string TitleLabel(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return text ?? "";
            CultureInfo turkish = CultureInfo.GetCultureInfo("tr-TR");
            string lower = text.Trim().ToLower(turkish);
            StringBuilder built = new StringBuilder(lower.Length);
            bool word = true;
            foreach (char character in lower)
            {
                if (char.IsLetter(character))
                {
                    built.Append(word ? char.ToUpper(character, turkish) : character);
                    word = false;
                }
                else
                {
                    built.Append(character);
                    word = true;
                }
            }
            return built.ToString();
        }

        static void WriteIncome(List<Line> rows, Book book, bool collapse)
        {
            List<Fact> facts = book.Income
                .Where(fact => IsGlOrGd(fact.Group))
                .OrderBy(fact => IncomeKey(fact.Group), StringComparer.Ordinal)
                .ThenBy(fact => BudgetCdTypeRules.Digits(fact.Account), StringComparer.Ordinal)
                .ToList();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> keys = new List<string>();
            foreach (Fact fact in facts)
            {
                if (seen.Add(fact.Group))
                    keys.Add(fact.Group);
            }
            foreach (Card card in book.Cards)
            {
                if (!card.Code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seen.Add(card.Code))
                    keys.Add(card.Code);
            }
            keys.Sort((left, right) => string.Compare(IncomeKey(left), IncomeKey(right), StringComparison.Ordinal));
            foreach (string key in keys)
            {
                List<Fact> members = facts.Where(fact => fact.Group.Equals(key, StringComparison.OrdinalIgnoreCase)).ToList();
                string name = GroupTitle(key, members, book);
                bool any = members.Any(fact => HasAmount(fact.Budget) || HasAmount(fact.Actual));
                bool groupRow = collapse || members.Count != 1 || !any;
                if (groupRow)
                {
                    decimal[] budget = new decimal[13];
                    decimal[] actual = new decimal[13];
                    foreach (Fact fact in members)
                    {
                        Add(budget, fact.Budget);
                        Add(actual, fact.Actual);
                    }
                    rows.Add(GroupLine(members.Count == 0 ? "I:G:" + key : "I:T:" + key, "", key, name, budget, actual));
                }
                if (collapse || members.Count == 0 || (members.Count == 1 && !any))
                    continue;
                foreach (Fact fact in members)
                    rows.Add(AccountIncome(fact));
            }
        }

        static void WriteGd(List<Line> rows, Book book, bool ana)
        {
            HashSet<string> codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Card card in book.Cards)
            {
                if (card.Code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                    codes.Add(Norm(card.Code));
            }
            foreach (string code in book.GdBudget.Keys)
                codes.Add(Norm(code));
            foreach (string code in book.GdActual.Keys)
                codes.Add(Norm(code));
            List<string> ordered = codes.Where(code => code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)).ToList();
            ordered.Sort((left, right) => string.Compare(NumberKey(left), NumberKey(right), StringComparison.Ordinal));
            foreach (string code in ordered)
            {
                string name = "";
                book.GdName.TryGetValue(code, out name);
                if (string.IsNullOrEmpty(name))
                    name = CardName(book, code);
                if (string.IsNullOrEmpty(name))
                    name = code;
                decimal[] budget = Bag(book.GdBudget, code);
                decimal[] actual = Bag(book.GdActual, code);
                string marker = ana ? "" : code;
                string shown = ana ? code : "";
                rows.Add(GroupLine("GD:" + code, marker, shown, name, budget, actual));
            }
        }

        static void WriteContra(List<Line> rows, Book book)
        {
            foreach (Fact fact in book.Contra.OrderBy(item => BudgetCdTypeRules.Digits(item.Account), StringComparer.Ordinal))
            {
                Line line = new Line
                {
                    LineCode = "IADE:" + BudgetCdTypeRules.Digits(fact.Account),
                    Marker = "GELİR",
                    Code = fact.Account,
                    Label = fact.AccountName.Length == 0 ? fact.Account : fact.AccountName,
                    Account = fact.Account,
                    Kind = "Detail",
                    Format = "Money"
                };
                CopyMonths(line, fact.Budget, fact.Actual);
                rows.Add(line);
            }
        }

        static void WriteGc(List<Line> rows, Book book, string shape, bool ana)
        {
            List<string> groups = GcGroups(book);
            foreach (string code in groups)
            {
                List<Fact> members = book.Expense
                    .Where(fact => fact.Group.Equals(code, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                foreach (Fact fact in members)
                {
                    Add(budget, fact.Budget);
                    Add(actual, fact.Actual);
                }
                string name = CardName(book, code);
                if (name.Length == 0 && members.Count > 0)
                    name = members[0].GroupName;
                if (name.Length == 0)
                    name = code;
                string marker = ana ? "" : code;
                string shown = ana ? code : "";
                rows.Add(GroupLine("G:" + code, marker, shown, name, budget, actual));
                if (shape == ShapeCost)
                    WriteCosts(rows, members);
                else if (shape == ShapeAccount)
                    WriteAccounts(rows, members);
            }
        }

        static void WriteCosts(List<Line> rows, List<Fact> members)
        {
            foreach (IGrouping<string, Fact> group in members
                .GroupBy(fact => fact.Cost ?? "", StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Min(fact => fact.Order))
                .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                Fact sample = group.OrderBy(fact => fact.Order).First();
                decimal[] budget = new decimal[13];
                decimal[] actual = new decimal[13];
                foreach (Fact fact in group)
                {
                    Add(budget, fact.Budget);
                    Add(actual, fact.Actual);
                }
                string code = sample.Cost ?? "";
                Line line = new Line
                {
                    LineCode = "C:" + sample.Group + "|" + code,
                    Marker = "MASRAFYERİ",
                    Code = code,
                    Label = sample.CostName.Length == 0 ? code : sample.CostName,
                    Kind = "Masraf",
                    Format = "Money"
                };
                CopyMonths(line, budget, actual);
                rows.Add(line);
            }
        }

        static void WriteAccounts(List<Line> rows, List<Fact> members)
        {
            foreach (Fact fact in members
                .Where(fact => !BudgetCdTypeRules.Digits(fact.Account).StartsWith("780", StringComparison.Ordinal))
                .OrderBy(fact => BudgetCdTypeRules.Digits(fact.Cost), StringComparer.Ordinal)
                .ThenBy(fact => fact.Cost, StringComparer.OrdinalIgnoreCase)
                .ThenBy(fact => BudgetCdTypeRules.Digits(fact.Account), StringComparer.Ordinal)
                .ThenBy(fact => fact.Account, StringComparer.OrdinalIgnoreCase))
            {
                Line line = new Line
                {
                    LineCode = "D:" + fact.Group + "|" + fact.Cost + "|" + BudgetCdTypeRules.Digits(fact.Account),
                    Marker = "MASRAFYERİ",
                    Code = fact.Cost,
                    Label = fact.AccountName.Length == 0 ? fact.Account : fact.AccountName,
                    Account = fact.Account,
                    Kind = "Hesap",
                    Format = "Money"
                };
                CopyMonths(line, fact.Budget, fact.Actual);
                rows.Add(line);
            }
        }

        static void ApplyFormulas(List<Line> rows)
        {
            List<BudgetReportFormulas.Spec> specs = BudgetReportFormulas.Load(BudgetDb.CompanyId);
            if (specs != null && specs.Count > 0)
            {
                List<BudgetReportFormulas.Slot> slots = new List<BudgetReportFormulas.Slot>();
                foreach (Line line in rows)
                {
                    slots.Add(new BudgetReportFormulas.Slot
                    {
                        LineCode = line.LineCode,
                        Code = FormulaToken(line),
                        Kind = line.Kind,
                        Format = line.Format,
                        Budget = line.Budget,
                        Actual = line.Actual
                    });
                }
                BudgetReportFormulas.Apply(slots, specs);
                return;
            }
            ApplyBuiltIn(rows);
        }

        static string FormulaToken(Line line)
        {
            if (line == null)
                return "";
            string fromLine = TokenFromLine(line.LineCode);
            if (fromLine.Length > 0)
                return fromLine;
            if (!string.IsNullOrEmpty(line.Code))
                return line.Code;
            string marker = GroupOfCode(line.Marker);
            if (marker.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || marker.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || marker.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return marker;
            return "";
        }

        static string TokenFromLine(string lineCode)
        {
            if (string.IsNullOrEmpty(lineCode))
                return "";
            string raw = null;
            if (lineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                raw = lineCode.Substring(3);
            else if (lineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                raw = lineCode.Substring(2);
            else if (lineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase))
                raw = lineCode.Substring(4);
            if (string.IsNullOrEmpty(raw))
                return "";
            string group = GroupOfCode(raw);
            return group.Length > 0 ? group : raw;
        }

        static void ApplyBuiltIn(List<Line> rows)
        {
            decimal[] gelir = MonthsOf(Find(rows, "GELIR_TOP"), false);
            decimal[] gelirA = MonthsOf(Find(rows, "GELIR_TOP"), true);
            decimal[] gd = SumGroups(rows, true);
            decimal[] gdA = SumGroups(rows, true, true);
            decimal[] gc = SumGroups(rows, false);
            decimal[] gcA = SumGroups(rows, false, true);
            Set(rows, "GIDER_TOP", gd, gdA);
            Set(rows, "GIDER_TOP_ALT", gc, gcA);
            decimal[] amort = Read(rows, BudgetManagementConsts.AmortizationGroupCode, false);
            decimal[] amortA = Read(rows, BudgetManagementConsts.AmortizationGroupCode, true);
            decimal[] gd01 = Read(rows, BudgetManagementConsts.GroupGd01, false);
            decimal[] gd01A = Read(rows, BudgetManagementConsts.GroupGd01, true);
            decimal[] gd02 = Read(rows, BudgetManagementConsts.GroupGd02, false);
            decimal[] gd02A = Read(rows, BudgetManagementConsts.GroupGd02, true);
            decimal[] gd03 = Read(rows, BudgetManagementConsts.GroupGd03, false);
            decimal[] gd03A = Read(rows, BudgetManagementConsts.GroupGd03, true);
            decimal[] gc33 = Read(rows, BudgetManagementConsts.FinanceGroupCode, false);
            decimal[] gc33A = Read(rows, BudgetManagementConsts.FinanceGroupCode, true);
            decimal[] gc34 = Read(rows, BudgetManagementConsts.ForexDiffGroupCode, false);
            decimal[] gc34A = Read(rows, BudgetManagementConsts.ForexDiffGroupCode, true);
            decimal[] gd09 = Read(rows, BudgetManagementConsts.GroupGd09, false);
            decimal[] gd09A = Read(rows, BudgetManagementConsts.GroupGd09, true);
            decimal[] gl13 = Read(rows, BudgetManagementConsts.GroupGl13, false);
            decimal[] gl13A = Read(rows, BudgetManagementConsts.GroupGl13, true);
            decimal[] kg = MonthsOf(Find(rows, "TONAJ"), false);
            decimal[] kgA = MonthsOf(Find(rows, "TONAJ"), true);
            decimal[] kur = MonthsOf(Find(rows, "KUR"), false);
            decimal[] kurA = MonthsOf(Find(rows, "KUR"), true);
            decimal[] satis = new decimal[13];
            decimal[] satisA = new decimal[13];
            decimal[] net = new decimal[13];
            decimal[] netA = new decimal[13];
            decimal[] kar = new decimal[13];
            decimal[] karA = new decimal[13];
            decimal[] ahkar = new decimal[13];
            decimal[] ahkarA = new decimal[13];
            decimal[] ebitda = new decimal[13];
            decimal[] ebitdaA = new decimal[13];
            for (int month = 1; month <= 12; month++)
            {
                satis[month] = gelir[month] - gl13[month];
                satisA[month] = gelirA[month] - gl13A[month];
                net[month] = satis[month] - gd01[month] - gd02[month];
                netA[month] = satisA[month] - gd01A[month] - gd02A[month];
                kar[month] = gelir[month] - gc[month];
                karA[month] = gelirA[month] - gcA[month];
                ahkar[month] = gelir[month] - (gc[month] - amort[month]);
                ahkarA[month] = gelirA[month] - (gcA[month] - amortA[month]);
                ebitda[month] = ahkar[month] + gc33[month] + gc34[month] + gd03[month] + gd09[month] - gl13[month];
                ebitdaA[month] = ahkarA[month] + gc33A[month] + gc34A[month] + gd03A[month] + gd09A[month] - gl13A[month];
            }
            Set(rows, "KAR", kar, karA);
            Set(rows, "KAR_AMORT", ahkar, ahkarA);
            Set(rows, "EBITDA", ebitda, ebitdaA);
            Set(rows, "BRUT_KG", Per(gelir, kg), Per(gelirA, kgA));
            Set(rows, "SATIS_KG", Per(satis, kg), Per(satisA, kgA));
            Set(rows, "NET_KG", Per(net, kg), Per(netA, kgA));
            Set(rows, "GIDER_KG", Per(gc, kg), Per(gcA, kgA));
            decimal[] amortHaric = new decimal[13];
            decimal[] amortHaricA = new decimal[13];
            decimal[] ebitdaKg = new decimal[13];
            decimal[] ebitdaKgA = new decimal[13];
            for (int month = 1; month <= 12; month++)
            {
                amortHaric[month] = gc[month] - amort[month];
                amortHaricA[month] = gcA[month] - amortA[month];
                ebitdaKg[month] = amortHaric[month] - gc33[month];
                ebitdaKgA[month] = amortHaricA[month] - gc33A[month];
            }
            Set(rows, "AMORT_HARIC_KG", Per(amortHaric, kg), Per(amortHaricA, kgA));
            Set(rows, "EBITDA_KG", Per(ebitdaKg, kg), Per(ebitdaKgA, kgA));
            Set(rows, "FX_GIDER_KG", Per(MonthsOf(Find(rows, "EBITDA_KG"), false), kur), Per(MonthsOf(Find(rows, "EBITDA_KG"), true), kurA));
            Set(rows, "FX_GELIR", Per(MonthsOf(Find(rows, "SATIS_KG"), false), kur), Per(MonthsOf(Find(rows, "SATIS_KG"), true), kurA));
            Set(rows, "EBITDA_EUR", Per(ebitda, kur), Per(ebitdaA, kurA));
            Set(rows, "EBITDA_PCT", Percent(ebitda, gelir), Percent(ebitdaA, gelirA));
        }

        static decimal[] SumIncome(Book book, bool actual)
        {
            decimal[] total = new decimal[13];
            foreach (Fact fact in book.Income)
            {
                if (!KeepIncome(fact.Account) || !IsGlOrGd(fact.Group))
                    continue;
                Add(total, actual ? fact.Actual : fact.Budget);
            }
            return total;
        }

        static decimal[] SumGroups(List<Line> rows, bool gdOnly)
        {
            return SumGroups(rows, gdOnly, false);
        }

        static decimal[] SumGroups(List<Line> rows, bool gdOnly, bool actual)
        {
            decimal[] total = new decimal[13];
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Line line in rows)
            {
                string code = SumKey(line);
                if (code.Length == 0 || !seen.Add(code))
                    continue;
                bool gd = code.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
                bool gc = code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase);
                if (gdOnly)
                {
                    if (!gd)
                        continue;
                }
                else if (!gc && Array.IndexOf(GdInTotal, code) < 0)
                    continue;
                Add(total, actual ? line.Actual : line.Budget);
            }
            return total;
        }

        static string SumKey(Line line)
        {
            if (line == null)
                return "";
            if (line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                return Norm(line.LineCode.Substring(3));
            if (line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                return Norm(line.LineCode.Substring(2));
            return "";
        }

        static List<string> GcGroups(Book book)
        {
            HashSet<string> codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Card card in book.Cards)
            {
                string code = Norm(card.Code);
                if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                    codes.Add(code);
            }
            foreach (Fact fact in book.Expense)
                codes.Add(fact.Group);
            List<string> list = codes.ToList();
            list.Sort((left, right) =>
            {
                int order = string.Compare(NumberKey(left), NumberKey(right), StringComparison.Ordinal);
                if (order != 0)
                    return order;
                return string.Compare(Norm(left), Norm(right), StringComparison.Ordinal);
            });
            return list;
        }

        static bool IsHiddenDetail(Line line)
        {
            if (line.Skeleton || line.Kind == "Header" || line.Kind == "Total" || line.Kind == "Ratio" || line.Kind == "Result")
                return false;
            if (line.LineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                return false;
            bool detail = line.LineCode.StartsWith("I:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase);
            if (!detail)
                return false;
            return !HasAmount(line.Budget) && !HasAmount(line.Actual);
        }

        static List<CalcRow> Calculation(List<Line> rows)
        {
            List<CalcRow> list = new List<CalcRow>();
            List<string> gl = new List<string>();
            List<string> gd = new List<string>();
            List<string> gc = new List<string>();
            int no = 1;
            foreach (Line line in rows)
            {
                string code = Short(line);
                if (line.Kind == "Group")
                    Remember(code, gl, gd, gc);
                string text = FormulaText(line, gl, gd, gc);
                if (text.Length == 0 && line.Kind == "Header")
                    text = "Başlık";
                else if (text.Length == 0 && code.Length > 0)
                    text = code;
                list.Add(new CalcRow
                {
                    No = no++,
                    Code = code,
                    Label = line.Label,
                    Text = text
                });
            }
            return list;
        }

        static string FormulaText(Line line, List<string> gl, List<string> gd, List<string> gc)
        {
            string stored = BudgetReportFormulas.Text(line.LineCode);
            if (stored.Length > 0)
                return stored;
            if (line.LineCode.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase))
                return gl.Count == 0 ? "GL" : string.Join(" + ", gl);
            if (line.LineCode.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                return gd.Count == 0 ? "GD" : string.Join(" + ", gd);
            if (line.LineCode.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return ExpenseFormula(gc, gd);
            switch (line.LineCode)
            {
                case "TONAJ": return "Aylık Yıkama KG";
                case "KUR": return "KUR";
                case "BRUT_KG": return "GGTOP / Aylık Yıkama KG";
                case "SATIS_KG": return "(GGTOP − GL13) / Aylık Yıkama KG";
                case "NET_KG": return "(GGTOP − GL13 − GD01 − GD02) / Aylık Yıkama KG";
                case "FX_GELIR": return "SFKG / KUR";
                case "GIDER_KG": return "GÇTOP / Aylık Yıkama KG";
                case "AMORT_HARIC_KG": return "(GÇTOP − GÇ32) / Aylık Yıkama KG";
                case "EBITDA_KG": return "(GÇTOP − GÇ32 − GÇ33) / Aylık Yıkama KG";
                case "FX_GIDER_KG": return "EBKG / KUR";
                case "KAR": return "GGTOP − GÇTOP";
                case "KAR_AMORT": return "GGTOP-(GÇTOP-GÇ32)";
                case "EBITDA": return "AHKAR + GÇ33 + GÇ34 + GD03 + GD09 − GL13";
                case "EBITDA_EUR": return "EBITDA / KUR";
                case "EBITDA_PCT": return "EBITDA / GGTOP";
                default: return "";
            }
        }

        static string ExpenseFormula(List<string> gc, List<string> gd)
        {
            List<string> parts = new List<string>(gc);
            foreach (string code in GdInTotal)
            {
                if (gd.Any(item => item.Equals(code, StringComparison.OrdinalIgnoreCase)))
                    parts.Add(code);
            }
            if (parts.Count == 0)
                return "GÇ + GD01 + GD02 + GD03 + GD09";
            return string.Join(" + ", parts);
        }

        static string Short(Line line)
        {
            if (line.LineCode.Equals("TONAJ", StringComparison.OrdinalIgnoreCase))
                return "Aylık Yıkama KG";
            if (line.LineCode.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return "KUR";
            if (line.LineCode.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase))
                return "GGTOP";
            if (line.LineCode.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase))
                return "GDTOP";
            if (line.LineCode.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return "GÇTOP";
            string result = ResultCode(line.LineCode);
            if (result.Length > 0)
                return result;
            if (line.Kind == "Header")
                return "";
            string group = GroupOf(line);
            if (group.Length > 0 && (line.Kind == "Group" || line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase) || line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase) || line.LineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase) || line.LineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase)))
                return group;
            if (line.Account.Length > 0)
                return line.Account;
            if (line.Code.Length > 0 && GroupOfCode(line.Code).Length == 0)
                return line.Code;
            if (group.Length > 0)
                return group;
            return line.Marker ?? "";
        }

        static string ResultCode(string line)
        {
            switch (line)
            {
                case "BRUT_KG": return "GGKG";
                case "SATIS_KG": return "SFKG";
                case "NET_KG": return "NETKG";
                case "FX_GELIR": return "DVKG";
                case "GIDER_KG": return "GÇKG";
                case "AMORT_HARIC_KG": return "AHKG";
                case "EBITDA_KG": return "EBKG";
                case "FX_GIDER_KG": return "DGKG";
                case "KAR": return "KAR";
                case "KAR_AMORT": return "AHKAR";
                case "EBITDA": return "EBITDA";
                case "EBITDA_EUR": return "EBDVZ";
                case "EBITDA_PCT": return "EBORAN";
                default: return "";
            }
        }

        static string GroupOf(Line line)
        {
            string code = GroupOfCode(line.Code);
            if (code.Length > 0)
                return code;
            code = GroupOfCode(line.Marker);
            if (code.Length > 0)
                return code;
            int cut = line.LineCode.LastIndexOf(':');
            if (cut >= 0 && cut < line.LineCode.Length - 1)
                return GroupOfCode(line.LineCode.Substring(cut + 1));
            return "";
        }

        static void Remember(string code, List<string> gl, List<string> gd, List<string> gc)
        {
            if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                Once(gl, code);
            else if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                Once(gd, code);
            else if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                Once(gc, code);
        }

        static void Once(List<string> list, string code)
        {
            if (list.Any(item => item.Equals(code, StringComparison.OrdinalIgnoreCase)))
                return;
            list.Add(code);
        }

        static List<Column> ColumnsOf(string shape, Options options, int[] columns)
        {
            List<Column> list = new List<Column>();
            if (shape != ShapeGroup)
                list.Add(new Column { Field = "Marker", Caption = "Satır", Width = 120, Frozen = true });
            list.Add(new Column { Field = "Code", Caption = "Kod", Width = 120, Frozen = true });
            list.Add(new Column { Field = "Name", Caption = "Kalem", Width = 240, Frozen = true });
            if (shape == ShapeAccount)
                list.Add(new Column { Field = "Account", Caption = "Hesap", Width = 120, Frozen = true });
            bool both = options.ValueMode == ViewBoth;
            string side = options.ValueMode == ViewBudget ? "Bütçe" : "Fiili";
            if (columns.Length == 0)
            {
                AddValueColumns(list, "Total", "Toplam", both, side);
                return list;
            }
            foreach (int month in columns)
            {
                string name = MonthNames[month];
                if (both)
                    AddValueColumns(list, "M" + month.ToString(CultureInfo.InvariantCulture), name, true, side);
                else
                    list.Add(new Column
                    {
                        Field = "M" + month.ToString(CultureInfo.InvariantCulture),
                        Caption = name + "\n" + side,
                        Width = 110,
                        Amount = true
                    });
            }
            AddValueColumns(list, "Total", "Toplam", both, side);
            return list;
        }

        static void AddValueColumns(List<Column> list, string field, string caption, bool both, string side)
        {
            if (!both)
            {
                list.Add(new Column { Field = field, Caption = caption + "\n" + side, Width = 120, Amount = true });
                return;
            }
            string suffix = field == "Total" ? "" : field.Substring(1);
            string budgetField = field == "Total" ? "Total" : "M" + suffix;
            string actualField = field == "Total" ? "ActualTotal" : "A" + suffix;
            string diffField = field == "Total" ? "DiffTotal" : "D" + suffix;
            string rateField = field == "Total" ? "SapmaPct" : "S" + suffix + "Pct";
            list.Add(new Column { Field = budgetField, Caption = caption + "\nBütçe", Width = 120, Amount = true });
            list.Add(new Column { Field = actualField, Caption = caption + "\nFiili", Width = 120, Amount = true });
            list.Add(new Column { Field = diffField, Caption = caption + "\nFark", Width = 110, Amount = true });
            list.Add(new Column { Field = rateField, Caption = caption + "\nSapma", Width = 90, Amount = true, Sapma = true });
        }

        static DataTable Grid(List<Line> lines, List<Column> columns, Options options, int[] months, int[] window)
        {
            DataTable table = new DataTable("BudgetDetail");
            foreach (Column column in columns)
            {
                Type type = column.Amount ? typeof(decimal) : typeof(string);
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field, type);
            }
            BudgetGridTone.Ensure(table);
            bool both = options.ValueMode == ViewBoth;
            bool actualSide = options.ValueMode != ViewBudget;
            LineMath math = new LineMath(lines);
            foreach (Line line in lines)
            {
                DataRow row = table.NewRow();
                if (table.Columns.Contains("Marker"))
                    row["Marker"] = line.Marker;
                if (table.Columns.Contains("Code"))
                    row["Code"] = line.Code.Length > 0 ? line.Code : Short(line);
                if (table.Columns.Contains("Name"))
                    row["Name"] = line.Label;
                if (table.Columns.Contains("Account"))
                    row["Account"] = line.Account;
                if (line.Kind != "Header")
                {
                    foreach (int month in months)
                        WriteMonth(row, line, lines, month, both, actualSide, math);
                    WriteTotal(row, line, lines, window, both, actualSide, math);
                }
                string tone = ReportSectionPaint.Classify(line.LineCode, line.Kind, line.Label, line.Format);
                if (string.IsNullOrEmpty(tone))
                    tone = HasAmount(line.Budget) || HasAmount(line.Actual) ? BudgetGridTone.Detail : BudgetGridTone.Empty;
                BudgetGridTone.Paint(row, tone, FormatOf(line.Format));
                table.Rows.Add(row);
            }
            return table;
        }

        static void WriteMonth(DataRow row, Line line, List<Line> lines, int month, bool both, bool actualSide, LineMath math)
        {
            int[] one = { month };
            if (!both)
            {
                row["M" + month.ToString(CultureInfo.InvariantCulture)] = Cell(lines, line, one, actualSide, math);
                return;
            }
            string suffix = month.ToString(CultureInfo.InvariantCulture);
            decimal budget = Cell(lines, line, one, false, math);
            decimal actual = Cell(lines, line, one, true, math);
            row["M" + suffix] = budget;
            row["A" + suffix] = actual;
            row["D" + suffix] = actual - budget;
            if (budget == 0m)
                row["S" + suffix + "Pct"] = DBNull.Value;
            else
                row["S" + suffix + "Pct"] = (actual - budget) / budget * 100m;
        }

        static void WriteTotal(DataRow row, Line line, List<Line> lines, int[] window, bool both, bool actualSide, LineMath math)
        {
            if (!both)
            {
                row["Total"] = Cell(lines, line, window, actualSide, math);
                return;
            }
            decimal budget = Cell(lines, line, window, false, math);
            decimal actual = Cell(lines, line, window, true, math);
            row["Total"] = budget;
            row["ActualTotal"] = actual;
            row["DiffTotal"] = actual - budget;
            if (budget == 0m)
                row["SapmaPct"] = DBNull.Value;
            else
                row["SapmaPct"] = (actual - budget) / budget * 100m;
        }

        sealed class LineMath
        {
            public readonly Dictionary<string, Line> ByCode;
            public readonly List<BudgetReportFormulas.Slot> Slots;

            public LineMath(List<Line> lines)
            {
                ByCode = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
                Slots = new List<BudgetReportFormulas.Slot>();
                if (lines == null)
                    return;
                foreach (Line item in lines)
                {
                    if (!string.IsNullOrEmpty(item.LineCode) && !ByCode.ContainsKey(item.LineCode))
                        ByCode[item.LineCode] = item;
                    Slots.Add(new BudgetReportFormulas.Slot
                    {
                        LineCode = item.LineCode,
                        Code = FormulaToken(item),
                        Kind = item.Kind,
                        Format = item.Format,
                        Budget = item.Budget,
                        Actual = item.Actual
                    });
                }
            }

            public Line Find(string lineCode)
            {
                if (string.IsNullOrEmpty(lineCode))
                    return null;
                Line line;
                return ByCode.TryGetValue(lineCode, out line) ? line : null;
            }
        }

        static decimal Cell(List<Line> lines, Line line, int[] window, bool actual, LineMath math)
        {
            if (BudgetReportFormulas.Text(line.LineCode).Length > 0)
            {
                if (window != null && window.Length == 1)
                {
                    decimal[] source = actual ? line.Actual : line.Budget;
                    int month = window[0];
                    if (source != null && month >= 1 && month < source.Length)
                        return source[month];
                }
                decimal year;
                if (math != null && BudgetReportFormulas.TryYear(math.Slots, line.LineCode, window, actual, out year))
                    return year;
            }
            switch (line.LineCode)
            {
                case "KUR":
                    return Average(line, window, actual);
                case "BRUT_KG":
                    return Div(Sum(math.Find("GELIR_TOP"), window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "SATIS_KG":
                    return Div(Sum(math.Find("GELIR_TOP"), window, actual) - SumCode(lines, BudgetManagementConsts.GroupGl13, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "NET_KG":
                    return Div(Sum(math.Find("GELIR_TOP"), window, actual) - SumCode(lines, BudgetManagementConsts.GroupGl13, window, actual) - SumCode(lines, BudgetManagementConsts.GroupGd01, window, actual) - SumCode(lines, BudgetManagementConsts.GroupGd02, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "FX_GELIR":
                    return Div(Cell(lines, math.Find("SATIS_KG") ?? line, window, actual, math), Average(math.Find("KUR"), window, actual));
                case "GIDER_KG":
                    return Div(Sum(math.Find("GIDER_TOP_ALT"), window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "AMORT_HARIC_KG":
                    return Div(Sum(math.Find("GIDER_TOP_ALT"), window, actual) - SumCode(lines, BudgetManagementConsts.AmortizationGroupCode, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "EBITDA_KG":
                    return Div(Sum(math.Find("GIDER_TOP_ALT"), window, actual) - SumCode(lines, BudgetManagementConsts.AmortizationGroupCode, window, actual) - SumCode(lines, BudgetManagementConsts.FinanceGroupCode, window, actual), Sum(math.Find("TONAJ"), window, actual));
                case "FX_GIDER_KG":
                    return Div(Cell(lines, math.Find("EBITDA_KG") ?? line, window, actual, math), Average(math.Find("KUR"), window, actual));
                case "EBITDA_EUR":
                    return Div(Sum(math.Find("EBITDA"), window, actual), Average(math.Find("KUR"), window, actual));
                case "EBITDA_PCT":
                    if (window != null && window.Length >= 12)
                    {
                        decimal[] year = actual ? line.Actual : line.Budget;
                        if (year != null && year.Length > 0)
                            return year[0];
                    }
                    return PercentOf(Sum(math.Find("EBITDA"), window, actual), Sum(math.Find("GELIR_TOP"), window, actual));
                default:
                    return Sum(line, window, actual);
            }
        }

        static void ReadCards(Book book, int companyId)
        {
            DataTable table = BudgetDb.Query("DetailGroups", @"
SELECT ISNULL(BudgetGroupCode, N'') AS Code, ISNULL(BudgetGroupName, N'') AS Name, ISNULL(ExpenseOrderNo, 0) AS Ord
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(InUse, 1) = 1",
                BudgetDb.Args("C", companyId));
            foreach (DataRow row in table.Rows)
            {
                string code = Norm(BudgetDb.Str(row["Code"]));
                if (code.Length == 0)
                    continue;
                book.Cards.Add(new Card
                {
                    Code = code,
                    Name = BudgetDb.Str(row["Name"]).Trim(),
                    ExpenseOrder = BudgetDb.Int(row["Ord"])
                });
                if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase) && !book.GdName.ContainsKey(code))
                    book.GdName[code] = BudgetDb.Str(row["Name"]).Trim();
            }
        }

        public static decimal[] ActualTonnageMonths(int companyId, int year)
        {
            Book book = new Book();
            ReadTonaj(book, companyId, year, true);
            return book.TonajActual;
        }

        static string ActualFrom(string alias, long closeId)
        {
            if (closeId > 0)
                return "FROM Erp_BudgetActualCloseItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActualClose " + alias + " WITH (NOLOCK) ON " + alias + ".RecId = i.CloseId";
            return "FROM Erp_BudgetActualItem i WITH (NOLOCK) INNER JOIN Erp_BudgetActual " + alias + " WITH (NOLOCK) ON " + alias + ".RecId = i.BudgetActualId";
        }

        static string ActualWhere(string alias, long closeId)
        {
            if (closeId > 0)
                return alias + ".RecId = @CloseId AND " + alias + ".CompanyId = @C AND ISNULL(" + alias + ".IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0";
            return alias + ".CompanyId = @C AND " + alias + ".FiscalYear = @Y AND ISNULL(" + alias + ".IsDeleted, 0) = 0 AND ISNULL(" + alias + ".IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0";
        }

        static Dictionary<string, object> ActualArgs(int companyId, int year, int budgetType, long closeId)
        {
            Dictionary<string, object> args = BudgetDb.Args("C", companyId, "Y", year, "T", budgetType);
            if (closeId > 0)
                args["CloseId"] = closeId;
            return args;
        }

        static void ReadTonaj(Book book, int companyId, int year, bool actual, long closeId = 0)
        {
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Kg
" + ActualFrom("a", closeId) + @"
WHERE " + ActualWhere("a", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
GROUP BY i.FiscalMonth"
                : @"
SELECT l.Ay, SUM(l.Kg) AS Kg
FROM (
    SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.Quantity, 0) AS Kg, i.BudgetId,
           ISNULL(i.ServiceCardId, 0) AS ServiceCardId,
           CASE WHEN ISNULL(i.CurrentAccountId, 0) <> 0 THEN 1 ELSE 0 END AS HasAccount
    FROM Erp_BudgetItem i WITH (NOLOCK)
    INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
    WHERE b.CompanyId = @C AND b.BudgetType = @T
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
      AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
) l
LEFT JOIN (
    SELECT DISTINCT c.BudgetId, ISNULL(c.ServiceCardId, 0) AS ServiceCardId
    FROM Erp_BudgetItem c WITH (NOLOCK)
    INNER JOIN Erp_Budget hb WITH (NOLOCK) ON hb.RecId = c.BudgetId
    WHERE hb.CompanyId = @C AND hb.BudgetType = @T
      AND ISNULL(c.IsDeleted, 0) = 0 AND ISNULL(c.IsCancelled, 0) = 0
      AND ISNULL(c.CurrentAccountId, 0) <> 0
) k ON k.BudgetId = l.BudgetId AND k.ServiceCardId = l.ServiceCardId
WHERE l.HasAccount = 1 OR k.BudgetId IS NULL
GROUP BY l.Ay";
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailTonajC" : "DetailTonajA") : "DetailTonajB", sql,
                ActualArgs(companyId, year, (int)BudgetManagementConsts.SalesBudgetType, closeId));
            decimal[] target = actual ? book.TonajActual : book.TonajBudget;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    target[month] += BudgetDb.Dec(row["Kg"]);
            }
        }

        static void ReadKur(Book book, int companyId, int year, bool actual, long closeId = 0)
        {
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, ISNULL(i.ForexRate, 0) AS Kur
" + ActualFrom("a", closeId) + @"
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE " + ActualWhere("a", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'"
                : @"
SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.ForexRate, 0) AS Kur
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'";
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailKurC" : "DetailKurA") : "DetailKurB", sql,
                ActualArgs(companyId, year, (int)BudgetManagementConsts.ForexBudgetType, closeId));
            decimal[] target = actual ? book.KurActual : book.KurBudget;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                decimal rate = BudgetDb.Dec(row["Kur"]);
                if (month >= 1 && month <= 12 && rate != 0m)
                    target[month] = rate;
            }
        }

        static void ReadIncome(Book book, int companyId, int year, bool actual, long closeId = 0, bool signedGd = false)
        {
            string sql = actual
                ? @"
SELECT ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')) AS GroupCode,
       ISNULL(NULLIF(ag.BudgetGroupName, N''), ISNULL(i.BudgetGroupName, N'')) AS GroupName,
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) AS AccountCode,
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')) AS AccountName,
       i.FiscalMonth AS Ay,
       SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) AS Amt
" + ActualFrom("h", closeId) + @"
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE " + ActualWhere("h", closeId) + " AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'6'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'7'
  AND ISNULL(i.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
GROUP BY ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')),
         ISNULL(NULLIF(ag.BudgetGroupName, N''), ISNULL(i.BudgetGroupName, N'')),
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')),
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')),
         i.FiscalMonth"
                : @"
SELECT ISNULL(g.BudgetGroupCode, N'') AS GroupCode, ISNULL(g.BudgetGroupName, N'') AS GroupName,
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
GROUP BY ISNULL(g.BudgetGroupCode, N''), ISNULL(g.BudgetGroupName, N''),
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), MONTH(i.StartDate)";
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailIncomeC" : "DetailIncomeA") : "DetailIncomeB", sql,
                ActualArgs(companyId, year, (int)BudgetManagementConsts.GLAccountBudgetType, actual ? closeId : 0));
            foreach (DataRow row in table.Rows)
                AbsorbIncome(book, row, actual, signedGd);
        }

        static void AbsorbIncome(Book book, DataRow row, bool actual, bool signedGd)
        {
            int month = BudgetDb.Int(row["Ay"]);
            if (month < 1 || month > 12)
                return;
            string group = Norm(BudgetDb.Str(row["GroupCode"]));
            string account = BudgetDb.Str(row["AccountCode"]).Trim();
            string accountName = BudgetDb.Str(row["AccountName"]).Trim();
            string groupName = BudgetDb.Str(row["GroupName"]).Trim();
            decimal amount = BudgetDb.Dec(row["Amt"]);
            if (!BudgetCdTypeRules.Digits(account).StartsWith("6", StringComparison.Ordinal))
                return;
            if (group.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return;
            if (group.StartsWith("GD", StringComparison.OrdinalIgnoreCase) && BudgetCdTypeRules.Digits(account).StartsWith("6", StringComparison.Ordinal))
            {
                decimal gd = actual ? -amount : amount;
                AddBag(book, group, groupName, month, gd, actual);
                if (!KeepIncome(account))
                    return;
            }
            else if (IsReturn(account))
            {
                Fact contra = FindFact(book.Contra, group, groupName, account, accountName, "", "");
                (actual ? contra.Actual : contra.Budget)[month] += Math.Abs(amount);
                return;
            }
            else if (!KeepIncome(account) || !IsGlOrGd(group))
                return;
            Fact fact = FindFact(book.Income, group, groupName, account, accountName, "", "");
            (actual ? fact.Actual : fact.Budget)[month] += amount;
        }

        static string ProjectIn(IDictionary<string, object> args, IReadOnlyCollection<string> projects, string column)
        {
            return " AND " + column + " IN (" + BudgetSql.Codes(args, projects, "Pc") + ")";
        }

        static string AccountGroupWins(string accountCode)
        {
            string folded = "REPLACE(REPLACE(ISNULL(" + accountCode + ", N''), N'Ç', N'C'), N'ç', N'c')";
            return folded + " IN (N'GC33', N'GC34')";
        }

        static string ExpenseGroupSql(string accountCode, string accountName, string otherCode, string otherName, bool alias)
        {
            string wins = AccountGroupWins(accountCode);
            string code = "CASE WHEN " + wins + " THEN ISNULL(" + accountCode + ", N'') ELSE ISNULL(" + otherCode + ", N'') END";
            string name = "CASE WHEN " + wins + " THEN ISNULL(" + accountName + ", N'') ELSE ISNULL(" + otherName + ", N'') END";
            if (!alias)
                return code + ", " + name;
            return code + " AS GroupCode, " + name + " AS GroupName";
        }

        static void ReadExpense(Book book, int companyId, int year, bool actual, IReadOnlyCollection<string> expenseProjects, bool signedGc, long closeId = 0)
        {
            string actualGroup = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "i.BudgetGroupCode", "i.BudgetGroupName", true);
            string actualGroupBy = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "i.BudgetGroupCode", "i.BudgetGroupName", false);
            string budgetGroup = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "g.BudgetGroupCode", "g.BudgetGroupName", true);
            string budgetGroupBy = ExpenseGroupSql("ag.BudgetGroupCode", "ag.BudgetGroupName", "g.BudgetGroupCode", "g.BudgetGroupName", false);
            Dictionary<string, object> args = BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.GLAccountBudgetType);
            string canteen = "N'" + BudgetManagementConsts.CanteenProjectCode + "'";
            string projectColumn = actual ? "ISNULL(i.ProjectCode, N'')" : "ISNULL(p.ProjectCode, N'')";
            string projectFilter = expenseProjects != null
                ? ProjectIn(args, expenseProjects, projectColumn)
                : " AND " + projectColumn + " <> " + canteen
                    + (actual
                        ? " AND ISNULL(p.ProjectCode, N'') <> " + canteen
                            + " AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) NOT LIKE N'" + BudgetManagementConsts.CanteenProjectCode + "%'"
                        : string.Empty);
            string sql = actual
                ? @"
SELECT MIN(ISNULL(i.ItemOrderNo, 0)) AS Ord,
       ISNULL(i.CostCenterCode, N'') AS CostCode, ISNULL(i.CostCenterName, N'') AS CostName,
       " + actualGroup + @",
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) AS AccountCode,
       ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')) AS AccountName,
       i.FiscalMonth AS Ay, SUM(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)) AS Amt
" + ActualFrom("h", closeId) + @"
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE " + ActualWhere("h", closeId) + " AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
  " + projectFilter + @"
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'7'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'8'
GROUP BY ISNULL(i.CostCenterCode, N''), ISNULL(i.CostCenterName, N''),
         " + actualGroupBy + @",
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')),
         ISNULL(NULLIF(LTRIM(RTRIM(i.AccountName)), N''), ISNULL(a.AccountName, N'')),
         i.FiscalMonth"
                : @"
SELECT MIN(ISNULL(i.ItemOrderNo, 0)) AS Ord,
       ISNULL(c.CostCenterCode, N'') AS CostCode, ISNULL(c.CostCenterName, N'') AS CostName,
       " + budgetGroup + @",
       ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = c.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  " + projectFilter + @"
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
GROUP BY ISNULL(c.CostCenterCode, N''), ISNULL(c.CostCenterName, N''),
         " + budgetGroupBy + @",
         ISNULL(a.AccountCode, N''), ISNULL(a.AccountName, N''), MONTH(i.StartDate)";
            if (actual && closeId > 0)
                args["CloseId"] = closeId;
            DataTable table = BudgetDb.Query(actual ? (closeId > 0 ? "DetailExpenseC" : "DetailExpenseA") : "DetailExpenseB", sql, args);
            foreach (DataRow row in table.Rows)
                AbsorbExpense(book, row, actual, signedGc);
        }

        static void AbsorbExpense(Book book, DataRow row, bool actual, bool signedGc)
        {
            int month = BudgetDb.Int(row["Ay"]);
            if (month < 1 || month > 12)
                return;
            string group = Norm(BudgetDb.Str(row["GroupCode"]));
            decimal amount = BudgetDb.Dec(row["Amt"]);
            PlaceExpenseGroup(
                book,
                group,
                BudgetDb.Str(row["GroupName"]).Trim(),
                BudgetDb.Str(row["AccountCode"]).Trim(),
                BudgetDb.Str(row["AccountName"]).Trim(),
                BudgetDb.Str(row["CostCode"]).Trim(),
                BudgetDb.Str(row["CostName"]).Trim(),
                month,
                amount,
                actual,
                BudgetDb.Int(row["Ord"]));
        }

        static void PlaceExpenseGroup(Book book, string group, string groupName, string account, string accountName, string cost, string costName, int month, decimal amount, bool actual, int order = 0)
        {
            if (month < 1 || month > 12 || !group.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase))
                return;
            Fact fact = FindFact(book.Expense, group, groupName, account, accountName, cost, costName);
            if (order > 0 && order < fact.Order)
                fact.Order = order;
            (actual ? fact.Actual : fact.Budget)[month] += amount;
        }

        static Fact FindFact(List<Fact> list, string group, string groupName, string account, string accountName, string cost, string costName)
        {
            foreach (Fact fact in list)
            {
                if ((fact.Group + "|" + fact.Cost + "|" + fact.Account).Equals(group + "|" + cost + "|" + account, StringComparison.OrdinalIgnoreCase)
                    && (string.IsNullOrEmpty(cost) || fact.Cost.Equals(cost, StringComparison.OrdinalIgnoreCase)))
                {
                    if (fact.GroupName.Length == 0)
                        fact.GroupName = groupName;
                    if (fact.AccountName.Length == 0)
                        fact.AccountName = accountName;
                    if (fact.CostName.Length == 0)
                        fact.CostName = costName;
                    return fact;
                }
            }
            Fact created = new Fact
            {
                Group = group,
                GroupName = groupName,
                Account = account,
                AccountName = accountName,
                Cost = cost,
                CostName = costName
            };
            list.Add(created);
            return created;
        }

        static void AddBag(Book book, string code, string name, int month, decimal amount, bool actual)
        {
            code = Norm(code);
            Dictionary<string, decimal[]> bag = actual ? book.GdActual : book.GdBudget;
            decimal[] months;
            if (!bag.TryGetValue(code, out months))
            {
                months = new decimal[13];
                bag[code] = months;
            }
            months[month] += amount;
            if (!string.IsNullOrEmpty(name) && !book.GdName.ContainsKey(code))
                book.GdName[code] = name;
        }

        static Line TonajLine(Book book, bool ana)
        {
            Line line = new Line
            {
                LineCode = "TONAJ",
                Marker = ana ? "" : "Hizmet",
                Code = ana ? "Hizmet" : "",
                Label = "Aylık Yıkama KG",
                Kind = "Meta",
                Format = "Qty",
                Skeleton = true
            };
            CopyMonths(line, book.TonajBudget, book.TonajActual);
            return line;
        }

        static Line KurLine(Book book, bool ana)
        {
            Line line = new Line
            {
                LineCode = "KUR",
                Marker = ana ? "" : "Döviz",
                Code = ana ? "Döviz - EUR" : "EUR",
                Label = "KUR",
                Kind = "Meta",
                Format = "Rate",
                Skeleton = true
            };
            CopyMonths(line, book.KurBudget, book.KurActual);
            return line;
        }

        static Line Header(string code, string label)
        {
            return new Line { LineCode = code, Label = label, Kind = "Header", Skeleton = true };
        }

        static Line Money(string lineCode, string code, string label, decimal[] budget, decimal[] actual)
        {
            Line line = new Line
            {
                LineCode = lineCode,
                Code = code,
                Label = label,
                Kind = "Total",
                Format = "Money",
                Skeleton = true
            };
            CopyMonths(line, budget, actual);
            return line;
        }

        static Line Formula(string lineCode, string code, string label, string format)
        {
            string kind = format == "Money" && (lineCode == "GIDER_TOP" || lineCode == "GIDER_TOP_ALT") ? "Total" : format == "Money" ? "Result" : "Ratio";
            if (lineCode == "KAR" || lineCode == "KAR_AMORT" || lineCode == "EBITDA")
                kind = "Result";
            return new Line
            {
                LineCode = lineCode,
                Code = code,
                Label = label,
                Kind = kind,
                Format = format,
                Skeleton = true
            };
        }

        static Line GroupLine(string lineCode, string marker, string code, string label, decimal[] budget, decimal[] actual)
        {
            Line line = new Line
            {
                LineCode = lineCode,
                Marker = marker,
                Code = code,
                Label = label,
                Kind = "Group",
                Format = "Money",
                Skeleton = true
            };
            CopyMonths(line, budget, actual);
            return line;
        }

        static Line AccountIncome(Fact fact)
        {
            Line line = new Line
            {
                LineCode = "I:" + BudgetCdTypeRules.Digits(fact.Account),
                Marker = "GELİR",
                Code = fact.Group,
                Label = fact.AccountName.Length == 0 ? fact.Account : fact.AccountName,
                Account = fact.Account,
                Kind = "Detail",
                Format = "Money"
            };
            CopyMonths(line, fact.Budget, fact.Actual);
            return line;
        }

        static void CopyMonths(Line line, decimal[] budget, decimal[] actual)
        {
            if (budget != null)
                Add(line.Budget, budget);
            if (actual != null)
                Add(line.Actual, actual);
        }

        static void Set(List<Line> rows, string lineCode, decimal[] budget, decimal[] actual)
        {
            Line line = Find(rows, lineCode);
            if (line == null)
                return;
            line.Budget = budget ?? new decimal[13];
            line.Actual = actual ?? new decimal[13];
        }

        static Line Find(List<Line> rows, string lineCode)
        {
            if (rows == null || lineCode == null)
                return null;
            foreach (Line line in rows)
            {
                if (line.LineCode.Equals(lineCode, StringComparison.OrdinalIgnoreCase))
                    return line;
            }
            return null;
        }

        static Line FindPreferred(List<Line> rows, string code)
        {
            Line fallback = null;
            foreach (Line line in rows)
            {
                if (!Matches(line, code))
                    continue;
                if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase) && line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                    return line;
                if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) && line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                    return line;
                if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase) && line.LineCode.StartsWith("I:", StringComparison.OrdinalIgnoreCase))
                    return line;
                if (fallback == null)
                    fallback = line;
            }
            return fallback;
        }

        static bool Matches(Line line, string code)
        {
            string want = Norm(code);
            if (Norm(line.Code).Equals(want, StringComparison.OrdinalIgnoreCase))
                return true;
            if (Norm(line.Marker).Equals(want, StringComparison.OrdinalIgnoreCase))
                return true;
            int cut = line.LineCode.LastIndexOf(':');
            return cut >= 0 && Norm(line.LineCode.Substring(cut + 1)).Equals(want, StringComparison.OrdinalIgnoreCase);
        }

        static decimal[] Read(List<Line> rows, string code, bool actual)
        {
            return MonthsOf(FindPreferred(rows, code), actual);
        }

        static decimal[] MonthsOf(Line line, bool actual)
        {
            if (line == null)
                return new decimal[13];
            return actual ? line.Actual : line.Budget;
        }

        static decimal Sum(Line line, int[] window, bool actual)
        {
            if (line == null)
                return 0m;
            decimal[] months = actual ? line.Actual : line.Budget;
            decimal total = 0m;
            foreach (int month in window)
            {
                if (month >= 1 && month <= 12)
                    total += months[month];
            }
            return total;
        }

        static decimal SumCode(List<Line> rows, string code, int[] window, bool actual)
        {
            return Sum(FindPreferred(rows, code), window, actual);
        }

        static decimal Average(Line line, int[] window, bool actual)
        {
            if (line == null)
                return 0m;
            decimal[] months = actual ? line.Actual : line.Budget;
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (month < 1 || month > 12 || months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static decimal[] Bag(Dictionary<string, decimal[]> bag, string code)
        {
            decimal[] months;
            if (bag != null && bag.TryGetValue(code, out months))
                return months;
            return new decimal[13];
        }

        static decimal[] Per(decimal[] pay, decimal[] kg)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = Div(pay[month], kg == null ? 0m : kg[month]);
            return result;
        }

        static decimal[] Percent(decimal[] pay, decimal[] baseMonths)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = PercentOf(pay[month], baseMonths == null ? 0m : baseMonths[month]);
            return result;
        }

        static decimal Div(decimal pay, decimal baseValue)
        {
            return baseValue == 0m ? 0m : pay / baseValue;
        }

        static decimal PercentOf(decimal pay, decimal baseValue)
        {
            return baseValue == 0m ? 0m : pay / baseValue * 100m;
        }

        static void Add(decimal[] target, decimal[] source)
        {
            if (target == null || source == null)
                return;
            for (int month = 1; month <= 12 && month < source.Length && month < target.Length; month++)
                target[month] += source[month];
        }

        static bool HasAmount(decimal[] months)
        {
            if (months == null)
                return false;
            for (int month = 1; month <= 12 && month < months.Length; month++)
            {
                if (months[month] != 0m)
                    return true;
            }
            return false;
        }

        static string GroupTitle(string code, List<Fact> members, Book book)
        {
            if (members != null)
            {
                foreach (Fact fact in members)
                {
                    if (!string.IsNullOrEmpty(fact.GroupName))
                        return fact.GroupName;
                }
            }
            string card = CardName(book, code);
            return card.Length == 0 ? code : card;
        }

        static string CardName(Book book, string code)
        {
            foreach (Card card in book.Cards)
            {
                if (card.Code.Equals(code, StringComparison.OrdinalIgnoreCase) && card.Name.Length > 0)
                    return card.Name;
            }
            return "";
        }

        static bool KeepIncome(string account)
        {
            string digits = BudgetCdTypeRules.Digits(account);
            if (IsReturn(account))
                return false;
            return digits.StartsWith("60", StringComparison.Ordinal)
                || digits.StartsWith("64", StringComparison.Ordinal)
                || digits.StartsWith("67", StringComparison.Ordinal);
        }

        static bool IsReturn(string account)
        {
            string digits = BudgetCdTypeRules.Digits(account);
            return digits.StartsWith("610", StringComparison.Ordinal) || digits.StartsWith("611", StringComparison.Ordinal);
        }

        static bool IsGlOrGd(string code)
        {
            code = code ?? "";
            return code.StartsWith("GL", StringComparison.OrdinalIgnoreCase) || code.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
        }

        static string IncomeKey(string code)
        {
            code = Norm(code);
            if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                return "1|" + NumberKey(code);
            if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return "2|" + NumberKey(code);
            return "9|" + code;
        }

        static string NumberKey(string code)
        {
            return BudgetCdTypeRules.Digits(code).PadLeft(6, '0');
        }

        static string GroupOfCode(string raw)
        {
            return Norm(raw);
        }

        public static string Norm(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return "";
            string text = code.Trim().ToUpper(BudgetManagementConsts.Turkish);
            text = text.Replace("Ç", "C");
            string prefix = "";
            if (text.StartsWith("GL", StringComparison.Ordinal))
                prefix = "GL";
            else if (text.StartsWith("GD", StringComparison.Ordinal))
                prefix = "GD";
            else if (text.StartsWith("GC", StringComparison.Ordinal))
                prefix = "GÇ";
            else
                return code.Trim();
            int end = 2;
            while (end < text.Length && char.IsDigit(text[end]))
                end++;
            if (end == 2)
                return code.Trim();
            return prefix + text.Substring(2, end - 2);
        }

        static string NormalizeShape(string shape)
        {
            if (shape == ShapeCost || shape == ShapeAccount)
                return shape;
            return ShapeGroup;
        }

        static int[] ColumnMonths(Options options)
        {
            return BudgetMonthWindow.Columns(options.Period, BudgetMonthWindow.FromFlags(options.Months));
        }

        static int[] WindowMonths(Options options)
        {
            return BudgetMonthWindow.Total(options.Period, BudgetMonthWindow.FromFlags(options.Months));
        }

        static int[] All()
        {
            int[] months = new int[12];
            for (int month = 1; month <= 12; month++)
                months[month - 1] = month;
            return months;
        }

        static string FormatOf(string format)
        {
            if (format == "Qty")
                return BudgetGridTone.Qty;
            if (format == "Rate")
                return BudgetGridTone.Rate;
            if (format == "Fx")
                return BudgetGridTone.Fx;
            return BudgetGridTone.Money;
        }

        /// <summary>
        /// Bütçe Kapak, detay sayfasının grup satırıdır. Hesap ve masraf yeri dökümü yazılmaz.
        /// Eski hizmet, pazarlama, deterjan ve personel kovaları bu listeye girmez.
        /// </summary>
        public static List<BudgetReportResultRow> CoverRows(int companyId, int year, bool actualReady)
        {
            Book book = Load(companyId, year, actualReady);
            List<Line> lines = BuildLines(book, ShapeAccount);
            ApplyFormulas(lines);
            return Publish(lines, SelectCover(lines));
        }

        /// <summary>Kapak satırları. Sıra, bütçe detay raporunun ana grup sırasıdır.</summary>
        public static List<BudgetReportResultRow> CoverCompareRows(int companyId, int year, bool actualReady)
        {
            Book book = Load(companyId, year, actualReady);
            List<Line> lines = BuildLines(book, ShapeGroup);
            ApplyFormulas(lines);
            Dictionary<string, int> numbers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int no = 1;
            foreach (Line line in lines)
            {
                if (!numbers.ContainsKey(line.LineCode))
                    numbers[line.LineCode] = no;
                no++;
            }
            int[] window = All();
            LineMath math = new LineMath(lines);
            List<BudgetReportResultRow> rows = new List<BudgetReportResultRow>();
            foreach (Line line in SelectCover(lines))
            {
                int sira;
                if (!numbers.TryGetValue(line.LineCode, out sira))
                    sira = no++;
                rows.Add(ToCoverRow(line, sira, lines, window, math));
            }
            return rows;
        }

        /// <summary>
        /// Fiili İcmal ana grup gideri. GÇ satırları ve giderler toplamı,
        /// Bütçe Detay Raporunun imzalı fiili tutarıdır.
        /// </summary>
        public static List<BudgetReportResultRow> ExpenseGroupRows(int companyId, int year, bool actualReady)
        {
            Book book = LoadDetail(companyId, year, actualReady);
            List<Line> lines = BuildLines(book, ShapeGroup);
            ApplyFormulas(lines);
            return Publish(lines, SelectExpenseGroups(lines));
        }

        /// <summary>
        /// Fiili İcmal başı. İlk iki satır yıkama kg ve kurdur.
        /// Ardından GL grupları, gelir toplamı, kg ve döviz gelir satırları, GD grupları ve GD toplamı gelir.
        /// </summary>
        public static List<BudgetReportResultRow> GlGdRows(int companyId, int year, bool actualReady)
        {
            Book book = Load(companyId, year, actualReady, null);
            List<Line> lines = BuildLines(book, ShapeGroup);
            ApplyFormulas(lines);
            List<BudgetReportResultRow> rows = Publish(lines, SelectGlGd(lines));
            foreach (BudgetReportResultRow row in rows)
            {
                if (row.LineCode.Equals("TONAJ", StringComparison.OrdinalIgnoreCase))
                    row.Label = "Yıkama KG";
                else if (row.LineCode.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                    row.Label = "Kur";
                else if (row.LineCode.Equals("BRUT_KG", StringComparison.OrdinalIgnoreCase))
                    row.Label = "Brüt Gelir/Kg";
                else if (row.LineCode.Equals("SATIS_KG", StringComparison.OrdinalIgnoreCase))
                    row.Label = "Satış Gelir / Kg";
                else if (row.LineCode.Equals("NET_KG", StringComparison.OrdinalIgnoreCase))
                    row.Label = "Net Satış Gelir / Kg";
                else if (row.LineCode.Equals("FX_GELIR", StringComparison.OrdinalIgnoreCase))
                    row.Label = "Döviz Gelir/Kg Baş.";
            }
            return rows;
        }

        static List<BudgetReportResultRow> Publish(List<Line> lines, IEnumerable<Line> picked)
        {
            int[] window = All();
            LineMath math = new LineMath(lines);
            List<BudgetReportResultRow> rows = new List<BudgetReportResultRow>();
            int no = 1;
            foreach (Line line in picked)
                rows.Add(ToCoverRow(line, no++, lines, window, math));
            return rows;
        }

        static List<Line> SelectCover(List<Line> rows)
        {
            List<Line> list = new List<Line>();
            Take(list, rows, "TONAJ");
            Take(list, rows, "KUR");
            Take(list, rows, "GELIR_HDR");
            AddCoverIncome(list, rows);
            Take(list, rows, "GELIR_TOP");
            Take(list, rows, "BRUT_KG");
            Take(list, rows, "SATIS_KG");
            Take(list, rows, "NET_KG");
            Take(list, rows, "FX_GELIR");
            Take(list, rows, "GIDER_HDR");
            AddPrefixed(list, rows, "GD:");
            Take(list, rows, "GIDER_TOP");
            foreach (Line row in rows)
            {
                if (row.Kind == "Group" && row.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                    list.Add(row);
            }
            Take(list, rows, "GIDER_TOP_ALT");
            list.AddRange(SelectFooter(rows));
            return list;
        }

        /// <summary>
        /// Bütçe Raporunun sonundaki alt toplamlar.
        /// Kg başına maliyetten E Bitda orana kadar. Tutar, Bütçe Raporu ile aynı formüldür.
        /// </summary>
        public static List<BudgetReportResultRow> FooterRows(int companyId, int year, bool actualReady)
        {
            Book book = Load(companyId, year, actualReady);
            List<Line> lines = BuildLines(book, ShapeGroup);
            ApplyFormulas(lines);
            return Publish(lines, SelectFooter(lines));
        }

        static List<Line> SelectFooter(List<Line> rows)
        {
            List<Line> list = new List<Line>();
            Take(list, rows, "GIDER_KG");
            Take(list, rows, "AMORT_HARIC_KG");
            Take(list, rows, "EBITDA_KG");
            Take(list, rows, "FX_GIDER_KG");
            Take(list, rows, "KAR");
            Take(list, rows, "KAR_AMORT");
            Take(list, rows, "EBITDA");
            Take(list, rows, "EBITDA_EUR");
            Take(list, rows, "EBITDA_PCT");
            return list;
        }

        static List<Line> SelectExpenseGroups(List<Line> rows)
        {
            List<Line> list = new List<Line>();
            AddPrefixed(list, rows, "G:");
            Take(list, rows, "GIDER_TOP_ALT");
            return list;
        }

        static List<Line> SelectGlGd(List<Line> rows)
        {
            List<Line> list = new List<Line>();
            Take(list, rows, "TONAJ");
            Take(list, rows, "KUR");
            Take(list, rows, "GELIR_HDR");
            AddGlGroups(list, rows);
            Take(list, rows, "GELIR_TOP");
            Take(list, rows, "BRUT_KG");
            Take(list, rows, "SATIS_KG");
            Take(list, rows, "NET_KG");
            Take(list, rows, "FX_GELIR");
            Take(list, rows, "GIDER_HDR");
            AddPrefixed(list, rows, "GD:");
            Take(list, rows, "GIDER_TOP");
            return list;
        }

        static void AddGlGroups(List<Line> list, List<Line> rows)
        {
            foreach (Line row in rows)
            {
                if (!row.LineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase)
                    && !row.LineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (GroupOf(row).StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                    list.Add(row);
            }
        }

        static void AddPrefixed(List<Line> list, List<Line> rows, string prefix)
        {
            foreach (Line row in rows)
            {
                if (row.LineCode.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    list.Add(row);
            }
        }

        static void AddCoverIncome(List<Line> list, List<Line> rows)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Line row in rows)
            {
                if (!row.LineCode.StartsWith("I:", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (row.LineCode.IndexOf(":T:", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    seen.Add(row.Code);
                    list.Add(row);
                    continue;
                }
                if (row.LineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase))
                {
                    if (seen.Add(row.Code))
                        list.Add(row);
                    continue;
                }
                if (row.Code.Length == 0 || !seen.Add(row.Code))
                    continue;
                list.Add(row);
            }
        }

        static void Take(List<Line> list, List<Line> rows, string code)
        {
            Line line = Find(rows, code);
            if (line != null)
                list.Add(line);
        }

        static BudgetReportResultRow ToCompareRow(Line line, int no, List<Line> lines, int[] window, LineMath math)
        {
            BudgetReportResultRow row = ToCoverRow(line, no, lines, window, math);
            row.MainGroupCode = BudgetGroupOnly(line);
            row.Account = line.Account ?? "";
            row.CostCenter = PlaceCode(line);
            row.Section = CompareSection(line);
            return row;
        }

        static string CompareSection(Line line)
        {
            string code = line.LineCode ?? "";
            if (code.StartsWith("IADE:", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gelir;
            if (code.StartsWith("C:", StringComparison.OrdinalIgnoreCase) || code.StartsWith("D:", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gider;
            return CoverSection(line);
        }

        static string BudgetGroupOnly(Line line)
        {
            string fromLine = GroupFromLineCode(line.LineCode);
            if (IsBudgetGroup(fromLine))
                return fromLine;
            if (IsBudgetGroup(Norm(line.Code)))
                return Norm(line.Code);
            string group = GroupOf(line);
            return IsBudgetGroup(group) ? group : "";
        }

        static string GroupFromLineCode(string lineCode)
        {
            if (string.IsNullOrEmpty(lineCode))
                return "";
            string body = "";
            if (lineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                body = lineCode.Substring(3);
            else if (lineCode.StartsWith("I:T:", StringComparison.OrdinalIgnoreCase) || lineCode.StartsWith("I:G:", StringComparison.OrdinalIgnoreCase))
            {
                int cut = lineCode.LastIndexOf(':');
                body = cut >= 0 ? lineCode.Substring(cut + 1) : "";
            }
            else if (lineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || lineCode.StartsWith("D:", StringComparison.OrdinalIgnoreCase))
            {
                int start = lineCode.IndexOf(':');
                int end = lineCode.IndexOf('|', start + 1);
                body = end > start ? lineCode.Substring(start + 1, end - start - 1) : lineCode.Substring(start + 1);
            }
            return Norm(body);
        }

        static bool IsBudgetGroup(string code)
        {
            if (string.IsNullOrEmpty(code))
                return false;
            return code.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase);
        }

        static string PlaceCode(Line line)
        {
            if (line.Kind != "Masraf" && line.Kind != "Hesap")
                return "";
            string code = (line.Code ?? "").Trim();
            if (code.Length == 0 || IsBudgetGroup(Norm(code)))
                return "";
            return code;
        }

        static BudgetReportResultRow ToCoverRow(Line line, int no, List<Line> lines, int[] window, LineMath math)
        {
            BudgetReportResultRow row = new BudgetReportResultRow
            {
                Sira = no,
                LineCode = line.LineCode,
                MainGroupCode = CoverCode(line),
                Label = line.Label,
                Section = CoverSection(line),
                LineKind = CoverKind(line),
                ValueKind = CoverValue(line),
                YearRule = CoverYearRule(line),
                YearValue = Cell(lines, line, window, false, math),
                ActualYear = Cell(lines, line, window, true, math),
                Tone = ReportSectionPaint.Classify(line.LineCode, line.Kind, line.Label, line.Format) ?? ""
            };
            for (int month = 1; month <= 12; month++)
            {
                row.Months[month] = line.Budget[month];
                row.ActualMonths[month] = line.Actual[month];
            }
            return row;
        }

        static string CoverCode(Line line)
        {
            if (line.Kind == "Header")
                return "";
            if (line.LineCode.Equals("TONAJ", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return line.LineCode;
            return Short(line);
        }

        static string CoverSection(Line line)
        {
            string code = line.LineCode ?? "";
            if (code.Equals("TONAJ", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Tonaj;
            if (code.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Kur;
            if (code.Equals("GELIR_HDR", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("I:", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase)
                || code.Equals("BRUT_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("SATIS_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("NET_KG", StringComparison.OrdinalIgnoreCase)
                || code.Equals("FX_GELIR", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gelir;
            if (code.Equals("GIDER_HDR", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD:", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("G:", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase)
                || code.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gider;
            return BudgetReportSections.Sonuc;
        }

        static string CoverKind(Line line)
        {
            if (line.Kind == "Header")
                return BudgetReportLineKinds.Header;
            if (line.LineCode.Equals("GELIR_TOP", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.Equals("GIDER_TOP", StringComparison.OrdinalIgnoreCase)
                || line.LineCode.Equals("GIDER_TOP_ALT", StringComparison.OrdinalIgnoreCase))
                return BudgetReportLineKinds.Total;
            return BudgetReportLineKinds.Formula;
        }

        static string CoverYearRule(Line line)
        {
            string rule = BudgetReportFormulas.Rule(line.LineCode);
            if (rule.Length > 0)
                return rule;
            if (line.LineCode.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return BudgetReportYearRules.AverageNonZero;
            return BudgetReportYearRules.Sum;
        }

        static string CoverValue(Line line)
        {
            if (line.Format == "Qty")
                return BudgetReportValueKinds.Quantity;
            if (line.LineCode.Equals("KUR", StringComparison.OrdinalIgnoreCase) || line.Format == "Rate")
                return BudgetReportValueKinds.ForexRate;
            if (line.Format == "PerKg")
                return BudgetReportValueKinds.PerKg;
            if (line.Format == "Fx")
                return BudgetReportValueKinds.Fx;
            if (line.Format == "Percent")
                return BudgetReportValueKinds.Rate;
            return BudgetReportValueKinds.Amount;
        }
    }
}
