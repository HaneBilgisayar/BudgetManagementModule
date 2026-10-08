using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Reports;
using Sentez.Localization;

namespace BudgetManagementModule.Services
{
    public enum WorkbookSpan
    {
        Yearly = 0,
        Monthly = 1,
        Seasonal = 2
    }

    public enum WorkbookLayout
    {
        Beside = 0,
        Below = 1
    }

    public static class WorkbookKinds
    {
        public const string Reel = "Reel";
    }

    public sealed class WorkbookOptions
    {
        public int CompanyId;
        public int Year;
        public WorkbookSpan Span;
        public bool[] Months = BudgetCoverService.AllMonths();
        public WorkbookLayout Layout;
        public bool HideZeroBudget;
        public bool HideZeroActual;
        public bool HideIdle;

        /// <summary>Toplamlara giren aylar: Yıllık ve Aylık'ta 12 ay, Dönemsel'de seçilenler.</summary>
        public bool[] UsedMonths => Span == WorkbookSpan.Seasonal ? Months : BudgetCoverService.AllMonths();

        /// <summary>Ekranda kolonu görünen aylar: Yıllık'ta yok, yalnız toplamlar.</summary>
        public IEnumerable<int> ColumnMonths => Span == WorkbookSpan.Yearly ? Enumerable.Empty<int>() : Enumerable.Range(1, 12).Where(m => UsedMonths[m]);
    }

    public sealed class WorkbookSheet
    {
        public WorkbookSheet(string key, string title, BudgetVarianceDimension dimension = BudgetVarianceDimension.Group, bool income = false)
        {
            Key = key;
            Title = SLanguage.GetString(title);
            Dimension = dimension;
            Income = income;
        }

        public string Key { get; }
        public string Title { get; }
        public BudgetVarianceDimension Dimension { get; }
        public bool Income { get; }
        public bool IsCover => Key == BudgetWorkbookBuilder.CoverKey;

        public override string ToString()
        {
            return Title;
        }
    }

    public sealed class WorkbookColumn
    {
        public string Field;
        public string Caption;
        public bool IsNumber;
        public bool IsPercent;
        public double Width;
    }

    public sealed class WorkbookResult
    {
        public WorkbookSheet Sheet;
        public DataTable Table;
        public List<WorkbookColumn> Columns = new List<WorkbookColumn>();
    }

    /// <summary>
    /// Bütçe Rapor Kitabı sayfalarını Excel sayfası düzeninde tabloya çevirir.
    /// Kind kolonu satır rengini, Format kolonu sayı biçimini belirler. Filtreler yalnız detay satırlarını gizler; toplamlar tüm satırlardan hesaplanır.
    /// </summary>
    public static class BudgetWorkbookBuilder
    {
        public const string CoverKey = "cover";
        public const string KindColumn = "Kind";
        public const string FormatColumn = "Format";

        const string Money = "N2";
        const string Quantity = "N0";
        const string Rate = "N4";

        public static readonly IReadOnlyList<WorkbookSheet> Sheets = new List<WorkbookSheet>
        {
            new WorkbookSheet(CoverKey, "Bütçe Kapak"),
            new WorkbookSheet("group", "Bütçe Raporu Grup", BudgetVarianceDimension.Group),
            new WorkbookSheet("costcenter", "Bütçe Raporu Masraf Yeri", BudgetVarianceDimension.CostCenter),
            new WorkbookSheet("project", "Bütçe Raporu Proje", BudgetVarianceDimension.Project),
            new WorkbookSheet("account", "Bütçe Raporu Gider (Hesap)", BudgetVarianceDimension.Account),
            new WorkbookSheet("income", "Muhasebe Gelir Bütçesi Raporu", BudgetVarianceDimension.Account, true)
        };

        static string T(string text)
        {
            return SLanguage.GetString(text);
        }

        static string Mm(int month)
        {
            return month.ToString("00", CultureInfo.InvariantCulture);
        }

