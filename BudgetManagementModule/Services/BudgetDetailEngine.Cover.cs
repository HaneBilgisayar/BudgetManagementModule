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
        /// Fiili Detay Raporu ana grup gideri. GÇ satırları ve giderler toplamı,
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
        /// Fiili Detay Raporu başı. İlk iki satır yıkama kg ve kurdur.
        /// Ardından GL grupları, gelir toplamı, kg ve döviz gelir satırları, GD grupları ve GD toplamı gelir.
        /// </summary>
        public static List<BudgetReportResultRow> GlGdRows(int companyId, int year, bool actualReady)
        {
            Book book = BudgetDetailCache.Load(companyId, year, actualReady, null);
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
