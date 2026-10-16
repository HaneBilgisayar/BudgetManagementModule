using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>Cari hesap, hizmet kartı ve ay bazında satış bütçesi (tip 1) ile fatura fiilisi.</summary>
    public sealed class TonajAccount
    {
        public int Id;
        public string Code = string.Empty;
        public string Name = string.Empty;
        public int ServiceId;
        public string ServiceCode = string.Empty;
        public string ServiceName = string.Empty;
        public readonly decimal[] BudgetKg = new decimal[13];
        public readonly decimal[] BudgetAmount = new decimal[13];
        public readonly decimal[] ActualKg = new decimal[13];
        public readonly decimal[] ActualAmount = new decimal[13];

        public bool HasBudget(bool[] use)
        {
            return WorkbookMath.Sum(BudgetKg, use) != 0m || WorkbookMath.Sum(BudgetAmount, use) != 0m;
        }

        public bool HasActual(bool[] use)
        {
            return WorkbookMath.Sum(ActualKg, use) != 0m || WorkbookMath.Sum(ActualAmount, use) != 0m;
        }

        /// <summary>Kova on iki ayın tamamına göre seçilir: 1 karşılaştırmalı, 2 yalnız bütçe, 3 yalnız fiili.</summary>
        public int Bucket
        {
            get
            {
                bool[] all = WorkbookMath.AllMonths();
                bool budget = HasBudget(all);
                bool actual = HasActual(all);
                return budget && actual ? 1 : budget ? 2 : actual ? 3 : 0;
            }
        }
    }

    /// <summary>
    /// Bütçe: tip 1, cari dolu, onaylı satır; miktar = kg. Hizmet kartının özel kodu parametredeki değerdir (varsayılan "Bütçe").
    /// Fiili: fatura satırı kg kolonu (varsayılan UD_KG), tutar satır tutarı. Fatura fiş tipi ve cari ticari grup parametreden gelir. 31 Aralık dahildir.
    /// </summary>
    public static class TonajSource
    {
        public static List<TonajAccount> Read(WorkbookContext context)
        {
            return context.Cached("tonaj.accounts", () => Load(context.CompanyId, context.Year));
        }

        static List<TonajAccount> Load(int companyId, int year)
        {
            string kg = BudgetSettings.InvoiceLineKgColumn;
            string sql = @"
DECLARE @Fact TABLE (CurrentAccountId INT, ServiceCardId INT, Mon INT, BudKg DECIMAL(28,3), BudAmt DECIMAL(28,2), ActKg DECIMAL(28,3), ActAmt DECIMAL(28,2));
INSERT INTO @Fact (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)
SELECT i.CurrentAccountId, s.RecId, MONTH(i.StartDate), SUM(ISNULL(i.Quantity, 0)), SUM(ISNULL(i.Amount, 0)), 0, 0
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = i.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = @SpecialCode
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType" + BudgetWriter.ActiveBudgetFilter + @"
  AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.CurrentAccountId, 0) <> 0
  AND i.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND i.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY i.CurrentAccountId, s.RecId, MONTH(i.StartDate);

DECLARE @Sql NVARCHAR(MAX) = N'SELECT inv.CurrentAccountId, s.RecId, MONTH(inv.ReceiptDate), 0, 0, SUM(' + CASE WHEN COL_LENGTH(N'Erp_InventoryReceiptItem', N'" + kg + @"') IS NULL THEN N'0' ELSE N'ISNULL(ri." + kg + @", 0)' END + N'), SUM(ISNULL(ri.ItemTotal, 0))
FROM Erp_Invoice inv WITH (NOLOCK)
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = inv.CurrentAccountId
INNER JOIN Erp_InventoryReceipt r WITH (NOLOCK) ON r.InvoiceId = inv.RecId AND ISNULL(r.IsDeleted, 0) = 0
INNER JOIN Erp_InventoryReceiptItem ri WITH (NOLOCK) ON ri.InventoryReceiptId = r.RecId AND ISNULL(ri.IsDeleted, 0) = 0
INNER JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = ri.ServiceCardId AND ISNULL(s.IsDeleted, 0) = 0 AND s.SpecialCode = @SpecialCode
WHERE inv.CompanyId = @CompanyId AND inv.ReceiptType = @ReceiptType AND c.TradingGroupId = @TradingGroup
  AND ISNULL(inv.IsDeleted, 0) = 0 AND ISNULL(inv.IsCancelled, 0) = 0
  AND inv.ReceiptDate >= DATEFROMPARTS(@Year, 1, 1) AND inv.ReceiptDate < DATEFROMPARTS(@Year + 1, 1, 1)
GROUP BY inv.CurrentAccountId, s.RecId, MONTH(inv.ReceiptDate)';
INSERT INTO @Fact (CurrentAccountId, ServiceCardId, Mon, BudKg, BudAmt, ActKg, ActAmt)
EXEC sp_executesql @Sql, N'@CompanyId INT, @Year INT, @ReceiptType INT, @TradingGroup INT, @SpecialCode NVARCHAR(50)', @CompanyId, @Year, @ReceiptType, @TradingGroup, @SpecialCode;

SELECT f.CurrentAccountId, f.ServiceCardId, f.Mon, SUM(f.BudKg) AS BudKg, SUM(f.BudAmt) AS BudAmt, SUM(f.ActKg) AS ActKg, SUM(f.ActAmt) AS ActAmt,
       ISNULL(c.CurrentAccountCode, N'') AS Code, ISNULL(c.CurrentAccountName, N'') AS Name,
       ISNULL(s.ServiceCode, N'') AS ServiceCode, ISNULL(s.ServiceName, N'') AS ServiceName
FROM @Fact f
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = f.CurrentAccountId
LEFT JOIN Erp_Service s WITH (NOLOCK) ON s.RecId = f.ServiceCardId
WHERE f.Mon BETWEEN 1 AND 12 AND LTRIM(RTRIM(ISNULL(c.CurrentAccountCode, N''))) <> N''
GROUP BY f.CurrentAccountId, f.ServiceCardId, f.Mon, c.CurrentAccountCode, c.CurrentAccountName, s.ServiceCode, s.ServiceName";

            DataTable table = BudgetDb.Query("WorkbookTonaj", sql, BudgetDb.Args(
                "CompanyId", companyId,
                "Year", year,
                "BudgetType", BudgetManagementConsts.SalesBudgetType,
                "ReceiptType", (int)BudgetSettings.InvoiceTonajReceiptType,
                "TradingGroup", BudgetSettings.InvoiceTonajTradingGroupId,
                "SpecialCode", BudgetSettings.SalesServiceSpecialCode));
            Dictionary<string, TonajAccount> map = new Dictionary<string, TonajAccount>(StringComparer.Ordinal);
            foreach (DataRow row in table.Rows)
            {
                int id = BudgetDb.Int(row["CurrentAccountId"]);
                int serviceId = BudgetDb.Int(row["ServiceCardId"]);
                int month = BudgetDb.Int(row["Mon"]);
                string key = id.ToString(CultureInfo.InvariantCulture) + "|" + serviceId.ToString(CultureInfo.InvariantCulture);
                if (!map.TryGetValue(key, out TonajAccount account))
                {
                    account = new TonajAccount
                    {
                        Id = id,
                        Code = BudgetDb.Str(row["Code"]).Trim(),
                        Name = BudgetDb.Str(row["Name"]).Trim(),
                        ServiceId = serviceId,
                        ServiceCode = BudgetDb.Str(row["ServiceCode"]).Trim(),
                        ServiceName = BudgetDb.Str(row["ServiceName"]).Trim()
                    };
                    map.Add(key, account);
                }
                account.BudgetKg[month] += BudgetDb.Dec(row["BudKg"]);
                account.BudgetAmount[month] += BudgetDb.Dec(row["BudAmt"]);
                account.ActualKg[month] += BudgetDb.Dec(row["ActKg"]);
                account.ActualAmount[month] += BudgetDb.Dec(row["ActAmt"]);
            }
            return map.Values.OrderBy(a => a.ServiceCode, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Code, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>
    /// Cari Hesap Tonaj Bütçe Raporu ve Satış (Tonaj) Bütçe Raporu. Hizmet kartı alt sekmeleri yıkama ve üniformayı ayırır; "Tümü" hepsini birlikte gösterir.
    /// Her kova için seçili ölçüler (Tutar, Tonaj, Fiyat) ayrı satırdır. Fiyat, seçili ayların tutar toplamı / kg toplamıdır; kg 0 ise "—".
    /// Cari sekmesi: karşılaştırmalı cariler, "Bütçesi olup fiili olmayan cariler", "Bütçe girilmeyen, fiili olan cariler", "Genel Toplam".
    /// Satış sekmesi cari açmaz; üç kümüle grup ve genel toplam yazılır. Kova tam yıla, süzgeç seçili aylara bakar.
    /// </summary>
    public sealed class TonajPage : IWorkbookPage
    {
        const string CodeField = "AccountCode";
        const string NameField = "AccountName";
        const string GroupField = "GroupLabel";
        const string MeasureField = "Measure";

        const string BudgetHeader = "#1D4ED8";
        const string BudgetCell = "#DBEAFE";
        const string ActualHeader = "#047857";
        const string ActualCell = "#D1FAE5";
        const string DiffHeader = "#B45309";
        const string DiffCell = "#FEF3C7";
        const string RateHeader = "#6D28D9";
        const string RateCell = "#EDE9FE";

        readonly bool _cumulative;

        public TonajPage(bool cumulative)
        {
            _cumulative = cumulative;
        }

        public string Key => _cumulative ? "salestonaj" : "caritonaj";

        public string Title => WorkbookMath.T(_cumulative ? "Satış (Tonaj) Bütçe Raporu" : "Cari Hesap Tonaj Bütçe Raporu");

        public WorkbookSpan DefaultSpan => WorkbookSpan.Yearly;

        public WorkbookFeatures Features => WorkbookFeatures.Layout | WorkbookFeatures.RowFilters | WorkbookFeatures.Measures;

        public WorkbookTheme Theme => WorkbookTheme.Tonaj;

        enum Measure
        {
            Amount,
            Ton,
            Price
        }

        sealed class Figures
        {
            public readonly decimal[] BudgetKg = new decimal[13];
            public readonly decimal[] BudgetAmount = new decimal[13];
            public readonly decimal[] ActualKg = new decimal[13];
            public readonly decimal[] ActualAmount = new decimal[13];

            public void Add(TonajAccount account)
            {
                WorkbookMath.Add(BudgetKg, account.BudgetKg);
                WorkbookMath.Add(BudgetAmount, account.BudgetAmount);
                WorkbookMath.Add(ActualKg, account.ActualKg);
                WorkbookMath.Add(ActualAmount, account.ActualAmount);
            }
        }

        static Figures Of(IEnumerable<TonajAccount> accounts)
        {
            Figures figures = new Figures();
            foreach (TonajAccount account in accounts)
                figures.Add(account);
            return figures;
        }

        static object Value(Measure measure, decimal amount, decimal kg)
        {
            switch (measure)
            {
                case Measure.Amount:
                    return amount;
                case Measure.Ton:
                    return kg;
                default:
                    return kg == 0m ? (object)DBNull.Value : amount / kg;
            }
        }

        static string FormatOf(Measure measure)
        {
            return measure == Measure.Amount ? WorkbookFormats.Money2 : measure == Measure.Ton ? WorkbookFormats.Ton : WorkbookFormats.Price;
        }

        static string Caption(Measure measure)
        {
            return WorkbookMath.T(measure == Measure.Amount ? "Tutar" : measure == Measure.Ton ? "Tonaj" : "Fiyat");
        }

        static void Colors(WorkbookColumn column, string header, string cell)
        {
            column.HeaderBack = WorkbookPalette.HeaderBack(WorkbookTheme.Tonaj);
            column.HeaderFore = WorkbookPalette.HeaderFore(WorkbookTheme.Tonaj);
            column.CellBack = cell;
            column.NullText = WorkbookFormats.Dash;
        }

        public WorkbookResult Build(WorkbookContext context)
        {
            WorkbookState state = context.State;
            bool[] use = state.UsedMonths;
            bool beside = state.Beside;
            int[] months = state.ColumnMonths.ToArray();

            WorkbookTable t = new WorkbookTable(this);
            if (_cumulative)
                t.Text(GroupField, "Grup", 240);
            else
            {
                t.Text(CodeField, "Cari Kodu", 110);
                t.Text(NameField, "Cari Adı", 260);
            }
            t.Text(MeasureField, "Ölçü", 80);

            Action<string, string> group = (field, caption) =>
            {
                Colors(t.Number("B" + field, caption + " " + WorkbookMath.T("Bütçe")), BudgetHeader, BudgetCell);
                if (beside)
                {
                    WorkbookColumn actual = t.Number("A" + field, caption + " " + WorkbookMath.T("Fiili"));
                    actual.IsActual = true;
                    Colors(actual, ActualHeader, ActualCell);
                }
                Colors(t.Number("D" + field, caption + " " + WorkbookMath.T("Fark")), DiffHeader, DiffCell);
                WorkbookColumn rate = t.Number("R" + field, caption + " %", WorkbookFormats.P2, 80);
                Colors(rate, RateHeader, RateCell);
            };
            foreach (int m in months)
                group(WorkbookMath.Mm(m), WorkbookMath.MonthName(m));
            group("T", WorkbookMath.T("Toplam"));
            foreach (WorkbookColumn column in t.Result.Columns.Where(c => c.Field.EndsWith("T", StringComparison.Ordinal) && c.IsNumber))
                column.Bold = true;

            List<Measure> measures = new List<Measure>();
            if (state.ShowAmount)
                measures.Add(Measure.Amount);
            if (state.ShowQuantity)
                measures.Add(Measure.Ton);
            if (state.ShowPrice)
                measures.Add(Measure.Price);
            if (measures.Count == 0)
                return t.Result;

            List<TonajAccount> accounts = TonajSource.Read(context);
            var services = accounts.GroupBy(a => a.ServiceId)
                .Select(g => new { Id = g.Key, Code = g.First().ServiceCode, Title = WorkbookMath.Display(g.First().ServiceCode, g.First().ServiceName) })
                .OrderBy(s => s.Code, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();
            t.Result.SubTabs.Add(new WorkbookSubTab(string.Empty, WorkbookMath.T("Tümü")));
            foreach (var service in services)
                t.Result.SubTabs.Add(new WorkbookSubTab(service.Id.ToString(CultureInfo.InvariantCulture), service.Title.Length == 0 ? service.Id.ToString(CultureInfo.InvariantCulture) : service.Title));
            string selected = !string.IsNullOrEmpty(state.SubTab) && t.Result.SubTabs.Any(s => s.Key == state.SubTab) ? state.SubTab : string.Empty;
            t.Result.SubTab = selected;
            if (selected.Length > 0)
            {
                int serviceId = int.Parse(selected, CultureInfo.InvariantCulture);
                accounts = accounts.Where(a => a.ServiceId == serviceId).ToList();
            }
            accounts = accounts.Where(a => a.Bucket > 0 && state.Keep(a.HasBudget(use) ? 1m : 0m, a.HasActual(use) ? 1m : 0m)).ToList();

            Action<string, string, string, string, Figures> write = (kind, tone, code, name, figures) =>
            {
                foreach (Measure measure in measures)
                {
                    string format = FormatOf(measure);
                    DataRow row = t.Add(kind, format, tone, code);
                    Label(row, code, name, Caption(measure));
                    bool hasActual = false;
                    foreach (string field in months.Select(WorkbookMath.Mm).Concat(new[] { "T" }))
                    {
                        decimal budgetAmount, budgetKg, actualAmount, actualKg;
                        if (field == "T")
                        {
                            budgetAmount = WorkbookMath.Sum(figures.BudgetAmount, use);
                            budgetKg = WorkbookMath.Sum(figures.BudgetKg, use);
                            actualAmount = WorkbookMath.Sum(figures.ActualAmount, use);
                            actualKg = WorkbookMath.Sum(figures.ActualKg, use);
                        }
                        else
                        {
                            int m = int.Parse(field, CultureInfo.InvariantCulture);
                            budgetAmount = figures.BudgetAmount[m];
                            budgetKg = figures.BudgetKg[m];
                            actualAmount = figures.ActualAmount[m];
                            actualKg = figures.ActualKg[m];
                        }
                        object budget = Value(measure, budgetAmount, budgetKg);
                        object actual = Value(measure, actualAmount, actualKg);
                        row["B" + field] = budget;
                        if (beside)
                            row["A" + field] = actual;
                        if (budget is decimal b && actual is decimal a)
                        {
                            row["D" + field] = a - b;
                            row["R" + field] = WorkbookMath.Deviation(b, a);
                        }
                        if (field == "T" && actual is decimal total && total != 0m)
                            hasActual = true;
                    }
                    if (!beside && hasActual)
                    {
                        DataRow reel = t.Add(WorkbookKinds.Reel, format, null, code);
                        Label(reel, code, name, WorkbookMath.T("Fiili"));
                        foreach (string field in months.Select(WorkbookMath.Mm).Concat(new[] { "T" }))
                        {
                            int m = field == "T" ? 0 : int.Parse(field, CultureInfo.InvariantCulture);
                            decimal amount = m == 0 ? WorkbookMath.Sum(figures.ActualAmount, use) : figures.ActualAmount[m];
                            decimal kg = m == 0 ? WorkbookMath.Sum(figures.ActualKg, use) : figures.ActualKg[m];
                            reel["B" + field] = Value(measure, amount, kg);
                        }
                    }
                }
            };

            string[] bucketTitles =
            {
                string.Empty,
                _cumulative ? WorkbookMath.T("Karşılaştırmalı") : string.Empty,
                WorkbookMath.T(_cumulative ? "Bütçesi olup fiili olmayan" : "Bütçesi olup fiili olmayan cariler"),
                WorkbookMath.T(_cumulative ? "Bütçe girilmeyen, fiili olan" : "Bütçe girilmeyen, fiili olan cariler")
            };
            string[] tones = { string.Empty, string.Empty, WorkbookTones.OnlyBudget, WorkbookTones.OnlyActual };

            for (int bucket = 1; bucket <= 3; bucket++)
            {
                List<TonajAccount> members = accounts.Where(a => a.Bucket == bucket).ToList();
                if (members.Count == 0)
                    continue;
                if (_cumulative)
                {
                    write(WorkbookKinds.Detail, tones[bucket], "bucket" + bucket, bucketTitles[bucket], Of(members));
                    continue;
                }
                if (bucket > 1)
                {
                    DataRow section = t.Add(WorkbookKinds.Section, null, null, "section" + bucket);
                    section[CodeField] = bucketTitles[bucket];
                }
                foreach (TonajAccount account in members)
                {
                    Figures figures = new Figures();
                    figures.Add(account);
                    write(WorkbookKinds.Detail, tones[bucket], account.Code, account.Name, figures);
                }
            }

            if (accounts.Count > 0)
                write(WorkbookKinds.Total, null, "total", WorkbookMath.T("Genel Toplam"), Of(accounts));
            return t.Result;
        }

        void Label(DataRow row, string code, string name, string measure)
        {
            row[MeasureField] = measure;
            if (_cumulative)
            {
                row[GroupField] = name;
                return;
            }
            bool total = code == "total";
            row[CodeField] = total ? name : code;
            if (!total)
                row[NameField] = name;
        }
    }
}
