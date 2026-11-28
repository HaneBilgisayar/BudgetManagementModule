namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Tip 2 muhasebe bütçesinde gelir/gider tarafı: başlık Erp_Budget.CDType.
    /// Dolu CDType numarayı ezer; boşken eski GL00/GD01/sayaç kuralları uygulanır.
    /// </summary>
    public static class LedgerBudgetSide
    {
        public const byte Income = 0;
        public const byte Expense = 1;

        public static byte Normalize(int? value)
        {
            if (value == null)
                return Expense;
            if (value.Value <= Income)
                return Income;
            return Expense;
        }

        public static byte? NormalizeNullable(object value)
        {
            if (value == null || value == System.DBNull.Value)
                return null;
            int n = System.Convert.ToInt32(value);
            if (n <= Income)
                return Income;
            return Expense;
        }

        /// <summary>Sayaç fişi: 0000 ile başlayan salt rakam (ör. 00000001).</summary>
        public static string UnsetCounterSql(string alias = "b")
        {
            string b = alias ?? "b";
            return "("
                + b + ".CDType IS NULL"
                + " AND " + b + ".BudgetNo LIKE N'0000%'"
                + " AND " + b + ".BudgetNo NOT LIKE N'%[^0-9]%'"
                + ")";
        }

        public static string IncomeSql(string alias = "b")
        {
            string b = alias ?? "b";
            return "("
                + b + ".CDType = 0"
                + " OR (" + b + ".CDType IS NULL AND " + b + ".BudgetNo LIKE N'GL00%')"
                + ")";
        }

        public static string ExpenseSql(string alias = "b")
        {
            string b = alias ?? "b";
            return "("
                + b + ".CDType = 1"
                + " OR (" + b + ".CDType IS NULL AND " + b + ".BudgetNo LIKE N'GD01%')"
                + " OR ("
                + b + ".CDType IS NULL"
                + " AND " + b + ".BudgetNo NOT LIKE N'GL00%'"
                + " AND NOT (" + b + ".BudgetNo LIKE N'0000%' AND " + b + ".BudgetNo NOT LIKE N'%[^0-9]%')"
                + ")"
                + ")";
        }

        /// <summary>Gelir listesi: gelir ifadesi veya seçilmemiş sayaç.</summary>
        public static string ListIncomeSql(string alias = "b")
        {
            return "(" + IncomeSql(alias) + " OR " + UnsetCounterSql(alias) + ")";
        }

        /// <summary>Gider listesi: gider ifadesi veya seçilmemiş sayaç.</summary>
        public static string ListExpenseSql(string alias = "b")
        {
            return "(" + ExpenseSql(alias) + " OR " + UnsetCounterSql(alias) + ")";
        }
    }
}
