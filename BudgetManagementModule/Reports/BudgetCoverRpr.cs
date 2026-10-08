using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BudgetManagementModule.Services;
using Prism.Ioc;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Data.MetaData;

namespace BudgetManagementModule.Reports
{
    /// <summary>
    /// Bütçe kapak: yılın gelir, gider, tonaj, kur ve kg başı özeti. Her bütçe satırının altında aynı kalemin fiili satırı durur.
    /// Hesap <see cref="BudgetCoverService"/> içindedir; Bütçe Rapor Kitabı formu da aynı hesabı kullanır.
    /// </summary>
    public class BudgetCoverRpr : BudgetReportBase
    {
        public const string ReportName = "BudgetCoverRpr";
        const string ActualOption = "OptionsGroup2";

        public BudgetCoverRpr(IContainerExtension container) : base(container, ReportName, "Bütçe Kapak")
        {
        }

        bool ShowActual => ReadInt(ActualOption, 0) == 0;

        protected override void LoadExtraOptions()
        {
            RepOps actual = AddOptionGroup(ActualOption, Caption("Görünüm"), false, EditorType.ComboBox);
            actual.AddItem(0, "Bütçe ve fiili");
            actual.AddItem(1, "Yalnız bütçe");
            actual.SelItem(0);
        }

        protected override string BuildSql()
        {
            List<CoverLine> budget = BudgetCoverService.Budget(ActiveCompanyId, Year);
            List<CoverLine> actual = ShowActual ? BudgetCoverService.Actual(ActiveCompanyId, Year) : null;
            Dictionary<string, CoverLine> actualByCode = actual?.ToDictionary(r => r.Code, StringComparer.OrdinalIgnoreCase);

            List<string> values = new List<string>();
            int order = 0;
            foreach (CoverLine row in budget)
            {
                bool header = row.Kind == CoverKinds.Header;
                values.Add(RowValues(++order, row, header ? string.Empty : Caption("Bütçe")));
                if (actualByCode != null && !header && actualByCode.TryGetValue(row.Code, out CoverLine reel))
                    values.Add(RowValues(++order, new CoverLine { Code = row.Code + ":R", Label = Caption("Fiili"), Kind = row.Kind, Months = reel.Months, Total = reel.Total }, Caption("Fiili")));
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("CREATE TABLE " + ResultTable + " (SortKey INT, LineCode NVARCHAR(30), Label NVARCHAR(200), Source NVARCHAR(20), " + MonthDdl("M", "DECIMAL(28,4)") + ", Total DECIMAL(28,4));");
            if (values.Count > 0)
                sb.AppendLine(InsertValues("SortKey, LineCode, Label, Source, " + MonthList("M") + ", Total", values));
            return sb.ToString();
        }

        static string RowValues(int order, CoverLine row, string source)
        {
            bool header = row.Kind == CoverKinds.Header;
            StringBuilder sb = new StringBuilder();
            sb.Append("(").Append(order).Append(", ").Append(Text(row.Code)).Append(", ").Append(Text(row.Label)).Append(", ").Append(Text(source));
            for (int m = 1; m <= 12; m++)
                sb.Append(", ").Append(header ? "NULL" : Lit(decimal.Round(row.Months[m], 4, MidpointRounding.AwayFromZero)));
            sb.Append(", ").Append(header ? "NULL" : Lit(decimal.Round(row.Total, 4, MidpointRounding.AwayFromZero))).Append(")");
            return sb.ToString();
        }

        protected override void AddColumns(Statement statement)
        {
            AddText(statement, "Label", "Kalem");
            AddText(statement, "Source", "Tür");
            AddText(statement, "LineCode", "Satır Kodu", false);
            AddMonths(statement, "M", null);
            AddNumber(statement, "Total", "Toplam");
        }
    }
}
