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
    public static class CoverFieldPreview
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

        static bool DefinedCode(IList<CoverFieldMap.Row> map, CoverRowXml.Row line)
        {
            string key = line == null || line.Code == null ? "" : line.Code.Trim();
            if (key.Length == 0 || map == null)
                return false;
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null)
                    continue;
                if (Same((row.Code ?? "").Trim(), key)
                    || Same((row.BudgetField ?? "").Trim(), key)
                    || Same((row.ActualField ?? "").Trim(), key))
                    return true;
            }
            return false;
        }

        static void ApplyReportOrder(List<CoverRowXml.Row> ordered, IList<CoverFieldMap.Row> map)
        {
            if (ordered == null || map == null)
                return;
            bool changed = false;
            foreach (CoverRowXml.Row line in ordered)
            {
                if (line == null || line.Code == null || line.Code.Length == 0)
                    continue;
                int sequence = CoverFieldMap.ReportSequence(map, line.Code);
                if (sequence <= 0 || line.Sort == sequence)
                    continue;
                line.Sort = sequence;
                changed = true;
            }
            if (changed)
                ordered.Sort((left, right) => left.Sort.CompareTo(right.Sort));
        }

        static void EnsureBudgetFields(
            IList<CoverFieldMap.Row> map,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered)
        {
            if (map == null)
                return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool added = false;
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || !row.CostCenter)
                    continue;
                string field = (row.BudgetField ?? "").Trim();
                if (field.Length == 0 || !seen.Add(field) || values.ContainsKey(field))
                    continue;
                string name = CoverRowTitle.Display(titles, field, field);
                if (name == null)
                    continue;
                CoverRowXml.Row line = new CoverRowXml.Row
                {
                    Sort = TitleSort(titles, field),
                    Code = field,
                    Name = name,
                    Kind = BudgetReportLineKinds.Detail,
                    Section = BudgetReportSections.Gider,
                    Year = BudgetReportYearRules.Sum,
                    Include = true,
                    InUse = true
                };
                CoverLine value = new CoverLine { Code = field, Label = name, Kind = line.Kind };
                values[field] = value;
                slots.Add(new Slot { Line = line, Value = value });
                ordered.Add(line);
                added = true;
            }
            if (added)
                ordered.Sort((left, right) => left.Sort.CompareTo(right.Sort));
        }

        static int TitleSort(IList<CoverRowTitle.Row> titles, string code)
        {
            if (titles == null)
                return 0;
            foreach (CoverRowTitle.Row title in titles)
            {
                if (title != null && string.Equals((title.Code ?? "").Trim(), code, StringComparison.OrdinalIgnoreCase))
                    return title.Sort;
            }
            return 0;
        }

        static void AddCostLines(
            IList<CoverFieldMap.Row> map,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            Dictionary<string, List<CoverRowXml.Row>> under,
            List<CoverRowXml.Row> loose)
        {
            if (map == null)
                return;
            string parent = "";
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null)
                    continue;
                string code = (row.Code ?? "").Trim();
                if (!row.CostCenter)
                {
                    if (code.Length > 0)
                        parent = code;
                    continue;
                }
                string field = (row.ActualField ?? "").Trim();
                if (field.Length == 0 || !CoverFieldMap.CostCode(field, map) || values.ContainsKey(field))
                    continue;
                string name = CoverRowTitle.Display(titles, field, ReportTitle(map, field));
                if (name == null)
                    continue;
                CoverLine value = new CoverLine { Code = field, Label = name, Kind = BudgetReportLineKinds.Detail };
                values[field] = value;
                CoverRowXml.Row line = new CoverRowXml.Row
                {
                    Code = field,
                    Name = name,
                    Kind = BudgetReportLineKinds.Detail,
                    Section = BudgetReportSections.Gider,
                    Year = BudgetReportYearRules.Sum,
                    Include = true,
                    InUse = true
                };
                slots.Add(new Slot { Line = line, Value = value });
                if (parent.Length > 0 && values.ContainsKey(parent))
                {
                    List<CoverRowXml.Row> children;
                    if (!under.TryGetValue(parent, out children))
                    {
                        children = new List<CoverRowXml.Row>();
                        under[parent] = children;
                    }
                    children.Add(line);
                }
                else
                    loose.Add(line);
            }
        }

        static string FinanceTitle(IList<CoverFieldMap.Row> map, string code)
        {
            if (map == null)
                return "";
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || !Same((row.Code ?? "").Trim(), code))
                    continue;
                string title = (row.ReportTitle ?? "").Trim();
                if (title.Length > 0)
                    return title;
                return (row.Name ?? "").Trim();
            }
            return "";
        }

        static string ReportTitle(IList<CoverFieldMap.Row> map, string code)
        {
            string fallback = code;
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null)
                    continue;
                if (row.CostCenter && string.Equals((row.Code ?? "").Trim(), code, StringComparison.OrdinalIgnoreCase))
                    fallback = string.IsNullOrWhiteSpace(row.Name) ? code : row.Name.Trim();
                if (!string.Equals((row.ActualField ?? "").Trim(), code, StringComparison.OrdinalIgnoreCase))
                    continue;
                string title = (row.ReportTitle ?? "").Trim();
                if (title.Length > 0)
                    return title;
            }
            return fallback;
        }

        static void WriteRow(DataTable table, IList<CoverRowTitle.Row> titles, IList<CoverFieldMap.Row> map, CoverRowXml.Row line, Dictionary<string, CoverLine> values)
        {
            string shown = CoverRowTitle.Display(titles, line.Code, line.Name);
            if (CoverFieldMap.FinanceTotal(line.Code))
            {
                string title = FinanceTitle(map, line.Code);
                if (title.Length > 0)
                    shown = title;
                else if (shown == null)
                    shown = string.IsNullOrWhiteSpace(line.Name) ? line.Code : line.Name.Trim();
            }
            if (string.IsNullOrWhiteSpace(shown))
                return;
            DataRow row = table.NewRow();
            row["Sira"] = line.Sort;
            row["Kod"] = line.Code;
            row["Kalem"] = shown;
            bool blank = Same(line.Kind, BudgetReportLineKinds.Header) || line.Code.Length == 0;
            CoverLine value;
            values.TryGetValue(line.Code, out value);
            for (int month = 1; month <= 12; month++)
                row["M" + month.ToString(CultureInfo.InvariantCulture)] = blank || value == null ? (object)DBNull.Value : value.Months[month];
            row["Total"] = blank || value == null ? (object)DBNull.Value : value.Total;
            string kind = ValueKind(line);
            string tone = ReportSectionPaint.Classify(line.Code, line.Kind, line.Name, kind) ?? "";
            if (tone.Length == 0 && Same(line.Kind, BudgetReportLineKinds.Header))
                tone = BudgetGridTone.Section;
            else if (tone.Length == 0 && Same(line.Kind, BudgetReportLineKinds.Formula))
                tone = BudgetGridTone.Total;
            else if (tone.Length == 0)
                tone = BudgetGridTone.Detail;
            BudgetGridTone.Paint(row, tone, NumberFormat(kind));
            table.Rows.Add(row);
        }

        sealed class Posting
        {
            public string Cost = "";
            public string Group = "";
            public string GroupName = "";
            public string AccountGroup = "";
            public decimal Amount;
        }

        static void PlaceCosts(
            IList<CoverFieldMap.Row> map,
            bool actual,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered,
            int month,
            List<Posting> postings)
        {
            if (postings == null)
                return;
            foreach (Posting posting in postings)
            {
                if (posting == null || posting.Amount == 0m)
                    continue;
                string finance = FinanceCover(posting.AccountGroup);
                string field = finance.Length > 0 ? "" : MappedField(map, actual, posting.Cost);
                string target = finance.Length > 0 ? finance : (field.Length > 0 ? field : (posting.Group ?? "").Trim());
                if (target.Length == 0)
                    continue;
                string name = finance.Length > 0 ? finance : (field.Length > 0 ? target : posting.GroupName);
                CoverLine line = EnsureLine(target, name, titles, values, slots, ordered);
                if (line != null)
                    line.Months[month] += posting.Amount;
            }
        }

        static string FinanceCover(string code)
        {
            string key = (code ?? "").Trim().Replace('Ç', 'C').Replace('ç', 'C');
            if (string.Equals(key, "GC33", StringComparison.OrdinalIgnoreCase))
                return BudgetManagementConsts.FinanceGroupCode;
            if (string.Equals(key, "GC34", StringComparison.OrdinalIgnoreCase))
                return BudgetManagementConsts.ForexDiffGroupCode;
            return "";
        }

        static string MappedField(IList<CoverFieldMap.Row> map, bool actual, string cost)
        {
            if (map == null || string.IsNullOrWhiteSpace(cost))
                return "";
            string bare = Bare(cost);
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || !row.CostCenter)
                    continue;
                if (!SameCost((row.Code ?? "").Trim(), cost, bare))
                    continue;
                return Field(row, actual);
            }
            return "";
        }

        static bool SameCost(string left, string right, string bareRight)
        {
            if (string.Equals(left, right.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
            return bareRight.Length > 0 && string.Equals(Bare(left), bareRight, StringComparison.OrdinalIgnoreCase);
        }

        static string Bare(string code)
        {
            string bare = (code ?? "").Trim().TrimStart('0');
            return bare.Length == 0 ? "0" : bare;
        }

        static void PlaceCode(
            IList<CoverFieldMap.Row> map,
            bool actual,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered,
            int month,
            Dictionary<string, decimal> amounts)
        {
            if (map == null || amounts == null)
                return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || row.CostCenter || Same(row.Marker, "Hizmet") || Same(row.Marker, "Döviz"))
                    continue;
                string code = (row.Code ?? "").Trim();
                string field = Field(row, actual);
                string target = field.Length == 0 ? code : field;
                if (code.Length == 0 || target.Length == 0 || !seen.Add(target + "|" + code))
                    continue;
                decimal amount;
                if (!amounts.TryGetValue(code, out amount) || amount == 0m)
                    continue;
                if (actual && code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                    amount = -amount;
                CoverLine line = EnsureLine(target, field.Length == 0 ? row.Name : target, titles, values, slots, ordered);
                if (line != null)
                    line.Months[month] += amount;
            }
        }

        static void PlaceMarker(
            IList<CoverFieldMap.Row> map,
            bool actual,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered,
            int month,
            string marker,
            decimal amount,
            bool replace)
        {
            if (map == null || amount == 0m)
                return;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null || !Same(row.Marker, marker))
                    continue;
                string field = Field(row, actual);
                string target = field.Length == 0 ? (row.Code ?? "").Trim() : field;
                if (target.Length == 0 || !seen.Add(target))
                    continue;
                CoverLine line = EnsureLine(target, field.Length == 0 ? row.Name : target, titles, values, slots, ordered);
                if (line == null)
                    continue;
                if (replace)
                    line.Months[month] = amount;
                else
                    line.Months[month] += amount;
            }
        }

        static CoverLine EnsureLine(
            string code,
            string name,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered)
        {
            CoverLine found;
            if (values.TryGetValue(code, out found))
                return found;
            string shown = CoverRowTitle.Display(titles, code, string.IsNullOrWhiteSpace(name) ? code : name);
            if (string.IsNullOrWhiteSpace(shown))
                shown = string.IsNullOrWhiteSpace(name) ? code : name.Trim();
            CoverRowXml.Row line = new CoverRowXml.Row
            {
                Sort = TitleSort(titles, code),
                Code = code,
                Name = shown,
                Kind = BudgetReportLineKinds.Detail,
                Section = BudgetReportSections.Gider,
                Year = BudgetReportYearRules.Sum,
                Include = true,
                InUse = true
            };
            CoverLine value = new CoverLine { Code = code, Label = shown, Kind = line.Kind };
            values[code] = value;
            slots.Add(new Slot { Line = line, Value = value });
            ordered.Add(line);
            ordered.Sort((left, right) => left.Sort.CompareTo(right.Sort));
            return value;
        }

        static string Field(CoverFieldMap.Row row, bool actual)
        {
            return ((actual ? row.ActualField : row.BudgetField) ?? "").Trim();
        }

        static string CoverTokens(string formula)
        {
            if (string.IsNullOrEmpty(formula))
                return "";
            return formula.Replace("GELIR_TOP", "GGTOP");
        }

        static void EnsureFormulaLines(
            IList<CoverFieldMap.Row> map,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered)
        {
            if (map == null || values == null || slots == null || ordered == null)
                return;
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null)
                    continue;
                string code = (row.Code ?? "").Trim();
                string formula = (row.Formula ?? "").Trim();
                if (code.Length == 0 || formula.Length == 0 || values.ContainsKey(code))
                    continue;
                string shown = CoverRowTitle.Display(titles, code, string.IsNullOrWhiteSpace(row.Name) ? code : row.Name);
                if (string.IsNullOrWhiteSpace(shown))
                    shown = string.IsNullOrWhiteSpace(row.Name) ? code : row.Name.Trim();
                CoverRowXml.Row line = new CoverRowXml.Row
                {
                    Sort = row.ReportSort > 0 ? row.ReportSort : ordered.Count * 10,
                    Code = code,
                    Name = shown,
                    Kind = BudgetReportLineKinds.Formula,
                    Section = BudgetReportSections.Gelir,
                    Year = BudgetReportYearRules.Sum,
                    Formula = formula,
                    Include = false,
                    InUse = true
                };
                CoverLine value = new CoverLine { Code = code, Label = shown, Kind = line.Kind };
                values[code] = value;
                slots.Add(new Slot { Line = line, Value = value });
                ordered.Add(line);
            }
        }

        static void ApplyMapFormulas(List<CoverRowXml.Row> lines, IList<CoverFieldMap.Row> map)
        {
            if (lines == null || map == null)
                return;
            Dictionary<string, string> formulas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null)
                    continue;
                string formula = (row.Formula ?? "").Trim();
                string code = (row.Code ?? "").Trim();
                if (formula.Length == 0 || code.Length == 0)
                    continue;
                formulas[code] = formula;
            }
            foreach (CoverRowXml.Row line in lines)
            {
                if (line == null)
                    continue;
                string formula;
                if (!formulas.TryGetValue(line.Code ?? "", out formula))
                    continue;
                line.Formula = formula;
                line.Kind = BudgetReportLineKinds.Formula;
            }
        }

        /// <summary>XX soneki, formül olmayan satır kodlarının toplamıdır. GDXX yeni GD satırını da alır.</summary>
        static string ExpandPrefixes(string formula, List<Slot> slots)
        {
            if (string.IsNullOrWhiteSpace(formula) || formula.IndexOf("XX", StringComparison.OrdinalIgnoreCase) < 0)
                return formula ?? "";
            List<string> tokens = CoverFormulaEngine.Tokenize(formula);
            System.Text.StringBuilder text = new System.Text.StringBuilder();
            foreach (string token in tokens)
                text.Append(PrefixToken(token) ? PrefixExpr(token, slots) : token);
            return text.ToString();
        }

        static bool PrefixToken(string token)
        {
            return token != null
                && token.Length > 2
                && token.EndsWith("XX", StringComparison.OrdinalIgnoreCase)
                && char.IsLetter(token[0]);
        }

        static string PrefixExpr(string token, List<Slot> slots)
        {
            string prefix = FoldCode(token.Substring(0, token.Length - 2));
            List<string> codes = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (slots != null)
            {
                foreach (Slot slot in slots)
                {
                    if (slot == null || slot.Line == null || IsFormula(slot.Line))
                        continue;
                    string code = (slot.Line.Code ?? "").Trim();
                    if (code.Length == 0 || !seen.Add(code))
                        continue;
                    if (!FoldCode(code).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        continue;
                    codes.Add(code);
                }
            }
            if (codes.Count == 0)
                return "0";
            return "(" + string.Join("+", codes) + ")";
        }

        static string FoldCode(string code)
        {
            return (code ?? "").Trim().Replace('Ç', 'C').Replace('ç', 'C');
        }

        static Func<string, int, decimal> SectionSum(List<Slot> slots)
        {
            return (token, month) =>
            {
                string section = Same(token, "GELIR") ? BudgetReportSections.Gelir : Same(token, "GIDER") ? BudgetReportSections.Gider : "";
                if (section.Length == 0)
                    return 0m;
                decimal total = 0m;
                foreach (Slot slot in slots)
                {
                    if (!slot.Line.Include || !slot.Line.InUse || IsFormula(slot.Line) || Same(slot.Line.Kind, BudgetReportLineKinds.Header))
                        continue;
                    if (!Same(slot.Line.Section, section))
                        continue;
                    total += slot.Value.Months[month];
                }
                return total;
            };
        }

        static decimal RoleSum(string role, int month)
        {
            return string.IsNullOrEmpty(role) || month < 1 ? 0m : 0m;
        }

        static List<Posting>[] LoadCostPostings(int companyId, int year, bool actual)
        {
            List<Posting>[] bags = new List<Posting>[13];
            for (int month = 1; month <= 12; month++)
                bags[month] = new List<Posting>();
            string sql = actual
                ? @"
SELECT LTRIM(RTRIM(ISNULL(i.CostCenterCode, N''))) AS Code,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS GroupCode,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) AS GroupName,
       LTRIM(RTRIM(ISNULL(NULLIF(i.AccountGroupCode, N''), ISNULL(ag.BudgetGroupCode, N'')))) AS AccountGroup,
       i.FiscalMonth AS Ay,
       SUM(ISNULL(i.Debit, 0) - ISNULL(i.Credit, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
OUTER APPLY (
    SELECT TOP 1 cc.BudgetGroupId
    FROM Erp_CostCenter cc WITH (NOLOCK)
    WHERE cc.CompanyId = h.CompanyId AND ISNULL(cc.IsDeleted, 0) = 0
      AND LTRIM(RTRIM(ISNULL(cc.CostCenterCode, N''))) = LTRIM(RTRIM(ISNULL(i.CostCenterCode, N'')))
) cc
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(i.BudgetGroupId, 0), NULLIF(a.BudgetGroupId, 0), NULLIF(cc.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK)
    ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemExpense + @"
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'7'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'8'
  AND ISNULL(i.ProjectCode, N'') <> @K AND ISNULL(p.ProjectCode, N'') <> @K
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) NOT LIKE @Kp
GROUP BY LTRIM(RTRIM(ISNULL(i.CostCenterCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         LTRIM(RTRIM(ISNULL(NULLIF(i.AccountGroupCode, N''), ISNULL(ag.BudgetGroupCode, N'')))),
         i.FiscalMonth"
                : @"
SELECT LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))) AS Code,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS GroupCode,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) AS GroupName,
       LTRIM(RTRIM(ISNULL(ag.BudgetGroupCode, N''))) AS AccountGroup,
       MONTH(i.StartDate) AS Ay,
       SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_CostCenter c WITH (NOLOCK) ON c.RecId = i.CostCenterId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = COALESCE(NULLIF(a.BudgetGroupId, 0), NULLIF(c.BudgetGroupId, 0))
   AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK)
    ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND " + LedgerBudgetSide.ExpenseSql("b") + @"
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'7' AND a.AccountCode < N'8'
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         LTRIM(RTRIM(ISNULL(ag.BudgetGroupCode, N''))),
         MONTH(i.StartDate)";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualCost" : "CoverFieldBudgetCost", sql, Args(companyId, year, actual ? 0 : BudgetManagementConsts.GLAccountBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month < 1 || month > 12)
                    continue;
                bags[month].Add(new Posting
                {
                    Cost = BudgetDb.Str(row["Code"]).Trim(),
                    Group = BudgetDb.Str(row["GroupCode"]).Trim(),
                    GroupName = BudgetDb.Str(row["GroupName"]).Trim(),
                    AccountGroup = BudgetDb.Str(row["AccountGroup"]).Trim(),
                    Amount = BudgetDb.Dec(row["Amt"])
                });
            }
            return bags;
        }

        static Dictionary<string, decimal>[] LoadIncome(int companyId, int year, bool actual)
        {
            Dictionary<string, decimal>[] bags = Bags();
            string sql = actual
                ? @"
SELECT LTRIM(RTRIM(ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')))) AS Code,
       i.FiscalMonth AS Ay, SUM(ISNULL(i.Credit, 0) - ISNULL(i.Debit, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup ag WITH (NOLOCK) ON ag.RecId = NULLIF(a.BudgetGroupId, 0) AND ISNULL(ag.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) >= N'6'
  AND ISNULL(NULLIF(LTRIM(RTRIM(i.AccountCode)), N''), ISNULL(a.AccountCode, N'')) < N'7'
  AND ISNULL(i.ProjectCode, N'') <> @K AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(NULLIF(ag.BudgetGroupCode, N''), ISNULL(i.BudgetGroupCode, N'')))), i.FiscalMonth"
                : @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS Code, MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND LEFT(LTRIM(a.AccountCode), 3) NOT IN (N'610', N'611')
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))), MONTH(i.StartDate)";
            Fill(bags, actual ? "CoverFieldActualIncome" : "CoverFieldBudgetIncome", sql, Args(companyId, year, BudgetManagementConsts.GLAccountBudgetType));
            return bags;
        }

        static void PlaceBudgetDeductions(
            int companyId,
            int year,
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered)
        {
            SetCoverMonths(titles, values, slots, ordered, "GD01", "Satıştan İadeler", LoadBudgetPrefix(companyId, year, "610"));
            SetCoverMonths(titles, values, slots, ordered, "GD02", "Satış İskontoları", LoadBudgetPrefix(companyId, year, "611"));
        }

        static void SetCoverMonths(
            IList<CoverRowTitle.Row> titles,
            Dictionary<string, CoverLine> values,
            List<Slot> slots,
            List<CoverRowXml.Row> ordered,
            string code,
            string name,
            decimal[] amounts)
        {
            if (!HasAmount(amounts))
                return;
            CoverLine line = EnsureLine(code, name, titles, values, slots, ordered);
            if (line == null)
                return;
            for (int month = 1; month <= 12; month++)
                line.Months[month] = amounts[month];
        }

        static bool HasAmount(decimal[] amounts)
        {
            if (amounts == null)
                return false;
            for (int month = 1; month <= 12; month++)
            {
                if (amounts[month] != 0m)
                    return true;
            }
            return false;
        }

        static decimal[] LoadBudgetPrefix(int companyId, int year, string prefix)
        {
            decimal[] months = new decimal[13];
            Dictionary<string, object> extra = Args(companyId, year, BudgetManagementConsts.GLAccountBudgetType);
            extra["P"] = prefix;
            DataTable table = BudgetDb.Query("CoverFieldBudget" + prefix, @"
SELECT MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Amount, 0)) AS Amt
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE b.CompanyId = @C AND b.BudgetType = @T AND (" + LedgerBudgetSide.IncomeSql("b") + " OR " + LedgerBudgetSide.ExpenseSql("b") + @")
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1
  AND LEFT(LTRIM(a.AccountCode), 3) = @P
  AND ISNULL(p.ProjectCode, N'') <> @K
