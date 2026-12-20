using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>Gelir Hesaplar Mizan. Aynı şirket ve yıl bellekte kalır. Dönem ve bakiye fişi yeniden okumaz.</summary>
    public static class IncomeAccountTrialEngine
    {
        public const string Menu = "Gelir Hesaplar Mizan Raporu";
        public const string Band = Menu;
        public const string HelpKey = "gelirhesapmizan";
        const int CacheCap = 6;
        static readonly object CacheGate = new object();
        static readonly Dictionary<string, Source> Cache = new Dictionary<string, Source>(StringComparer.Ordinal);
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        /// <summary>Bu şirket ve yılın gelir ve gider mizanını düşürür. Yenile ve fiili yenileme bunu çağırır.</summary>
        public static void Forget(int companyId, int year)
        {
            if (companyId <= 0 || year <= 0)
                return;
            string prefix = companyId.ToString(CultureInfo.InvariantCulture) + "|" + year.ToString(CultureInfo.InvariantCulture) + "|";
            lock (CacheGate)
            {
                List<string> keys = new List<string>();
                foreach (string key in Cache.Keys)
                {
                    if (key.StartsWith(prefix, StringComparison.Ordinal))
                        keys.Add(key);
                }
                foreach (string key in keys)
                    Cache.Remove(key);
            }
        }

        public sealed class Scope
        {
            public string Menu;
            public string QueryName;
            public string FromCode;
            public string ToCode;
            public int GroupType;
            public string AccountBand;

            public static readonly Scope Income = new Scope
            {
                Menu = IncomeAccountTrialEngine.Menu,
                QueryName = "IncomeAccountTrial",
                FromCode = "6",
                ToCode = "7",
                GroupType = 0,
                AccountBand = "6"
            };

            public static readonly Scope Expense = new Scope
            {
                Menu = "Gider Hesaplar Mizan Raporu",
                QueryName = "ExpenseAccountTrial",
                FromCode = "7",
                ToCode = "8",
                GroupType = 1,
                AccountBand = "7"
            };
        }

        public sealed class Fact
        {
            public string GroupCode = "";
            public string GroupName = "";
            public int IncomeOrder = int.MaxValue;
            public int ExpenseOrder = int.MaxValue;
            public int AccountId;
            public string AccountCode = "";
            public string AccountName = "";
            public decimal[] Debit = new decimal[13];
            public decimal[] Credit = new decimal[13];
        }

        public sealed class Source
        {
            public int Year;
            public List<Fact> Facts = new List<Fact>();
            public string Note = "";
            public string AccountBand = "6";
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public double Width;
            public bool Frozen;
            public bool Amount;
            public bool Center;
            public string HeaderBack = "#FDE047";
        }

        public sealed class Line
        {
            public string Look = "Line";
            public Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        public sealed class Page
        {
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
            public string Note = "";
        }

        public static Source Load(int companyId, int year)
        {
            return Load(companyId, year, Scope.Income);
        }

        public static Source Load(int companyId, int year, Scope scope)
        {
            scope = scope ?? Scope.Income;
            if (companyId <= 0 || year <= 0)
                return Read(companyId, year, scope);
            ActualStamp.Refresh(companyId, year);
            string key = companyId.ToString(CultureInfo.InvariantCulture) + "|"
                + year.ToString(CultureInfo.InvariantCulture) + "|"
                + (scope.QueryName ?? "");
            lock (CacheGate)
            {
                Source hit;
                if (Cache.TryGetValue(key, out hit))
                    return hit;
            }
            Source loaded = Read(companyId, year, scope);
            lock (CacheGate)
            {
                Cache[key] = loaded;
                while (Cache.Count > CacheCap)
                {
                    string oldest = null;
                    foreach (string item in Cache.Keys)
                    {
                        if (!string.Equals(item, key, StringComparison.Ordinal))
                        {
                            oldest = item;
                            break;
                        }
                    }
                    if (oldest == null)
                        break;
                    Cache.Remove(oldest);
                }
            }
            return loaded;
        }

        static Source Read(int companyId, int year, Scope scope)
        {
            scope = scope ?? Scope.Income;
            Source source = new Source { Year = year, AccountBand = scope.AccountBand ?? "6" };
            if (companyId <= 0)
            {
                source.Note = "Şirket seçili değil.";
                return source;
            }

            DataTable table = BudgetDb.Query(scope.QueryName ?? "IncomeAccountTrial", @"
SELECT LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) GroupCode,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))) GroupName,
       g.IncomeOrderNo IncomeOrder,
       g.ExpenseOrderNo ExpenseOrder,
       a.RecId AccountId,
       LTRIM(RTRIM(ISNULL(a.AccountCode, N''))) AccountCode,
       LTRIM(RTRIM(ISNULL(a.AccountName, N''))) AccountName,
       MONTH(gli.ReceiptDate) Mon,
       SUM(ISNULL(gli.Debit, 0)) Debit,
       SUM(ISNULL(gli.Credit, 0)) Credit
