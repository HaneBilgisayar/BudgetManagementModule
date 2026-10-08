using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>
    /// Muhasebe Gelir Bütçesi Raporu: 6 ile başlayan hesaplar, fiili alacak − borç; bütçesi olmayan fişli hesaplar da listelenir.
    /// Yıllık: hesaplar ilk 3 haneye göre gruplanır, grup satırı önekteki bütün hesapların toplamıdır.
    /// Aylık / Dönemsel: alt hesap fiilisi ana hesabın ay fiiline eklenir, alt hesap kendi fiilisini de gösterir.
    /// Dip şerit: 60/64/67 gelir, 61-63/65/66/68/69 gider (mutlak), kâr = gelir − gider.
    /// </summary>
    public sealed class IncomePage : IWorkbookPage
    {
        const string MainField = "MainLabel";
        const string AccountField = "AccountLabel";

        public string Key => "incomeaccountreport";
        public string Title => WorkbookMath.T("Muhasebe Gelir Bütçesi Raporu");
        public WorkbookSpan DefaultSpan => WorkbookSpan.Yearly;
        public WorkbookFeatures Features => WorkbookFeatures.Layout | WorkbookFeatures.RowFilters | WorkbookFeatures.IncomeEntry | WorkbookFeatures.AccountMenu;
        public WorkbookTheme Theme => WorkbookTheme.Variance;

        sealed class Account
        {
            public int Id;
            public string Code;
            public string Display;
            public string Prefix;
            public bool IsMain;
            public readonly decimal[] Budget = new decimal[13];
            public readonly decimal[] Actual = new decimal[13];
            public decimal BudgetTotal => Sum(Budget);
            public decimal ActualTotal => Sum(Actual);
        }

        static string Digits(string code)
        {
            return new string((code ?? string.Empty).Where(char.IsDigit).ToArray());
        }

        public static string Prefix3(string code)
        {
            string digits = Digits(code);
            return digits.Length <= 3 ? digits : digits.Substring(0, 3);
        }

        /// <summary>Gelir tablosu işareti: 1 gelir, -1 gider, 0 dip şeride girmez.</summary>
        public static int StatementSign(string code)
        {
            string digits = Digits(code);
            if (digits.Length < 2)
                return 0;
            switch (digits.Substring(0, 2))
            {
                case "60":
                case "64":
                case "67":
                    return 1;
                case "61":
                case "62":
                case "63":
                case "65":
                case "66":
                case "68":
                case "69":
                    return -1;
                default:
                    return 0;
            }
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                total += months[m];
            return total;
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            Dictionary<int, Account> accounts = new Dictionary<int, Account>();
            foreach (BudgetLine line in BudgetLineSource.Income(context).Where(l => use[l.Month]))
            {
                if (!accounts.TryGetValue(line.AccountId, out Account account))
                {
                    account = new Account { Id = line.AccountId, Code = line.AccountCode, Display = line.AccountDisplay, Prefix = Prefix3(line.AccountCode), IsMain = Digits(line.AccountCode).Length <= 3 };
                    accounts.Add(line.AccountId, account);
                }
                account.Budget[line.Month] += line.Budget;
                account.Actual[line.Month] += line.Actual;
            }

            WorkbookTable t = new WorkbookTable(this);
            t.Text(MainField, "Ana Hesap", 220);
            t.Text(AccountField, "Hesap", 260);
            VarianceWriter writer = new VarianceWriter(t, state, false, AccountField);
            writer.Columns();

            List<Account> ordered = accounts.Values.OrderBy(a => a.Prefix, StringComparer.Ordinal).ThenBy(a => a.Code, StringComparer.Ordinal).ToList();
            Dictionary<string, Account> mains = ordered.Where(a => a.IsMain).GroupBy(a => a.Prefix).ToDictionary(g => g.Key, g => g.First());
            Func<string, string> mainLabel = prefix => mains.TryGetValue(prefix, out Account main) ? main.Display : prefix;

            if (!state.HasMonthColumns)
            {
                foreach (IGrouping<string, Account> group in ordered.GroupBy(a => a.Prefix))
                {
                    List<Account> visible = group.Where(a => state.Keep(a.BudgetTotal, a.ActualTotal)).ToList();
                    if (visible.Count == 0)
                        continue;
                    decimal[] budget = new decimal[13];
                    decimal[] actual = new decimal[13];
                    foreach (Account account in visible)
                    {
                        WorkbookMath.Add(budget, account.Budget);
                        WorkbookMath.Add(actual, account.Actual);
                    }
                    Account main = visible.FirstOrDefault(a => a.IsMain);
                    string label = mainLabel(group.Key);
                    writer.Write(WorkbookKinds.Total, r => r[MainField] = label, budget, actual, main?.Id ?? 0, "prefix:" + group.Key, false);
                    foreach (Account account in visible.Where(a => a != main))
                        writer.Write(WorkbookKinds.Detail, r => { r[MainField] = label; r[AccountField] = account.Display; }, account.Budget, account.Actual, account.Id);
                }
            }
            else
            {
                Dictionary<string, decimal[]> childActual = new Dictionary<string, decimal[]>();
                foreach (Account account in ordered.Where(a => !a.IsMain))
                {
                    if (!childActual.TryGetValue(account.Prefix, out decimal[] months))
                    {
                        months = new decimal[13];
                        childActual.Add(account.Prefix, months);
                    }
                    WorkbookMath.Add(months, account.Actual);
                }
                foreach (Account account in ordered)
                {
                    decimal[] actual = (decimal[])account.Actual.Clone();
                    if (account.IsMain && childActual.TryGetValue(account.Prefix, out decimal[] children))
                        WorkbookMath.Add(actual, children);
                    if (!state.Keep(account.BudgetTotal, Sum(actual)))
                        continue;
                    string label = mainLabel(account.Prefix);
                    writer.Write(WorkbookKinds.Detail, r => { r[MainField] = label; r[AccountField] = account.Display; }, account.Budget, actual, account.Id);
                }
            }

            decimal incomeBudget = 0m, incomeActual = 0m, expenseBudget = 0m, expenseActual = 0m;
            foreach (Account account in accounts.Values.Where(a => state.Keep(a.BudgetTotal, a.ActualTotal)))
            {
                int sign = StatementSign(account.Code);
                if (sign > 0)
                {
                    incomeBudget += account.BudgetTotal;
                    incomeActual += account.ActualTotal;
                }
                else if (sign < 0)
                {
                    expenseBudget += Math.Abs(account.BudgetTotal);
                    expenseActual += Math.Abs(account.ActualTotal);
                }
            }
            t.Result.Footer.Add(new WorkbookFooterLine { Label = WorkbookMath.T("Gelir"), Budget = incomeBudget, Actual = incomeActual, Back = "#ECFDF5" });
            t.Result.Footer.Add(new WorkbookFooterLine { Label = WorkbookMath.T("Gider"), Budget = expenseBudget, Actual = expenseActual, Back = "#FEF2F2" });
            t.Result.Footer.Add(new WorkbookFooterLine { Label = WorkbookMath.T("Kâr"), Budget = incomeBudget - expenseBudget, Actual = incomeActual - expenseActual, Back = "#DBEAFE", IsBold = true });
            return t.Result;
        }
    }
}
