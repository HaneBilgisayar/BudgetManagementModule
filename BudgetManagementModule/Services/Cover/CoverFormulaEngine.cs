using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Kapak şablon formül dili: satır kodları, GELIR/GIDER/DIGER/IADE/ISKONTO/AMORT/FINANS,
    /// + - ABS DIV PCT SUM AVG Y. Payda 0 → 0.
    /// </summary>
    public static class CoverFormulaEngine
    {
        static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "GELIR", "GIDER", "DIGER", "IADE", "ISKONTO", "AMORT", "FINANS",
            "ABS", "DIV", "PCT", "SUM", "AVG", "Y"
        };

        public static string Validate(string formula, IReadOnlyDictionary<string, CoverTemplateLine> lines, string selfCode, bool yearContext)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return null;
            try
            {
                List<string> tokens = Tokenize(formula);
                ParseExpr(tokens, 0, out int end);
                if (end != tokens.Count)
                    return "Formül tam çözümlenemedi: " + formula;
                foreach (string id in Identifiers(tokens))
                {
                    if (Keywords.Contains(id))
                        continue;
                    if (!lines.TryGetValue(id, out CoverTemplateLine target))
                        return "Bilinmeyen satır kodu: " + id;
                    if (!target.InUse)
                        return "Kullanım dışı satır kodu: " + id;
                    if (string.Equals(id, selfCode, StringComparison.OrdinalIgnoreCase))
                        return "Formül kendi satırını çağıramaz: " + id;
                }
                if (HasCycle(selfCode, formula, lines, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                    return "Döngüsel formül: " + selfCode;
                if (!yearContext && tokens.Any(t => IsFn(t, "SUM") || IsFn(t, "AVG") || IsFn(t, "Y")))
                    return "SUM/AVG/Y yalnız yıl formülünde kullanılabilir.";
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static decimal EvalMonth(
            string formula,
            int month,
            IReadOnlyDictionary<string, CoverLine> values,
            Func<string, int, decimal> roleSum,
            Func<string, int, decimal> sectionSum)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return 0m;
            return Eval(Tokenize(formula), 0, out _, month, false, values, roleSum, sectionSum, null);
        }

        public static decimal EvalYear(
            string formula,
            IReadOnlyDictionary<string, CoverLine> values,
            Func<string, int, decimal> roleSum,
            Func<string, int, decimal> sectionSum,
            Func<string, decimal> yearOf)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return 0m;
            return Eval(Tokenize(formula), 0, out _, 0, true, values, roleSum, sectionSum, yearOf);
        }

        static bool HasCycle(string code, string formula, IReadOnlyDictionary<string, CoverTemplateLine> lines, HashSet<string> stack)
        {
            if (!stack.Add(code))
                return true;
            foreach (string id in Identifiers(Tokenize(formula ?? string.Empty)))
            {
                if (Keywords.Contains(id))
                    continue;
                if (!lines.TryGetValue(id, out CoverTemplateLine other))
                    continue;
                if (other.SourceKind != CoverSourceKinds.Formula)
                    continue;
                if (HasCycle(id, other.Formula, lines, stack))
                    return true;
                if (!string.IsNullOrWhiteSpace(other.YearFormula) && HasCycle(id, other.YearFormula, lines, stack))
                    return true;
            }
            stack.Remove(code);
            return false;
        }

        static IEnumerable<string> Identifiers(List<string> tokens)
        {
            foreach (string t in tokens)
            {
                if (t.Length > 0 && char.IsLetter(t[0]))
                    yield return t;
            }
        }

        static bool IsFn(string token, string name)
        {
            return string.Equals(token, name, StringComparison.OrdinalIgnoreCase);
        }

        public static List<string> Tokenize(string formula)
        {
            List<string> tokens = new List<string>();
            string text = formula ?? string.Empty;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                if (c == '+' || c == '-' || c == '*' || c == '/' || c == '(' || c == ')' || c == ',')
                {
                    tokens.Add(c.ToString());
                    i++;
                    continue;
                }
                if (char.IsDigit(c) || c == '.')
                {
                    int start = i;
                    i++;
                    while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.'))
                        i++;
                    tokens.Add(text.Substring(start, i - start));
                    continue;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    i++;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_'))
                        i++;
                    tokens.Add(text.Substring(start, i - start));
                    continue;
                }
                throw new InvalidOperationException("Geçersiz karakter: " + SheetFormula.Describe(c));
            }
            return tokens;
        }

        static int ParseExpr(List<string> tokens, int index, out int end)
        {
            ParseTerm(tokens, index, out int mid);
            while (mid < tokens.Count && (tokens[mid] == "+" || tokens[mid] == "-"))
                ParseTerm(tokens, mid + 1, out mid);
            end = mid;
            return end;
        }

        static int ParseTerm(List<string> tokens, int index, out int end)
        {
            ParseFactor(tokens, index, out int mid);
            while (mid < tokens.Count && (tokens[mid] == "*" || tokens[mid] == "/"))
                ParseFactor(tokens, mid + 1, out mid);
            end = mid;
            return end;
        }

        static int ParseFactor(List<string> tokens, int index, out int end)
        {
            if (index >= tokens.Count)
                throw new InvalidOperationException("Formül eksik.");
            string t = tokens[index];
            if (t == "+" || t == "-")
                return ParseFactor(tokens, index + 1, out end);
            if (t == "(")
            {
                ParseExpr(tokens, index + 1, out int mid);
                if (mid >= tokens.Count || tokens[mid] != ")")
                    throw new InvalidOperationException("Kapanmayan parantez.");
                end = mid + 1;
                return end;
            }
            if (IsFn(t, "ABS") || IsFn(t, "DIV") || IsFn(t, "PCT") || IsFn(t, "SUM") || IsFn(t, "AVG") || IsFn(t, "Y"))
            {
                if (index + 1 >= tokens.Count || tokens[index + 1] != "(")
                    throw new InvalidOperationException(t + " sonrası '(' beklenir.");
                int mid = index + 2;
                ParseExpr(tokens, mid, out mid);
                if (IsFn(t, "DIV") || IsFn(t, "PCT"))
                {
                    if (mid >= tokens.Count || tokens[mid] != ",")
                        throw new InvalidOperationException(t + " iki argüman ister.");
                    ParseExpr(tokens, mid + 1, out mid);
                }
                if (mid >= tokens.Count || tokens[mid] != ")")
                    throw new InvalidOperationException(t + " kapanmayan parantez.");
                end = mid + 1;
                return end;
            }
            end = index + 1;
            return end;
        }

        static decimal Eval(
            List<string> tokens,
            int index,
            out int end,
            int month,
            bool yearContext,
            IReadOnlyDictionary<string, CoverLine> values,
            Func<string, int, decimal> roleSum,
            Func<string, int, decimal> sectionSum,
            Func<string, decimal> yearOf)
        {
            decimal left = EvalTerm(tokens, index, out int mid, month, yearContext, values, roleSum, sectionSum, yearOf);
            while (mid < tokens.Count && (tokens[mid] == "+" || tokens[mid] == "-"))
            {
                string op = tokens[mid];
                decimal right = EvalTerm(tokens, mid + 1, out mid, month, yearContext, values, roleSum, sectionSum, yearOf);
                left = op == "+" ? left + right : left - right;
            }
            end = mid;
            return left;
        }

        static decimal EvalTerm(
            List<string> tokens,
            int index,
            out int end,
            int month,
            bool yearContext,
            IReadOnlyDictionary<string, CoverLine> values,
            Func<string, int, decimal> roleSum,
            Func<string, int, decimal> sectionSum,
            Func<string, decimal> yearOf)
        {
            decimal left = EvalFactor(tokens, index, out int mid, month, yearContext, values, roleSum, sectionSum, yearOf);
            while (mid < tokens.Count && (tokens[mid] == "*" || tokens[mid] == "/"))
            {
                string op = tokens[mid];
                decimal right = EvalFactor(tokens, mid + 1, out mid, month, yearContext, values, roleSum, sectionSum, yearOf);
                left = op == "*" ? left * right : Div(left, right);
            }
            end = mid;
            return left;
        }

        static decimal EvalFactor(
            List<string> tokens,
            int index,
            out int end,
            int month,
            bool yearContext,
            IReadOnlyDictionary<string, CoverLine> values,
            Func<string, int, decimal> roleSum,
            Func<string, int, decimal> sectionSum,
            Func<string, decimal> yearOf)
        {
            string t = tokens[index];
            if (t == "+")
                return EvalFactor(tokens, index + 1, out end, month, yearContext, values, roleSum, sectionSum, yearOf);
            if (t == "-")
                return -EvalFactor(tokens, index + 1, out end, month, yearContext, values, roleSum, sectionSum, yearOf);
            if (t == "(")
            {
                decimal inner = Eval(tokens, index + 1, out int mid, month, yearContext, values, roleSum, sectionSum, yearOf);
                end = mid + 1;
                return inner;
            }
            if (IsFn(t, "ABS"))
            {
                decimal a = Eval(tokens, index + 2, out int mid, month, yearContext, values, roleSum, sectionSum, yearOf);
                end = mid + 1;
                return Math.Abs(a);
            }
            if (IsFn(t, "DIV") || IsFn(t, "PCT"))
            {
                decimal a = Eval(tokens, index + 2, out int mid, month, yearContext, values, roleSum, sectionSum, yearOf);
                decimal b = Eval(tokens, mid + 1, out mid, month, yearContext, values, roleSum, sectionSum, yearOf);
                end = mid + 1;
                decimal q = Div(a, b);
                return IsFn(t, "PCT") ? q * 100m : q;
            }
            if (IsFn(t, "SUM") || IsFn(t, "AVG") || IsFn(t, "Y"))
            {
                if (!yearContext)
                    throw new InvalidOperationException(t + " yalnız yıl formülünde.");
                string id = tokens[index + 2];
                end = index + 4;
                if (IsFn(t, "Y"))
                    return yearOf != null ? yearOf(id) : LookupYear(id, values, roleSum, sectionSum);
                if (!values.TryGetValue(id, out CoverLine line))
                    return 0m;
                if (IsFn(t, "SUM"))
                    return SumMonths(line.Months);
                return AverageNonZero(line.Months);
            }
            if (decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number))
            {
                end = index + 1;
                return number;
            }
            end = index + 1;
            return ResolveId(t, month, yearContext, values, roleSum, sectionSum, yearOf);
        }

        static decimal ResolveId(
            string id,
            int month,
            bool yearContext,
            IReadOnlyDictionary<string, CoverLine> values,
            Func<string, int, decimal> roleSum,
            Func<string, int, decimal> sectionSum,
            Func<string, decimal> yearOf)
        {
            if (IsFn(id, "GELIR") || IsFn(id, "GIDER"))
            {
                if (yearContext)
                {
                    decimal total = 0m;
                    for (int m = 1; m <= 12; m++)
                        total += sectionSum(id, m);
                    return total;
                }
                return sectionSum(id, month);
            }
            if (IsFn(id, "DIGER") || IsFn(id, "IADE") || IsFn(id, "ISKONTO") || IsFn(id, "AMORT") || IsFn(id, "FINANS"))
            {
                if (yearContext)
                {
                    decimal total = 0m;
                    for (int m = 1; m <= 12; m++)
                        total += roleSum(id, m);
                    return total;
                }
                return roleSum(id, month);
            }
            if (yearContext)
                return yearOf != null ? yearOf(id) : LookupYear(id, values, roleSum, sectionSum);
            if (values.TryGetValue(id, out CoverLine line))
                return line.Months[month];
            return 0m;
        }

        static decimal LookupYear(string id, IReadOnlyDictionary<string, CoverLine> values, Func<string, int, decimal> roleSum, Func<string, int, decimal> sectionSum)
        {
            if (IsFn(id, "GELIR") || IsFn(id, "GIDER"))
            {
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += sectionSum(id, m);
                return total;
            }
            if (IsFn(id, "DIGER") || IsFn(id, "IADE") || IsFn(id, "ISKONTO") || IsFn(id, "AMORT") || IsFn(id, "FINANS"))
            {
                decimal total = 0m;
                for (int m = 1; m <= 12; m++)
                    total += roleSum(id, m);
                return total;
            }
            return values.TryGetValue(id, out CoverLine line) ? line.Total : 0m;
        }

        static decimal Div(decimal a, decimal b)
        {
            return b == 0m ? 0m : a / b;
        }

        static decimal SumMonths(decimal[] months)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                total += months[m];
            return total;
        }

        static decimal AverageNonZero(decimal[] months)
        {
            decimal total = 0m;
            int count = 0;
            for (int m = 1; m <= 12; m++)
            {
                if (months[m] == 0m)
                    continue;
                total += months[m];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        public static string NormalizeFormula(string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return string.Empty;
            StringBuilder sb = new StringBuilder();
            foreach (string t in Tokenize(formula))
            {
                if (sb.Length > 0 && t != "," && t != ")" && sb[sb.Length - 1] != '(')
                    sb.Append(' ');
                sb.Append(t);
            }
            return sb.ToString();
        }
    }
}
