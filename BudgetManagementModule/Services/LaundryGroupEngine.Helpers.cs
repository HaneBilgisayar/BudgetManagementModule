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
    /// Laundry Grup. Üç parçayı ayrı okur, aynı grup kodunda birleştirir.
    /// Seçenekler okunmuş satırı yeniden okumaz. Rapor kutusu yeniden okur.
    /// </summary>

    public static partial class LaundryGroupEngine
    {
        static decimal SumOf(decimal[] values, int[] months)
        {
            decimal sum = 0m;
            foreach (int month in months)
                sum += values[month];
            return sum;
        }

        static void AddInto(decimal[] budget, decimal[] actual, decimal[] addBudget, decimal[] addActual)
        {
            for (int m = 1; m <= 12; m++)
            {
                budget[m] += addBudget[m];
                actual[m] += addActual[m];
            }
        }

        static int CodeOrder(Slot slot)
        {
            string digits = new string((slot.Code ?? string.Empty).Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out int number) ? number : int.MaxValue;
        }

        static string Prefix(string accountCode)
        {
            string text = (accountCode ?? string.Empty).Trim();
            if (text.Length == 0)
                return string.Empty;
            string[] parts = text.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
                return parts[0] + "-" + (parts[1] == "03" ? "93" : parts[1]);
            return text.Length <= 6 ? text : text.Substring(0, 6);
        }

        static string Rate(decimal budget, decimal actual)
        {
            if (budget == 0m)
                return 0m.ToString("P1", Tr);
            return ((actual - budget) / budget).ToString("P1", Tr);
        }

        static string SectionOf(string kind, string code, string name, string account)
        {
            string paint = code ?? string.Empty;
            if (string.Equals(kind, "Detail", StringComparison.OrdinalIgnoreCase))
                paint = !string.IsNullOrEmpty(account) ? "A:" + account : "C:" + (code ?? string.Empty);
            string group = string.Equals(kind, "Detail", StringComparison.OrdinalIgnoreCase) ? null : code;
            return ReportSectionPaint.Classify(paint, kind, name, null, group) ?? string.Empty;
        }

        static string Tone(decimal budget, decimal actual)
        {
            if (budget == 0m && actual == 0m)
                return "Zero";
            if (budget == 0m)
                return "Unbudgeted";
            if (actual > budget)
                return "Over";
            if (actual < budget)
                return "Under";
            return "Equal";
        }
    }
}
