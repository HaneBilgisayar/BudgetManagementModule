using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gelir bütçe karşılaştırması. Yılı okur, tabloyu kurar. Bütçe fişi yazmaz.
    /// </summary>
    public static class RevenueBudgetCompareEngine
    {
        public const string Menu = "Gelir Bütçe Karşılaştırma";

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public string HeaderBack;
            public bool Amount;
            public bool Frozen;
            public double Width;
            public int CellIndex = -1;
        }

        public sealed class Line
        {
            public int Sira;
            public string Group = "";
            public string Code = "";
            public string Moving = "";
            public string Name = "";
            public string Look = "";
            public string[] Cells = new string[52];
        }

        public sealed class Page
        {
            public string Note = "";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public static Page Load(int companyId, int year)
        {
            Page page = new Page { Columns = Columns() };
            if (companyId <= 0)
            {
                page.Note = "Şirket seçili değil.";
                return page;
            }
            if (year < 2000 || year > 2100)
            {
                page.Note = "Bütçe yılı geçersiz.";
                return page;
            }

            decimal[] direct = SumBudget(companyId, year, "6", "7");
            decimal[] sales = SumMonths(direct) != 0 ? direct : SumBudget(companyId, year, "740", "741");
            string note = SumMonths(direct) != 0
                ? "Eksiği olan aylar, aynı yılın 6’lı satış bütçesinden gerçekleşme oranıyla doldu."
                : SumMonths(sales) != 0
                    ? "Eksiği olan aylar, satış bütçesindeki 740 tutarından gerçekleşme oranıyla doldu."
                    : "Eksiği olan aylarda satış bütçesi bulunamadı; o aylar boş kaldı.";
            decimal[] budgetKg;
            decimal[] actualKg;
            ReadTonaj(companyId, year, out budgetKg, out actualKg);
            List<IncomePlanMove> moves = ReadMoves(companyId, year);
            Dictionary<string, string> groups = ReadGroups(companyId);

            List<IncomePlanRow> built = new List<IncomePlanRow> { IncomePlanBuilder.Tonaj(budgetKg, actualKg) };
            built.AddRange(IncomePlanBuilder.Build(moves, sales, groups));
            int sira = 1;
            foreach (IncomePlanRow row in built)
            {
                page.Lines.Add(new Line
                {
                    Sira = sira++,
                    Group = row.BudgetGroup ?? "",
                    Code = row.Code ?? "",
                    Moving = row.MovingAccount ?? "",
                    Name = row.Name ?? "",
                    Look = row.Tone ?? "",
                    Cells = row.Cells ?? new string[52]
                });
            }

            page.Note = year.ToString(CultureInfo.InvariantCulture)
                + " gelir, satış bütçesi ve tonaj okundu. İlk satır Bütçe Yıkama KG / Fiili Yıkama KG’dir ve tutar toplamına girmez. Fark, gelir eksi bütçedir. Oran, farkın bütçeye bölümüdür. Bütçe fişi yazılmadı. "
                + note;
            return page;
        }

        public static List<Column> Columns()
        {
            List<Column> list = new List<Column>
            {
                Col("Sira", "Sıra", true, 56, -1),
                Col("Group", "Bütçe Ana Grup", true, 160, -1),
                Col("Code", "Hesap", true, 80, -1),
                Col("Moving", "Hareketli Hesap", true, 140, -1),
                Col("Name", "Kalem", true, 260, -1)
            };
            for (int month = 1; month <= 12; month++)
                AddBlock(list, BudgetManagementConsts.MonthName(month), "M" + month.ToString("00", CultureInfo.InvariantCulture), (month - 1) * 4);
            AddBlock(list, "Toplam", "T", 48);
            return list;
        }

        static void AddBlock(List<Column> list, string title, string prefix, int origin)
        {
            list.Add(Amount(prefix + "B", title + " Bütçe", origin));
            list.Add(Amount(prefix + "G", title + " Gelir", origin + 1));
            list.Add(Amount(prefix + "F", title + " Fark", origin + 2));
            list.Add(Amount(prefix + "O", title + " Oran", origin + 3));
        }

        static Column Col(string field, string caption, bool frozen, double width, int cell)
        {
            return new Column
            {
                Field = field,
                Caption = caption,
                HeaderBack = "",
                Amount = false,
                Frozen = frozen,
                Width = width,
                CellIndex = cell
            };
        }

        static Column Amount(string field, string caption, int cell)
        {
            return new Column
            {
                Field = field,
                Caption = caption,
                HeaderBack = "",
                Amount = true,
                Frozen = false,
                Width = 96,
                CellIndex = cell
            };
        }

        static decimal[] SumBudget(int companyId, int year, string from, string to)
        {
            DataTable table = BudgetDb.Query("RevenueBudgetComparePlan", @"
SELECT MONTH(i.StartDate) Ay, SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK)
    ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
WHERE b.CompanyId = @C
  AND b.BudgetType = @T
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
  AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND a.AccountCode >= @From AND a.AccountCode < @To
  AND ISNULL(b.IsDeleted, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsCancelled, 0) = 0
GROUP BY MONTH(i.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType, "From", from, "To", to));
            return Months(table, "Ay", "Tutar");
        }

        static void ReadTonaj(int companyId, int year, out decimal[] budget, out decimal[] actual)
        {
            DataTable budgetTable = BudgetDb.Query("RevenueBudgetCompareTonaj", @"
WITH Satir AS (
    SELECT MONTH(i.StartDate) AS Ay, SUM(ISNULL(i.Quantity, 0)) AS Deger
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(i.CurrentAccountId, 0) <> 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
    GROUP BY MONTH(i.StartDate)
    UNION ALL
    SELECT MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0))
    FROM Erp_Budget b WITH (NOLOCK)
    INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
    WHERE b.CompanyId = @C
      AND b.BudgetType = @T
      AND ISNULL(i.CurrentAccountId, 0) = 0
      AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
      AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
      AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
      AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1)
      AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
      AND NOT EXISTS (
            SELECT 1
            FROM Erp_BudgetItem c WITH (NOLOCK)
            WHERE c.BudgetId = i.BudgetId
              AND ISNULL(c.ServiceCardId, 0) = ISNULL(i.ServiceCardId, 0)
              AND ISNULL(c.IsDeleted, 0) = 0
              AND ISNULL(c.IsCancelled, 0) = 0
              AND ISNULL(c.CurrentAccountId, 0) <> 0)
    GROUP BY MONTH(i.StartDate)
)
SELECT Ay, SUM(Deger) Tutar
FROM Satir
GROUP BY Ay",
                BudgetDb.Args("C", companyId, "Y", year, "T", (int)BudgetManagementConsts.SalesBudgetType));
            budget = Months(budgetTable, "Ay", "Tutar");

            string kilo = Num("UD_Kilo");
            string bedelsiz = Num("UD_Bedelsiz");
            string beyan = HasColumn("UD_Beyan")
                ? "CASE WHEN LTRIM(RTRIM(ISNULL(INV.UD_Beyan, N''))) IN (N'', N'Temiz') THEN N'Temiz' ELSE LTRIM(RTRIM(INV.UD_Beyan)) END"
                : "N'Temiz'";
            DataTable actualTable = BudgetDb.Query("RevenueBudgetActualKg", @"
SELECT MONTH(INV.ReceiptDate) Ay,
       CAST(SUM(CASE
            WHEN K.Beyan IN (N'Temiz', N'SözleşmeGereğiBedelsiz', N'SözleşmeDışıBedelsiz')
                THEN " + kilo + @"
                   - CASE WHEN K.Beyan = N'SözleşmeGereğiBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
                   - CASE WHEN K.Beyan = N'SözleşmeDışıBedelsiz' THEN " + bedelsiz + @" ELSE 0 END
            ELSE 0
        END) AS decimal(18, 3)) Tutar
FROM " + BudgetSql.InvoiceActual + @" INV
INNER JOIN Erp_CurrentAccount C WITH (NOLOCK) ON C.RecId = INV.CurrentAccountId
CROSS APPLY (SELECT " + beyan + @" AS Beyan) K
WHERE INV.CompanyId = @C
  AND C.CompanyId = @C
  AND INV.ReceiptType = @R
  AND ISNULL(C.TradingGroupId, 0) = @G
  AND ISNULL(INV.IsApproved, 0) = 1
  AND ISNULL(INV.IsCancelled, 0) = 0
  AND ISNULL(INV.IsDeleted, 0) = 0
  AND INV.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1)
  AND INV.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)
