using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Gelir Tablosu. Şablon kalemlerini seçili yılın bütçe ve fiili bakiyesinden kurar.
    /// 6800 okumaya girmez. Formül okuma anında kurulur. Seçenekler fişi yeniden okumaz.
    /// </summary>
    public static class IncomeStatementEngine
    {
        public const string Menu = "Gelir Tablosu";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Source
        {
            public List<Row> Rows = new List<Row>();
            public string Note = "";
        }

        public sealed class Row
        {
            public string Code = "";
            public string Group = "";
            public string Label = "";
            public bool Header;
            public bool Computed;
            public decimal[] Budget = new decimal[13];
            public decimal[] Actual = new decimal[13];
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public string HeaderBack;
            public bool Amount;
            public bool Frozen;
            public double Width;
        }

        public sealed class Line
        {
            public string Label = "";
            public string Look = "";
            public Dictionary<string, string> Values = new Dictionary<string, string>();
        }

        public sealed class Page
        {
            public string Note = "";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        sealed class Spec
        {
            public string Code;
            public string Group;
            public string Label;
            public string Match;
            public string Value;
            public int Sign;
            public bool Computed;
            public string Formula;
            public bool Header;
        }

        public static Source Load(int companyId, int year)
        {
            Source source = new Source();
            if (companyId <= 0)
            {
                source.Note = "Şirket seçili değil.";
                return source;
            }
            if (year < 2000 || year > 2100)
            {
                source.Note = "Bütçe yılı geçersiz.";
                return source;
            }

            List<Spec> catalog = Catalog();
            List<Row> rows = new List<Row>();
            Dictionary<string, Row> byCode = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            foreach (Spec spec in catalog)
            {
                Row row = new Row { Code = spec.Code, Group = spec.Group, Label = spec.Label, Header = spec.Header, Computed = spec.Computed };
                rows.Add(row);
                byCode[spec.Code] = row;
            }

            List<Spec> matchers = catalog.Where(spec => !spec.Computed && !spec.Header && spec.Match != "None").ToList();
            Dictionary<string, Spec> lineByAccount = new Dictionary<string, Spec>(StringComparer.OrdinalIgnoreCase);
            foreach (Fact fact in Read(companyId, year))
            {
                if (fact.Month < 1 || fact.Month > 12)
                    continue;
                if (IsCafeteria(fact.Project))
                    continue;
                Spec line;
                if (!lineByAccount.TryGetValue(fact.Account, out line))
                {
                    line = matchers.FirstOrDefault(candidate => Matches(candidate, fact.Account));
                    lineByAccount[fact.Account] = line;
                }
                if (line == null || !byCode.TryGetValue(line.Code, out Row target))
                    continue;
                decimal value = IsReturnOrDiscount(fact.Account) ? Math.Abs(fact.Balance) : fact.Balance * line.Sign;
                decimal[] bucket = fact.Budget ? target.Budget : target.Actual;
                bucket[fact.Month] += value;
            }

            foreach (Spec spec in catalog.Where(item => item.Computed))
            {
                if (!byCode.TryGetValue(spec.Code, out Row target))
                    continue;
                if (spec.Formula == "SUM:GELIR" || spec.Formula == "SUM:GIDER")
                {
                    string group = spec.Formula.Substring(4);
                    foreach (Spec src in catalog)
                    {
                        if (src.Group != group || src.Computed || src.Header)
                            continue;
                        Add(target.Budget, byCode[src.Code].Budget);
                        Add(target.Actual, byCode[src.Code].Actual);
                    }
                }
                else if (spec.Formula == "KAR"
                    && byCode.TryGetValue("GELIR_TOP", out Row gelir)
                    && byCode.TryGetValue("GIDER_TOP", out Row gider))
                {
                    for (int month = 1; month <= 12; month++)
                    {
                        target.Budget[month] = gelir.Budget[month] - gider.Budget[month];
                        target.Actual[month] = gelir.Actual[month] - gider.Actual[month];
                    }
                }
            }

            source.Rows = rows;
            source.Note = year.ToString(CultureInfo.InvariantCulture) + " gelir tablosu okundu. " + BudgetManagementConsts.CanteenProjectCode + " Yemekhane girmedi. Fark, fiili eksi bütçedir.";
            return source;
        }

        public static Page Present(Source source, string period, IReadOnlyCollection<int> checkedMonths, bool hideBudget, bool hideActual, bool hideIdle)
        {
            Page page = new Page();
            if (source == null)
                return page;
            bool seasonal = period == "Dönemsel";
            List<int> columns = seasonal
                ? (checkedMonths ?? new int[0]).Where(month => month >= 1 && month <= 12).Distinct().OrderBy(month => month).ToList()
                : period == "Aylık" ? Enumerable.Range(1, 12).ToList() : new List<int>();
            int end = !seasonal ? 12 : columns.Count == 0 ? 0 : columns.Max();
            page.Columns.Add(new Column { Field = "Label", Caption = "Kalem", HeaderBack = "#1E3A5F", Frozen = true, Width = 260 });
            if (period != "Yıllık")
            {
                foreach (int month in columns)
                    AddBlock(page.Columns, BudgetManagementConsts.MonthName(month), "M" + month.ToString("00", CultureInfo.InvariantCulture));
            }
            AddBlock(page.Columns, "Toplam", "T");

            if (source.Rows == null)
                return page;
            foreach (Row row in source.Rows)
            {
                decimal budget = 0;
                decimal actual = 0;
                for (int month = 1; month <= end; month++)
                {
                    budget += row.Budget[month];
                    actual += row.Actual[month];
                }
                if (!row.Header && !row.Computed && !Keep(hideBudget, hideActual, hideIdle, budget, actual))
                    continue;
                Line line = new Line
                {
                    Label = row.Label,
                    Look = row.Header
                        ? (ReportSectionPaint.Classify(row.Code, "Header", row.Label, null) ?? "Header")
                        : (ReportSectionPaint.KeepsFamilyColor(row.Code, row.Group)
                            ? (ReportSectionPaint.Classify(row.Code, row.Group, row.Label, null) ?? ReportSectionPaint.NumberedFamily(row.Code, row.Group))
                            : (ReportSectionPaint.Overlay(budget, actual) ?? ReportSectionPaint.Classify(row.Code, row.Group, row.Label, null) ?? "Equal"))
                };
                line.Values["Label"] = row.Label ?? "";
                foreach (int month in columns)
                    Write(line, "M" + month.ToString("00", CultureInfo.InvariantCulture), row.Budget[month], row.Actual[month]);
                Write(line, "T", budget, actual);
                page.Lines.Add(line);
            }
            page.Note = source.Note ?? "";
            if (seasonal && columns.Count == 0)
                page.Note = "Ay seçilmedi.";
            return page;
        }

        static void AddBlock(List<Column> columns, string title, string prefix)
        {
            columns.Add(Amount(prefix + "B", title + "\nBütçe", "#1D4ED8"));
            columns.Add(Amount(prefix + "F", title + "\nFiili", "#047857"));
            columns.Add(Amount(prefix + "D", title + "\nFark", "#B45309"));
            columns.Add(Amount(prefix + "S", title + "\nSapma", "#6D28D9"));
        }

        static Column Amount(string field, string caption, string back)
        {
            return new Column { Field = field, Caption = caption, HeaderBack = back, Amount = true, Width = 96 };
        }

        static void Write(Line line, string prefix, decimal budget, decimal actual)
        {
            line.Values[prefix + "B"] = Money(budget);
            line.Values[prefix + "F"] = Money(actual);
            line.Values[prefix + "D"] = Money(actual - budget);
            line.Values[prefix + "S"] = budget == 0 ? "—" : ((actual - budget) / budget).ToString("P1", Tr);
        }

        static bool Keep(bool hideBudget, bool hideActual, bool hideIdle, decimal budget, decimal actual)
        {
            return (!hideIdle || budget != 0m || actual != 0m)
                && (!hideBudget || budget != 0m)
                && (!hideActual || actual != 0m);
        }

        static string Tone(decimal budget, decimal actual)
        {
            if (budget == 0m && actual == 0m)
                return "Zero";
            if (budget == 0m)
                return "Unbudgeted";
            if (actual > budget)
                return "Over";
            if (actual < budget)
                return "Under";
            return "Equal";
        }

        static string Money(decimal value)
        {
            return value.ToString("N2", Tr);
        }

        static void Add(decimal[] target, decimal[] source)
        {
            for (int month = 1; month <= 12; month++)
                target[month] += source[month];
        }

        static bool IsCafeteria(string code)
        {
            return string.Equals((code ?? "").Trim(), BudgetManagementConsts.CanteenProjectCode, StringComparison.OrdinalIgnoreCase);
        }

        static bool IsReturnOrDiscount(string account)
        {
            string prefix = Prefix3(account);
            return prefix == "610" || prefix == "611";
        }

        static bool IsCost7(string account)
        {
            string prefix = Prefix3(account);
            return prefix.Length == 3 && prefix[0] == '7' && prefix[2] != '1';
        }

        static string Prefix3(string account)
        {
            string digits = BudgetCdTypeRules.Digits(account);
            return digits.Length >= 3 ? digits.Substring(0, 3) : digits;
        }

        static bool Matches(Spec line, string account)
        {
            string digits = BudgetCdTypeRules.Digits(account);
            string prefix = Prefix3(account);
            if (line.Match == "PrefixDigits")
                return digits.StartsWith(line.Value ?? "", StringComparison.Ordinal);
            if (line.Match == "Prefix3")
                return prefix == line.Value;
            if (line.Match == "Prefix3Set")
                return (line.Value ?? "").Split(',').Any(part => part.Trim() == prefix);
            if (line.Match == "Cost7x0")
                return IsCost7(account) && prefix == line.Value;
            return false;
        }

        sealed class Fact
        {
            public bool Budget;
            public int Month;
            public string Account = "";
            public string Project = "";
            public decimal Balance;
        }

        static List<Fact> Read(int companyId, int year)
        {
            List<Fact> list = new List<Fact>();
            DateTime start = new DateTime(year, 1, 1);
            DateTime end = start.AddYears(1);
            bool tag = HasColumn("Erp_GLAccount", "UD_ButceEtiket");
            string incomeSql = tag
                ? @"
SELECT MONTH(gli.ReceiptDate) Ay, a.AccountCode Kod,
       ISNULL(CONVERT(nvarchar(40), TRY_CAST(a.UD_ButceEtiket AS bigint)), N'') Etiket,
       SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE a.CompanyId = @C AND a.AccountCode LIKE N'6%' AND a.UD_ButceEtiket IS NOT NULL
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gl.IsCancelled, 0) = 0 AND ISNULL(gli.IsApproved, 0) = 1
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
GROUP BY MONTH(gli.ReceiptDate), a.AccountCode, ISNULL(CONVERT(nvarchar(40), TRY_CAST(a.UD_ButceEtiket AS bigint)), N'')"
                : @"
SELECT MONTH(gli.ReceiptDate) Ay, a.AccountCode Kod, N'' Etiket,
       SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE a.CompanyId = @C AND a.AccountCode LIKE N'6%'
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gl.IsCancelled, 0) = 0 AND ISNULL(gli.IsApproved, 0) = 1
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
GROUP BY MONTH(gli.ReceiptDate), a.AccountCode";
            DataTable income = BudgetDb.Query("GelirTabloFiili6", incomeSql, BudgetDb.Args("C", companyId, "S", start, "E", end));
            Dictionary<string, string> labels = Labels(income);
            foreach (DataRow row in income.Rows)
            {
                string etiket = BudgetDb.Str(row["Etiket"]).Trim();
                string place = "";
                if (etiket.Length > 0)
                    labels.TryGetValue(etiket, out place);
                list.Add(new Fact
                {
                    Budget = false,
                    Month = BudgetDb.Int(row["Ay"]),
                    Account = BudgetDb.Str(row["Kod"]),
                    Project = place ?? "",
                    Balance = BudgetDb.Dec(row["Tutar"])
                });
            }

            DataTable cost = BudgetDb.Query("GelirTabloFiili7", @"
SELECT MONTH(gli.ReceiptDate) Ay, a.AccountCode Kod, ISNULL(p.ProjectCode, N'') Proje,
       SUM(ISNULL(gli.Credit, 0) - ISNULL(gli.Debit, 0)) Tutar
FROM " + BudgetSql.ApprovedActual + @" gli
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = gli.AccountId
INNER JOIN (SELECT a.RecId, a.CompanyId, ISNULL(a.BudgetNo, N'') AS ReceiptNo, CAST(N'' AS nvarchar(50)) AS DocumentNo, CAST(1 AS smallint) AS ReceiptType, ISNULL(a.SpecialCode, N'') AS SpecialCode, CAST(1 AS tinyint) AS IsApproved, CAST(0 AS tinyint) AS IsDeleted, CAST(0 AS tinyint) AS IsCancelled, DATEFROMPARTS(a.FiscalYear, 1, 1) AS ReceiptDate FROM Erp_BudgetActual a WITH (NOLOCK) WHERE ISNULL(a.IsDeleted, 0) = 0 AND ISNULL(a.IsApproved, 0) = 1) gl ON gl.RecId = gli.GLReceiptId
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = gli.ProjectId
WHERE a.CompanyId = @C AND a.AccountCode LIKE N'7%' AND gli.ProjectId IS NOT NULL
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(gl.IsDeleted, 0) = 0 AND ISNULL(gli.IsDeleted, 0) = 0
  AND ISNULL(gl.IsApproved, 0) = 1 AND ISNULL(gl.IsCancelled, 0) = 0 AND ISNULL(gli.IsApproved, 0) = 1
  AND gli.ReceiptDate >= @S AND gli.ReceiptDate < @E
GROUP BY MONTH(gli.ReceiptDate), a.AccountCode, ISNULL(p.ProjectCode, N'')",
                BudgetDb.Args("C", companyId, "S", start, "E", end));
            foreach (DataRow row in cost.Rows)
            {
                list.Add(new Fact
                {
                    Budget = false,
                    Month = BudgetDb.Int(row["Ay"]),
                    Account = BudgetDb.Str(row["Kod"]),
                    Project = BudgetDb.Str(row["Proje"]),
                    Balance = BudgetDb.Dec(row["Tutar"])
                });
            }

            string side = "(" + LedgerBudgetSide.IncomeSql("b") + " AND ISNULL(a.AccountCode, N'') >= N'6' AND ISNULL(a.AccountCode, N'') < N'7') OR ("
                + LedgerBudgetSide.ExpenseSql("b") + " AND NOT (ISNULL(a.AccountCode, N'') >= N'6' AND ISNULL(a.AccountCode, N'') < N'7'))";
            DataTable budget = BudgetDb.Query("GelirTabloButce", @"
SELECT MONTH(i.StartDate) Ay, ISNULL(a.AccountCode, N'') Kod,
       ISNULL(NULLIF(LTRIM(RTRIM(ISNULL(p.ProjectCode, N''))), N''), ISNULL(i.UD_ProjectCode, N'')) Proje, SUM(ISNULL(i.Amount, 0)) Tutar
FROM Erp_Budget b WITH (NOLOCK)
INNER JOIN Erp_BudgetItem i WITH (NOLOCK) ON i.BudgetId = b.RecId
LEFT JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = COALESCE(NULLIF(i.AccountId, 0), NULLIF(i.ItemId, 0))
LEFT JOIN Erp_Project p WITH (NOLOCK) ON p.RecId = NULLIF(i.ProjectId, 0)
WHERE a.CompanyId = @C
  AND ISNULL(p.ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND ISNULL(i.UD_ProjectCode, N'') <> N'" + BudgetManagementConsts.CanteenProjectCode + @"'
  AND (ISNULL(b.BudgetType, 0) <> 2 OR (" + side + @"))
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(i.IsDeleted, 0) = 0
  AND ISNULL(b.IsCancelled, 0) = 0 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(i.IsApproved, 0) = 1
  AND i.StartDate >= @S AND i.StartDate < @E
GROUP BY MONTH(i.StartDate), ISNULL(a.AccountCode, N''), ISNULL(NULLIF(LTRIM(RTRIM(ISNULL(p.ProjectCode, N''))), N''), ISNULL(i.UD_ProjectCode, N''))",
                BudgetDb.Args("C", companyId, "S", start, "E", end));
            foreach (DataRow row in budget.Rows)
            {
                list.Add(new Fact
                {
                    Budget = true,
                    Month = BudgetDb.Int(row["Ay"]),
                    Account = BudgetDb.Str(row["Kod"]),
                    Project = BudgetDb.Str(row["Proje"]),
                    Balance = BudgetDb.Dec(row["Tutar"])
                });
            }
            return list;
        }

        static Dictionary<string, string> Labels(DataTable income)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<long> ids = new List<long>();
            foreach (DataRow row in income.Rows)
            {
                long id;
                if (long.TryParse(BudgetDb.Str(row["Etiket"]).Trim(), out id) && id > 0 && !ids.Contains(id))
                    ids.Add(id);
            }
            if (ids.Count == 0)
                return map;
            string parameters = string.Join(", ", ids.Select((id, index) => "@T" + index.ToString(CultureInfo.InvariantCulture)));
            Dictionary<string, object> args = new Dictionary<string, object>();
            for (int index = 0; index < ids.Count; index++)
                args["T" + index.ToString(CultureInfo.InvariantCulture)] = ids[index];
            DataTable table = BudgetDb.Query("GelirTabloEtiket",
                "SELECT CONVERT(nvarchar(40), RecId) RecId, ISNULL(CodeValue, N'') Kod FROM Meta_DataFieldValue WITH (NOLOCK) WHERE RecId IN (" + parameters + ")",
                args);
            foreach (DataRow row in table.Rows)
                map[BudgetDb.Str(row["RecId"])] = BudgetDb.Str(row["Kod"]);
            return map;
        }

        static bool HasColumn(string table, string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(@T, @C)", BudgetDb.Args("T", table, "C", column));
            return value != null && value != DBNull.Value;
        }

        static List<Spec> Catalog()
        {
            return new List<Spec>
            {
                SpecOf("GELIR_HDR", "GELIR", "GELİRLER", "None", "", 1, false, "", true),
                SpecOf("YIKAMA", "GELIR", "Yıkama geliri", "PrefixDigits", "600030101", 1, false, "", false),
                SpecOf("KURU", "GELIR", "Kuru temizleme geliri", "PrefixDigits", "600030102", 1, false, "", false),
                SpecOf("OZEL", "GELIR", "Özel yıkama gelirleri", "PrefixDigits", "600030106", 1, false, "", false),
                SpecOf("SATIS_DIGER", "GELIR", "Diğer satış gelirleri (600)", "Prefix3", "600", 1, false, "", false),
                SpecOf("SATIS_602", "GELIR", "Diğer satışlar (602)", "Prefix3", "602", 1, false, "", false),
                SpecOf("DIGER_GELIR", "GELIR", "Diğer faaliyet gelirleri", "Prefix3Set", "642,646,649", 1, false, "", false),
                SpecOf("OLA_GELIR", "GELIR", "Olağandışı gelirler (679)", "Prefix3", "679", 1, false, "", false),
                SpecOf("GELIR_TOP", "GELIR", "Gelirler toplamı", "Computed", "", 1, true, "SUM:GELIR", false),
                SpecOf("GIDER_HDR", "GIDER", "GİDERLER", "None", "", 1, false, "", true),
                SpecOf("IADE", "GIDER", "Satıştan iadeler", "Prefix3", "610", 1, false, "", false),
                SpecOf("ISKONTO", "GIDER", "Satış iskontoları", "Prefix3", "611", 1, false, "", false),
                SpecOf("MADDE", "GIDER", "Direkt ilk madde (710)", "Cost7x0", "710", -1, false, "", false),
                SpecOf("ISCILIK", "GIDER", "Direkt işçilik (720)", "Cost7x0", "720", -1, false, "", false),
                SpecOf("GUG", "GIDER", "Genel üretim (730)", "Cost7x0", "730", -1, false, "", false),
                SpecOf("HIZMET", "GIDER", "Hizmet üretim (740)", "Cost7x0", "740", -1, false, "", false),
                SpecOf("PAZARLAMA", "GIDER", "Pazarlama (760)", "Cost7x0", "760", -1, false, "", false),
                SpecOf("YONETIM", "GIDER", "Yönetim (770)", "Cost7x0", "770", -1, false, "", false),
                SpecOf("FINANSMAN", "GIDER", "Finansman (780)", "Cost7x0", "780", -1, false, "", false),
                SpecOf("DIGER_GID", "GIDER", "Diğer giderler (65x/68x)", "Prefix3Set", "656,689,653,654", -1, false, "", false),
                SpecOf("GIDER_TOP", "GIDER", "Giderler toplamı", "Computed", "", 1, true, "SUM:GIDER", false),
                SpecOf("KAR", "KAR", "Kar / zarar (yönetim)", "Computed", "", 1, true, "KAR", false)
            };
        }

        static Spec SpecOf(string code, string group, string label, string match, string value, int sign, bool computed, string formula, bool header)
        {
            return new Spec
            {
                Code = code,
                Group = group,
                Label = label,
                Match = match,
                Value = value,
                Sign = sign,
                Computed = computed,
                Formula = formula,
                Header = header
            };
        }
    }
}
