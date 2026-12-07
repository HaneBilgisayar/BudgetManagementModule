using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public enum IncomeBudgetSource
    {
        Manual,
        Link,
        Sum,
        Expr
    }

    public sealed class IncomeBudgetLine
    {
        public string Code { get; set; } = string.Empty;
        public string Account { get; set; } = string.Empty;
        public string Item { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public IncomeBudgetSource Source { get; set; }
        public string Kind { get; set; } = "Detail";
        public string[] SumOf { get; set; } = new string[0];
        public string Expr { get; set; } = string.Empty;
        public int Sign { get; set; } = 1;
        public bool IsPercent => Kind == "Ratio";
        public bool CanEdit => Source == IncomeBudgetSource.Manual;
    }

    /// <summary>
    /// Muhasebe gelir bütçesi kalem kataloğu (gelir tablosu düzeni). Manuel kalemler Erp_IncomeBudget tablosunda,
    /// bağlı kalemler tip 1 ve tip 2 bütçe satırlarından, toplam ve oran kalemleri formülle hesaplanır.
    /// </summary>
    public static class IncomeBudgetCatalog
    {
        public static IReadOnlyList<IncomeBudgetLine> Lines { get; } = Build();

        public static void Compute(IDictionary<string, decimal[]> months)
        {
            foreach (IncomeBudgetLine line in Lines)
            {
                if (!months.ContainsKey(line.Code))
                    months[line.Code] = new decimal[13];
            }

            for (int pass = 0; pass < 8; pass++)
            {
                foreach (IncomeBudgetLine line in Lines)
                {
                    if (line.Source == IncomeBudgetSource.Manual || line.Source == IncomeBudgetSource.Link)
                        continue;

                    decimal[] target = months[line.Code];
                    Array.Clear(target, 0, target.Length);
                    if (line.SumOf.Length > 0)
                    {
                        foreach (string child in line.SumOf)
                            Add(target, months[child]);
                    }
                    else if (line.Expr.Contains("/"))
                    {
                        string[] parts = line.Expr.Split('/');
                        decimal[] num = months[parts[0]];
                        decimal[] den = months[parts[1]];
                        for (int m = 1; m <= 12; m++)
                            target[m] = den[m] == 0 ? 0 : num[m] / den[m];
                    }
                    else
                    {
                        foreach (string part in line.Expr.Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries))
                            Add(target, months[part.Trim()]);
                    }
                }
            }
        }

        public static decimal TotalOf(IncomeBudgetLine line, IDictionary<string, decimal[]> months)
        {
            if (line.Expr.Contains("/"))
            {
                string[] parts = line.Expr.Split('/');
                decimal den = BudgetActualService.Sum(months[parts[1]]);
                return den == 0 ? 0 : BudgetActualService.Sum(months[parts[0]]) / den;
            }
            return BudgetActualService.Sum(months[line.Code]);
        }

        public static decimal TotalOf(IncomeBudgetLine line, IReadOnlyDictionary<string, decimal[]> months, IReadOnlyList<int> window)
        {
            if (line.Expr.Contains("/"))
            {
                string[] parts = line.Expr.Split('/');
                decimal den = SumWindow(months[parts[1]], window);
                return den == 0 ? 0 : SumWindow(months[parts[0]], window) / den;
            }
            return SumWindow(months[line.Code], window);
        }

        static decimal SumWindow(decimal[] values, IReadOnlyList<int> window)
        {
            if (window == null)
                return BudgetActualService.Sum(values);
            decimal total = 0m;
            foreach (int month in window)
            {
                if (month >= 1 && month <= 12)
                    total += values[month];
            }
            return total;
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int m = 1; m <= 12; m++)
                target[m] += source[m];
        }

        /// <summary>Manuel kalem tutarları. Anahtar: kalem kodu.</summary>
        public static Dictionary<string, decimal[]> ReadManual(int year)
        {
            Dictionary<string, decimal[]> map = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            DataTable table = BudgetDb.Query("IncomeBudget", @"
SELECT LineCode, SUM(ISNULL(Amount01,0)) A1, SUM(ISNULL(Amount02,0)) A2, SUM(ISNULL(Amount03,0)) A3, SUM(ISNULL(Amount04,0)) A4,
       SUM(ISNULL(Amount05,0)) A5, SUM(ISNULL(Amount06,0)) A6, SUM(ISNULL(Amount07,0)) A7, SUM(ISNULL(Amount08,0)) A8,
       SUM(ISNULL(Amount09,0)) A9, SUM(ISNULL(Amount10,0)) A10, SUM(ISNULL(Amount11,0)) A11, SUM(ISNULL(Amount12,0)) A12
FROM Erp_IncomeBudget WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND FiscalYear = @Year AND ISNULL(IsDeleted, 0) = 0
GROUP BY LineCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Year", year));
            foreach (DataRow row in table.Rows)
            {
                decimal[] months = new decimal[13];
                for (int m = 1; m <= 12; m++)
                    months[m] = BudgetDb.Dec(row["A" + m]);
                map[BudgetDb.Str(row["LineCode"])] = months;
            }
            return map;
        }

        /// <summary>Manuel kalemleri yazar (hesapsız satır). Başarıda null döner.</summary>
        public static string SaveManual(int year, IDictionary<string, decimal[]> values)
        {
            if (values == null || values.Count == 0)
                return null;

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("DECLARE @Lines TABLE (LineCode NVARCHAR(25), A1 DECIMAL(28,8), A2 DECIMAL(28,8), A3 DECIMAL(28,8), A4 DECIMAL(28,8), A5 DECIMAL(28,8), A6 DECIMAL(28,8), A7 DECIMAL(28,8), A8 DECIMAL(28,8), A9 DECIMAL(28,8), A10 DECIMAL(28,8), A11 DECIMAL(28,8), A12 DECIMAL(28,8));");
            Dictionary<string, object> args = BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Year", year, "UserId", BudgetDb.UserId);
            int index = 0;
            foreach (KeyValuePair<string, decimal[]> item in values)
            {
                string code = "C" + index;
                args[code] = item.Key;
                string amounts = string.Join(",", Enumerable.Range(1, 12).Select(m => BudgetManagementConsts.Round2(item.Value[m]).ToString(System.Globalization.CultureInfo.InvariantCulture)));
                sb.AppendLine("INSERT INTO @Lines VALUES (@" + code + "," + amounts + ");");
                index++;
            }
            sb.AppendLine(@"
UPDATE ib SET Amount01 = l.A1, Amount02 = l.A2, Amount03 = l.A3, Amount04 = l.A4, Amount05 = l.A5, Amount06 = l.A6,
              Amount07 = l.A7, Amount08 = l.A8, Amount09 = l.A9, Amount10 = l.A10, Amount11 = l.A11, Amount12 = l.A12,
              UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_IncomeBudget ib
INNER JOIN @Lines l ON l.LineCode = ib.LineCode
WHERE ib.CompanyId = @CompanyId AND ib.FiscalYear = @Year AND ib.AccountId IS NULL AND ISNULL(ib.IsDeleted, 0) = 0;

INSERT INTO Erp_IncomeBudget (CompanyId, FiscalYear, LineCode, AccountId, Amount01, Amount02, Amount03, Amount04, Amount05, Amount06,
                              Amount07, Amount08, Amount09, Amount10, Amount11, Amount12, IsDeleted, InsertedAt, InsertedBy)
SELECT @CompanyId, @Year, l.LineCode, NULL, l.A1, l.A2, l.A3, l.A4, l.A5, l.A6, l.A7, l.A8, l.A9, l.A10, l.A11, l.A12, 0, GETDATE(), @UserId
FROM @Lines l
WHERE NOT EXISTS (SELECT 1 FROM Erp_IncomeBudget ib WHERE ib.CompanyId = @CompanyId AND ib.FiscalYear = @Year AND ib.LineCode = l.LineCode AND ib.AccountId IS NULL AND ISNULL(ib.IsDeleted, 0) = 0);");
            return BudgetDb.Execute(sb.ToString(), args);
        }

        /// <summary>Bağlı kalemler: tip 1 (satış) ve tip 2 (muhasebe) onaylı bütçe satırlarından hesap koduna göre.</summary>
        public static Dictionary<string, decimal[]> ReadLinked(int year)
        {
            Dictionary<string, decimal[]> map = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (string code in new[] { "A1", "B1", "B2", "D3", "F2", "F3", "H9", "J1", "FX", "AM" })
                map[code] = new decimal[13];

            DataTable table = BudgetDb.Query("IncomeLinked", @"
SELECT b.BudgetType, MONTH(b.StartDate) AS Mon, ISNULL(a.AccountCode, N'') AS AccountCode, ISNULL(a.AccountName, N'') AS AccountName,
       ISNULL(g.BudgetGroupName, N'') AS GroupName, SUM(ISNULL(i.Amount, 0)) AS Amount
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
LEFT JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON g.RecId = a.BudgetGroupId AND ISNULL(g.IsDeleted, 0) = 0
WHERE b.CompanyId = @CompanyId AND b.BudgetType IN (1, 2)
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND i.Pax IS NULL" + BudgetWriter.ActiveBudgetFilter + @"
GROUP BY b.BudgetType, MONTH(b.StartDate), a.AccountCode, a.AccountName, g.BudgetGroupName",
                BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "Year", year));

            foreach (DataRow row in table.Rows)
            {
                int budgetType = BudgetDb.Int(row["BudgetType"]);
                int month = BudgetDb.Int(row["Mon"]);
                if (month < 1 || month > 12)
                    continue;

                string digits = BudgetCdTypeRules.Digits(BudgetDb.Str(row["AccountCode"]));
                string prefix = digits.Length >= 3 ? digits.Substring(0, 3) : digits;
                string label = (BudgetDb.Str(row["AccountName"]) + " " + BudgetDb.Str(row["GroupName"])).ToUpper(BudgetManagementConsts.Turkish);
                decimal amount = BudgetDb.Dec(row["Amount"]);

                if (budgetType == BudgetManagementConsts.SalesBudgetType)
                {
                    if (digits.StartsWith("600030101", StringComparison.Ordinal) || digits.StartsWith("600030102", StringComparison.Ordinal) || digits.StartsWith("600030106", StringComparison.Ordinal))
                        map["A1"][month] += amount;
                    else if (prefix == "610")
                        map["B1"][month] -= amount;
                    else if (prefix == "611")
                        map["B2"][month] -= amount;
                    else if (int.TryParse(prefix, out int head) && head >= 640 && head <= 679)
                        map["H9"][month] += amount;
                }
                else
                {
                    if (prefix == "740")
                        map["D3"][month] -= amount;
                    else if (prefix == "760")
                        map["F2"][month] -= amount;
                    else if (prefix == "770")
                        map["F3"][month] -= amount;
                    else if (prefix == "780")
                        map["J1"][month] -= amount;

                    if (label.Contains("AMORT"))
                        map["AM"][month] += amount;
                    if (label.Contains("DÖVİZ KREDİ") || label.Contains("DOVIZ KREDI"))
                        map["FX"][month] -= amount;
                }
            }
            return map;
        }

        static List<IncomeBudgetLine> Build()
        {
            List<IncomeBudgetLine> lines = new List<IncomeBudgetLine>();

            lines.Add(Group("A", "60*", "A.", "BRÜT SATIŞLAR", "A1", "A2", "A3"));
            lines.Add(Link("A1", "600", "A.1", "Yurtiçi Satışlar", 1));
            lines.Add(Manual("A2", "601", "A.2", "Yurtdışı Satışlar"));
            lines.Add(Manual("A3", "602", "A.3", "Diğer Gelirler"));

            lines.Add(Group("B", "61*", "B.", "SATIŞ İNDİRİMLERİ", "B1", "B2", "B3"));
            lines.Add(Link("B1", "610", "B.1", "Satıştan İadeler", -1));
            lines.Add(Link("B2", "611", "B.2", "Satış İskontoları", -1));
            lines.Add(Manual("B3", "612", "B.3", "Diğer İndirimler"));

            lines.Add(Total("C", "", "C.", "NET SATIŞLAR", "A+B"));

            lines.Add(Group("D", "62*", "D.", "SATIŞLARIN MALİYETİ", "D1", "D2", "D3", "D4"));
            lines.Add(Manual("D1", "620", "D.1", "Satılan Mamuller Maliyeti"));
            lines.Add(Manual("D2", "621", "D.2", "Satılan Ticari Mallar Maliyeti"));
            lines.Add(Link("D3", "622", "D.3", "Satılan Hizmet Maliyeti", -1));
            lines.Add(Manual("D4", "623", "D.4", "Diğer Satışların Maliyeti"));

            lines.Add(Total("E", "", "E.", "BRÜT SATIŞ KARI VEYA ZARARI", "C+D"));
            lines.Add(Ratio("ER", "BRÜT SATIŞ KARI VEYA ZARARI / NET SATIŞ (%)", "E/C"));

            lines.Add(Group("F", "63*", "F.", "FAALİYET GİDERLERİ", "F1", "F2", "F3"));
            lines.Add(Manual("F1", "630", "F.1", "Araştırma ve Geliştirme Giderleri"));
            lines.Add(Link("F2", "631", "F.2", "Pazarlama Satış ve Dağıtım Giderleri", -1));
            lines.Add(Link("F3", "632", "F.3", "Genel Yönetim Giderleri", -1));

            lines.Add(Total("G", "", "G.", "FAALİYET KARI VEYA ZARARI", "E+F"));
            lines.Add(Ratio("GR", "FAALİYET KARI VEYA ZARARI / NET SATIŞLAR (%)", "G/C"));

            lines.Add(Group("H", "64*", "H.", "DİĞER FAALİYETLERDEN OLAĞAN GELİR ve KARLAR", "H1", "H2", "H3", "H4", "H5", "H6", "H7", "H8", "H9"));
            lines.Add(Manual("H1", "640", "H.1", "İştiraklerden Temettü Gelirleri"));
            lines.Add(Manual("H2", "641", "H.2", "Bağlı Ortaklıklardan Temettü Gelirleri"));
            lines.Add(Manual("H3", "642", "H.3", "Faiz Gelirleri"));
            lines.Add(Manual("H4", "643", "H.4", "Komisyon Gelirleri"));
            lines.Add(Manual("H5", "644", "H.5", "Konusu Kalmayan Karşılıklar"));
            lines.Add(Manual("H6", "645", "H.6", "Menkul Kıymetler Satış Karları"));
            lines.Add(Manual("H7", "646", "H.7", "Kambiyo Karları"));
            lines.Add(Manual("H8", "", "H.8", "Reeskont Faiz Gelirleri"));
            lines.Add(Link("H9", "649", "H.9", "Diğer Olağan Gelir ve Karlar", 1));

            lines.Add(Group("I", "65*", "I.", "DİĞER FAALİYETLERDEN OLAĞAN GİDER ve ZARARLAR", "I1", "I2", "I3", "I4", "I5", "I6", "I7"));
            lines.Add(Manual("I1", "653", "I.1", "Komisyon Giderleri"));
            lines.Add(Manual("I2", "654", "I.2", "Karşılık Giderleri"));
            lines.Add(Manual("I3", "655", "I.3", "Menkul Kıymetler Satış Zararları"));
            lines.Add(Manual("I4", "656", "I.4", "Kambiyo Zararları"));
            lines.Add(Manual("I5", "", "I.5", "Reeskont Faiz Giderleri"));
            lines.Add(Manual("I6", "658", "I.6", "Enflasyon Düzeltmesi Zararları"));
            lines.Add(Manual("I7", "659", "I.7", "Diğer Olağan Gider ve Zararlar"));

            lines.Add(Group("J", "66*", "J.", "FİNANSMAN GİDERLERİ", "J1", "J2"));
            lines.Add(Link("J1", "660", "J.1", "Kısa Vadeli Borçlanma Giderleri", -1));
            lines.Add(Manual("J2", "661", "J.2", "Uzun Vadeli Borçlanma Giderleri"));

            lines.Add(Total("K", "", "K.", "OLAĞAN KAR VEYA ZARAR", "G+H+I+J"));

            lines.Add(Group("L", "67*", "L.", "OLAĞANDIŞI GELİR ve KARLAR", "L1", "L2"));
            lines.Add(Manual("L1", "671", "L.1", "Önceki Döneme Ait Gelir ve Karlar"));
            lines.Add(Manual("L2", "679", "L.2", "Diğer Olağandışı Gelir ve Karlar"));

            lines.Add(Group("M", "68*", "M.", "OLAĞANDIŞI GİDER ve ZARARLAR", "M1", "M2", "M3"));
            lines.Add(Manual("M1", "680", "M.1", "Çalışmayan Kısım Gider ve Zararlar"));
            lines.Add(Manual("M2", "681", "M.2", "Önceki Dönem Gider ve Zararlar"));
            lines.Add(Manual("M3", "689", "M.3", "Diğer Olağandışı Gider ve Zararlar"));

            lines.Add(Total("N", "", "N.", "DÖNEM KARI VEYA ZARARI", "K+L+M"));
            lines.Add(Manual("N1", "690", "N.1", "Dönem Karı Vergi ve Diğer Yükümlülükler Karşılığı"));
            lines.Add(Total("O", "", "O.", "DÖNEM NET KARI VEYA ZARARI (Döviz Kredi Kur Farkı Hariç)", "N+N1"));
            lines.Add(Ratio("OR", "DÖNEM NET KARI VEYA ZARARI / NET SATIŞ (%) (Döviz Kredi Kur Farkı Hariç)", "O/C"));

            lines.Add(Link("FX", "662", "", "Döviz Kredi Kur Farkı", -1));
            lines.Add(Total("NFX", "", "", "DÖNEM NET KARI VEYA ZARARI (Döviz Kredi Kur Farkı Dahil)", "O+FX"));
            lines.Add(Ratio("NFXR", "DÖNEM NET KARI VEYA ZARARI / NET SATIŞ (%) (Döviz Kredi Kur Farkı Dahil)", "NFX/C"));

            lines.Add(Total("AMH", "72*", "", "Amortisman", "AM"));
            lines.Add(Link("AM", "", "", "Amortisman Gid.", 1));
            lines.Add(Total("EBITDA", "", "", "EBITDA", "G+AM"));
            lines.Add(Ratio("EBITDAR", "EBITDA DÖNEM NET KARI VEYA ZARARI / NET SATIŞ (%) (Döviz Kredi Kur Farkı Dahil)", "EBITDA/C"));

            return lines;
        }

        static IncomeBudgetLine Group(string code, string account, string item, string name, params string[] children)
        {
            return new IncomeBudgetLine { Code = code, Account = account, Item = item, Name = SLanguage.GetString(name), Source = IncomeBudgetSource.Sum, Kind = "Group", SumOf = children };
        }

        static IncomeBudgetLine Manual(string code, string account, string item, string name)
        {
            return new IncomeBudgetLine { Code = code, Account = account, Item = item, Name = SLanguage.GetString(name), Source = IncomeBudgetSource.Manual };
        }

        static IncomeBudgetLine Link(string code, string account, string item, string name, int sign)
        {
            return new IncomeBudgetLine { Code = code, Account = account, Item = item, Name = SLanguage.GetString(name), Source = IncomeBudgetSource.Link, Sign = sign };
        }

        static IncomeBudgetLine Total(string code, string account, string item, string name, string expr)
        {
            return new IncomeBudgetLine { Code = code, Account = account, Item = item, Name = SLanguage.GetString(name), Source = IncomeBudgetSource.Expr, Kind = "Total", Expr = expr };
        }

        static IncomeBudgetLine Ratio(string code, string name, string expr)
        {
            return new IncomeBudgetLine { Code = code, Name = SLanguage.GetString(name), Source = IncomeBudgetSource.Expr, Kind = "Ratio", Expr = expr };
        }
    }
}
