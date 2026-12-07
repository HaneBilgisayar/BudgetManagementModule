using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Bütçe kapak: kitap ile aynı şablon motoru (Erp_BudgetCoverLine / KAPAK). Rapor Seçenekleri: Yıl, Fiili, Dönem, aylar, Yerleşim, satır filtreleri.
    /// </summary>
    public class BudgetCoverRpr : BudgetReportBase
    {
        public const string ReportName = "BudgetCoverRpr";
        const string ActualOption = "OptionsGroup2";

        public BudgetCoverRpr(IContainerExtension container) : this(container, ReportName, "Bütçe Rapor Kapak")
        {
        }

        protected BudgetCoverRpr(IContainerExtension container, string name, string title) : base(container, name, title)
        {
        }

        protected virtual List<CoverLine> ReadBudget(int companyId, int year, bool[] months, bool seasonal)
        {
            return BudgetCoverService.Budget(companyId, year, months, seasonal);
        }

        protected virtual List<CoverLine> ReadActual(int companyId, int year, bool[] months, bool seasonal)
        {
            return BudgetCoverService.Actual(companyId, year, months, seasonal);
        }

        bool ShowActual => ReadInt(ActualOption, 0) == 0;

        protected override void LoadExtraOptions()
        {
            RepOps actual = AddOptionGroup(ActualOption, Caption("Veri Değerleri"), false, EditorType.ComboBox);
            actual.AddItem(0, Caption("Fiili - Bütçe"));
            actual.AddItem(1, Caption("Bütçe Değerler"));
            actual.SelItem(0);
            LoadWorkbookOptions(WorkbookFeatures.Layout | WorkbookFeatures.RowFilters);
        }

        public override void LoadReportSubInformation()
        {
            base.LoadReportSubInformation();
            AppendWorkbookSubInformation(true);
            AddReportSubInformation(Caption("Veri Değerleri") + " :", Caption(ShowActual ? "Fiili - Bütçe" : "Bütçe Değerler"));
        }

        protected override bool UsesActual => ShowActual;

        protected override string BuildSql()
        {
            if (ReportNoMonthSelected || ActualBlocked)
            {
                StringBuilder empty = new StringBuilder();
                empty.AppendLine("CREATE TABLE " + ResultTable + " (SortKey INT, LineCode NVARCHAR(30), Label NVARCHAR(200), Source NVARCHAR(20), Total DECIMAL(28,4));");
                return empty.ToString();
            }

            bool seasonal = ReportSpan == WorkbookSpan.Seasonal;
            bool[] use = ReportTotalMonths;
            List<int> columns = ReportColumnMonths.ToList();
            List<CoverLine> budget = ReadBudget(ActiveCompanyId, Year, use, seasonal);
            Dictionary<string, CoverLine> actualByCode = null;
            if (ShowActual)
            {
                actualByCode = ReadActual(ActiveCompanyId, Year, use, seasonal).ToDictionary(r => r.Code, StringComparer.OrdinalIgnoreCase);
                BudgetCoverService.MergeActualOnlyDetails(budget, actualByCode);
            }

            List<string> values = new List<string>();
            int order = 0;
            bool beside = ReportBeside && ShowActual;
            foreach (CoverLine row in budget)
            {
                bool header = row.Kind == CoverKinds.Header;
                CoverLine reel = null;
                actualByCode?.TryGetValue(row.Code, out reel);
                decimal actualTotal = reel?.Total ?? 0m;
                if (!header && row.Kind == CoverKinds.Detail && !ReportKeep(row.Total, ShowActual ? actualTotal : row.Total))
                    continue;

                if (beside)
                {
                    values.Add(BesideRow(++order, row, reel, columns, header));
                    continue;
                }

                values.Add(StackedRow(++order, row, Caption("Bütçe"), columns, header, ReportSpan == WorkbookSpan.Yearly));
                if (ShowActual && !header && reel != null)
                    values.Add(StackedRow(++order, new CoverLine { Code = row.Code + ":R", Label = Caption("Fiili"), Kind = row.Kind, Months = reel.Months, Total = reel.Total }, Caption("Fiili"), columns, false, ReportSpan == WorkbookSpan.Yearly));
            }

            StringBuilder sb = new StringBuilder();
            if (beside)
            {
                sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey INT, LineCode NVARCHAR(30), Label NVARCHAR(200), Source NVARCHAR(20),");
                foreach (int m in columns)
                {
                    string mm = m.ToString("00", CultureInfo.InvariantCulture);
                    sb.AppendLine("  B" + mm + " DECIMAL(28,4), A" + mm + " DECIMAL(28,4), D" + mm + " DECIMAL(28,4), S" + mm + " DECIMAL(28,8),");
                }
                sb.AppendLine("  BudgetTotal DECIMAL(28,4), ActualTotal DECIMAL(28,4), DiffTotal DECIMAL(28,4), DiffRate DECIMAL(28,8));");
                if (values.Count > 0)
                    sb.AppendLine(InsertValues(BesideColumns(columns), values));
            }
            else
            {
                sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey INT, LineCode NVARCHAR(30), Label NVARCHAR(200), Source NVARCHAR(20), " + MonthDdl("M", "DECIMAL(28,4)") + ", Total DECIMAL(28,4));");
                if (values.Count > 0)
                    sb.AppendLine(InsertValues("SortKey, LineCode, Label, Source, " + MonthList("M") + ", Total", values));
            }
            return sb.ToString();
        }

        static string BesideColumns(List<int> months)
        {
            StringBuilder sb = new StringBuilder("SortKey, LineCode, Label, Source");
            foreach (int m in months)
            {
                string mm = m.ToString("00", CultureInfo.InvariantCulture);
                sb.Append(", B").Append(mm).Append(", A").Append(mm).Append(", D").Append(mm).Append(", S").Append(mm);
            }
            sb.Append(", BudgetTotal, ActualTotal, DiffTotal, DiffRate");
            return sb.ToString();
        }

        static string BesideRow(int order, CoverLine budget, CoverLine actual, List<int> months, bool header)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("(").Append(order).Append(", ").Append(Text(budget.Code)).Append(", ").Append(Text(budget.Label)).Append(", ").Append(Text(string.Empty));
            foreach (int m in months)
            {
                decimal b = header ? 0m : budget.Months[m];
                decimal a = header || actual == null ? 0m : actual.Months[m];
                sb.Append(", ").Append(header ? "NULL" : Lit(Round(b)));
                sb.Append(", ").Append(header || actual == null ? "NULL" : Lit(Round(a)));
                sb.Append(", ").Append(header || actual == null ? "NULL" : Lit(Round(a - b)));
                sb.Append(", ").Append(header || actual == null || b == 0m ? "NULL" : Lit((a - b) / b));
            }
            decimal bt = header ? 0m : budget.Total;
            decimal at = header || actual == null ? 0m : actual.Total;
            sb.Append(", ").Append(header ? "NULL" : Lit(Round(bt)));
            sb.Append(", ").Append(header || actual == null ? "NULL" : Lit(Round(at)));
            sb.Append(", ").Append(header || actual == null ? "NULL" : Lit(Round(at - bt)));
            sb.Append(", ").Append(header || actual == null || bt == 0m ? "NULL" : Lit((at - bt) / bt));
            sb.Append(")");
            return sb.ToString();
        }

        static string StackedRow(int order, CoverLine row, string source, List<int> months, bool header, bool yearly)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("(").Append(order).Append(", ").Append(Text(row.Code)).Append(", ").Append(Text(row.Label)).Append(", ").Append(Text(source));
            for (int m = 1; m <= 12; m++)
            {
                if (yearly || (months.Count > 0 && !months.Contains(m)))
                {
                    sb.Append(", NULL");
                    continue;
                }
                sb.Append(", ").Append(header ? "NULL" : Lit(Round(row.Months[m])));
            }
            sb.Append(", ").Append(header ? "NULL" : Lit(Round(row.Total))).Append(")");
            return sb.ToString();
        }

        static decimal Round(decimal value)
        {
            return decimal.Round(value, 4, MidpointRounding.AwayFromZero);
        }

        protected override void AddColumns(Statement statement)
        {
            AddNumber(statement, "SortKey", "Sıra", true, FieldUsage.Integer);
            AddText(statement, "Label", "Kalem");
            AddText(statement, "Source", "Tür");
            AddText(statement, "LineCode", "Satır Kodu", false);
            if (ReportBeside && ShowActual)
            {
                foreach (int m in ReportColumnMonths)
                {
                    string name = Caption(BudgetManagementConsts.MonthName(m));
                    string mm = m.ToString("00", CultureInfo.InvariantCulture);
                    AddNumber(statement, "B" + mm, name + " " + Caption("Bütçe"));
                    AddNumber(statement, "A" + mm, name + " " + Caption("Fiili Giderleri"));
                    AddNumber(statement, "D" + mm, name + " " + Caption("Fark"));
                    AddNumber(statement, "S" + mm, name + " " + Caption("Sapma"));
                }
                AddNumber(statement, "BudgetTotal", "Toplam Bütçe");
                AddNumber(statement, "ActualTotal", "Toplam Fiili Giderleri");
                AddNumber(statement, "DiffTotal", "Fark");
                AddNumber(statement, "DiffRate", "Sapma");
                return;
            }
            if (ReportSpan == WorkbookSpan.Yearly)
                AddNumber(statement, "Total", "Toplam");
            else
            {
                foreach (int m in ReportColumnMonths)
                    statement.AddCol(Col("M", m), Alias, Caption(BudgetManagementConsts.MonthName(m)), 0, SqlAggregationFunction.None, true, false, FieldUsage.Amount);
                AddNumber(statement, "Total", "Toplam");
            }
        }
    }

    public class BudgetCoverIcmalRpr : BudgetCoverRpr
    {
        public new const string ReportName = "BudgetCoverIcmalRpr";

        public BudgetCoverIcmalRpr(IContainerExtension container)
            : base(container, ReportName, "Bütçe Rapor Kapak İcmal")
        {
        }

        protected override List<CoverLine> ReadBudget(int companyId, int year, bool[] months, bool seasonal)
        {
            return BudgetCoverService.IcmalBudget(companyId, year, months, seasonal);
        }

        protected override List<CoverLine> ReadActual(int companyId, int year, bool[] months, bool seasonal)
        {
            return BudgetCoverService.IcmalActual(companyId, year, months, seasonal);
        }
    }
}
