using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    /// <summary>
    /// Satış tonaj. İki alt rapor aynı cari fişinden kurulur. 007 (b) hizmet kartına bölmez.
    /// </summary>
    public static class SalesTonnageEngine
    {
        public const string Menu = "Cari Hesap Yıkama (Fiili - Bütçe) Karşılaştırma";
        public const string ShapeCari = "Cari tonaj bütçe";
        public const string ShapeSales = "Satış tonaj bütçe";
        const string Dash = "—";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public sealed class Fact
        {
            public string Code;
            public string Name;
            public string AccountCode;
            public string AccountName;
            public int Month;
            public decimal Qty;
            public decimal Amount;
            public DateTime? ContractStart;
            public DateTime? ContractEnd;
            public int ContractStatus;
            /// <summary>Fiili satır. Bütçe satırında false.</summary>
            public bool Actual;
            /// <summary>İki fiili yıl yan yanaysa true. Kolon Actual ile değil SelectedYear ile seçilir.</summary>
            public bool YearPair;
            /// <summary>YearPair iken sağ kolon. Seçilen yıl true, karşılaştırma yılı false.</summary>
            public bool SelectedYear;
        }

        public sealed class Labels
        {
            public string CodeCaption;
            public string NameCaption;
            public string GroupCaption;
            public string ScopeDetail;
            public string ScopeRollup;
            public string PairedCount;
            public string PairedTitle;
            public string PairedTotal;
            public string BudgetOnlyCount;
            public string ActualOnlyCount;
            public string BudgetOnlyTitle;
            public string BudgetOnlyTotal;
            public string ActualOnlyTitle;
            public string ActualOnlyTotal;
            public string RollupPaired;
            public string RollupBudget;
            public string RollupActual;
            public string ReportTotal;
            public string GrandTotal;
            public bool ShowAccount;
            public string AccountCodeCaption;
            public string AccountNameCaption;
            public string LeftCaption;
            public string RightCaption;

            public static Labels Account => new Labels
            {
                CodeCaption = "Cari Hesap Kodu",
                NameCaption = "Cari Hesap Adı",
                GroupCaption = "Grup",
                ScopeDetail = "cari",
                ScopeRollup = "satış kümüle",
                PairedCount = "karşılaştırmalı cari",
                PairedTitle = "Karşılaştırmalı cariler",
                PairedTotal = "Fiili = Bütçe toplam",
                BudgetOnlyCount = "bütçe var fiili yok",
                ActualOnlyCount = "bütçesiz fiili",
                BudgetOnlyTitle = "Bütçesi olup fiili olmayan cariler",
                BudgetOnlyTotal = "Bütçede olup fiilide olmayan toplam",
                ActualOnlyTitle = "Bütçe girilmeyen, fiili olan cariler",
                ActualOnlyTotal = "Fiilide olup bütçede olmayan toplam",
                RollupPaired = "Karşılaştırmalı",
                RollupBudget = "Bütçesi olup fiili olmayan",
                RollupActual = "Bütçe girilmeyen, fiili olan",
                ReportTotal = "Rapor toplamı",
                GrandTotal = "Genel Toplam",
                LeftCaption = "Bütçe",
                RightCaption = "Fiili"
            };

            public static Labels Category => new Labels
            {
                CodeCaption = "Kategori Kodu",
                NameCaption = "Kategori Adı",
                GroupCaption = "Grup",
                ScopeDetail = "kategori ve cari",
                ScopeRollup = "satış kümüle",
                PairedCount = "iki yılda da olan",
                PairedTitle = "İki yılda da olan",
                PairedTotal = "İki yılda da olan toplam",
                BudgetOnlyCount = "yalnız karşılaştırma yılı",
                ActualOnlyCount = "yalnız seçilen yıl",
                BudgetOnlyTitle = "Karşılaştırma yılında olup seçilen yılda olmayan",
                BudgetOnlyTotal = "Karşılaştırma yılında olup seçilen yılda olmayan toplam",
                ActualOnlyTitle = "Seçilen yılda olup karşılaştırma yılında olmayan",
                ActualOnlyTotal = "Seçilen yılda olup karşılaştırma yılında olmayan toplam",
                RollupPaired = "İki yılda da olan",
                RollupBudget = "Yalnız karşılaştırma yılı",
                RollupActual = "Yalnız seçilen yıl",
                ReportTotal = "Rapor toplamı",
                GrandTotal = "Genel Toplam",
                ShowAccount = true,
                AccountCodeCaption = "Cari Hesap Kodu",
                AccountNameCaption = "Cari Hesap Adı",
                LeftCaption = "Karşılaştırma",
                RightCaption = "Fiili"
            };
        }

        public sealed class Options
        {
            public bool ByAccount = true;
            public string Period = "Aylık";
            public bool Beside = true;
            public bool HideZeroBudget;
            public bool HideZeroActual;
            public bool HideIdle;
            public bool ShowTutar = true;
            public bool ShowTonaj = true;
            public bool ShowFiyat = true;
            public bool ShowContractDates;
            public int ReportStatus;
            public int[] Months = new int[0];
            public Labels Labels;
        }

        public sealed class Column
        {
            public string Field;
            public string Caption;
            public string CellBack;
            public bool Amount;
            public bool Frozen;
            public double Width;
            public int ValueIndex = -1;
        }

        public sealed class Line
        {
            public int Sira;
            public string Code = "";
            public string Name = "";
            public string AccountCode = "";
            public string AccountName = "";
            public string ContractStart = "";
            public string ContractEnd = "";
            public string ReportStatus = "";
            public string Kalem = "";
            public string Look = "Paired";
            public bool Section;
            public bool Total;
            public string Format = "";
            public string[] Values = new string[0];
            public decimal?[] Numbers = new decimal?[0];
        }

        public sealed class Page
        {
            public string Info = "";
            public List<Column> Columns = new List<Column>();
            public List<Line> Lines = new List<Line>();
        }

        public static List<Fact> Load(int companyId, int year)
        {
            List<Fact> facts = new List<Fact>();
            if (companyId <= 0 || year < 2000 || year > 2100)
                return facts;
            ReadBudget(facts, companyId, year);
            ReadActual(facts, companyId, year);
            return facts;
        }

        public static Page Build(IReadOnlyList<Fact> facts, Options options, int year)
        {
            Page page = new Page();
            options = options ?? new Options();
            Labels labels = options.Labels ?? Labels.Account;
            options.Labels = labels;
            List<Measure> measures = Measures(options);
            page.Columns = Columns(options);
            if (measures.Count == 0)
            {
                page.Info = "Yıkama KG, tutar veya fiyat seçin.";
                return page;
            }

            int[] columns = ColumnMonths(options);
            int[] window = Window(options);
            bool seasonal = options.Period == "Dönemsel";
            bool showStatus = options.ByAccount;
            Dictionary<string, Bucket> map = new Dictionary<string, Bucket>(StringComparer.OrdinalIgnoreCase);
            if (facts != null)
            {
                foreach (Fact fact in facts)
                {
                    if (fact == null || fact.Month < 1 || fact.Month > 12)
                        continue;
                    string code = (fact.Code ?? string.Empty).Trim();
                    if (code.Length == 0)
                        continue;
                    bool splitAccount = options.ByAccount && labels.ShowAccount;
                    Bucket bucket = Take(
                        map,
                        code,
                        fact.Name,
                        splitAccount ? fact.AccountCode : "",
                        splitAccount ? fact.AccountName : "",
                        fact.ContractStart,
                        fact.ContractEnd,
                        fact.ContractStatus);
                    bool right = fact.YearPair ? fact.SelectedYear : fact.Actual;
                    if (right)
                    {
                        bucket.ActualQty[fact.Month] += fact.Qty;
                        bucket.ActualAmt[fact.Month] += fact.Amount;
                    }
                    else
                    {
                        bucket.BudgetQty[fact.Month] += fact.Qty;
                        bucket.BudgetAmt[fact.Month] += fact.Amount;
                    }
                }
            }

            List<Bucket> paired = new List<Bucket>();
            List<Bucket> budgetOnly = new List<Bucket>();
            List<Bucket> actualOnly = new List<Bucket>();
            foreach (Bucket bucket in map.Values
                .OrderBy(item => item.Code, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.AccountCode, StringComparer.OrdinalIgnoreCase))
            {
                if (!Keep(bucket, window, options))
                    continue;
                if (showStatus)
                    bucket.ReportStatus = AccountReportStatus.Resolve(bucket.ContractStatus, bucket.ContractStart, bucket.ContractEnd, year, window, columns, seasonal);
                if (showStatus && !AccountReportStatus.Keep(bucket.ReportStatus, options.ReportStatus))
                    continue;
                switch (Group(seasonal, columns, bucket))
                {
                    case "Paired": paired.Add(bucket); break;
                    case "BudgetOnly": budgetOnly.Add(bucket); break;
                    case "ActualOnly": actualOnly.Add(bucket); break;
                }
            }

            List<Bucket> kept = new List<Bucket>();
            kept.AddRange(paired);
            kept.AddRange(budgetOnly);
            kept.AddRange(actualOnly);

            List<Line> rows = new List<Line>();
            if (options.ByAccount)
            {
                foreach (string status in AccountReportStatus.Choices)
                {
                    List<Bucket> group = kept.FindAll(item => string.Equals(item.ReportStatus, status, StringComparison.Ordinal));
                    AddStatusSection(rows, group, measures, status, seasonal, columns, window);
                    AddTotal(rows, group, measures, status + " toplam", columns, window);
                }
            }
            else
            {
                AddCumulative(rows, paired, measures, labels.RollupPaired, "Paired", columns, window);
                AddCumulative(rows, budgetOnly, measures, labels.RollupBudget, "BudgetOnly", columns, window);
                AddCumulative(rows, actualOnly, measures, labels.RollupActual, "Unbudgeted", columns, window);
            }

            if (kept.Count > 0)
            {
                string reportLabel = options.ByAccount ? labels.ReportTotal : labels.GrandTotal;
                foreach (Measure measure in measures)
                    rows.Add(ToRow(Sum(kept), measure, "Total", true, reportLabel, columns, window));
            }

            if (!options.Beside)
                rows = WithFiili(rows);

            int sira = 1;
            foreach (Line line in rows)
                line.Sira = sira++;
            page.Lines = rows;
            string scope = options.ByAccount ? labels.ScopeDetail : labels.ScopeRollup;
            if (options.ByAccount)
            {
                page.Info = year.ToString(CultureInfo.InvariantCulture) + " · " + scope;
                foreach (string status in AccountReportStatus.Choices)
                {
                    int count = kept.FindAll(item => string.Equals(item.ReportStatus, status, StringComparison.Ordinal)).Count;
                    page.Info += " · " + count.ToString(CultureInfo.InvariantCulture) + " " + status;
                }
                page.Info += " · " + measures.Count.ToString(CultureInfo.InvariantCulture) + " ölçü";
            }
            else
            {
                page.Info = year.ToString(CultureInfo.InvariantCulture) + " · " + scope + " · "
                    + paired.Count.ToString(CultureInfo.InvariantCulture) + " " + labels.PairedCount + " · "
                    + budgetOnly.Count.ToString(CultureInfo.InvariantCulture) + " " + labels.BudgetOnlyCount + " · "
                    + actualOnly.Count.ToString(CultureInfo.InvariantCulture) + " " + labels.ActualOnlyCount + " · "
                    + measures.Count.ToString(CultureInfo.InvariantCulture) + " ölçü";
            }
            return page;
        }

        static void ReadBudget(List<Fact> facts, int companyId, int year)
        {
            DataTable table = BudgetDb.Query("SalesTonnageButce", @"
SELECT ISNULL(ca.CurrentAccountCode, N'') Code,
       ISNULL(ca.CurrentAccountName, N'') Name,
       MAX(ca.ContractStartDate) ContractStart,
       MAX(ca.ContractEndDate) ContractEnd,
       " + AccountReportStatus.SelectSql("ca") + @",
       MONTH(i.StartDate) Mon,
       SUM(ISNULL(i.Quantity, 0)) Qty,
       SUM(ISNULL(i.Amount, 0)) Amt
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId
WHERE b.CompanyId = @C AND b.BudgetType = @T
  AND ISNULL(b.IsDeleted, 0) = 0 AND ISNULL(b.IsApproved, 0) = 1 AND ISNULL(b.IsCancelled, 0) = 0
  AND ISNULL(i.IsDeleted, 0) = 0 AND ISNULL(i.IsApproved, 0) = 1 AND ISNULL(i.IsCancelled, 0) = 0
  AND ISNULL(i.CurrentAccountId, 0) <> 0
  AND i.StartDate >= DATEFROMPARTS(@Y, 1, 1) AND i.StartDate < DATEFROMPARTS(@Y + 1, 1, 1)
GROUP BY ISNULL(ca.CurrentAccountCode, N''), ISNULL(ca.CurrentAccountName, N''), MONTH(i.StartDate)",
                BudgetDb.Args("C", companyId, "Y", year, "T", BudgetManagementConsts.SalesBudgetType));
            foreach (DataRow row in table.Rows)
                Add(facts, row, false);
        }

        static void ReadActual(List<Fact> facts, int companyId, int year)
        {
            DataTable table = BudgetDb.Query("SalesTonnageFiili", @"
SELECT ISNULL(c.CurrentAccountCode, N'') Code,
       MAX(ISNULL(c.CurrentAccountName, N'')) Name,
       MAX(c.ContractStartDate) ContractStart,
       MAX(c.ContractEndDate) ContractEnd,
       " + AccountReportStatus.SelectSql("c") + @",
       i.FiscalMonth Mon,
       SUM(ISNULL(i.Quantity, 0)) Qty,
       SUM(ISNULL(i.Amount, 0)) Amt
FROM " + BudgetSql.TonnageActual + @" i
INNER JOIN Erp_CurrentAccount c WITH (NOLOCK) ON c.RecId = i.CurrentAccountId
WHERE i.CompanyId = @C AND c.CompanyId = @C AND i.FiscalYear = @Y
GROUP BY ISNULL(c.CurrentAccountCode, N''), i.FiscalMonth",
                BudgetDb.Args("C", companyId, "Y", year));
            foreach (DataRow row in table.Rows)
                Add(facts, row, true);
        }

        static void Add(List<Fact> facts, DataRow row, bool actual)
        {
            string code = BudgetDb.Str(row["Code"]).Trim();
            if (code.Length == 0)
                return;
            facts.Add(new Fact
            {
                Code = code,
                Name = BudgetDb.Str(row["Name"]).Trim(),
                Month = BudgetDb.Int(row["Mon"]),
                Qty = BudgetDb.Dec(row["Qty"]),
                Amount = BudgetDb.Dec(row["Amt"]),
                ContractStart = DateOf(row, "ContractStart"),
                ContractEnd = DateOf(row, "ContractEnd"),
                ContractStatus = StatusOf(row),
                Actual = actual
            });
        }

        static List<Column> Columns(Options options)
        {
            List<Column> list = new List<Column>
            {
                new Column { Field = "Sira", Caption = "Sıra", CellBack = "#FFFFFF", Frozen = true, Width = 56 }
            };
            Labels labels = options.Labels ?? Labels.Account;
            if (options.ByAccount)
            {
                list.Add(new Column { Field = "ReportStatus", Caption = AccountReportStatus.Caption, CellBack = "#FFFFFF", Frozen = true, Width = 190 });
                if (labels.ShowAccount)
                {
                    list.Add(new Column { Field = "AccountCode", Caption = labels.AccountCodeCaption, CellBack = "#FFFFFF", Frozen = true, Width = 140 });
                    list.Add(new Column { Field = "AccountName", Caption = labels.AccountNameCaption, CellBack = "#FFFFFF", Frozen = true, Width = 220 });
                }
                list.Add(new Column { Field = "Code", Caption = labels.CodeCaption, CellBack = "#FFFFFF", Frozen = true, Width = 140 });
                list.Add(new Column { Field = "Name", Caption = labels.NameCaption, CellBack = "#FFFFFF", Frozen = true, Width = 220 });
                if (options.ShowContractDates && !labels.ShowAccount)
                {
                    list.Add(new Column { Field = "ContractStart", Caption = "Sözleşme Başlangıç Tarihi", CellBack = "#FFFFFF", Frozen = true, Width = 150 });
                    list.Add(new Column { Field = "ContractEnd", Caption = "Sözleşme Bitiş Tarihi", CellBack = "#FFFFFF", Frozen = true, Width = 140 });
                }
            }
            else
                list.Add(new Column { Field = "Name", Caption = labels.GroupCaption, CellBack = "#FFFFFF", Frozen = true, Width = 240 });
            list.Add(new Column { Field = "Kalem", Caption = "Kalem", CellBack = "#FFFFFF", Frozen = true, Width = 80 });

            if (options.Period != "Yıllık")
            {
                foreach (int month in ColumnMonths(options))
                    AddGroup(list, BudgetManagementConsts.MonthName(month), options);
            }
            AddGroup(list, "Toplam", options);
            return list;
        }

        static void AddGroup(List<Column> list, string title, Options options)
        {
            Labels labels = options.Labels ?? Labels.Account;
            int origin = GroupCount(list) * 4;
            AddMetric(list, origin, title, string.IsNullOrEmpty(labels.LeftCaption) ? "Bütçe" : labels.LeftCaption, "#DBEAFE", 120);
            if (options.Beside)
                AddMetric(list, origin + 1, title, string.IsNullOrEmpty(labels.RightCaption) ? "Fiili" : labels.RightCaption, "#D1FAE5", 120);
            AddMetric(list, origin + 2, title, "Fark", "#FEF3C7", 110);
            AddMetric(list, origin + 3, title, "%", "#EDE9FE", 84);
        }

        static int GroupCount(List<Column> list)
        {
            int count = 0;
            foreach (Column column in list)
            {
                if (column.ValueIndex >= 0 && column.ValueIndex % 4 == 0)
                    count++;
            }
            return count;
        }

        static void AddMetric(List<Column> list, int valueIndex, string title, string label, string cell, double width)
        {
            list.Add(new Column
            {
                Field = "V" + valueIndex.ToString(CultureInfo.InvariantCulture),
                Caption = title + "\n" + label,
                CellBack = cell,
                Amount = true,
                Width = width,
                ValueIndex = valueIndex
            });
        }

        static int[] ColumnMonths(Options options)
        {
            return BudgetMonthWindow.Columns(options.Period, options.Months);
        }

        static int[] Window(Options options)
        {
            return BudgetMonthWindow.Total(options.Period, options.Months);
        }

        static string Group(bool seasonal, int[] selected, Bucket bucket)
        {
            bool hasBudget = Any(bucket.BudgetQty) || Any(bucket.BudgetAmt);
            bool hasActual = Any(bucket.ActualQty) || Any(bucket.ActualAmt);
            if (seasonal && selected.Length > 0 && !Any(bucket.ActualQty, selected) && !Any(bucket.ActualAmt, selected))
                return hasBudget || hasActual ? "BudgetOnly" : "None";
            if (hasBudget && hasActual)
                return "Paired";
            if (hasBudget)
                return "BudgetOnly";
            if (hasActual)
                return "ActualOnly";
            return "None";
        }

        static bool Any(decimal[] values, int[] months = null)
        {
            if (months == null)
            {
                for (int month = 1; month <= 12; month++)
                {
                    if (values[month] != 0m)
                        return true;
                }
                return false;
            }
            foreach (int month in months)
            {
                if (month >= 1 && month <= 12 && values[month] != 0m)
                    return true;
            }
            return false;
        }

        static bool Keep(Bucket bucket, int[] window, Options options)
        {
            decimal budgetQty = 0m, actualQty = 0m, budgetAmt = 0m, actualAmt = 0m;
            foreach (int month in window)
            {
                budgetQty += bucket.BudgetQty[month];
                actualQty += bucket.ActualQty[month];
                budgetAmt += bucket.BudgetAmt[month];
                actualAmt += bucket.ActualAmt[month];
            }
            decimal budget = budgetQty != 0m || budgetAmt != 0m ? 1m : 0m;
            decimal actual = actualQty != 0m || actualAmt != 0m ? 1m : 0m;
            if (options.HideIdle && budget == 0m && actual == 0m)
                return false;
            if (options.HideZeroBudget && budget == 0m)
                return false;
            if (options.HideZeroActual && actual == 0m)
                return false;
            return true;
        }

        static void AddStatusSection(List<Line> rows, List<Bucket> accounts, List<Measure> measures, string title, bool seasonal, int[] columns, int[] window)
        {
            if (accounts.Count == 0)
                return;
            Line section = new Line { Name = title, Look = "Section", Section = true };
            Blank(section, columns);
            rows.Add(section);
            foreach (Bucket bucket in accounts)
            {
                string look = RowLook(seasonal, columns, bucket);
                foreach (Measure measure in measures)
                    rows.Add(ToRow(bucket, measure, look, false, null, columns, window));
            }
        }

        static string RowLook(bool seasonal, int[] columns, Bucket bucket)
        {
            string group = Group(seasonal, columns, bucket);
            if (group == "BudgetOnly")
                return "BudgetOnly";
            if (group == "ActualOnly")
                return "Unbudgeted";
            return "Paired";
        }

        static void AddCumulative(List<Line> rows, List<Bucket> accounts, List<Measure> measures, string label, string look, int[] columns, int[] window)
        {
            if (accounts.Count == 0)
                return;
            Bucket bucket = Sum(accounts);
            foreach (Measure measure in measures)
                rows.Add(ToRow(bucket, measure, look, false, label, columns, window));
        }

        static void AddTotal(List<Line> rows, List<Bucket> accounts, List<Measure> measures, string label, int[] columns, int[] window)
        {
            if (accounts.Count == 0)
                return;
            Bucket bucket = Sum(accounts);
            foreach (Measure measure in measures)
                rows.Add(ToRow(bucket, measure, "Total", true, label, columns, window));
        }

        static Line ToRow(Bucket bucket, Measure measure, string look, bool total, string nameOverride, int[] columns, int[] window)
        {
            bool showCode = !total && nameOverride == null;
            Line line = new Line
            {
                Code = showCode ? bucket.Code : "",
                Name = nameOverride ?? bucket.Name,
                AccountCode = showCode ? bucket.AccountCode : "",
                AccountName = showCode ? bucket.AccountName : "",
                ContractStart = showCode ? DateText(bucket.ContractStart) : "",
                ContractEnd = showCode ? DateText(bucket.ContractEnd) : "",
                ReportStatus = showCode ? (bucket.ReportStatus ?? "") : "",
                Kalem = measure.Name,
                Look = look,
                Total = total
            };
            line.Format = measure.Format;
            FillValues(line, bucket, measure.Format, columns, window);
            return line;
        }

        static void FillValues(Line line, Bucket bucket, string format, int[] columns, int[] window)
        {
            int count = (columns.Length + 1) * 4;
            string[] cells = new string[count];
            decimal?[] numbers = new decimal?[count];
            int index = 0;
            decimal budgetQty = 0m, actualQty = 0m, budgetAmt = 0m, actualAmt = 0m;
            foreach (int month in window)
            {
                budgetQty += bucket.BudgetQty[month];
                actualQty += bucket.ActualQty[month];
                budgetAmt += bucket.BudgetAmt[month];
                actualAmt += bucket.ActualAmt[month];
            }
            foreach (int month in columns)
                Write(cells, numbers, ref index, Slice(bucket, month, format, true), Slice(bucket, month, format, false), format);
            Write(cells, numbers, ref index, YearValue(format, budgetQty, budgetAmt), YearValue(format, actualQty, actualAmt), format);
            line.Values = cells;
            line.Numbers = numbers;
        }

        static void Blank(Line line, int[] columns)
        {
            int count = (columns.Length + 1) * 4;
            line.Values = new string[count];
            line.Numbers = new decimal?[count];
        }

        static void Write(string[] cells, decimal?[] numbers, ref int index, decimal? budget, decimal? actual, string format)
        {
            Put(cells, numbers, ref index, budget, Text(budget, format));
            Put(cells, numbers, ref index, actual, Text(actual, format));
            if (format == "Price" && (budget == null || actual == null))
            {
                Put(cells, numbers, ref index, null, Dash);
                Put(cells, numbers, ref index, null, Dash);
                return;
            }
            decimal left = budget ?? 0m;
            decimal right = actual ?? 0m;
            decimal diff = right - left;
            Put(cells, numbers, ref index, diff, Text(diff, format));
            if (left == 0m)
                Put(cells, numbers, ref index, null, Dash);
            else
                Put(cells, numbers, ref index, diff / left, (diff / left).ToString("P2", Tr));
        }

        static void Put(string[] cells, decimal?[] numbers, ref int index, decimal? number, string text)
        {
            cells[index] = text;
            numbers[index] = number;
            index++;
        }

        static decimal? Slice(Bucket bucket, int month, string format, bool budget)
        {
            if (format == "Money")
                return budget ? bucket.BudgetAmt[month] : bucket.ActualAmt[month];
            if (format == "Price")
                return Price(budget ? bucket.BudgetAmt[month] : bucket.ActualAmt[month], budget ? bucket.BudgetQty[month] : bucket.ActualQty[month]);
            return budget ? bucket.BudgetQty[month] : bucket.ActualQty[month];
        }

        static decimal? YearValue(string format, decimal qty, decimal amount)
        {
            if (format == "Money")
                return amount;
            if (format == "Price")
                return Price(amount, qty);
            return qty;
        }

        static decimal? Price(decimal amount, decimal quantity)
        {
            if (quantity == 0m)
                return null;
            return decimal.Round(amount / quantity, 4, MidpointRounding.AwayFromZero);
        }

        static string Text(decimal? value, string format)
        {
            if (value == null)
                return Dash;
            if (format == "Money")
                return value.Value.ToString("N2", Tr);
            if (format == "Price")
                return value.Value.ToString("N4", Tr);
            return value.Value.ToString("N3", Tr);
        }

        static List<Line> WithFiili(List<Line> rows)
        {
            List<Line> expanded = new List<Line>();
            foreach (Line row in rows)
            {
                expanded.Add(row);
                if (row.Section || !HasActual(row))
                    continue;
                Line reel = new Line
                {
                    Kalem = "Fiili",
                    Look = "Reel",
                    Total = row.Total,
                    Format = row.Format,
                    Values = new string[row.Values.Length],
                    Numbers = new decimal?[row.Values.Length]
                };
                for (int group = 0; group < row.Values.Length / 4; group++)
                {
                    reel.Values[group * 4] = row.Values[group * 4 + 1];
                    if (row.Numbers != null && group * 4 + 1 < row.Numbers.Length)
                        reel.Numbers[group * 4] = row.Numbers[group * 4 + 1];
                }
                expanded.Add(reel);
            }
            return expanded;
        }

        static bool HasActual(Line row)
        {
            if (row.Values == null)
                return false;
            for (int group = 0; group < row.Values.Length / 4; group++)
            {
                string text = row.Values[group * 4 + 1];
                if (Live(text))
                    return true;
            }
            return false;
        }

        static bool Live(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text == Dash)
                return false;
            decimal number;
            return decimal.TryParse(text, NumberStyles.Number, Tr, out number) && number != 0m;
        }

        static Bucket Sum(IEnumerable<Bucket> buckets)
        {
            Bucket total = new Bucket("", "Genel Toplam");
            foreach (Bucket bucket in buckets)
            {
                for (int month = 1; month <= 12; month++)
                {
                    total.BudgetQty[month] += bucket.BudgetQty[month];
                    total.ActualQty[month] += bucket.ActualQty[month];
                    total.BudgetAmt[month] += bucket.BudgetAmt[month];
                    total.ActualAmt[month] += bucket.ActualAmt[month];
                }
            }
            return total;
        }

        static Bucket Take(Dictionary<string, Bucket> map, string code, string name, string accountCode, string accountName, DateTime? contractStart, DateTime? contractEnd, int contractStatus)
        {
            string account = (accountCode ?? string.Empty).Trim();
            string key = account.Length == 0 ? code : code + "\u001f" + account;
            if (!map.TryGetValue(key, out Bucket bucket))
            {
                bucket = new Bucket(code, (name ?? string.Empty).Trim());
                bucket.AccountCode = account;
                bucket.AccountName = (accountName ?? string.Empty).Trim();
                bucket.ContractStart = contractStart;
                bucket.ContractEnd = contractEnd;
                bucket.ContractStatus = contractStatus;
                map[key] = bucket;
            }
            else
            {
                if (bucket.Name.Length == 0 && !string.IsNullOrWhiteSpace(name))
                    bucket.Name = name.Trim();
                if (bucket.AccountName.Length == 0 && !string.IsNullOrWhiteSpace(accountName))
                    bucket.AccountName = accountName.Trim();
                if (bucket.ContractStart == null && contractStart != null)
                    bucket.ContractStart = contractStart;
                if (bucket.ContractEnd == null && contractEnd != null)
                    bucket.ContractEnd = contractEnd;
                if (bucket.ContractStatus <= AccountReportStatus.All && contractStatus > AccountReportStatus.All)
                    bucket.ContractStatus = contractStatus;
            }
            return bucket;
        }

        static int StatusOf(DataRow row)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains("ContractStatus") || row.IsNull("ContractStatus"))
                return AccountReportStatus.All;
            return BudgetDb.Int(row["ContractStatus"]);
        }

        static DateTime? DateOf(DataRow row, string column)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return null;
            if (row[column] is DateTime date)
                return date;
            DateTime parsed;
            return DateTime.TryParse(Convert.ToString(row[column]), CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed)
                ? parsed
                : (DateTime?)null;
        }

        static string DateText(DateTime? value)
        {
            return value.HasValue ? value.Value.ToString("dd.MM.yyyy", Tr) : "";
        }

        static List<Measure> Measures(Options options)
        {
            List<Measure> list = new List<Measure>();
            if (options.ShowTutar)
                list.Add(new Measure("Tutar", "Money"));
            if (options.ShowTonaj)
                list.Add(new Measure("Yıkama KG", "Qty"));
            if (options.ShowFiyat)
                list.Add(new Measure("Fiyat", "Price"));
            return list;
        }

        sealed class Bucket
        {
            public readonly string Code;
            public string Name;
            public string AccountCode;
            public string AccountName;
            public DateTime? ContractStart;
            public DateTime? ContractEnd;
            public int ContractStatus;
            public string ReportStatus;
            public readonly decimal[] BudgetQty = new decimal[13];
            public readonly decimal[] ActualQty = new decimal[13];
            public readonly decimal[] BudgetAmt = new decimal[13];
            public readonly decimal[] ActualAmt = new decimal[13];

            public Bucket(string code, string name)
            {
                Code = code ?? "";
                Name = name ?? "";
            }
        }

        sealed class Measure
        {
            public readonly string Name;
            public readonly string Format;
            public Measure(string name, string format)
            {
                Name = name;
                Format = format;
            }
        }
    }
}
