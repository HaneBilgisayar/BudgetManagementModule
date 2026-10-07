using System;
using System.Globalization;

namespace BudgetManagementModule.Common
{
    public static class BudgetManagementConsts
    {
        public const short SalesBudgetType = 1;
        public const short GLAccountBudgetType = 2;
        public const short ForexBudgetType = 10;
        public const short OtherBudgetType = 99;
        public const short LegacyIncomeBudgetType = 50;

        public const byte CDTypeIncome = 0;
        public const byte CDTypeExpense = 1;

        public const string PersonnelAccountPrefix = "740030101";
        public const int PersonnelAccountMinLength = 11;

        public const short InvoiceTonajReceiptType = 138;
        public const int InvoiceTonajTradingGroupId = 1;

        public const string SalesServiceSpecialCode = "Bütçe";
        public const string AmortizationGroupCode = "GÇ32";

        public static readonly int[] ExpensePrefixes = { 710, 720, 730, 740, 750, 760, 770, 780, 790 };

        public const int EurSeedYear = 2026;
        public static readonly decimal[] EurSeedRates2026 =
        {
            53.39m, 54.59m, 55.67m, 56.36m, 56.92m, 57.00m,
            57.57m, 58.03m, 58.49m, 59.54m, 60.61m, 62.00m
        };

        static readonly string[] _monthNames =
        {
            "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran",
            "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"
        };

        public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

        public static string MonthName(int month)
        {
            return month >= 1 && month <= 12 ? _monthNames[month - 1] : string.Empty;
        }

        public static string BudgetNo(int year, int month)
        {
            return (year * 100 + month).ToString(CultureInfo.InvariantCulture);
        }

        public static DateTime MonthStart(int year, int month)
        {
            return new DateTime(year, month, 1);
        }

        public static DateTime MonthEnd(int year, int month)
        {
            return new DateTime(year, month, DateTime.DaysInMonth(year, month));
        }

        public static string MonthColumn(int month)
        {
            return "M" + month.ToString("00", CultureInfo.InvariantCulture);
        }

        public static string ActualColumn(int month)
        {
            return "A" + month.ToString("00", CultureInfo.InvariantCulture);
        }

        public static decimal Round2(decimal value)
        {
            return decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        }
    }
}
