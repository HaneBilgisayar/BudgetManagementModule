using System;
using System.Globalization;

namespace BudgetManagementModule.Common
{
    public static class BudgetManagementConsts
    {
        public const short SalesBudgetType = 1;
        public const short GLAccountBudgetType = 2;
        /// <summary>Personel bütçesi. Numara yyyyAA. Tutar ve kişi aynı satırdadır. Salt okunur tip listesindedir.</summary>
        public const short PersonnelBudgetType = 5;
        /// <summary>Muhasebe fiili. Gelir ve gider aynı tiptedir; taraf önek ve CDType ile ayrılır. Bütçe tipi listesine eklenmez.</summary>
        public const short ActualBudgetType = 20;
        /// <summary>Satış fiili. Bütçe tipi listesine eklenmez.</summary>
        public const short SalesActualBudgetType = 21;
        /// <summary>Döviz fiili. Bütçe tipi listesine eklenmez.</summary>
        public const short ForexActualBudgetType = 30;
        public const short ForexBudgetType = 10;
        public const short OtherBudgetType = 99;
        public const short LegacyIncomeBudgetType = 50;

        public const byte CDTypeIncome = 0;
        public const byte CDTypeExpense = 1;

        public const string IncomeActualPrefix = "GLR0";
        public const string ExpenseActualPrefix = "GDR1";
        public const string SalesActualPrefix = "STN1";
        public const string ForexActualPrefix = "KUR0";

        /// <summary>Çekirdek kart hesabı ItemId'dedir; modül AccountId yazar. Rapor ikisini de okur.</summary>
        public const string BudgetAccountExpr = "COALESCE(NULLIF(i.ItemId, 0), i.AccountId)";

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

        /// <summary>Gelir GL, gider GD. Seri iki hane, ardından yıl ve ay. Örnek GL00202601, GD01202612.</summary>
        public static string SideBudgetNo(int year, int month, bool income, string series)
        {
            string ser = string.IsNullOrEmpty(series) || series.Length != 2 ? (income ? "00" : "01") : series;
            string prefix = income ? "GL" : "GD";
            return prefix + ser + year.ToString("0000", CultureInfo.InvariantCulture) + month.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Muhasebe fiili. Gelir GLR0202501, gider GDR1202501.</summary>
        public static string ActualBudgetNo(int year, int month, bool income)
        {
            string prefix = income ? IncomeActualPrefix : ExpenseActualPrefix;
            return prefix + BudgetNo(year, month);
        }

        /// <summary>Satış fiili. Örnek STN1202501.</summary>
        public static string SalesActualBudgetNo(int year, int month)
        {
            return SalesActualPrefix + BudgetNo(year, month);
        }

        /// <summary>Döviz fiili. Örnek KUR0202501.</summary>
        public static string ForexActualBudgetNo(int year, int month)
        {
            return ForexActualPrefix + BudgetNo(year, month);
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
