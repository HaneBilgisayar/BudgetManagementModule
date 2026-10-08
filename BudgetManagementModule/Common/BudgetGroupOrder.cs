using System.Globalization;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Bütçe ana grubunun rapor sırası. Sıra no dolu (0'dan büyük) gruplar küçükten büyüğe, boş olanlar sonda;
    /// eşitlikte grup kodu belirler. Gelir bölümünde IncomeOrderNo, gider bölümünde ExpenseOrderNo kullanılır.
    /// </summary>
    public static class BudgetGroupOrder
    {
        public const string IncomeColumn = "IncomeOrderNo";
        public const string ExpenseColumn = "ExpenseOrderNo";

        const int Empty = 999999;

        public static string Column(bool income)
        {
            return income ? IncomeColumn : ExpenseColumn;
        }

        /// <summary>String SortKey içinde doğru sıralanan, 6 hane sıfır dolgulu SQL ifadesi.</summary>
        public static string Sql(string alias, bool income)
        {
            string column = alias + "." + Column(income);
            return "RIGHT(N'000000' + CAST(CASE WHEN ISNULL(" + column + ", 0) > 0 THEN " + column + " ELSE " + Empty + " END AS NVARCHAR(6)), 6)";
        }

        public static int Key(object orderNo)
        {
            int value = BudgetDb.Int(orderNo);
            return value > 0 ? value : Empty;
        }

        public static string KeyText(object orderNo)
        {
            return Key(orderNo).ToString("000000", CultureInfo.InvariantCulture);
        }
    }
}