        public static WorkbookResult Build(WorkbookSheet sheet, WorkbookOptions options)
        {
            WorkbookResult result = new WorkbookResult { Sheet = sheet };
            result.Table = new DataTable(sheet.Key);
            result.Table.Columns.Add(KindColumn, typeof(string));
            result.Table.Columns.Add(FormatColumn, typeof(string));

            if (sheet.IsCover)
                BuildCover(result, options);
            else
                BuildVariance(result, sheet, options);
            return result;
        }

        #region Kolonlar

        static void AddText(WorkbookResult result, string field, string caption, double width)
        {
            result.Table.Columns.Add(field, typeof(string));
            result.Columns.Add(new WorkbookColumn { Field = field, Caption = T(caption), Width = width });
        }

        static void AddNumber(WorkbookResult result, string field, string caption, bool percent = false)
        {
            result.Table.Columns.Add(field, typeof(decimal));
            result.Columns.Add(new WorkbookColumn { Field = field, Caption = caption, IsNumber = true, IsPercent = percent, Width = percent ? 70 : 95 });
        }

        static void AddValueColumns(WorkbookResult result, WorkbookOptions options)
        {
            if (options.Layout == WorkbookLayout.Beside)
            {
                foreach (int m in options.ColumnMonths)
                {
                    string month = T(BudgetManagementConsts.MonthName(m));
                    AddNumber(result, "B" + Mm(m), month + " " + T("Bütçe"));
                    AddNumber(result, "A" + Mm(m), month + " " + T("Fiili"));
                }
                AddNumber(result, "BT", T("Toplam Bütçe"));
                AddNumber(result, "AT", T("Toplam Fiili"));
                AddNumber(result, "DT", T("Fark"));
                AddNumber(result, "DR", T("Fark %"), true);
            }
            else
            {
                AddText(result, "Source", "Tür", 60);
                foreach (int m in options.ColumnMonths)
                    AddNumber(result, "M" + Mm(m), T(BudgetManagementConsts.MonthName(m)));
                AddNumber(result, "T", T("Toplam"));
            }
        }

        #endregion

        #region Satırlar

        static decimal Sum(decimal[] months, bool[] use)
        {
            decimal total = 0m;
            for (int m = 1; m <= 12; m++)
                if (use[m])
                    total += months[m];
            return total;
        }

        static bool Hidden(decimal budgetTotal, decimal actualTotal, WorkbookOptions options)
        {
            if (options.HideZeroBudget && budgetTotal == 0m)
                return true;
            if (options.HideZeroActual && actualTotal == 0m)
                return true;
            return options.HideIdle && budgetTotal == 0m && actualTotal == 0m;
        }

        /// <summary>Bütçe ve fiili değerlerini seçili gösterime göre bir (Yanında) veya iki (Alt satır) satır olarak ekler.</summary>
        static void AddValueRows(WorkbookResult result, WorkbookOptions options, string kind, string format, Action<DataRow> fillLabels,
            decimal[] budget, decimal budgetTotal, decimal[] actual, decimal actualTotal)
        {
            DataTable table = result.Table;
            if (options.Layout == WorkbookLayout.Beside)
            {
                DataRow row = table.NewRow();
                row[KindColumn] = kind;
                row[FormatColumn] = format;
                fillLabels(row);
                foreach (int m in options.ColumnMonths)
                {
                    row["B" + Mm(m)] = budget[m];
                    if (actual != null)
                        row["A" + Mm(m)] = actual[m];
                }
                row["BT"] = budgetTotal;
                if (actual != null)
                {
                    row["AT"] = actualTotal;
                    row["DT"] = actualTotal - budgetTotal;
                    if (budgetTotal != 0m)
                        row["DR"] = decimal.Round((actualTotal - budgetTotal) * 100m / Math.Abs(budgetTotal), 2, MidpointRounding.AwayFromZero);
                }
                table.Rows.Add(row);
                return;
            }

            DataRow budgetRow = table.NewRow();
            budgetRow[KindColumn] = kind;
            budgetRow[FormatColumn] = format;
            fillLabels(budgetRow);
            budgetRow["Source"] = T("Bütçe");
            foreach (int m in options.ColumnMonths)
                budgetRow["M" + Mm(m)] = budget[m];
            budgetRow["T"] = budgetTotal;
            table.Rows.Add(budgetRow);

            if (actual == null)
                return;
            DataRow actualRow = table.NewRow();
            actualRow[KindColumn] = WorkbookKinds.Reel;
            actualRow[FormatColumn] = format;
            actualRow["Source"] = T("Fiili");
            foreach (int m in options.ColumnMonths)
                actualRow["M" + Mm(m)] = actual[m];
            actualRow["T"] = actualTotal;
            table.Rows.Add(actualRow);
        }

