using System;
using System.Collections.Generic;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gelir-gider anahtarı: GG.T:*, GG.GÇ40, GG.HESAP_622, TB.KAR.
    /// * sonda önek toplamıdır. : ve | anahtarın parçasıdır, işleç değildir.
    /// </summary>
    public static class SheetFormula
    {
        public static bool IsSheet(string formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return false;
            if (formula.IndexOf("GG.", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            if (formula.IndexOf("TB.", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            for (int i = 0; i < formula.Length; i++)
            {
                char c = formula[i];
                if (c == ':' || c == '|')
                    return true;
            }
            return false;
        }

        public static decimal Eval(string formula, int month, SheetKeySheet gg, SheetKeySheet tb, SheetKeySheet self)
        {
            string body = StripAssignment(formula);
            if (body.Length == 0)
                return 0m;
            Parser parser = new Parser(body, month, gg, tb, self);
            decimal value = parser.ParseExpression();
            if (parser.HasMore)
                throw new InvalidOperationException("Formülün sonu okunamadı.");
            return value;
        }

        public static string Describe(char c)
        {
            if (c == ':')
                return ":";
            if (char.IsControl(c) || char.IsWhiteSpace(c))
                return "U+" + ((int)c).ToString("X4");
            return c.ToString();
        }

        static string StripAssignment(string formula)
        {
            string text = (formula ?? string.Empty).Trim();
            int eq = text.IndexOf('=');
            if (eq <= 0)
                return text;
            string left = text.Substring(0, eq).Trim();
            if (!IsCell(left))
                return text;
            return text.Substring(eq + 1).Trim();
        }

        static bool IsCell(string text)
        {
            if (text.Length < 2)
                return false;
            char letter = char.ToUpperInvariant(text[0]);
            if (letter < 'A' || letter > 'Z' || !char.IsDigit(text[1]))
                return false;
            for (int i = 1; i < text.Length; i++)
            {
                if (!char.IsDigit(text[i]))
                    return false;
            }
            return true;
        }

        sealed class Parser
        {
            readonly string _text;
            readonly int _month;
            readonly SheetKeySheet _gg;
            readonly SheetKeySheet _tb;
            readonly SheetKeySheet _self;
            int _index;

            public Parser(string text, int month, SheetKeySheet gg, SheetKeySheet tb, SheetKeySheet self)
            {
                _text = text ?? string.Empty;
                _month = month;
                _gg = gg ?? new SheetKeySheet();
                _tb = tb ?? new SheetKeySheet();
                _self = self ?? new SheetKeySheet();
            }

            public bool HasMore
            {
                get { return Skip() < _text.Length; }
            }

            public decimal ParseExpression()
            {
                decimal value = ParseTerm();
                while (true)
                {
                    char op = Peek();
                    if (op != '+' && op != '-')
                        return value;
                    _index++;
                    decimal right = ParseTerm();
                    value = op == '+' ? value + right : value - right;
                }
            }

            decimal ParseTerm()
            {
                decimal value = ParseFactor();
                while (true)
                {
                    char op = Peek();
                    if (op != '*' && op != '/')
                        return value;
                    _index++;
                    decimal right = ParseFactor();
                    value = op == '*' ? value * right : right == 0m ? 0m : value / right;
                }
            }

            decimal ParseFactor()
            {
                int mark = Skip();
                if (mark >= _text.Length)
                    throw new InvalidOperationException("Formül eksik.");
                if (_text[mark] == '+')
                {
                    _index++;
                    return ParseFactor();
                }
                if (_text[mark] == '-')
                {
                    _index++;
                    return -ParseFactor();
                }
                if (_text[mark] == '(')
                {
                    _index++;
                    decimal value = ParseExpression();
                    if (Peek() != ')')
                        throw new InvalidOperationException("Parantez kapanmadı.");
                    _index++;
                    return value;
                }
                if (StartsWith("ABS("))
                {
                    _index += 4;
                    decimal value = ParseExpression();
                    if (Peek() != ')')
                        throw new InvalidOperationException("ABS kapanmadı.");
                    _index++;
                    return Math.Abs(value);
                }

                SheetKeySheet sheet = _self;
                if (StartsWith("GG."))
                {
                    sheet = _gg;
                    _index += 3;
                }
                else if (StartsWith("TB."))
                {
                    sheet = _tb;
                    _index += 3;
                }
                else if (char.IsDigit(_text[mark]))
                    return ReadNumber();

                string token = ReadToken();
                return sheet.Get(token, _month);
            }

            decimal ReadNumber()
            {
                int start = _index;
                while (_index < _text.Length && (char.IsDigit(_text[_index]) || _text[_index] == '.'))
                    _index++;
                decimal value;
                if (!decimal.TryParse(_text.Substring(start, _index - start), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out value))
                    throw new InvalidOperationException("Sayı okunamadı.");
                return value;
            }

            string ReadToken()
            {
                int start = Skip();
                if (start >= _text.Length)
                    throw new InvalidOperationException("Hücre yok.");
                _index = start;
                while (_index < _text.Length && IsToken(_text[_index]))
                    _index++;
                if (_index == start)
                    throw new InvalidOperationException("Geçersiz karakter: " + SheetFormula.Describe(_text[start]));
                return _text.Substring(start, _index - start);
            }

            static bool IsToken(char value)
            {
                return char.IsLetterOrDigit(value) || value == '_' || value == ':' || value == '|' || value == '*' || value == '.';
            }

            char Peek()
            {
                int index = Skip();
                return index >= _text.Length ? '\0' : _text[index];
            }

            int Skip()
            {
                while (_index < _text.Length && char.IsWhiteSpace(_text[_index]))
                    _index++;
                return _index;
            }

            bool StartsWith(string value)
            {
                return _index + value.Length <= _text.Length
                    && string.Compare(_text, _index, value, 0, value.Length, StringComparison.OrdinalIgnoreCase) == 0;
            }
        }
    }

    public sealed class SheetKeySheet
    {
        readonly Dictionary<string, decimal[]> _keys = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);

        public void Add(string key, int month, decimal value)
        {
            if (string.IsNullOrWhiteSpace(key) || month < 1 || month > 12 || value == 0m)
                return;
            decimal[] months = Slot(key.Trim());
            months[month] += value;
        }

        public void Set(string key, int month, decimal value)
        {
            if (string.IsNullOrWhiteSpace(key) || month < 1 || month > 12)
                return;
            Slot(key.Trim())[month] = value;
        }

        public void AddLineIfAbsent(string key, decimal[] months)
        {
            if (string.IsNullOrWhiteSpace(key) || months == null || _keys.ContainsKey(key.Trim()))
                return;
            decimal[] slot = Slot(key.Trim());
            if (months.Length > 0)
                slot[0] += months[0];
            int n = Math.Min(12, months.Length - 1);
            for (int m = 1; m <= n; m++)
                slot[m] += months[m];
        }

        public bool Has(string key)
        {
            return !string.IsNullOrWhiteSpace(key) && _keys.ContainsKey(key.Trim());
        }

        public bool HasPrefix(string prefix)
        {
            if (string.IsNullOrEmpty(prefix))
                return false;
            foreach (string key in _keys.Keys)
            {
                if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public decimal Get(string token, int month)
        {
            if (string.IsNullOrEmpty(token) || month < 0 || month > 12)
                return 0m;
            bool prefix = token[token.Length - 1] == '*';
            string body = prefix ? token.Substring(0, token.Length - 1) : token;
            if (body.Length == 0)
                return 0m;
            if (!prefix)
                return _keys.TryGetValue(body, out decimal[] exact) ? exact[month] : 0m;

            decimal total = 0m;
            foreach (KeyValuePair<string, decimal[]> pair in _keys)
            {
                if (pair.Key.StartsWith(body, StringComparison.OrdinalIgnoreCase))
                    total += pair.Value[month];
            }
            return total;
        }

        decimal[] Slot(string key)
        {
            if (!_keys.TryGetValue(key, out decimal[] months))
            {
                months = new decimal[13];
                _keys[key] = months;
            }
            return months;
        }
    }
}
