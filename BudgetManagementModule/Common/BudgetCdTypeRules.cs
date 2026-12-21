using System;
using System.Linq;
using Sentez.Localization;

namespace BudgetManagementModule.Common
{
    public static class BudgetCdTypeRules
    {
        public static string Digits(string accountCode)
        {
            if (string.IsNullOrEmpty(accountCode))
                return string.Empty;
            return new string(accountCode.Where(char.IsDigit).ToArray());
        }

        public static bool IsIncome6(string accountCode)
        {
            return Digits(accountCode).StartsWith("6", StringComparison.Ordinal);
        }

        public static bool IsExpense7(string accountCode)
        {
            return Digits(accountCode).StartsWith("7", StringComparison.Ordinal);
        }

        public static byte? ForAccount(string accountCode)
        {
            if (IsIncome6(accountCode))
                return BudgetManagementConsts.CDTypeIncome;
            if (IsExpense7(accountCode))
                return BudgetManagementConsts.CDTypeExpense;
            return null;
        }

        public static byte Normalize(int cdType)
        {
            return cdType == BudgetManagementConsts.CDTypeIncome ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
        }

        public static bool Matches(string accountCode, int cdType)
        {
            byte? required = ForAccount(accountCode);
            return required == null || required.Value == Normalize(cdType);
        }

        public static string NameOf(int cdType)
        {
            return Normalize(cdType) == BudgetManagementConsts.CDTypeIncome ? SLanguage.GetString("Gelir") : SLanguage.GetString("Gider");
        }

        public static string RejectMessage(string accountCode, int cdType)
        {
            string accountSide = ForAccount(accountCode) == BudgetManagementConsts.CDTypeIncome ? SLanguage.GetString("gelir") : SLanguage.GetString("gider");
            return string.Format(SLanguage.GetString("{0} {1} hesabıdır. {2} bütçe grubu seçilemez."), accountCode, accountSide, NameOf(cdType));
        }

        /// <summary>Hesap kodu parametredeki gelir öneki veya gider öneklerinden biriyle başlar.</summary>
        public static bool IsBudgetPrefixAccount(string accountCode)
        {
            string digits = Digits(accountCode);
            if (digits.Length == 0)
                return false;
            string income = BudgetSettings.IncomePrefixDigits;
            if (!string.IsNullOrEmpty(income) && digits.StartsWith(income, StringComparison.Ordinal))
                return true;
            return IsExpenseBudgetAccount(accountCode);
        }

        public static bool IsExpenseBudgetAccount(string accountCode)
        {
            string digits = Digits(accountCode);
            if (digits.Length < 3 || !int.TryParse(digits.Substring(0, 3), out int head))
                return false;
            return BudgetSettings.ExpensePrefixes.Contains(head);
        }

        public static bool IsIncomeChartAccount(string accountCode)
        {
            string digits = Digits(accountCode);
            if (digits.Length < 3 || !int.TryParse(digits.Substring(0, 3), out int head))
                return false;
            return head >= 600 && head <= 699;
        }

        public static bool IsPersonnelAccount(string accountCode)
        {
            string digits = Digits(accountCode);
            return digits.StartsWith(BudgetSettings.PersonnelAccountPrefix, StringComparison.Ordinal) && digits.Length >= BudgetSettings.PersonnelAccountMinLength;
        }
    }
}
