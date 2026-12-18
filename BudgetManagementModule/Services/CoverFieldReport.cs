using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;
using BudgetManagementModule.Parameters;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe Kapak yerleşiminde kapak alan raporu. Satır ve tutar, Kapak Rapor Alan Tanımından gelir.
    /// </summary>
    public static class CoverFieldReport
    {
        public static BudgetReportRunResult Run(int companyId, int year, bool includeActual)
        {
            BudgetReportRunResult result = new BudgetReportRunResult();
            try
            {
                BudgetManagementParameters parameters = BudgetDb.Session?.ParamService?.GetParameterClass<BudgetManagementParameters>();
                string mapError;
                List<CoverFieldMap.Row> map = CoverFieldMap.Open(parameters?.CoverFieldMapXml, out mapError);
                string budgetError;
                List<CoverRowXml.Row> budgetLines = CoverRowXml.Open(parameters?.BudgetCoverRowXml, "Bütçe Kapak", out budgetError);
                string actualError;
                List<CoverRowXml.Row> actualLines = CoverRowXml.Open(parameters?.ActualCoverRowXml, "Fiili Kapak", out actualError);
                string titleError;
                List<CoverRowTitle.Row> titles = CoverRowTitle.Load(companyId, out titleError);

                string note;
                DataTable budget = CoverFieldPreview.Build(companyId, year, false, budgetLines, map, titles, out note);
                DataTable actual = includeActual
                    ? CoverFieldPreview.Build(companyId, year, true, actualLines, map, titles, out note)
                    : null;

                Dictionary<string, CoverRowXml.Row> specs = new Dictionary<string, CoverRowXml.Row>(StringComparer.OrdinalIgnoreCase);
                Remember(specs, budgetLines);
                Remember(specs, actualLines);

                Dictionary<string, BudgetReportResultRow> rows = new Dictionary<string, BudgetReportResultRow>(StringComparer.OrdinalIgnoreCase);
                Absorb(rows, budget, false, specs, map);
                Absorb(rows, actual, true, specs, map);
                HashSet<string> chosen = ChosenFields(map);
                List<string> unused = new List<string>();
                foreach (string code in rows.Keys)
                {
                    if (!chosen.Contains(code))
                        unused.Add(code);
                }
                foreach (string code in unused)
                    rows.Remove(code);

                List<BudgetReportResultRow> lines = new List<BudgetReportResultRow>(rows.Values);
                AddHeaders(result, map, lines);
                result.Rows.AddRange(lines);
                result.Rows.Sort(Order);
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
            }
            return result;
        }

        static HashSet<string> ChosenFields(IList<CoverFieldMap.Row> map)
        {
            HashSet<string> chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (map == null)
                return chosen;
            foreach (CoverFieldMap.Row row in map)
            {
                if (row == null)
                    continue;
                AddCode(chosen, row.BudgetField);
                AddCode(chosen, row.ActualField);
                if (CoverFieldMap.FinanceTotal(row.Code) || !string.IsNullOrWhiteSpace(row.Formula))
                    AddCode(chosen, row.Code);
            }
            return chosen;
        }

        static void AddCode(HashSet<string> codes, string value)
        {
            string code = (value ?? "").Trim();
            if (code.Length > 0)
                codes.Add(code);
        }

        static void AddHeaders(BudgetReportRunResult result, IList<CoverFieldMap.Row> map, IList<BudgetReportResultRow> lines)
        {
            if (result == null || map == null || lines == null || lines.Count == 0)
                return;
            List<CoverFieldMap.Row> headers = new List<CoverFieldMap.Row>();
            foreach (CoverFieldMap.Row field in map)
            {
                if (field != null && string.IsNullOrWhiteSpace(field.Code) && !string.IsNullOrWhiteSpace(field.Marker))
                    headers.Add(field);
            }
            headers.Sort((left, right) => left.ReportSort.CompareTo(right.ReportSort));
            for (int index = 0; index < headers.Count; index++)
            {
                int start = headers[index].ReportSort;
                int end = index + 1 < headers.Count ? headers[index + 1].ReportSort : int.MaxValue;
                bool used = false;
                foreach (BudgetReportResultRow line in lines)
                {
                    if (line != null && line.Sira >= start && line.Sira < end)
                    {
                        used = true;
                        break;
                    }
                }
                if (!used)
                    continue;
                result.Rows.Add(new BudgetReportResultRow
                {
                    Sira = start,
                    Label = headers[index].Marker.Trim(),
                    LineKind = BudgetReportLineKinds.Header,
                    Section = HeaderSection(headers[index].Marker),
                    YearRule = BudgetReportYearRules.Sum,
                    ValueKind = BudgetReportValueKinds.Amount
                });
            }
        }

        static void Remember(Dictionary<string, CoverRowXml.Row> specs, IList<CoverRowXml.Row> lines)
        {
            if (lines == null)
                return;
            foreach (CoverRowXml.Row line in lines)
            {
                if (line == null || string.IsNullOrWhiteSpace(line.Code))
                    continue;
                specs[line.Code.Trim()] = line;
            }
        }

        static void Absorb(
            Dictionary<string, BudgetReportResultRow> rows,
            DataTable table,
            bool actual,
            Dictionary<string, CoverRowXml.Row> specs,
            IList<CoverFieldMap.Row> map)
        {
            if (table == null)
                return;
            foreach (DataRow data in table.Rows)
            {
                if (data.RowState == DataRowState.Deleted)
                    continue;
                string code = Text(data, "Kod");
                if (code.Length == 0)
                    continue;
                BudgetReportResultRow row;
                if (!rows.TryGetValue(code, out row))
                {
                    row = Create(code, data, specs, map);
                    rows[code] = row;
                }
                decimal total = data.IsNull("Total") ? 0m : Convert.ToDecimal(data["Total"]);
                for (int month = 1; month <= 12; month++)
                {
                    string column = "M" + month.ToString(CultureInfo.InvariantCulture);
                    decimal value = data.Table.Columns.Contains(column) && !data.IsNull(column)
                        ? Convert.ToDecimal(data[column])
                        : 0m;
                    if (actual)
                        row.ActualMonths[month] = value;
                    else
                        row.Months[month] = value;
                }
                if (actual)
                    row.ActualYear = total;
                else
                    row.YearValue = total;
            }
        }

        static BudgetReportResultRow Create(
            string code,
            DataRow data,
            Dictionary<string, CoverRowXml.Row> specs,
            IList<CoverFieldMap.Row> map)
        {
            CoverRowXml.Row spec;
            specs.TryGetValue(code, out spec);
            CoverFieldMap.Row field = Find(map, code);
            string section = SectionOf(code, spec, field);
            bool formula = spec != null && string.Equals(spec.Kind, BudgetReportLineKinds.Formula, StringComparison.OrdinalIgnoreCase);
            string year = spec != null && !string.IsNullOrWhiteSpace(spec.Year) ? spec.Year : BudgetReportYearRules.Sum;
            if (string.Equals(section, BudgetReportSections.Kur, StringComparison.OrdinalIgnoreCase))
                year = BudgetReportYearRules.AverageNonZero;
            int sira = data.Table.Columns.Contains("Sira") && !data.IsNull("Sira") ? Convert.ToInt32(data["Sira"]) : 0;
            if (sira <= 0 && field != null)
                sira = field.ReportSort;
            return new BudgetReportResultRow
            {
                Sira = sira,
                LineCode = code,
                MainGroupCode = code,
                Label = Text(data, "Kalem").Length == 0 ? code : Text(data, "Kalem"),
                Section = section,
                LineKind = formula ? BudgetReportLineKinds.Formula : BudgetReportLineKinds.Detail,
                YearRule = year,
                ValueKind = ValueKind(section),
                IncludeInTotal = spec == null || spec.Include,
                Tone = TotalColor(code) ? BudgetGridTone.SameAs24 : (PlainAmount(code) ? BudgetGridTone.Plain : null)
            };
        }

        static CoverFieldMap.Row Find(IList<CoverFieldMap.Row> map, string code)
        {
            if (map == null)
                return null;
            foreach (CoverFieldMap.Row row in map)
            {
                if (row != null && string.Equals((row.Code ?? "").Trim(), code, StringComparison.OrdinalIgnoreCase))
                    return row;
            }
            return null;
        }

        static string SectionOf(string code, CoverRowXml.Row spec, CoverFieldMap.Row field)
        {
            if (spec != null && !string.IsNullOrWhiteSpace(spec.Section))
                return spec.Section;
            string marker = field == null ? "" : (field.Marker ?? "").Trim();
            if (string.Equals(marker, "Hizmet", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Tonaj;
            if (string.Equals(marker, "Döviz", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Kur;
            if (string.Equals(marker, "Gelirler", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GL", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "SFKG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "NETGELIR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "NETKG", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "DVKG", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gelir;
            if (string.Equals(marker, "Giderler", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GD", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith("GC", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gider;
            return BudgetReportSections.Sonuc;
        }

        static string HeaderSection(string marker)
        {
            if (string.Equals((marker ?? "").Trim(), "Gelirler", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gelir;
            if (string.Equals((marker ?? "").Trim(), "Giderler", StringComparison.OrdinalIgnoreCase))
                return BudgetReportSections.Gider;
            return "";
        }

        static bool TotalColor(string code)
        {
            string key = Fold(code);
            return key == "GDTOP" || key == "GCTOP";
        }

        static bool PlainAmount(string code)
        {
            string key = Fold(code);
            return key.StartsWith("KP", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("GC", StringComparison.OrdinalIgnoreCase);
        }

        static string Fold(string code)
        {
            return (code ?? "").Trim().Replace('Ç', 'C').Replace('ç', 'C');
        }

        static string ValueKind(string section)
        {
            if (string.Equals(section, BudgetReportSections.Tonaj, StringComparison.OrdinalIgnoreCase))
                return BudgetReportValueKinds.Quantity;
            if (string.Equals(section, BudgetReportSections.Kur, StringComparison.OrdinalIgnoreCase))
                return BudgetReportValueKinds.ForexRate;
            return BudgetReportValueKinds.Amount;
        }

        static int Order(BudgetReportResultRow left, BudgetReportResultRow right)
        {
            int order = left.Sira.CompareTo(right.Sira);
            if (order != 0)
                return order;
            bool leftHeader = string.Equals(left.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase);
            bool rightHeader = string.Equals(right.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase);
            if (leftHeader == rightHeader)
                return string.Compare(left.LineCode, right.LineCode, StringComparison.OrdinalIgnoreCase);
            return leftHeader ? -1 : 1;
        }

        static string Text(DataRow row, string column)
        {
            if (row == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return "";
            return Convert.ToString(row[column]).Trim();
        }
    }
}