GROUP BY MONTH(INV.ReceiptDate)",
                BudgetDb.Args(
                    "C", companyId,
                    "Y", year,
                    "R", (int)BudgetSettings.InvoiceTonnageReceiptType,
                    "G", BudgetSettings.InvoiceTonnageTradingGroupId));
            actual = Months(actualTable, "Ay", "Tutar");
        }

        static List<IncomePlanMove> ReadMoves(int companyId, int year)
        {
            DataTable table = BudgetDb.Query("RevenueBudgetCompareHareket", @"
SELECT REPLACE(RTRIM(ISNULL(a.AccountCode, N'')), N' ', N'') Kod,
       MAX(RTRIM(ISNULL(a.AccountName, N''))) Ad,
       MONTH(gli.ReceiptDate) Ay,
       SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
WHERE gl.CompanyId = @C
  AND gli.ReceiptDate >= DATEFROMPARTS(@Y, 1, 1)
  AND gli.ReceiptDate < DATEFROMPARTS(@Y + 1, 1, 1)
  AND gl.ReceiptType IN (1, 2, 3)
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'
  AND ISNULL(gl.IsDeleted, 0) = 0
  AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1
  AND ISNULL(gl.IsCancelled, 0) = 0
  AND ISNULL(gli.IsApproved, 0) = 1
  AND NOT EXISTS (
        SELECT 1
        FROM " + BudgetSql.ApprovedActual + @" rx
        WHERE rx.GLReceiptId = gl.RecId
          AND ISNULL(rx.IsDeleted, 0) = 0
          AND ISNULL(rx.IsReflecting, 0) = 1)
GROUP BY REPLACE(RTRIM(ISNULL(a.AccountCode, N'')), N' ', N''), MONTH(gli.ReceiptDate)",
                BudgetDb.Args("C", companyId, "Y", year));
            List<IncomePlanMove> list = new List<IncomePlanMove>();
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetCdTypeRules.Digits(BudgetDb.Str(row["Kod"]));
                int month = BudgetDb.Int(row["Ay"]);
                decimal net = BudgetDb.Dec(row["Tutar"]);
                if (code.Length == 0 || month < 1 || month > 12 || net == 0)
                    continue;
                list.Add(new IncomePlanMove(code, month, net, BudgetDb.Str(row["Ad"])));
            }
            return list;
        }

        static Dictionary<string, string> ReadGroups(int companyId)
        {
            DataTable table = BudgetDb.Query("RevenueBudgetCompareGrup", @"
SELECT REPLACE(RTRIM(ISNULL(a.AccountCode, N'')), N' ', N'') Kod,
       RTRIM(ISNULL(g.BudgetGroupCode, N'')) GrupKod,
       RTRIM(ISNULL(g.BudgetGroupName, N'')) GrupAd
FROM Erp_GLAccount a WITH (NOLOCK)
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
WHERE a.CompanyId = @C
  AND ISNULL(a.IsDeleted, 0) = 0
  AND a.AccountCode >= N'6' AND a.AccountCode < N'7'",
                BudgetDb.Args("C", companyId));
            Dictionary<string, string> groups = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DataRow row in table.Rows)
            {
                string code = BudgetCdTypeRules.Digits(BudgetDb.Str(row["Kod"]));
                string label = GroupLabel(BudgetDb.Str(row["GrupKod"]), BudgetDb.Str(row["GrupAd"]));
                if (code.Length == 0 || label.Length == 0)
                    continue;
                groups[code] = label;
            }
            return groups;
        }

        static string GroupLabel(string code, string name)
        {
            code = (code ?? "").Trim();
            name = (name ?? "").Trim();
            if (name.Length == 0)
                return code;
            if (code.Length == 0)
                return name;
            return code + " - " + name;
        }

        static decimal[] Months(DataTable table, string monthColumn, string valueColumn)
        {
            decimal[] months = new decimal[13];
            if (table == null)
                return months;
            foreach (DataRow row in table.Rows)
            {
                int month = BudgetDb.Int(row[monthColumn]);
                if (month >= 1 && month <= 12)
                    months[month] += BudgetDb.Dec(row[valueColumn]);
            }
            return months;
        }

        static decimal SumMonths(decimal[] months)
        {
            decimal total = 0;
            for (int month = 1; month <= 12 && month < months.Length; month++)
                total += months[month];
            return total;
        }

        static bool HasColumn(string column)
        {
            return InvoiceColumns.Exists(column);
        }

        static string Num(string column)
        {
            return HasColumn(column) ? "ISNULL(INV." + column + ", 0)" : "0";
        }
    }
}
