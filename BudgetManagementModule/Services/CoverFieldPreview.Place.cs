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

    }
}
