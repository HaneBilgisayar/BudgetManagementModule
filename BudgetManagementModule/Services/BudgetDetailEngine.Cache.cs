using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetDetailEngine
    {
        public static Book Load(int companyId, int year, bool actualReady)
        {
            return BudgetDetailCache.Load(companyId, year, actualReady);
        }

        /// <summary>Bütçe Detay Raporu. Fiili GÇ tutarı borç eksi alacaktır, eksi net durur.</summary>
        public static Book LoadDetail(int companyId, int year, bool actualReady)
        {
            return BudgetDetailCache.LoadDetail(companyId, year, actualReady);
        }

        /// <summary>Bu şirket ve yılın bütün kitaplarını düşürür. Yenile ve Veri Al bunu çağırır.</summary>
        public static void Forget(int companyId, int year)
        {
            BudgetDetailCache.Forget(companyId, year);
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

        /// <summary>
        /// Bütçe Detay şekli. Fiili GÇ tutarı borç eksi alacaktır.
        /// Satırda ana grup, masraf yeri ve hesap alanları doludur.
        /// </summary>
        public static List<BudgetReportResultRow> ShapeRows(int companyId, int year, bool actualReady, string shape)
        {
            return Finish(LoadDetail(companyId, year, actualReady), shape, true);
        }

        static List<BudgetReportResultRow> ReportRows(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, string shape, bool compare)
        {
            return Finish(BudgetDetailCache.Load(companyId, year, actualReady, expenseProjects), shape, compare);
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
            BudgetDetailReader.ReadCards(created, companyId);
            BudgetDetailReader.ReadTonaj(created, companyId, year, false);
            BudgetDetailReader.ReadKur(created, companyId, year, false);
            BudgetDetailReader.ReadIncome(created, companyId, year, false);
            BudgetDetailReader.ReadTonaj(created, companyId, year, true, closeId);
            BudgetDetailReader.ReadKur(created, companyId, year, true, closeId);
            BudgetDetailReader.ReadIncome(created, companyId, year, true, closeId);
            BudgetDetailReader.ReadExpense(created, companyId, year, false, null, false);
            BudgetDetailReader.ReadExpense(created, companyId, year, true, null, false, closeId);
            return created;
        }

        public static string[] ExpenseProjectCodes(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return new string[0];
            string[] held = BudgetDetailCache.TryExpenseProjectCodes(companyId, year);
            if (held != null)
                return held;
            return BudgetDetailReader.ExpenseProjectCodes(companyId, year);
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
    }
}