        static void AddHeaderRow(WorkbookResult result, string labelField, string label)
        {
            DataRow row = result.Table.NewRow();
            row[KindColumn] = CoverKinds.Header;
            row[FormatColumn] = Money;
            row[labelField] = label;
            result.Table.Rows.Add(row);
        }

        static string CoverFormat(CoverLine line)
        {
            if (line.Code == "TONAJ")
                return Quantity;
            if (line.Code == "KUR" || line.Code == "FX_GELIR")
                return Rate;
            return Money;
        }

        static void BuildCover(WorkbookResult result, WorkbookOptions options)
        {
            AddText(result, "Label", "Kalem", 230);
            AddValueColumns(result, options);

            bool[] use = options.UsedMonths;
            List<CoverLine> budget = BudgetCoverService.Budget(options.CompanyId, options.Year, use);
            Dictionary<string, CoverLine> actual = BudgetCoverService.Actual(options.CompanyId, options.Year, use)
                .ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);

            foreach (CoverLine line in budget)
            {
                if (line.Kind == CoverKinds.Header)
                {
                    AddHeaderRow(result, "Label", line.Label);
                    continue;
                }
                actual.TryGetValue(line.Code, out CoverLine reel);
                decimal actualTotal = reel?.Total ?? 0m;
                if (line.Kind == CoverKinds.Detail && Hidden(line.Total, actualTotal, options))
                    continue;
                AddValueRows(result, options, line.Kind, CoverFormat(line), r => r["Label"] = line.Label,
                    line.Months, line.Total, reel?.Months ?? new decimal[13], actualTotal);
            }
        }

        static void BuildVariance(WorkbookResult result, WorkbookSheet sheet, WorkbookOptions options)
        {
            AddText(result, "Code", "Kod", 110);
            AddText(result, "Label", "Ad", 230);
            AddValueColumns(result, options);

            bool[] use = options.UsedMonths;
            List<VarianceLine> lines = BudgetVarianceService.Read(sheet.Dimension, sheet.Income, options.CompanyId, options.Year);
            decimal[] budgetSum = new decimal[13];
            decimal[] actualSum = new decimal[13];

            foreach (VarianceLine line in lines)
            {
                for (int m = 1; m <= 12; m++)
                {
                    budgetSum[m] += line.Budget[m];
                    actualSum[m] += line.Actual[m];
                }
                decimal budgetTotal = Sum(line.Budget, use);
                decimal actualTotal = Sum(line.Actual, use);
                if (Hidden(budgetTotal, actualTotal, options))
                    continue;
                AddValueRows(result, options, CoverKinds.Detail, Money, r => { r["Code"] = line.Code; r["Label"] = line.Name; },
                    line.Budget, budgetTotal, line.Actual, actualTotal);
            }

            AddValueRows(result, options, CoverKinds.Total, Money, r => r["Label"] = T("TOPLAM"),
                budgetSum, Sum(budgetSum, use), actualSum, Sum(actualSum, use));
        }

        #endregion
    }
}
