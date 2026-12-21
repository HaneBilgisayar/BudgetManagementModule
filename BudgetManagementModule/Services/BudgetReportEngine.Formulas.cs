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
        static BudgetReportResultRow EvalFormula(
            LineDef line, SourceDef src, ReportDef report,
            Dictionary<string, ReportDef> reports, FactBundle facts,
            Dictionary<string, List<BudgetReportResultRow>> cache,
            Dictionary<string, List<BudgetReportResultRow>> byCode,
            ref SheetKeySheet ggSheet)
        {
            BudgetReportResultRow row = NewRow(line, line.Label, null, null);
            row.Formula = src.Formula;
            string formula = src.Formula ?? string.Empty;
            if (SheetFormula.IsSheet(formula))
            {
                try
                {
                    if (ggSheet == null)
                        ggSheet = BuildGelirGiderSheet(facts, reports, cache);
                    SheetKeySheet tb = SourceSheet(report, reports, cache);
                    SheetKeySheet self = LineSheet(byCode);
                    for (int m = 1; m <= 12; m++)
                        row.Months[m] = SheetFormula.Eval(formula, m, ggSheet, tb, self) * src.Sign;
                }
                catch (Exception ex)
                {
                    throw FormulaError("Formül hatası (", line.LineCode, ex);
                }
                decimal year = 0m;
                for (int m = 1; m <= 12; m++)
                    year += row.Months[m];
                row.YearValue = year;
                return row;
            }

            Dictionary<string, CoverLine> values = ToCoverValues(byCode);
            string unknown;
            try
            {
                unknown = UnknownFormulaCode(formula, values);
            }
            catch (Exception ex)
            {
                throw FormulaError("Formül hatası (", line.LineCode, ex);
            }
            if (unknown != null)
                throw new InvalidOperationException(SLanguage.GetString("Bilinmeyen satır kodu: ") + unknown + " (" + line.LineCode + ")");

            decimal RoleSum(string token, int month) => RoleMonth(report.Lines, byCode, token, month);
            decimal SectionSum(string token, int month) => SectionMonth(report.Lines, byCode, token, month);

            for (int m = 1; m <= 12; m++)
            {
                try
                {
                    row.Months[m] = CoverFormulaEngine.EvalMonth(formula, m, values, RoleSum, SectionSum) * src.Sign;
                }
                catch (Exception ex)
                {
                    throw FormulaError("Formül hatası (", line.LineCode, ex);
                }
            }

            if (string.Equals(line.YearRule, BudgetReportYearRules.Recompute, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    row.YearValue = CoverFormulaEngine.EvalYear(
                        formula, values, RoleSum, SectionSum,
                        id => YearOf(id, report.Lines, byCode, values)) * src.Sign;
                }
                catch (Exception ex)
                {
                    throw FormulaError("Yıl formül hatası (", line.LineCode, ex);
                }
            }
            return row;
        }

        static InvalidOperationException FormulaError(string prefix, string lineCode, Exception inner)
        {
            return new InvalidOperationException(SLanguage.GetString(prefix) + lineCode + "): " + inner.Message, inner);
        }

        static readonly HashSet<string> FormulaTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "GELIR", "GIDER", "DIGER", "IADE", "ISKONTO", "AMORT", "FINANS",
            "ABS", "DIV", "PCT", "SUM", "AVG", "Y"
        };

        static string UnknownFormulaCode(string formula, Dictionary<string, CoverLine> values)
        {
            foreach (string token in CoverFormulaEngine.Tokenize(formula))
            {
                if (token.Length == 0 || !char.IsLetter(token[0]))
                    continue;
                if (FormulaTokens.Contains(token))
                    continue;
                if (!values.ContainsKey(token))
                    return token;
            }
            return null;
        }

        static Dictionary<string, CoverLine> ToCoverValues(Dictionary<string, List<BudgetReportResultRow>> byCode)
        {
            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, List<BudgetReportResultRow>> kv in byCode)
            {
                CoverLine cl = new CoverLine { Code = kv.Key, Label = kv.Key, Months = new decimal[13] };
                foreach (BudgetReportResultRow r in kv.Value)
                {
                    for (int m = 1; m <= 12; m++)
                        cl.Months[m] += r.Months[m];
                }
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += cl.Months[m];
                cl.Total = total;
                values[kv.Key] = cl;
            }
            return values;
        }

        static decimal SectionMonth(List<LineDef> lines, Dictionary<string, List<BudgetReportResultRow>> byCode, string token, int month)
        {
            string section = string.Equals(token, "GIDER", StringComparison.OrdinalIgnoreCase)
                ? BudgetReportSections.Gider : BudgetReportSections.Gelir;
            string headerCode = section == BudgetReportSections.Gider ? "GIDER_HDR" : "GELIR_HDR";
            string totalCode = section == BudgetReportSections.Gider ? "GIDER_TOP" : "GELIR_TOP";
            int headerOrder = lines.FirstOrDefault(t => string.Equals(t.LineCode, headerCode, StringComparison.OrdinalIgnoreCase))?.SortOrder ?? int.MinValue;
            int totalOrder = lines.FirstOrDefault(t => string.Equals(t.LineCode, totalCode, StringComparison.OrdinalIgnoreCase))?.SortOrder ?? int.MaxValue;
            decimal sum = 0m;
            foreach (LineDef def in lines)
            {
                if (def.SortOrder <= headerOrder || def.SortOrder >= totalOrder)
                    continue;
                if (!string.Equals(def.Section, section, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.Equals(def.LineKind, BudgetReportLineKinds.Detail, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!def.IncludeInTotal)
                    continue;
                if (!byCode.TryGetValue(def.LineCode, out List<BudgetReportResultRow> list))
                    continue;
                foreach (BudgetReportResultRow r in list)
                    sum += r.Months[month];
            }
            return sum;
        }

        static decimal RoleMonth(List<LineDef> lines, Dictionary<string, List<BudgetReportResultRow>> byCode, string token, int month)
        {
            string role = (token ?? string.Empty).ToUpperInvariant() switch
            {
                "DIGER" => CoverRoles.DigerFaaliyet,
                "IADE" => CoverRoles.Iade,
                "ISKONTO" => CoverRoles.Iskonto,
                "AMORT" => CoverRoles.Amortisman,
                "FINANS" => CoverRoles.Finansman,
                _ => CoverRoles.Yok
            };
            if (role == CoverRoles.Yok)
                return 0m;
            decimal sum = 0m;
            foreach (LineDef def in lines.Where(t => string.Equals(t.Role, role, StringComparison.OrdinalIgnoreCase)))
            {
                if (!byCode.TryGetValue(def.LineCode, out List<BudgetReportResultRow> list))
                    continue;
                foreach (BudgetReportResultRow r in list)
                    sum += r.Months[month];
            }
            return sum;
        }

        static decimal YearOf(
            string id, List<LineDef> lines, Dictionary<string, List<BudgetReportResultRow>> byCode, Dictionary<string, CoverLine> values)
        {
            if (string.Equals(id, "GELIR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "GIDER", StringComparison.OrdinalIgnoreCase))
            {
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += SectionMonth(lines, byCode, id, m);
                return total;
            }
            if (string.Equals(id, "DIGER", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "IADE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "ISKONTO", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "AMORT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "FINANS", StringComparison.OrdinalIgnoreCase))
            {
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += RoleMonth(lines, byCode, id, m);
                return total;
            }
            return values.TryGetValue(id, out CoverLine line) ? line.Total : 0m;
        }
    }
}
