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
    }
}
