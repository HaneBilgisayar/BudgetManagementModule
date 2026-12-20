using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak alan eşlemesinin önizlemesi. Kayıt yazılmaz.
    /// Seçilen tarafta alan boşsa o satır hesaba girmez. Aynı alandaki masraf yerleri toplanır.
    /// </summary>

    public static partial class CoverFieldPreview
    {
        static readonly string[] MonthNames =
        {
            "", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        public static string MonthCaption(int month)
        {
            return month >= 1 && month <= 12 ? MonthNames[month] : "";
        }

        public static DataTable Build(int companyId, int year, bool actual, IList<CoverRowXml.Row> lines, IList<CoverFieldMap.Row> map, IList<CoverRowTitle.Row> titles, out string note)
        {
            note = (actual ? "Fiili" : "Bütçe") + " " + year.ToString(CultureInfo.InvariantCulture)
                + ". Alan tanımı doluysa tutar seçilen kapak alanına yazılır. Boşsa bütçe grubunun tutarı yazılır. Kayıt yazılmaz.";
            DataTable table = Grid();
            List<CoverRowXml.Row> ordered = new List<CoverRowXml.Row>();
            if (lines != null)
            {
                foreach (CoverRowXml.Row line in lines)
                {
                    if (line != null)
                        ordered.Add(line);
                }
            }
            ordered.Sort((left, right) => left.Sort.CompareTo(right.Sort));
            if (ordered.Count == 0)
            {
                note += " Kapak satırı yok.";
                return table;
            }

            List<Posting>[] costs = LoadCostPostings(companyId, year, actual);
            Dictionary<string, decimal>[] income = LoadIncome(companyId, year, actual);
            decimal[] tonnage = LoadTonnage(companyId, year, actual);
            decimal[] rate = LoadRate(companyId, year, actual);
            if (actual && Quiet(costs) && Quiet(income) && Quiet(tonnage))
                note += " Fiili kümesi boş.";

            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase);
            List<Slot> slots = new List<Slot>();
            foreach (CoverRowXml.Row line in ordered)
            {
                if (line.Code.Length == 0 || Same(line.Kind, BudgetReportLineKinds.Header))
                    continue;
                string shown = CoverRowTitle.Display(titles, line.Code, line.Name);
                if (shown == null)
                    continue;
                line.InUse = true;
                CoverLine value = new CoverLine { Code = line.Code, Label = shown, Kind = line.Kind };
                values[line.Code] = value;
                slots.Add(new Slot { Line = line, Value = value });
            }

            if (!actual)
                EnsureBudgetFields(map, titles, values, slots, ordered);

            Dictionary<string, List<CoverRowXml.Row>> under = new Dictionary<string, List<CoverRowXml.Row>>(StringComparer.OrdinalIgnoreCase);
            List<CoverRowXml.Row> loose = new List<CoverRowXml.Row>();
            if (actual)
                AddCostLines(map, titles, values, slots, under, loose);

            for (int month = 1; month <= 12; month++)
            {
                PlaceCosts(map, actual, titles, values, slots, ordered, month, costs[month]);
                PlaceCode(map, actual, titles, values, slots, ordered, month, income[month]);
                PlaceMarker(map, actual, titles, values, slots, ordered, month, "Hizmet", tonnage[month], false);
                PlaceMarker(map, actual, titles, values, slots, ordered, month, "Döviz", rate[month], true);
            }
            if (!actual)
                PlaceBudgetDeductions(companyId, year, titles, values, slots, ordered);

            ApplyMapFormulas(ordered, map);
            EnsureFormulaLines(map, titles, values, slots, ordered);
            Func<string, int, decimal> section = SectionSum(slots);
            for (int pass = 0; pass < 12; pass++)
            {
                foreach (Slot slot in slots)
                {
                    if (!IsFormula(slot.Line))
                        continue;
                    string formula = ExpandPrefixes(CoverTokens(slot.Line.Formula), slots);
                    for (int month = 1; month <= 12; month++)
                        slot.Value.Months[month] = CoverFormulaEngine.EvalMonth(formula, month, values, RoleSum, section);
                }
            }
            foreach (Slot slot in slots)
            {
                if (IsFormula(slot.Line) && Same(slot.Line.Year, BudgetReportYearRules.Recompute))
                    continue;
                slot.Value.Total = Same(slot.Line.Year, BudgetReportYearRules.AverageNonZero)
                    ? Average(slot.Value.Months)
                    : SumMonths(slot.Value.Months);
            }
            for (int pass = 0; pass < 12; pass++)
            {
                foreach (Slot slot in slots)
                {
                    if (!IsFormula(slot.Line) || !Same(slot.Line.Year, BudgetReportYearRules.Recompute))
                        continue;
                    slot.Value.Total = CoverFormulaEngine.EvalYear(ExpandPrefixes(CoverTokens(slot.Line.Formula), slots), values, RoleSum, section, code =>
                    {
                        CoverLine line;
                        return values.TryGetValue(code, out line) ? line.Total : 0m;
                    });
                }
            }

            ApplyReportOrder(ordered, map);
            HashSet<string> written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverRowXml.Row line in ordered)
            {
                if (!DefinedCode(map, line) || !written.Add(line.Code))
                    continue;
                WriteRow(table, titles, map, line, values);
                List<CoverRowXml.Row> children;
                if (line.Code == null || !under.TryGetValue(line.Code, out children))
                    continue;
                foreach (CoverRowXml.Row child in children)
                {
                    if (!DefinedCode(map, child) || !written.Add(child.Code))
                        continue;
                    WriteRow(table, titles, map, child, values);
                }
            }
            foreach (CoverRowXml.Row child in loose)
            {
                if (!DefinedCode(map, child) || !written.Add(child.Code))
                    continue;
                WriteRow(table, titles, map, child, values);
            }
            return table;
        }

    }
}
