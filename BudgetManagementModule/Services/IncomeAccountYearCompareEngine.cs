using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>Gelir Hesap Yıl Kıyası. İki yıl da hazır fiili kümeden okunur. Fiş yazmaz.</summary>
    public static class IncomeAccountYearCompareEngine
    {
        public const string Menu = "Yıllık Gelir Karşılaştırma";
        public const string Path = "Karşılaştırma \\ Geçmiş yıl Karşılaştırma Raporları";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Source
        {
            public int Year;
            public int PriorYear;
            public bool Archive;
            public List<Account> Accounts = new List<Account>();
        }

        public sealed class Account
        {
            public string Code = "";
            public string Name = "";
            public decimal[] Current = new decimal[13];
            public decimal[] Prior = new decimal[13];
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public int Width;
            public bool Frozen;
            public string Tone;
        }

        public sealed class Line
        {
            public string Look;
            public Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        public sealed class Page
        {
            public string Info = "";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source { Year = year, PriorYear = year - 1, Archive = true };
            if (companyId <= 0 || year <= 0)
                return source;

            source.Archive = ActualSnapshot.HasData(companyId, source.PriorYear);
            Dictionary<string, Account> map = new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase);
            ReadLive(map, companyId, year, true);
            if (source.Archive)
                ReadLive(map, companyId, source.PriorYear, false);
            source.Accounts = map.Values.OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase).ToList();
            return source;
        }

        public static Page Present(Source source, string period, IList<int> checkedMonths)
        {
            Page page = new Page();
            int count = source == null || source.Accounts == null ? 0 : source.Accounts.Count;
            int year = source == null ? 0 : source.Year;
            int prior = source == null ? 0 : source.PriorYear;
            bool archive = source != null && source.Archive;
            if (count == 0 && !archive)
                page.Info = prior.ToString(CultureInfo.InvariantCulture) + " fiili kümesi yok.";
            else
                page.Info = year.ToString(CultureInfo.InvariantCulture) + " · " + prior.ToString(CultureInfo.InvariantCulture) + " · " + count.ToString(CultureInfo.InvariantCulture) + " satır";

            int[] shown = ShownMonths(period, checkedMonths);
            int last = WindowEnd(period, checkedMonths);
            page.Columns.Add(Col("Sira", "Sıra", 56, true, "Identity"));
            page.Columns.Add(Col("Code", "Kod", 120, true, "Identity"));
            page.Columns.Add(Col("Name", "Ad", 280, true, "Identity"));
            foreach (int month in shown)
                AddQuad(page.Columns, "M" + month.ToString("00", CultureInfo.InvariantCulture), BudgetManagementConsts.MonthName(month), year, prior);
            AddQuad(page.Columns, "T", "Toplam", year, prior);

            if (source == null || source.Accounts == null)
                return page;

            int sıra = 0;
            decimal[] current = new decimal[13];
            decimal[] previous = new decimal[13];
            foreach (Account account in source.Accounts)
            {
                sıra++;
                Line line = new Line { Look = "HESAP" };
                line.Values["Sira"] = sıra.ToString(CultureInfo.InvariantCulture);
                line.Values["Code"] = account.Code ?? "";
                line.Values["Name"] = ShownName(account.Name);
                WriteQuad(line, account.Current, account.Prior, shown, last, archive);
                for (int month = 1; month <= 12; month++)
                {
                    current[month] += account.Current[month];
                    previous[month] += account.Prior[month];
                }
                page.Lines.Add(line);
            }
            if (count > 0)
            {
                Line total = new Line { Look = "ALT" };
                total.Values["Sira"] = "";
                total.Values["Code"] = "";
                total.Values["Name"] = "Genel Toplam";
                WriteQuad(total, current, previous, shown, last, archive);
                page.Lines.Add(total);
            }
            if (archive && Sum(current) == 0m && Sum(previous) != 0m)
                page.Info += ". " + year.ToString(CultureInfo.InvariantCulture) + " fiili kümesinde 6’lı gelir satırı yok. Dolu tutarlar " + prior.ToString(CultureInfo.InvariantCulture) + " fiili kümesi";
            return page;
        }

        static void AddQuad(List<Column> columns, string prefix, string title, int year, int prior)
        {
            columns.Add(Col(prefix + "C", title + "\n" + year.ToString(CultureInfo.InvariantCulture), 110, false, "Current"));
            columns.Add(Col(prefix + "P", title + "\n" + prior.ToString(CultureInfo.InvariantCulture), 110, false, "Prior"));
            columns.Add(Col(prefix + "D", title + "\nFark", 110, false, "Diff"));
            columns.Add(Col(prefix + "R", title + "\n%", 90, false, "Rate"));
        }

        static void WriteQuad(Line line, decimal[] current, decimal[] prior, int[] shown, int last, bool archive)
        {
            foreach (int month in shown)
                Write(line, "M" + month.ToString("00", CultureInfo.InvariantCulture), current[month], prior[month], archive);
            decimal thisTotal = 0m;
            decimal priorTotal = 0m;
            for (int month = 1; month <= last && month <= 12; month++)
            {
                thisTotal += current[month];
                priorTotal += prior[month];
            }
            Write(line, "T", thisTotal, priorTotal, archive);
        }

        static void Write(Line line, string prefix, decimal current, decimal prior, bool archive)
        {
            line.Values[prefix + "C"] = Money(current);
            if (!archive)
            {
                line.Values[prefix + "P"] = "—";
                line.Values[prefix + "D"] = "—";
                line.Values[prefix + "R"] = "—";
                return;
            }
            decimal diff = current - prior;
            line.Values[prefix + "P"] = Money(prior);
            line.Values[prefix + "D"] = Money(diff);
            line.Values[prefix + "R"] = prior == 0m ? "—" : (diff / prior).ToString("P2", Tr);
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            if (months == null)
                return total;
            for (int month = 1; month <= 12 && month < months.Length; month++)
                total += months[month];
            return total;
        }

        static string Money(decimal value)
        {
            return value.ToString("N2", Tr);
        }

        static string ShownName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Tutar";
            return name + " · Tutar";
        }

        static int[] ShownMonths(string period, IList<int> checkedMonths)
        {
            return BudgetMonthWindow.Columns(period, checkedMonths);
        }

        static int WindowEnd(string period, IList<int> checkedMonths)
        {
            return BudgetMonthWindow.TotalEnd(period, checkedMonths);
        }

        static Column Col(string field, string caption, int width, bool frozen, string tone)
        {
            return new Column { Field = field, Caption = caption, Width = width, Frozen = frozen, Tone = tone };
        }

        static void ReadLive(Dictionary<string, Account> map, int companyId, int year, bool current)
        {
            DataTable table = BudgetDb.Query("GelirYilCanli", @"
SELECT ISNULL(a.AccountCode, N'') Kod,
       MAX(ISNULL(a.AccountName, N'')) Ad,
       MONTH(gli.ReceiptDate) Ay,
       SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
WHERE gl.CompanyId = @C
  AND gli.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1) AND gli.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND gl.ReceiptType IN (1, 2, 3)
  AND NOT EXISTS (
        SELECT 1 FROM " + BudgetSql.ApprovedActual + @" rx
        WHERE rx.GLReceiptId = gl.RecId AND ISNULL(rx.IsDeleted, 0) = 0 AND ISNULL(rx.IsReflecting, 0) = 1)
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gli.IsApproved, 0) = 1 AND ISNULL(gli.IsCancelled, 0) = 0
GROUP BY a.AccountCode, MONTH(gli.ReceiptDate)",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow row in table.Rows)
                Put(map, BudgetDb.Str(row["Kod"]), BudgetDb.Str(row["Ad"]), BudgetDb.Int(row["Ay"]), BudgetDb.Dec(row["Tutar"]), current);
        }

        static void Put(Dictionary<string, Account> map, string code, string name, int month, decimal amount, bool current)
        {
            code = (code ?? "").Trim();
            if (code.Length == 0 || month < 1 || month > 12)
                return;
            amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            if (amount == 0m)
                return;
            Account account;
            if (!map.TryGetValue(code, out account))
            {
                account = new Account { Code = code, Name = (name ?? "").Trim() };
                map[code] = account;
            }
            else if (account.Name.Length == 0 && !string.IsNullOrEmpty(name))
                account.Name = name.Trim();
            if (current)
                account.Current[month] += amount;
            else
                account.Prior[month] += amount;
        }
    }
}
