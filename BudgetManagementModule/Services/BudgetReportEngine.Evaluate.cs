using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetReportEngine
    {
        static List<BudgetReportResultRow> EvaluateReport(
            ReportDef report,
            Dictionary<string, ReportDef> reports,
            FactBundle facts,
            Dictionary<string, List<BudgetReportResultRow>> cache,
            BudgetReportRunResult ui,
            bool applyUiKeys)
        {
            List<BudgetReportResultRow> rows = new List<BudgetReportResultRow>();
            Dictionary<string, List<BudgetReportResultRow>> byCode = new Dictionary<string, List<BudgetReportResultRow>>(StringComparer.OrdinalIgnoreCase);
            SheetKeySheet ggSheet = null;

            foreach (LineDef line in report.Lines.OrderBy(l => l.SortOrder).ThenBy(l => l.RecId))
            {
                if (string.Equals(line.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                {
                    BudgetReportResultRow hdr = NewRow(line, line.Label, null, null);
                    rows.Add(hdr);
                    byCode[line.LineCode] = new List<BudgetReportResultRow> { hdr };
                    continue;
                }

                List<BudgetReportResultRow> produced = new List<BudgetReportResultRow>();
                BudgetReportResultRow formulaRow = null;
                foreach (SourceDef src in line.Sources)
                {
                    if (src.Sign != 1 && src.Sign != -1)
                        throw new InvalidOperationException(SLanguage.GetString("Kaynak işareti yalnız +1 veya -1 olabilir: ") + line.LineCode);

                    if (string.Equals(src.SourceKind, BudgetReportSourceKinds.Fact, StringComparison.OrdinalIgnoreCase))
                    {
                        if (report.ReportLevel > BudgetReportLevels.Genel)
                            throw new InvalidOperationException(SLanguage.GetString("Üst katmanda Fact kaynağı yasaktır: ") + line.LineCode);
                        produced.AddRange(ExpandFact(line, src, facts, applyUiKeys ? ui : null));
                    }
                    else if (string.Equals(src.SourceKind, BudgetReportSourceKinds.ReportLine, StringComparison.OrdinalIgnoreCase))
                    {
                        produced.AddRange(ExpandReportLine(line, src, report, reports, facts, cache, ui));
                    }
                    else if (string.Equals(src.SourceKind, BudgetReportSourceKinds.Formula, StringComparison.OrdinalIgnoreCase))
                    {
                        BudgetReportResultRow part = EvalFormula(line, src, report, reports, facts, cache, byCode, ref ggSheet);
                        if (formulaRow == null)
                            formulaRow = part;
                        else
                        {
                            for (int m = 1; m <= 12; m++)
                                formulaRow.Months[m] += part.Months[m];
                        }
                    }
                }

                if (formulaRow != null)
                    produced.Add(formulaRow);

                if (formulaRow == null && ClosesSources(line) && produced.Count > 1)
                    produced = new List<BudgetReportResultRow> { SumSources(line, produced) };

                if (produced.Count == 0 && !string.Equals(line.LineKind, BudgetReportLineKinds.Header, StringComparison.OrdinalIgnoreCase))
                {
                    BudgetReportResultRow empty = NewRow(line, line.Label, null, null);
                    ApplyYear(empty);
                    produced.Add(empty);
                }

                if (produced.Count == 1)
                {
                    string defined = DefinedGroupCode(line);
                    if (!string.IsNullOrWhiteSpace(defined))
                        produced[0].MainGroupCode = defined;
                }

                foreach (BudgetReportResultRow r in produced)
                {
                    ApplyYear(r);
                    rows.Add(r);
                }
                byCode[line.LineCode] = produced;
            }
            return rows;
        }

        static bool ClosesSources(LineDef line)
        {
            string expand = (line.ExpandMode ?? string.Empty).Trim();
            return expand.Length == 0
                || string.Equals(expand, BudgetReportExpandModes.None, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Kapak kalemi birden fazla Bütçe Raporu satırını okur. ExpandMode None iken hepsi tek satırda toplanır.
        /// DETERJAN, YIKAMA_DET ile KURU_DET toplamıdır ve adı Deterjan Giderleri kalır.
        /// </summary>
        static BudgetReportResultRow SumSources(LineDef line, List<BudgetReportResultRow> parts)
        {
            BudgetReportResultRow row = NewRow(line, line.Label, null, null);
            foreach (BudgetReportResultRow part in parts)
            {
                for (int month = 1; month <= 12; month++)
                    row.Months[month] += part.Months[month];
                AddGroupCode(row, part.MainGroupCode);
            }
            return row;
        }

        static string DefinedGroupCode(LineDef line)
        {
            if (line == null)
                return string.Empty;
            List<string> codes = new List<string>();
            foreach (SourceDef source in line.Sources)
            {
                foreach (MemberDef member in source.Members)
                {
                    if (string.Equals(member.MemberKind, BudgetReportMemberKinds.MainGroup, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(member.MemberKind, BudgetReportMemberKinds.ReportCard, StringComparison.OrdinalIgnoreCase))
                        AddCode(codes, member.MemberCode);
                    else if (string.Equals(member.MemberKind, BudgetReportMemberKinds.CostCenter, StringComparison.OrdinalIgnoreCase))
                        AddCode(codes, CostGroup(member.MemberCode));
                }
                AddFormulaGroups(codes, source.Formula);
            }
            return string.Join(", ", codes);
        }

        static void AddGroupCode(BudgetReportResultRow row, string code)
        {
            if (row == null || string.IsNullOrWhiteSpace(code))
                return;
            if (string.IsNullOrWhiteSpace(row.MainGroupCode))
            {
                row.MainGroupCode = code.Trim();
                return;
            }
            List<string> codes = new List<string>();
            foreach (string part in row.MainGroupCode.Split(','))
                AddCode(codes, part);
            foreach (string part in code.Split(','))
                AddCode(codes, part);
            row.MainGroupCode = string.Join(", ", codes);
        }

        static void AddFormulaGroups(List<string> codes, string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return;
            int index = 0;
            while (index < formula.Length)
            {
                int at = formula.IndexOf("GG.", index, StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                    return;
                int start = at + 3;
                int end = start;
                while (end < formula.Length && IsGroupChar(formula[end]))
                    end++;
                AddGroupToken(codes, formula.Substring(start, end - start));
                index = end;
            }
        }

        static void AddGroupToken(List<string> codes, string token)
        {
            string text = (token ?? string.Empty).Trim();
            if (text.Length == 0 || text == "*" || text.StartsWith("T:", StringComparison.OrdinalIgnoreCase))
                return;
            if (text.StartsWith("HESAP", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("IADE", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("ISKONTO", StringComparison.OrdinalIgnoreCase)
                || text.Equals("TONAJ", StringComparison.OrdinalIgnoreCase)
                || text.Equals("KUR", StringComparison.OrdinalIgnoreCase))
                return;
            if (text.StartsWith("D:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("C:", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(2);
            int bar = text.IndexOf('|');
            if (bar >= 0)
                text = text.Substring(0, bar);
            int colon = text.IndexOf(':');
            if (colon >= 0)
                text = text.Substring(0, colon);
            AddCode(codes, text);
        }

        static bool IsGroupChar(char value)
        {
            return char.IsLetterOrDigit(value) || value == '_' || value == ':' || value == '|' || value == '*';
        }

        static void AddCode(List<string> codes, string code)
        {
            string text = (code ?? string.Empty).Trim();
            if (text.Length == 0 || text == "*")
                return;
            for (int i = 0; i < codes.Count; i++)
            {
                if (string.Equals(codes[i], text, StringComparison.OrdinalIgnoreCase))
                    return;
            }
            codes.Add(text);
        }

        static string CostGroup(string costCenterCode)
        {
            string code = (costCenterCode ?? string.Empty).Trim();
            if (code.Length == 0)
                return string.Empty;
            Dictionary<string, string> map = CostGroups();
            string group;
            return map.TryGetValue(code, out group) ? group : string.Empty;
        }

        static Dictionary<string, string> CostGroups()
        {
            int companyId = BudgetDb.CompanyId;
            lock (LiveGate)
            {
                Dictionary<string, string> cached;
                if (companyId > 0 && CostGroupsByCompany.TryGetValue(companyId, out cached))
                    return cached;
            }
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (companyId > 0)
            {
                DataTable table = BudgetDb.Query("ButceAnaGrupMasraf", @"
SELECT ISNULL(c.CostCenterCode, N'') Code, ISNULL(g.BudgetGroupCode, N'') GroupCode
FROM Erp_CostCenter c WITH (NOLOCK)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
  ON g.RecId = NULLIF(c.BudgetGroupId, 0) AND ISNULL(g.IsDeleted, 0) = 0
WHERE c.CompanyId = @C AND ISNULL(c.IsDeleted, 0) = 0", BudgetDb.Args("C", companyId));
                foreach (DataRow row in table.Rows)
                {
                    string code = BudgetDb.Str(row["Code"]).Trim();
                    string group = BudgetDb.Str(row["GroupCode"]).Trim();
                    if (code.Length > 0 && group.Length > 0 && !map.ContainsKey(code))
                        map[code] = group;
                }
            }
            if (companyId > 0)
            {
                lock (LiveGate)
                    CostGroupsByCompany[companyId] = map;
            }
            return map;
        }

        static BudgetReportResultRow NewRow(LineDef line, string label, string account, string costCenter)
        {
            return new BudgetReportResultRow
            {
                Marker = line.Marker,
                LineCode = line.LineCode,
                Label = label ?? line.Label,
                Account = account,
                CostCenter = costCenter,
                Section = line.Section,
                IncludeInTotal = line.IncludeInTotal,
                ValueKind = line.ValueKind,
                YearRule = line.YearRule,
                LineKind = line.LineKind,
                ExpandMode = line.ExpandMode
            };
        }

        static void ApplyYear(BudgetReportResultRow row)
        {
            if (string.Equals(row.YearRule, BudgetReportYearRules.AverageNonZero, StringComparison.OrdinalIgnoreCase))
            {
                int n = 0;
                decimal sum = 0m;
                for (int m = 1; m <= 12; m++)
                {
                    if (row.Months[m] != 0m)
                    {
                        sum += row.Months[m];
                        n++;
                    }
                }
                row.YearValue = n == 0 ? 0m : Math.Round(sum / n, 6, MidpointRounding.AwayFromZero);
            }
            else if (string.Equals(row.YearRule, BudgetReportYearRules.Recompute, StringComparison.OrdinalIgnoreCase)
                     && !string.IsNullOrWhiteSpace(row.Formula))
            {
                // Year already set by formula evaluator for Recompute
            }
            else
            {
                decimal sum = 0m;
                for (int m = 1; m <= 12; m++)
                    sum += row.Months[m];
                row.YearValue = sum;
            }
        }
    }
}
