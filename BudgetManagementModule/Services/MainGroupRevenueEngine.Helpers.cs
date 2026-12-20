using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>008 Ana grup geliri. Görünüm ve dönem fişi yeniden okumaz.</summary>

    public static partial class MainGroupRevenueEngine
    {
        static int CodeNumber(string code)
        {
            if (string.IsNullOrEmpty(code))
                return int.MaxValue;
            int start = 0;
            while (start < code.Length && !char.IsDigit(code[start]))
                start++;
            int end = start;
            while (end < code.Length && char.IsDigit(code[end]))
                end++;
            int value;
            if (end == start || !int.TryParse(code.Substring(start, end - start), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                return int.MaxValue;
            return value;
        }

        static bool IsGl(string code)
        {
            return (code ?? "").StartsWith("GL", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsGd(string code)
        {
            return (code ?? "").StartsWith("GD", StringComparison.OrdinalIgnoreCase);
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12; month++)
                target[month] += source[month];
        }

        static decimal Sum(decimal[] months, int[] window)
        {
            decimal total = 0m;
            foreach (int month in window)
                total += months[month];
            return total;
        }

        static decimal SumAll(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }

        static decimal Divide(decimal numerator, decimal denominator)
        {
            return denominator == 0m ? 0m : numerator / denominator;
        }

        static decimal AverageNonZero(decimal[] months, int[] window)
        {
            decimal total = 0m;
            int count = 0;
            foreach (int month in window)
            {
                if (months[month] == 0m)
                    continue;
                total += months[month];
                count++;
            }
            return count == 0 ? 0m : total / count;
        }

        static string Text(decimal value, int decimals)
        {
            return value.ToString("N" + decimals.ToString(CultureInfo.InvariantCulture), Tr);
        }

        sealed class Measure
        {
            public string Look;
            public string GroupCode;
            public string GroupName;
            public string AccountCode;
            public string AccountName;
            public decimal[] Budget;
            public decimal[] Actual;
            public int Decimals;
            public bool Ratio;
            public decimal BudgetTotal;
            public decimal ActualTotal;
        }

        sealed class GroupBlock
        {
            public readonly string Code;
            public readonly string Name;
            public readonly int Order;
            public readonly List<Fact> Lines;
            public GroupBlock(string code, string name, int order, List<Fact> lines)
            {
                Code = code;
                Name = name;
                Order = order;
                Lines = lines;
            }
        }
    }
}
