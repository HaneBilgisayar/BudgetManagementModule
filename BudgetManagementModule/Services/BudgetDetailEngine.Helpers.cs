using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    public static partial class BudgetDetailEngine
    {
        static Line TonajLine(Book book, bool ana)
        {
            Line line = new Line
            {
                LineCode = "TONAJ",
                Marker = ana ? "" : "Hizmet",
                Code = ana ? "Hizmet" : "",
                Label = "Aylık Yıkama KG",
                Kind = "Meta",
                Format = "Qty",
                Skeleton = true
            };
            CopyMonths(line, book.TonajBudget, book.TonajActual);
            return line;
        }

        static Line KurLine(Book book, bool ana)
        {
            Line line = new Line
            {
                LineCode = "KUR",
                Marker = ana ? "" : "Döviz",
                Code = ana ? "Döviz - EUR" : "EUR",
                Label = "KUR",
                Kind = "Meta",
                Format = "Rate",
                Skeleton = true
            };
            CopyMonths(line, book.KurBudget, book.KurActual);
            return line;
        }

        static Line Header(string code, string label)
        {
            return new Line { LineCode = code, Label = label, Kind = "Header", Skeleton = true };
        }

        static Line Money(string lineCode, string code, string label, decimal[] budget, decimal[] actual)
        {
            Line line = new Line
            {
                LineCode = lineCode,
                Code = code,
                Label = label,
                Kind = "Total",
                Format = "Money",
                Skeleton = true
            };
            CopyMonths(line, budget, actual);
            return line;
        }

        static Line Formula(string lineCode, string code, string label, string format)
        {
            string kind = format == "Money" && (lineCode == "GIDER_TOP" || lineCode == "GIDER_TOP_ALT") ? "Total" : format == "Money" ? "Result" : "Ratio";
            if (lineCode == "KAR" || lineCode == "KAR_AMORT" || lineCode == "EBITDA")
                kind = "Result";
            return new Line
            {
                LineCode = lineCode,
                Code = code,
                Label = label,
                Kind = kind,
                Format = format,
                Skeleton = true
            };
        }

        static Line GroupLine(string lineCode, string marker, string code, string label, decimal[] budget, decimal[] actual)
        {
            Line line = new Line
            {
                LineCode = lineCode,
                Marker = marker,
                Code = code,
                Label = label,
                Kind = "Group",
                Format = "Money",
                Skeleton = true
            };
            CopyMonths(line, budget, actual);
            return line;
        }

        static Line AccountIncome(Fact fact)
        {
            Line line = new Line
            {
                LineCode = "I:" + BudgetCdTypeRules.Digits(fact.Account),
                Marker = "GELİR",
                Code = fact.Group,
                Label = fact.AccountName.Length == 0 ? fact.Account : fact.AccountName,
                Account = fact.Account,
                Kind = "Detail",
                Format = "Money"
            };
            CopyMonths(line, fact.Budget, fact.Actual);
            return line;
        }

        static void CopyMonths(Line line, decimal[] budget, decimal[] actual)
        {
            if (budget != null)
                Add(line.Budget, budget);
            if (actual != null)
                Add(line.Actual, actual);
        }

        static void Set(List<Line> rows, string lineCode, decimal[] budget, decimal[] actual)
        {
            Line line = Find(rows, lineCode);
            if (line == null)
                return;
            line.Budget = budget ?? new decimal[13];
            line.Actual = actual ?? new decimal[13];
        }

        static Line Find(List<Line> rows, string lineCode)
        {
            if (rows == null || lineCode == null)
                return null;
            foreach (Line line in rows)
            {
                if (line.LineCode.Equals(lineCode, StringComparison.OrdinalIgnoreCase))
                    return line;
            }
            return null;
        }

        static Line FindPreferred(List<Line> rows, string code)
        {
            Line fallback = null;
            foreach (Line line in rows)
            {
                if (!Matches(line, code))
                    continue;
                if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase) && line.LineCode.StartsWith("GD:", StringComparison.OrdinalIgnoreCase))
                    return line;
                if (code.StartsWith("GÇ", StringComparison.OrdinalIgnoreCase) && line.LineCode.StartsWith("G:", StringComparison.OrdinalIgnoreCase))
                    return line;
                if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase) && line.LineCode.StartsWith("I:", StringComparison.OrdinalIgnoreCase))
                    return line;
                if (fallback == null)
                    fallback = line;
            }
            return fallback;
        }

        static bool Matches(Line line, string code)
        {
            string want = Norm(code);
            if (Norm(line.Code).Equals(want, StringComparison.OrdinalIgnoreCase))
                return true;
            if (Norm(line.Marker).Equals(want, StringComparison.OrdinalIgnoreCase))
                return true;
            int cut = line.LineCode.LastIndexOf(':');
            return cut >= 0 && Norm(line.LineCode.Substring(cut + 1)).Equals(want, StringComparison.OrdinalIgnoreCase);
        }

        static decimal[] Read(List<Line> rows, string code, bool actual)
        {
            return MonthsOf(FindPreferred(rows, code), actual);
        }

        static decimal[] MonthsOf(Line line, bool actual)
        {
            if (line == null)
                return new decimal[13];
            return actual ? line.Actual : line.Budget;
        }

        static decimal Sum(Line line, int[] window, bool actual)
        {
            if (line == null)
                return 0m;
            decimal[] months = actual ? line.Actual : line.Budget;
            decimal total = 0m;
            foreach (int month in window)
            {
                if (month >= 1 && month <= 12)
                    total += months[month];
            }
            return total;
        }

        static decimal SumCode(List<Line> rows, string code, int[] window, bool actual)
        {
            return Sum(FindPreferred(rows, code), window, actual);
        }

        static decimal Average(Line line, int[] window, bool actual)
        {
            if (line == null)
                return 0m;
            decimal[] months = actual ? line.Actual : line.Budget;
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (month < 1 || month > 12 || months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static decimal[] Bag(Dictionary<string, decimal[]> bag, string code)
        {
            decimal[] months;
            if (bag != null && bag.TryGetValue(code, out months))
                return months;
            return new decimal[13];
        }

        static decimal[] Per(decimal[] pay, decimal[] kg)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = Div(pay[month], kg == null ? 0m : kg[month]);
            return result;
        }

        static decimal[] Percent(decimal[] pay, decimal[] baseMonths)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = PercentOf(pay[month], baseMonths == null ? 0m : baseMonths[month]);
            return result;
        }

        static decimal Div(decimal pay, decimal baseValue)
        {
            return baseValue == 0m ? 0m : pay / baseValue;
        }

        static decimal PercentOf(decimal pay, decimal baseValue)
        {
            return baseValue == 0m ? 0m : pay / baseValue * 100m;
        }

        static void Add(decimal[] target, decimal[] source)
        {
            if (target == null || source == null)
                return;
            for (int month = 1; month <= 12 && month < source.Length && month < target.Length; month++)
                target[month] += source[month];
        }

        static bool HasAmount(decimal[] months)
        {
            if (months == null)
                return false;
            for (int month = 1; month <= 12 && month < months.Length; month++)
            {
                if (months[month] != 0m)
                    return true;
            }
            return false;
        }

        static string GroupTitle(string code, List<Fact> members, Book book)
        {
            if (members != null)
            {
                foreach (Fact fact in members)
                {
                    if (!string.IsNullOrEmpty(fact.GroupName))
                        return fact.GroupName;
                }
            }
            string card = CardName(book, code);
            return card.Length == 0 ? code : card;
        }

        static string CardName(Book book, string code)
        {
            foreach (Card card in book.Cards)
            {
                if (card.Code.Equals(code, StringComparison.OrdinalIgnoreCase) && card.Name.Length > 0)
                    return card.Name;
            }
            return "";
        }

        internal static bool KeepIncome(string account)
        {
            string digits = BudgetCdTypeRules.Digits(account);
            if (IsReturn(account))
                return false;
            return digits.StartsWith("60", StringComparison.Ordinal)
                || digits.StartsWith("64", StringComparison.Ordinal)
                || digits.StartsWith("67", StringComparison.Ordinal);
        }

        internal static bool IsReturn(string account)
        {
            string digits = BudgetCdTypeRules.Digits(account);
            return digits.StartsWith("610", StringComparison.Ordinal) || digits.StartsWith("611", StringComparison.Ordinal);
        }

        internal static bool IsGlOrGd(string code)
        {
            code = code ?? "";
            return code.StartsWith("GL", StringComparison.OrdinalIgnoreCase) || code.StartsWith("GD", StringComparison.OrdinalIgnoreCase);
        }

        static string IncomeKey(string code)
        {
            code = Norm(code);
            if (code.StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                return "1|" + NumberKey(code);
            if (code.StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return "2|" + NumberKey(code);
            return "9|" + code;
        }

        static string NumberKey(string code)
        {
            return BudgetCdTypeRules.Digits(code).PadLeft(6, '0');
        }

        static string GroupOfCode(string raw)
        {
            return Norm(raw);
        }

        public static string Norm(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return "";
            string text = code.Trim().ToUpper(BudgetManagementConsts.Turkish);
            text = text.Replace("Ç", "C");
            string prefix = "";
            if (text.StartsWith("GL", StringComparison.Ordinal))
                prefix = "GL";
            else if (text.StartsWith("GD", StringComparison.Ordinal))
                prefix = "GD";
            else if (text.StartsWith("GC", StringComparison.Ordinal))
                prefix = "GÇ";
            else
                return code.Trim();
            int end = 2;
            while (end < text.Length && char.IsDigit(text[end]))
                end++;
            if (end == 2)
                return code.Trim();
            return prefix + text.Substring(2, end - 2);
        }

        static string NormalizeShape(string shape)
        {
            if (shape == ShapeCost || shape == ShapeAccount)
                return shape;
            return ShapeGroup;
        }

        static int[] ColumnMonths(Options options)
        {
            return BudgetMonthWindow.Columns(options.Period, BudgetMonthWindow.FromFlags(options.Months));
        }

        static int[] WindowMonths(Options options)
        {
            return BudgetMonthWindow.Total(options.Period, BudgetMonthWindow.FromFlags(options.Months));
        }

        static int[] All()
        {
            int[] months = new int[12];
            for (int month = 1; month <= 12; month++)
                months[month - 1] = month;
            return months;
        }

        static string FormatOf(string format)
        {
            if (format == "Qty")
                return BudgetGridTone.Qty;
            if (format == "Rate")
                return BudgetGridTone.Rate;
            if (format == "Fx")
                return BudgetGridTone.Fx;
            return BudgetGridTone.Money;
        }
    }
}