GROUP BY MONTH(i.StartDate)", extra);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Amt"]);
            }
            return months;
        }

        static decimal[] LoadTonnage(int companyId, int year, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemTonnage + @"
GROUP BY i.FiscalMonth"
                : @"
SELECT l.Ay, SUM(l.Kg) AS Amt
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
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualTon" : "CoverFieldBudgetTon", sql,
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row["Amt"]);
            }
            return months;
        }

        static decimal[] LoadRate(int companyId, int year, bool actual)
        {
            decimal[] months = new decimal[13];
            string sql = actual
                ? @"
SELECT i.FiscalMonth AS Ay, ISNULL(i.ForexRate, 0) AS Amt
FROM Erp_BudgetActual h WITH (NOLOCK)
INNER JOIN Erp_BudgetActualItem i WITH (NOLOCK) ON i.BudgetActualId = h.RecId
LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE h.CompanyId = @C AND h.FiscalYear = @Y
  AND ISNULL(h.IsDeleted, 0) = 0 AND ISNULL(h.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType = " + BudgetManagementConsts.ActualItemForex + @"
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'"
                : @"
SELECT MONTH(i.StartDate) AS Ay, ISNULL(i.ForexRate, 0) AS Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND ISNULL(f.ForexCode, N'') LIKE N'%EUR%'";
            DataTable table = BudgetDb.Query(actual ? "CoverFieldActualRate" : "CoverFieldBudgetRate", sql,
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.ForexBudgetType));
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                decimal value = BudgetDb.Dec(row["Amt"]);
                if (month >= 1 && month <= 12 && value != 0m)
                    months[month] = value;
            }
            return months;
        }

        static void Fill(Dictionary<string, decimal>[] bags, string name, string sql, Dictionary<string, object> args)
        {
            DataTable table = BudgetDb.Query(name, sql, args);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                string code = BudgetDb.Str(row["Code"]).Trim();
                if (month < 1 || month > 12 || code.Length == 0)
                    continue;
                decimal current;
                bags[month].TryGetValue(code, out current);
                bags[month][code] = current + BudgetDb.Dec(row["Amt"]);
            }
        }

        static Dictionary<string, object> Args(int companyId, int year, int budgetType)
        {
            Dictionary<string, object> args = BudgetDb.Args(
                "C", companyId,
                "Y", year,
                "K", BudgetManagementConsts.CanteenProjectCode,
                "Kp", BudgetManagementConsts.CanteenProjectCode + "%");
            if (budgetType > 0)
                args["T"] = budgetType;
            return args;
        }

        static Dictionary<string, decimal>[] Bags()
        {
            Dictionary<string, decimal>[] bags = new Dictionary<string, decimal>[13];
            for (int month = 1; month <= 12; month++)
                bags[month] = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            return bags;
        }

        static DataTable Grid()
        {
            DataTable table = new DataTable();
            table.Columns.Add("Sira", typeof(int));
            table.Columns.Add("Kod", typeof(string));
            table.Columns.Add("Kalem", typeof(string));
            for (int month = 1; month <= 12; month++)
                table.Columns.Add("M" + month.ToString(CultureInfo.InvariantCulture), typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            BudgetGridTone.Ensure(table);
            return table;
        }

        static string ValueKind(CoverRowXml.Row line)
        {
            if (line == null)
                return "";
            if (Same(line.Section, BudgetReportSections.Tonaj))
                return "Qty";
            if (Same(line.Section, BudgetReportSections.Kur))
                return "Rate";
            return "";
        }

        static string NumberFormat(string kind)
        {
            if (kind == "Qty")
                return BudgetGridTone.Qty;
            if (kind == "Rate")
                return BudgetGridTone.Rate;
            return BudgetGridTone.Money;
        }

        static bool Quiet(List<Posting>[] bags)
        {
            if (bags == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (bags[month] != null && bags[month].Count > 0)
                    return false;
            }
            return true;
        }

        static bool Quiet(Dictionary<string, decimal>[] bags)
        {
            if (bags == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (bags[month] != null && bags[month].Count > 0)
                    return false;
            }
            return true;
        }

        static bool Quiet(decimal[] values)
        {
            if (values == null)
                return true;
            for (int month = 1; month <= 12; month++)
            {
                if (values[month] != 0m)
                    return false;
            }
            return true;
        }

        static decimal SumMonths(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }

        static decimal Average(decimal[] months)
        {
            decimal total = 0m;
            int count = 0;
            for (int month = 1; month <= 12; month++)
            {
                if (months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static bool IsFormula(CoverRowXml.Row line)
        {
            return line != null && Same(line.Kind, BudgetReportLineKinds.Formula);
        }

        static bool Same(string left, string right)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }

        sealed class Slot
        {
            public CoverRowXml.Row Line;
            public CoverLine Value;
        }
    }
}