FROM " + BudgetSql.ActualLines("C", "Y") + @" gli
INNER JOIN dbo.Erp_GLAccount AS a WITH (NOLOCK) ON a.RecId = gli.AccountId
LEFT JOIN dbo.Erp_BudgetMainGroup AS g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId
   AND ISNULL(g.IsDeleted, 0) = 0
   AND ISNULL(g.CDType, 1) = " + scope.GroupType.ToString(CultureInfo.InvariantCulture) + @"
WHERE LTRIM(RTRIM(a.AccountCode)) >= @From
  AND LTRIM(RTRIM(a.AccountCode)) < @To
  AND ISNULL(a.IsDeleted, 0) = 0
GROUP BY LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))),
         LTRIM(RTRIM(ISNULL(g.BudgetGroupName, N''))),
         g.IncomeOrderNo,
         g.ExpenseOrderNo,
         a.RecId,
         LTRIM(RTRIM(ISNULL(a.AccountCode, N''))),
         LTRIM(RTRIM(ISNULL(a.AccountName, N''))),
         MONTH(gli.ReceiptDate)", BudgetDb.Args("C", companyId, "Y", year, "From", scope.FromCode, "To", scope.ToCode));

            Dictionary<string, Fact> map = new Dictionary<string, Fact>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                string code = BudgetDb.Str(row["AccountCode"]);
                if (code.Length == 0)
                    continue;
                Fact line;
                if (!map.TryGetValue(code, out line))
                {
                    string groupCode = BudgetDb.Str(row["GroupCode"]);
                    line = new Fact
                    {
                        GroupCode = groupCode,
                        GroupName = groupCode.Length == 0 ? "" : BudgetDb.Str(row["GroupName"]),
                        IncomeOrder = OrderOf(row, "IncomeOrder"),
                        ExpenseOrder = OrderOf(row, "ExpenseOrder"),
                        AccountId = BudgetDb.Int(row["AccountId"]),
                        AccountCode = code,
                        AccountName = BudgetDb.Str(row["AccountName"])
                    };
                    map[code] = line;
                }
                else if (line.AccountName.Length == 0)
                {
                    line.AccountName = BudgetDb.Str(row["AccountName"]);
                }
                line.Debit[month] += BudgetDb.Dec(row["Debit"]);
                line.Credit[month] += BudgetDb.Dec(row["Credit"]);
            }
            source.Facts = Arrange(map.Values);
            return source;
        }

        /// <summary>
        /// Önce GL grupları, gelir sıra numarasına göre. Sonra diğer gruplar. En sonda GD grupları, gider sıra numarasına göre.
        /// Sıra numarası boş ya da sıfır olan grup kendi tarafının sonunda, koduna göre durur. Aynı grupta hesaplar kod sırasındadır.
        /// </summary>
        public static List<Fact> Arrange(IEnumerable<Fact> lines)
        {
            return lines
                .Where(line => line.Debit.Sum() != 0m || line.Credit.Sum() != 0m)
                .OrderBy(line => Side(line.GroupCode))
                .ThenBy(line => Placed(line))
                .ThenBy(line => line.GroupCode, StringComparer.OrdinalIgnoreCase)
                .ThenBy(line => (line.AccountCode ?? "").Replace(" ", ""), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static (decimal Amount, string Kind) Balance(decimal debit, decimal credit)
        {
            decimal net = debit - credit;
            if (net > 0m)
                return (net, "BB");
            if (net < 0m)
                return (-net, "AB");
            return (0m, "");
        }

        public static Page Present(Source source, string period, IList<int> checkedMonths, string balanceMode)
        {
            Page page = new Page();
            int year = source == null ? 0 : source.Year;
            if (source == null || !string.IsNullOrEmpty(source.Note))
            {
                page.Note = source == null ? "" : source.Note;
                return page;
            }
            if (source.Facts.Count == 0)
            {
                page.Note = year.ToString(CultureInfo.InvariantCulture) + " yılında " + BandOf(source) + " ile başlayan hesapta hareket yok.";
                return page;
            }

            int[] shown = ShownMonths(period, checkedMonths);
            int[] window = Window(period, checkedMonths);
            bool monthlyBalance = balanceMode == "Aylık Bakiye" && period != "Yıllık";
            bool totalBalance = balanceMode == "Toplam Bakiye" || balanceMode == "Aylık Bakiye";

            page.Columns.Add(Col("GroupCode", "Ana Grup Kodu", 120, true, false, false, "#FDE047"));
            page.Columns.Add(Col("GroupName", "Ana Grup Adı", 200, true, false, false, "#FDE047"));
            page.Columns.Add(Col("AccountCode", "Hesap Kodu", 140, true, false, false, "#FDE047"));
            page.Columns.Add(Col("AccountName", "Hesap Adı", 240, true, false, false, "#FDE047"));
            foreach (int month in shown)
            {
                string name = BudgetManagementConsts.MonthName(month);
                page.Columns.Add(Col("D" + month, name + " Borç", 118, false, true, false, "#FDE047"));
                page.Columns.Add(Col("C" + month, name + " Alacak", 118, false, true, false, "#A7F3D0"));
                if (!monthlyBalance)
                    continue;
                page.Columns.Add(Col("B" + month, name + " Bakiye Tutar", 124, false, true, false, "#BFDBFE"));
                page.Columns.Add(Col("K" + month, name + " Bakiye Türü", 96, false, false, true, "#BFDBFE"));
            }
            page.Columns.Add(Col("DebitTotal", "Toplam Borç", 128, false, true, false, "#FDE047"));
            page.Columns.Add(Col("CreditTotal", "Toplam Alacak", 128, false, true, false, "#A7F3D0"));
            if (totalBalance)
            {
                page.Columns.Add(Col("BalanceTotal", "Toplam Bakiye Tutar", 140, false, true, false, "#BFDBFE"));
                page.Columns.Add(Col("BalanceKind", "Toplam Bakiye Türü", 110, false, false, true, "#BFDBFE"));
            }

            decimal[] debit = new decimal[13];
            decimal[] credit = new decimal[13];
            foreach (Fact fact in source.Facts)
            {
                Add(debit, fact.Debit);
                Add(credit, fact.Credit);
                string look = string.IsNullOrWhiteSpace(fact.GroupCode) ? "Loose" : "Line";
                page.Lines.Add(Make(look, fact.AccountId, fact.GroupCode, fact.GroupName, fact.AccountCode, fact.AccountName, fact.Debit, fact.Credit, window, page.Columns));
            }
            page.Lines.Add(Make("Total", 0, "", "", "", "Rapor Toplamı", debit, credit, window, page.Columns));

            string balance = "";
            if (balanceMode == "Toplam Bakiye")
                balance = " Toplam bakiye, toplam borç ile toplam alacağın farkıdır. Ay kolonunda bakiye yoktur. Borç büyükse tür BB, alacak büyükse tür AB yazılır.";
            else if (balanceMode == "Aylık Bakiye")
                balance = " Aylık bakiye, o ayın borç ile alacağının farkıdır. Toplam bakiye, dönem toplamındandır. Borç büyükse tür BB, alacak büyükse tür AB yazılır.";
            page.Note = source.Facts.Count.ToString(CultureInfo.InvariantCulture) + " hesap. Borç ve alacak, " + BandOf(source) + " ile başlayan onaylı muhasebe fişinin ay toplamıdır." + balance;
            return page;
        }

        static Line Make(string look, int accountId, string groupCode, string groupName, string code, string name, decimal[] debit, decimal[] credit, int[] window, List<Column> columns)
        {
            decimal debitTotal = 0m;
            decimal creditTotal = 0m;
            foreach (int month in window)
            {
                debitTotal += debit[month];
                creditTotal += credit[month];
            }
            var total = Balance(debitTotal, creditTotal);
            Line line = new Line { Look = look };
            line.Values["GroupCode"] = groupCode ?? "";
            line.Values["GroupName"] = groupName ?? "";
            line.Values["AccountId"] = accountId > 0 ? accountId.ToString(CultureInfo.InvariantCulture) : "";
            line.Values["AccountCode"] = code ?? "";
            line.Values["AccountName"] = name ?? "";
            for (int month = 1; month <= 12; month++)
            {
                var monthBalance = Balance(debit[month], credit[month]);
                line.Values["D" + month] = Money(debit[month]);
                line.Values["C" + month] = Money(credit[month]);
                line.Values["B" + month] = Money(monthBalance.Amount);
                line.Values["K" + month] = monthBalance.Kind;
            }
            line.Values["DebitTotal"] = Money(debitTotal);
            line.Values["CreditTotal"] = Money(creditTotal);
            line.Values["BalanceTotal"] = Money(total.Amount);
            line.Values["BalanceKind"] = total.Kind;
            foreach (Column column in columns)
            {
                if (!line.Values.ContainsKey(column.Field))
                    line.Values[column.Field] = "";
            }
            return line;
        }

        static int[] ShownMonths(string period, IList<int> checkedMonths)
        {
            return BudgetMonthWindow.Columns(period, checkedMonths);
        }

        static int[] Window(string period, IList<int> checkedMonths)
        {
            return BudgetMonthWindow.Total(period, checkedMonths);
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12; month++)
                target[month] += source[month];
        }

        static int Side(string code)
        {
            if ((code ?? "").StartsWith("GL", StringComparison.OrdinalIgnoreCase))
                return 0;
            if ((code ?? "").StartsWith("GD", StringComparison.OrdinalIgnoreCase))
                return 2;
            return 1;
        }

        static int Placed(Fact line)
        {
            int order = (line.GroupCode ?? "").StartsWith("GD", StringComparison.OrdinalIgnoreCase) ? line.ExpenseOrder : line.IncomeOrder;
            return order > 0 && order < int.MaxValue ? order : int.MaxValue;
        }

        static int OrderOf(DataRow row, string column)
        {
            if (row.IsNull(column))
                return int.MaxValue;
            return BudgetDb.Int(row[column]);
        }

        static Column Col(string field, string caption, double width, bool frozen, bool amount, bool center, string header)
        {
            return new Column
            {
                Field = field,
                Caption = caption,
                Width = width,
                Frozen = frozen,
                Amount = amount,
                Center = center,
                HeaderBack = header
            };
        }

        /// <summary>Hesabın seçilen aydaki onaylı fiili satırları. Mizan tutarı bu satırların toplamıdır.</summary>
        public static DataTable Movements(int companyId, int year, int accountId, int month)
        {
            if (companyId <= 0 || year <= 0 || accountId <= 0 || month < 1 || month > 12)
                return new DataTable("IncomeAccountTrialMoves");
            return BudgetDb.Query("IncomeAccountTrialMoves", @"
SELECT ISNULL(i.ReceiptNo, N'') ReceiptNo,
       CONVERT(nvarchar(10), i.StartDate, 104) MoveDate,
       ISNULL(i.Explanation, N'') Explanation,
       ISNULL(i.CostCenterCode, N'') CostCenterCode,
       ISNULL(i.ProjectCode, N'') ProjectCode,
       ISNULL(i.Debit, 0) Debit,
       ISNULL(i.Credit, 0) Credit
FROM Erp_BudgetActualItem i WITH (NOLOCK)
INNER JOIN Erp_BudgetActual a WITH (NOLOCK) ON a.RecId = i.BudgetActualId
WHERE a.CompanyId = @C AND a.FiscalYear = @Y
  AND i.AccountId = @A
  AND ISNULL(i.FiscalMonth, 1) = @M
  AND ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1 AND ISNULL(i.IsDeleted, 0) = 0
  AND i.ItemType IN (" + BudgetManagementConsts.ActualItemIncome + ", " + BudgetManagementConsts.ActualItemExpense + @")
ORDER BY i.StartDate, i.ReceiptNo, i.ItemOrderNo",
                BudgetDb.Args("C", companyId, "Y", year, "A", accountId, "M", month));
        }

        static string BandOf(Source source)
        {
            string band = source == null ? "" : (source.AccountBand ?? "").Trim();
            return band.Length == 0 ? "6" : band;
        }

        static string Money(decimal value)
        {
            return value.ToString("N2", Tr);
        }
    }
}
