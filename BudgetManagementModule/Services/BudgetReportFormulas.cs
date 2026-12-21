using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Bütçe Detay toplamı. Formül Erp_BudgetReportTotalFormula satırındadır.
    /// GLXX, GDXX ve GÇXX her grup kodunu bir kez alır. Grup satırı varsa detay ikinci kez eklenmez.
    /// Payda sıfırsa sonuç sıfırdır.
    /// </summary>
    public static class BudgetReportFormulas
    {
        public sealed class Spec
        {
            public string Code = "";
            public string Name = "";
            public string Formula = "";
            public string YearRule = "Sum";
            public string LineCode = "";
            public int SortOrder;
        }

        public sealed class Slot
        {
            public string LineCode = "";
            public string Code = "";
            public string Kind = "";
            public string Format = "";
            public decimal[] Budget;
            public decimal[] Actual;
        }

        sealed class FormulaSet
        {
            public readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly List<Spec> Specs = new List<Spec>();
        }

        static readonly object Gate = new object();
        static readonly Dictionary<int, FormulaSet> ByCompany = new Dictionary<int, FormulaSet>();

        static FormulaSet Current()
        {
            lock (Gate)
            {
                FormulaSet set;
                return ByCompany.TryGetValue(BudgetDb.CompanyId, out set) ? set : null;
            }
        }

        public static string Text(string lineCode)
        {
            FormulaSet set = Current();
            if (set == null || string.IsNullOrEmpty(lineCode))
                return "";
            string text;
            return set.Texts.TryGetValue(lineCode, out text) ? text : "";
        }

        public static string Rule(string lineCode)
        {
            FormulaSet set = Current();
            if (set == null || string.IsNullOrEmpty(lineCode))
                return "";
            foreach (Spec spec in set.Specs)
            {
                if (!spec.LineCode.Equals(lineCode, StringComparison.OrdinalIgnoreCase))
                    continue;
                return string.IsNullOrEmpty(spec.YearRule) ? "Sum" : spec.YearRule;
            }
            return "";
        }

        public static bool TableExists()
        {
            object exists = BudgetDb.Scalar("SELECT CASE WHEN OBJECT_ID(N'Erp_BudgetReportTotalFormula', N'U') IS NULL THEN 0 ELSE 1 END");
            return BudgetDb.Int(exists) == 1;
        }

        public static int Count(int companyId)
        {
            if (companyId <= 0 || !TableExists())
                return 0;
            object count = BudgetDb.Scalar(@"
SELECT COUNT(1)
FROM Erp_BudgetReportTotalFormula WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0", BudgetDb.Args("C", companyId));
            return BudgetDb.Int(count);
        }

        public static List<Spec> Load(int companyId)
        {
            FormulaSet set = new FormulaSet();
            List<Spec> list = set.Specs;
            if (companyId <= 0)
                return list;
            if (!TableExists())
            {
                lock (Gate)
                    ByCompany[companyId] = set;
                return list;
            }
            BudgetReportFormulaSeed.EnsureMissing(companyId, BudgetDb.UserId);
            BudgetReportFormulaSeed.RefreshEboran(companyId, BudgetDb.UserId);
            DataTable table = BudgetDb.Query("ReportFormula", @"
SELECT Code, Formula, YearRule, LineCode, ISNULL(SortOrder, 0) AS SortOrder
FROM Erp_BudgetReportTotalFormula WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(InUse, 1) = 1
  AND LEN(LTRIM(RTRIM(ISNULL(Formula, N'')))) > 0
ORDER BY SortOrder, Code", BudgetDb.Args("C", companyId));
            foreach (DataRow row in table.Rows)
            {
                Spec spec = new Spec
                {
                    Code = BudgetDb.Str(row["Code"]).Trim(),
                    Formula = BudgetDb.Str(row["Formula"]).Trim(),
                    YearRule = BudgetDb.Str(row["YearRule"]).Trim(),
                    LineCode = BudgetDb.Str(row["LineCode"]).Trim(),
                    SortOrder = BudgetDb.Int(row["SortOrder"])
                };
                if (spec.Code.Length == 0 || spec.LineCode.Length == 0)
                    continue;
                spec.Formula = AmortismanHaricKar(spec);
                list.Add(spec);
                set.Texts[spec.LineCode] = spec.Formula;
            }
            lock (Gate)
            {
                if (companyId > 0)
                    ByCompany[companyId] = set;
            }
            return list;
        }

        /// <summary>
        /// Yıl veya dönem hücresi, kayıtlı formülün kendi kuralıdır. Toplam, penceredeki ayların toplamıdır.
        /// Yeniden hesap ve sıfır hariç ortalama, formülü bu pencerenin toplamları üzerinden kurar.
        /// </summary>
        public static bool TryYear(List<Slot> rows, string lineCode, int[] window, bool actual, out decimal value)
        {
            value = 0m;
            FormulaSet set = Current();
            if (rows == null || set == null || set.Specs.Count == 0 || string.IsNullOrEmpty(lineCode))
                return false;
            bool known = false;
            foreach (Spec spec in set.Specs)
            {
                if (spec.LineCode.Equals(lineCode, StringComparison.OrdinalIgnoreCase))
                {
                    known = true;
                    break;
                }
            }
            if (!known)
                return false;
            Engine engine = new Engine(rows, set.Specs);
            value = engine.YearOfLine(lineCode, window, actual);
            return true;
        }

        public sealed class Outcome
        {
            public string Code = "";
            public decimal Budget;
            public decimal Actual;
        }

        public static List<Outcome> Apply(List<Slot> rows, List<Spec> specs)
        {
            if (rows == null || specs == null || specs.Count == 0)
                return new List<Outcome>();
            Engine engine = new Engine(rows, specs);
            return engine.Run();
        }

        static string AmortismanHaricKar(Spec spec)
        {
            bool line = spec.LineCode.Equals("KAR_AMORT", StringComparison.OrdinalIgnoreCase)
                || spec.Code.Equals("AHKAR", StringComparison.OrdinalIgnoreCase);
            if (!line)
                return spec.Formula;
            string folded = spec.Formula.Trim().ToUpper(BudgetManagementConsts.Turkish)
                .Replace(" ", string.Empty)
                .Replace("Ç", "C")
                .Replace("−", "-")
                .Replace("–", "-")
                .Replace("—", "-");
            if (folded == "GCTOP-GC32-GGTOP")
                return "GGTOP-(GÇTOP-GÇ32)";
            return spec.Formula;
        }

        static string Fold(string code)
        {
            if (string.IsNullOrEmpty(code))
                return "";
            return code.Trim().ToUpperInvariant().Replace('Ç', 'C').Replace('ç', 'C');
        }

        sealed class Engine
        {
            readonly List<Slot> _rows;
            readonly List<Spec> _specs;
            readonly Dictionary<string, Value> _computed = new Dictionary<string, Value>(StringComparer.Ordinal);
            readonly HashSet<string> _formulaLines;
            bool _actual;
            bool _year;
            int _month;
            int[] _window;
            string _normalizedFormula;
            string _normalizedText;

            public Engine(List<Slot> rows, List<Spec> specs)
            {
                _rows = rows;
                _specs = specs;
                _formulaLines = new HashSet<string>(StringComparer.Ordinal);
                foreach (Spec spec in specs)
                {
                    string code = Fold(spec.LineCode);
                    if (code.Length > 0)
                        _formulaLines.Add(code);
                }
            }

            public decimal YearOfLine(string lineCode, int[] window, bool actual)
            {
                _window = window;
                _actual = actual;
                decimal found = 0m;
                foreach (Spec spec in _specs)
                {
                    decimal[] months = new decimal[13];
                    decimal year = 0m;
                    try
                    {
                        _year = false;
                        for (int month = 1; month <= 12; month++)
                        {
                            if (!InWindow(month))
                                continue;
                            months[month] = Eval(spec.Formula, month);
                        }
                        if (string.IsNullOrEmpty(spec.YearRule) || spec.YearRule.Equals("Sum", StringComparison.OrdinalIgnoreCase))
                        {
                            for (int month = 1; month <= 12; month++)
                                year += months[month];
                        }
                        else
                        {
                            _year = true;
                            year = Eval(spec.Formula, 0);
                        }
                    }
                    catch (FormatException)
                    {
                        months = new decimal[13];
                        year = 0m;
                    }
                    decimal[] empty = new decimal[13];
                    Value value = actual
                        ? new Value(empty, 0m, months, year)
                        : new Value(months, year, empty, 0m);
                    Remember(spec, value);
                    if (spec.LineCode.Equals(lineCode, StringComparison.OrdinalIgnoreCase))
                    {
                        found = year;
                        break;
                    }
                }
                return found;
            }

            void Remember(Spec spec, Value value)
            {
                string code = Fold(spec.Code);
                if (code.Length > 0)
                    _computed[code] = value;
                string line = Fold(spec.LineCode);
                if (line.Length > 0 && !line.Equals(code, StringComparison.Ordinal))
                    _computed[line] = value;
            }

            bool InWindow(int month)
            {
                if (_window == null || _window.Length == 0)
                    return month >= 1 && month <= 12;
                foreach (int item in _window)
                {
                    if (item == month)
                        return true;
                }
                return false;
            }

            public List<Outcome> Run()
            {
                List<Outcome> outcomes = new List<Outcome>();
                foreach (Spec spec in _specs)
                {
                    decimal[] budget = new decimal[13];
                    decimal[] actual = new decimal[13];
                    decimal budgetYear = 0m;
                    decimal actualYear = 0m;
                    try
                    {
                        for (int month = 1; month <= 12; month++)
                        {
                            _year = false;
                            _actual = false;
                            budget[month] = Eval(spec.Formula, month);
                            _actual = true;
                            actual[month] = Eval(spec.Formula, month);
                        }
                        _year = true;
                        _actual = false;
                        budgetYear = Year(spec, budget);
                        _actual = true;
                        actualYear = Year(spec, actual);
                    }
                    catch (FormatException)
                    {
                        for (int month = 1; month <= 12; month++)
                        {
                            budget[month] = 0m;
                            actual[month] = 0m;
                        }
                        budgetYear = 0m;
                        actualYear = 0m;
                    }
                    budget[0] = budgetYear;
                    actual[0] = actualYear;
                    _computed[Fold(spec.Code)] = new Value(budget, budgetYear, actual, actualYear);
                    Write(spec.LineCode, budget, actual);
                    outcomes.Add(new Outcome { Code = spec.Code, Budget = budgetYear, Actual = actualYear });
                }
                return outcomes;
            }

            decimal Year(Spec spec, decimal[] months)
            {
                if (string.IsNullOrEmpty(spec.YearRule) || spec.YearRule.Equals("Sum", StringComparison.OrdinalIgnoreCase))
                {
                    decimal total = 0m;
                    for (int month = 1; month <= 12; month++)
                        total += months[month];
                    return total;
                }
                return Eval(spec.Formula, 0);
            }

            decimal Eval(string formula, int month)
            {
                _month = month;
                if (!string.Equals(_normalizedFormula, formula, StringComparison.Ordinal))
                {
                    _normalizedFormula = formula;
                    _normalizedText = NormalizeOperators(formula);
                }
                Parser parser = new Parser(_normalizedText, Resolve);
                return parser.Parse();
            }

            static string NormalizeOperators(string formula)
            {
                if (string.IsNullOrEmpty(formula))
                    return formula ?? "";
                char[] buffer = null;
                for (int i = 0; i < formula.Length; i++)
                {
                    char current = formula[i];
                    char mapped;
                    switch (current)
                    {
                        case '−':
                        case '–':
                        case '—':
                            mapped = '-';
                            break;
                        case '×':
                            mapped = '*';
                            break;
                        case '÷':
                            mapped = '/';
                            break;
                        default:
                            continue;
                    }
                    if (buffer == null)
                        buffer = formula.ToCharArray();
                    buffer[i] = mapped;
                }
                return buffer == null ? formula : new string(buffer);
            }

            decimal Resolve(string ident)
            {
                string key = Fold(ident);
                if (key.Length == 0)
                    return 0m;
                Value computed;
                if (_computed.TryGetValue(key, out computed))
                    return _year ? (_actual ? computed.ActualYear : computed.BudgetYear) : (_actual ? computed.Actual[_month] : computed.Budget[_month]);
                if (key.EndsWith("XX", StringComparison.Ordinal) && key.Length > 2)
                    return Prefix(key.Substring(0, key.Length - 2));
                Slot exact = null;
                foreach (Slot row in _rows)
                {
                    if (Fold(row.LineCode).Equals(key, StringComparison.Ordinal))
                    {
                        exact = row;
                        break;
                    }
                }
                if (exact != null)
                    return Amount(exact);
                return Sum(RowsFor(key));
            }

            decimal Prefix(string prefix)
            {
                Dictionary<string, List<Slot>> codes = new Dictionary<string, List<Slot>>(StringComparer.Ordinal);
                foreach (Slot row in _rows)
                {
                    if (Skip(row))
                        continue;
                    string code = Fold(row.Code);
                    if (code.Length == 0 || !code.StartsWith(prefix, StringComparison.Ordinal))
                        continue;
                    List<Slot> list;
                    if (!codes.TryGetValue(code, out list))
                    {
                        list = new List<Slot>();
                        codes.Add(code, list);
                    }
                    list.Add(row);
                }
                decimal total = 0m;
                foreach (KeyValuePair<string, List<Slot>> pair in codes)
                    total += Sum(Pick(pair.Value));
                return total;
            }

            List<Slot> RowsFor(string code)
            {
                List<Slot> matches = new List<Slot>();
                foreach (Slot row in _rows)
                {
                    if (Skip(row))
                        continue;
                    if (Fold(row.Code).Equals(code, StringComparison.Ordinal))
                        matches.Add(row);
                }
                return Pick(matches);
            }

            static List<Slot> Pick(List<Slot> matches)
            {
                List<Slot> preferred = Prefer(matches);
                if (preferred.Count > 0)
                    matches = preferred;
                List<Slot> groups = new List<Slot>();
                foreach (Slot row in matches)
                {
                    if (row.Kind == "Group")
                        groups.Add(row);
                }
                if (groups.Count > 0)
                {
                    List<Slot> one = new List<Slot>();
                    one.Add(groups[0]);
                    return one;
                }
                return matches;
            }

            static List<Slot> Prefer(List<Slot> matches)
            {
                if (matches == null || matches.Count == 0)
                    return matches;
                string code = Fold(matches[0].Code);
                string needle = null;
                if (code.StartsWith("GD", StringComparison.Ordinal))
                    needle = "GD:";
                else if (code.StartsWith("GC", StringComparison.Ordinal))
                    needle = "G:";
                else if (code.StartsWith("GL", StringComparison.Ordinal))
                    needle = "I:";
                if (needle == null)
                    return matches;
                List<Slot> found = new List<Slot>();
                foreach (Slot row in matches)
                {
                    string line = Fold(row.LineCode);
                    if (needle == "G:" && line.StartsWith("GD:", StringComparison.Ordinal))
                        continue;
                    if (line.StartsWith(needle, StringComparison.Ordinal))
                        found.Add(row);
                }
                return found;
            }

            bool Skip(Slot row)
            {
                if (_formulaLines.Contains(Fold(row.LineCode)))
                    return true;
                return row.Kind == "Header" || row.Kind == "Total" || row.Kind == "Ratio" || row.Kind == "Result" || row.Kind == "Meta";
            }

            decimal Sum(List<Slot> rows)
            {
                decimal total = 0m;
                foreach (Slot row in rows)
                    total += Amount(row);
                return total;
            }

            decimal Amount(Slot row)
            {
                if (_year)
                    return YearOf(row);
                decimal[] source = _actual ? row.Actual : row.Budget;
                if (source == null || _month < 0 || _month >= source.Length)
                    return 0m;
                return source[_month];
            }

            decimal YearOf(Slot row)
            {
                if (row.Format == "Rate" || row.Format == "Fx")
                    return AverageNonZero(row);
                decimal total = 0m;
                decimal[] source = _actual ? row.Actual : row.Budget;
                if (source == null)
                    return 0m;
                for (int month = 1; month <= 12 && month < source.Length; month++)
                {
                    if (!InWindow(month))
                        continue;
                    total += source[month];
                }
                return total;
            }

            decimal AverageNonZero(Slot row)
            {
                decimal sum = 0m;
                int count = 0;
                decimal[] source = _actual ? row.Actual : row.Budget;
                if (source == null)
                    return 0m;
                for (int month = 1; month <= 12 && month < source.Length; month++)
                {
                    if (!InWindow(month) || source[month] == 0m)
                        continue;
                    sum += source[month];
                    count++;
                }
                return count == 0 ? 0m : sum / count;
            }

            void Write(string lineCode, decimal[] budget, decimal[] actual)
            {
                foreach (Slot row in _rows)
                {
                    if (!row.LineCode.Equals(lineCode, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (row.Budget != null)
                    {
                        if (row.Budget.Length > 0 && budget.Length > 0)
                            row.Budget[0] = budget[0];
                        for (int month = 1; month <= 12 && month < row.Budget.Length && month < budget.Length; month++)
                            row.Budget[month] = budget[month];
                    }
                    if (row.Actual != null)
                    {
                        if (row.Actual.Length > 0 && actual.Length > 0)
                            row.Actual[0] = actual[0];
                        for (int month = 1; month <= 12 && month < row.Actual.Length && month < actual.Length; month++)
                            row.Actual[month] = actual[month];
                    }
                }
            }
        }

        sealed class Value
        {
            public readonly decimal[] Budget;
            public readonly decimal BudgetYear;
            public readonly decimal[] Actual;
            public readonly decimal ActualYear;

            public Value(decimal[] budget, decimal budgetYear, decimal[] actual, decimal actualYear)
            {
                Budget = budget;
                BudgetYear = budgetYear;
                Actual = actual;
                ActualYear = actualYear;
            }
        }

        sealed class Parser
        {
            readonly string _text;
            readonly Func<string, decimal> _resolve;
            int _index;

            public Parser(string text, Func<string, decimal> resolve)
            {
                _text = text ?? "";
                _resolve = resolve;
            }

            public decimal Parse()
            {
                decimal value = Term();
                if (Peek() != '\0')
                    throw new FormatException("Formül kapanmadı.");
                return value;
            }

            decimal Term()
            {
                decimal value = Factor();
                while (true)
                {
                    char op = Peek();
                    if (op != '+' && op != '-')
                        return value;
                    _index++;
                    decimal right = Factor();
                    value = op == '+' ? value + right : value - right;
                }
            }

            decimal Factor()
            {
                decimal value = Unary();
                while (true)
                {
                    char op = Peek();
                    if (op != '*' && op != '/')
                        return value;
                    _index++;
                    decimal right = Unary();
                    value = op == '*' ? value * right : (right == 0m ? 0m : value / right);
                }
            }

            decimal Unary()
            {
                char op = Peek();
                if (op == '+')
                {
                    _index++;
                    return Unary();
                }
                if (op == '-')
                {
                    _index++;
                    return -Unary();
                }
                if (op == '(')
                {
                    _index++;
                    decimal value = Term();
                    if (Peek() != ')')
                        throw new FormatException("Parantez kapanmadı.");
                    _index++;
                    return value;
                }
                if (char.IsDigit(op))
                    return Number();
                if (char.IsLetter(op) || op == '_')
                    return _resolve(Ident());
                throw new FormatException("Formül okunamadı.");
            }

            decimal Number()
            {
                int start = _index;
                while (_index < _text.Length && char.IsDigit(_text[_index]))
                    _index++;
                if (_index < _text.Length && _text[_index] == '.')
                {
                    _index++;
                    while (_index < _text.Length && char.IsDigit(_text[_index]))
                        _index++;
                }
                return decimal.Parse(_text.Substring(start, _index - start), CultureInfo.InvariantCulture);
            }

            string Ident()
            {
                int start = _index;
                while (_index < _text.Length && (char.IsLetterOrDigit(_text[_index]) || _text[_index] == '_'))
                    _index++;
                return _text.Substring(start, _index - start);
            }

            char Peek()
            {
                while (_index < _text.Length && char.IsWhiteSpace(_text[_index]))
                    _index++;
                return _index < _text.Length ? _text[_index] : '\0';
            }
        }
    }
}
