using System;
using System.Collections.Generic;
using System.Linq;
using BudgetManagementModule.Parameters;

namespace BudgetManagementModule.Common
{
    /// <summary>
    /// Modül parametrelerini okur; parametre boşsa sabit varsayılanlara döner.
    /// </summary>
    public static class BudgetSettings
    {
        static BudgetManagementParameters Parameters
        {
            get
            {
                try
                {
                    return BudgetDb.Session?.ParamService?.GetParameterClass<BudgetManagementParameters>();
                }
                catch
                {
                    return null;
                }
            }
        }

        public static string PersonnelAccountPrefix
        {
            get
            {
                string value = BudgetCdTypeRules.Digits(Parameters?.PersonnelAccountPrefix);
                return string.IsNullOrEmpty(value) ? BudgetManagementConsts.PersonnelAccountPrefix : value;
            }
        }

        public static int PersonnelAccountMinLength => Math.Max(PersonnelAccountPrefix.Length, BudgetManagementConsts.PersonnelAccountMinLength);

        public static int[] ExpensePrefixes
        {
            get
            {
                int[] list = ParsePrefixes(Parameters?.ExpenseAccountPrefixes);
                return list.Length == 0 ? BudgetManagementConsts.ExpensePrefixes : list;
            }
        }

        public static string IncomeAccountPrefix
        {
            get
            {
                string value = BudgetCdTypeRules.Digits(Parameters?.IncomeAccountPrefix);
                return string.IsNullOrEmpty(value) ? "6" : value;
            }
        }

        public static short InvoiceTonajReceiptType
        {
            get
            {
                short value = Parameters?.InvoiceTonajReceiptType ?? 0;
                return value > 0 ? value : BudgetManagementConsts.InvoiceTonajReceiptType;
            }
        }

        public static int InvoiceTonajTradingGroupId
        {
            get
            {
                int value = Parameters?.InvoiceTonajTradingGroupId ?? 0;
                return value > 0 ? value : BudgetManagementConsts.InvoiceTonajTradingGroupId;
            }
        }

        static int[] ParsePrefixes(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new int[0];
            List<int> list = new List<int>();
            foreach (string part in text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string digits = BudgetCdTypeRules.Digits(part);
                if (digits.Length == 3 && int.TryParse(digits, out int prefix) && prefix >= 700 && prefix <= 799 && !list.Contains(prefix))
                    list.Add(prefix);
            }
            return list.OrderBy(x => x).ToArray();
        }
    }
}
