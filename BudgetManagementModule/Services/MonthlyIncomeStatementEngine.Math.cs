using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services.Workbook;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gelir Tablosu Aylık Bütçe. Satır kataloğu koddur; Erp_BudgetReport satırı değildir.
    /// Değer, dönem ve hareketsiz kutu fişi yeniden okumaz.
    /// </summary>

    public static partial class MonthlyIncomeStatementEngine
    {
        static string JoinNote(string current, string next)
        {
            if (string.IsNullOrEmpty(current))
                return next;
            if (string.IsNullOrEmpty(next))
                return current;
            return current + " " + next;
        }

        static Dictionary<string, object> YearArgs(int companyId, int year)
        {
            return BudgetDb.Args("C", companyId, "S", new DateTime(year, 1, 1), "E", new DateTime(year + 1, 1, 1));
        }

        static void AddMonths(decimal[] target, DataTable table)
        {
            if (table == null)
                return;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Ay"]);
                if (month >= 1 && month <= 12)
                    target[month] += BudgetDb.Dec(row["Tutar"]);
            }
        }

        static decimal[] ByCode(List<GroupAmount> groups, params string[] codes)
        {
            decimal[] total = new decimal[13];
            foreach (GroupAmount group in groups)
            {
                foreach (string code in codes)
                {
                    if (group.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                        Add(total, group.Months);
                }
            }
            return total;
        }

        static decimal[] ByPrefix(List<AccountAmount> lines, string prefix)
        {
            decimal[] total = new decimal[13];
            foreach (AccountAmount line in lines)
            {
                if (line.Main.Equals(prefix, StringComparison.Ordinal))
                    Add(total, line.Months);
            }
            return total;
        }

        static decimal[] FirstFilled(decimal[] primary, decimal[] fallback)
        {
            return HasAmount(primary) ? primary : fallback;
        }

        static bool HasAmount(decimal[] values)
        {
            for (int month = 1; month <= 12; month++)
            {
                if (values[month] != 0m)
                    return true;
            }
            return false;
        }

        static decimal[] Named(List<GroupAmount> groups, Func<GroupAmount, bool> match)
        {
            decimal[] total = new decimal[13];
            foreach (GroupAmount group in groups)
            {
                if (match(group))
                    Add(total, group.Months);
            }
            return total;
        }

        static decimal[] Amortisman(List<GroupAmount> groups)
        {
            List<GroupAmount> coded = groups.Where(group => IsAmortCode(group.Code) && !Finance(group) && !FxLoan(group)).ToList();
            if (coded.Count > 0)
                return Named(coded, group => true);
            return Named(groups, group => group.Name.IndexOf("AMORT", StringComparison.OrdinalIgnoreCase) >= 0 && !Finance(group) && !FxLoan(group));
        }

        static bool IsAmortCode(string code)
        {
            return code.Equals("GÇ32", StringComparison.OrdinalIgnoreCase) || code.Equals("GC32", StringComparison.OrdinalIgnoreCase);
        }

        static bool Finance(GroupAmount group)
        {
            return (group.Name.IndexOf("FİNANSMAN", StringComparison.OrdinalIgnoreCase) >= 0
                    || group.Name.IndexOf("FINANSMAN", StringComparison.OrdinalIgnoreCase) >= 0)
                && !FxLoan(group);
        }

        static bool FxLoan(GroupAmount group)
        {
            return group.Name.IndexOf("KUR FARK", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static decimal[] Negate(decimal[] values)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = -Math.Abs(values[month]);
            return result;
        }

        static decimal[] Signed(IReadOnlyDictionary<string, decimal[]> months, params string[] codes)
        {
            decimal[] result = new decimal[13];
            foreach (string code in codes)
                Add(result, months[code]);
            return result;
        }

        static decimal[] Magnitude(IReadOnlyDictionary<string, decimal[]> months, params string[] codes)
        {
            decimal[] result = new decimal[13];
            foreach (string code in codes)
            {
                decimal[] source = months[code];
                for (int month = 1; month <= 12; month++)
                    result[month] += Math.Abs(source[month]);
            }
            return result;
        }

        static decimal[] Minus(decimal[] left, params decimal[][] rights)
        {
            decimal[] result = (decimal[])left.Clone();
            foreach (decimal[] right in rights)
            {
                for (int month = 1; month <= 12; month++)
                    result[month] -= right[month];
            }
            return result;
        }

        static decimal[] Divide(decimal[] amount, decimal[] quantity)
        {
            decimal[] result = new decimal[13];
            for (int month = 1; month <= 12; month++)
                result[month] = Div(amount[month], quantity[month]);
            return result;
        }

        static decimal Sum(decimal[] values, IReadOnlyList<int> window)
        {
            decimal total = 0m;
            foreach (int month in window)
            {
                if (month >= 1 && month <= 12)
                    total += values[month];
            }
            return total;
        }

        static decimal Average(decimal[] values, IReadOnlyList<int> window)
        {
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (month < 1 || month > 12 || values[month] == 0m)
                    continue;
                total += values[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static decimal Aggregate(decimal[] values, IReadOnlyList<int> window, bool average)
        {
            return average ? Average(values, window) : Sum(values, window);
        }

        static decimal Div(decimal numerator, decimal denominator)
        {
            return denominator == 0m ? 0m : numerator / denominator;
        }

        static void Copy(decimal[] target, decimal[] source)
        {
            if (source == null)
                return;
            for (int month = 1; month <= 12 && month < source.Length; month++)
                target[month] = source[month];
        }

        static decimal[] CopyOf(decimal[] source)
        {
            decimal[] target = new decimal[13];
            Copy(target, source);
            return target;
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12 && month < source.Length; month++)
                target[month] += source[month];
        }
    }
}
