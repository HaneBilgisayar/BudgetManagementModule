using System;
using System.Collections.Generic;
using System.Linq;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Dönem kolonları ve toplam penceresi.
    /// Yıllık: kolon yok, toplam on iki aydır.
    /// Aylık: on iki kolon, toplam on iki aydır.
    /// Dönemsel: kolonlar işaretli aylardır. Toplam Ocak’tan son işaretli aya kadardır.
    /// </summary>
    public static class BudgetMonthWindow
    {
        public static bool IsYearly(string period)
        {
            return string.Equals(period, "Yıllık", StringComparison.CurrentCultureIgnoreCase);
        }

        public static bool IsSeasonal(string period)
        {
            return string.Equals(period, "Dönemsel", StringComparison.CurrentCultureIgnoreCase);
        }

        public static int[] Columns(string period, IEnumerable<int> selected)
        {
            if (IsYearly(period))
                return new int[0];
            if (IsSeasonal(period))
                return Checked(selected);
            return Year();
        }

        public static int[] Total(string period, IEnumerable<int> selected)
        {
            if (!IsSeasonal(period))
                return Year();
            int[] picked = Checked(selected);
            if (picked.Length == 0)
                return new int[0];
            return Enumerable.Range(1, picked[picked.Length - 1]).ToArray();
        }

        public static int TotalEnd(string period, IEnumerable<int> selected)
        {
            int[] window = Total(period, selected);
            return window.Length == 0 ? 0 : window[window.Length - 1];
        }

        public static int[] FromFlags(bool[] flags)
        {
            if (flags == null)
                return new int[0];
            List<int> list = new List<int>();
            for (int month = 1; month <= 12; month++)
            {
                if (month < flags.Length && flags[month])
                    list.Add(month);
            }
            return list.ToArray();
        }

        static int[] Checked(IEnumerable<int> selected)
        {
            if (selected == null)
                return new int[0];
            return selected.Where(month => month >= 1 && month <= 12).Distinct().OrderBy(month => month).ToArray();
        }

        static int[] Year()
        {
            return Enumerable.Range(1, 12).ToArray();
        }
    }
}
