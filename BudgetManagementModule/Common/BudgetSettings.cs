using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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

        /// <summary>Satış tonajı hizmet kartı özel kodu. Parametre boşsa "Bütçe".</summary>
        public static string SalesServiceSpecialCode
        {
            get
            {
                string value = (Parameters?.SalesServiceSpecialCode ?? string.Empty).Trim();
                return value.Length == 0 ? BudgetManagementConsts.SalesServiceSpecialCode : value;
            }
        }

        /// <summary>Gelir başlık serisi, iki hane. Boş veya geçersizse 00.</summary>
        public static string IncomeBudgetSeries => Series(Parameters?.IncomeBudgetSeries, "00");

        /// <summary>Gider başlık serisi, iki hane. Boş veya geçersizse 01.</summary>
        public static string ExpenseBudgetSeries => Series(Parameters?.ExpenseBudgetSeries, "01");

        static string Series(string value, string fallback)
        {
            string digits = BudgetCdTypeRules.Digits(value ?? string.Empty);
            if (digits.Length == 0)
                return fallback;
            if (digits.Length == 1)
                digits = "0" + digits;
            return digits.Length == 2 ? digits : fallback;
        }

        public static string PersonnelCodeSql(string accountAlias)
        {
            return "REPLACE(REPLACE(REPLACE(" + accountAlias + ".AccountCode, N' ', N''), N'.', N''), N'-', N'')";
        }

        public static string PersonnelLikeSql(string accountAlias, bool match)
        {
            string op = match ? "LIKE" : "NOT LIKE";
            return " AND " + PersonnelCodeSql(accountAlias) + " " + op + " N'" + BudgetManagementConsts.PersonnelAccountPrefix + "%'";
        }

        /// <summary>Fatura satırındaki fiili kg kolon adı. Yalnız harf, rakam ve alt çizgi kabul edilir; aksi halde UD_KG.</summary>
        public static string InvoiceLineKgColumn
        {
            get
            {
                string value = (Parameters?.InvoiceLineKgColumn ?? string.Empty).Trim();
                return Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_]{0,39}$") ? value : "UD_KG";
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
