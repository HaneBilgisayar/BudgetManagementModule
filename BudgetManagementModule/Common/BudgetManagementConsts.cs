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
        /// <summary>Sabit kıymet bütçesi. Numara SKB0yyyyMM. Salt okunur tip listesindedir.</summary>
        public const short FixedAssetBudgetType = 33;
        /// <summary>Bütçe kapak kartı. Masraf yeri kartındaki bütçe rapor kartı listesi bu tipi okur.</summary>
        public const short CoverBudgetType = 50;
        public const short OtherBudgetType = 99;

        /// <summary>Bütçe departman kartı. Erp_Department.DepartmentType değeri.</summary>
        public const int BudgetDepartmentType = 100;

        public const byte CDTypeIncome = 0;
        public const byte CDTypeExpense = 1;

        /// <summary>Erp_BudgetActualItem.ItemType. Tonaj.</summary>
        public const string ActualItemTonnage = "1";
        /// <summary>Gelir defteri.</summary>
        public const string ActualItemIncome = "2";
        /// <summary>Gider defteri.</summary>
        public const string ActualItemExpense = "3";
        /// <summary>Kur.</summary>
        public const string ActualItemForex = "4";
        /// <summary>Satış kategorisi.</summary>
        public const string ActualItemSalesCategory = "5";
        /// <summary>Personel fiili kişi. Proje ve ay satırıdır; kişi Pax kolonundadır.</summary>
        public const string ActualItemPersonnel = "7";

        /// <summary>Yemekhane proje kodu. Şirket toplamına girmez; kendi sekmesi okur.</summary>
        public const string CanteenProjectCode = "6800";

        public const string IncomeActualPrefix = "GLR0";
        public const string ExpenseActualPrefix = "GDR1";
        public const string SalesActualPrefix = "STN1";
        public const string ForexActualPrefix = "KUR0";

        /// <summary>Çekirdek kart hesabı ItemId'dedir; modül AccountId yazar. Rapor ikisini de okur.</summary>
        public const string BudgetAccountExpr = "COALESCE(NULLIF(i.ItemId, 0), i.AccountId)";

        public const string PersonnelAccountPrefix = "740030101";
        public const string IncomeAccountPrefix = "6";
        public const int PersonnelAccountMinLength = 11;

        public const short InvoiceTonnageReceiptType = 138;
        public const int InvoiceTonnageTradingGroupId = 1;

        public const string SalesServiceSpecialCode = "Bütçe";
        public const string AmortizationGroupCode = "GÇ32";
        public const string FinanceGroupCode = "GÇ33";
        public const string ForexDiffGroupCode = "GÇ34";
        public const string GroupGl13 = "GL13";
        public const string GroupGd01 = "GD01";
        public const string GroupGd02 = "GD02";
        public const string GroupGd03 = "GD03";
        public const string GroupGd09 = "GD09";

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

        /// <summary>Gelir ve gider fiş no. Maskede # yıl ve aydır. GL00##### → GL00202601. İki hane seri de geçerlidir.</summary>
        public static string SideBudgetNo(int year, int month, bool income, string series)
        {
            string tail = year.ToString("0000", CultureInfo.InvariantCulture) + month.ToString("00", CultureInfo.InvariantCulture);
            string text = (series ?? string.Empty).Trim();
            int hash = text.IndexOf('#');
            if (hash > 0)
                return text.Substring(0, hash) + tail;
            string ser = text.Length == 2 ? text : (income ? "00" : "01");
            string prefix = income ? "GL" : "GD";
            return prefix + ser + tail;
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
