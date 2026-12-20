using BudgetManagementModule.Common;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.PresentationModels;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        bool _applyingReportCards;

        void OfferReportCard(int rowHandle)
        {
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.GetRow(rowHandle) as DataRowView;
            DataRow row = item == null ? null : item.Row;
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                return;
            if (!string.Equals(Cell(row, "Marker"), "MASRAFYERİ", StringComparison.OrdinalIgnoreCase))
                return;
            string reportCode = Cell(row, "BudgetField");
            if (reportCode.Length == 0 || !CoverTitleCodes().Contains(reportCode))
                return;
            string costCode = Cell(row, "Code");
            long reportId = CoverTitleId(reportCode);
            if (costCode.Length == 0 || reportId <= 0)
                return;
            List<long> emptyCards = EmptyCostCenters(costCode);
            if (emptyCards.Count == 0)
                return;
            string title = CoverTitleText(reportCode);
            string shown = title.Length == 0 ? reportCode : reportCode + " — " + title;
            string question = SLanguage.GetString("Masraf yeri kartında Bütçe Rapor Kartı boş. Seçilen Kapak Rapor Satırı masraf yeri kartına yazılsın mı?")
                + "\n" + Cell(row, "Name") + "  →  " + shown;
            if (SysMng.ActWndMng.ShowMsgYesNo(question, ConstantStr.Warning) != Sentez.Common.InformationMessages.MessageBoxResult.Yes)
                return;
            foreach (long id in emptyCards)
            {
                string error = BudgetDb.Execute(@"
UPDATE Erp_CostCenter
SET BudgetReportId = @Report
WHERE RecId = @Id AND CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(BudgetReportId, 0) = 0",
                    BudgetDb.Args("Report", reportId, "Id", id, "C", TitleCompanyId()));
                if (!string.IsNullOrEmpty(error))
                {
                    SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                    return;
                }
            }
        }

        List<long> EmptyCostCenters(string costCode)
        {
            List<long> ids = new List<long>();
            int companyId = TitleCompanyId();
            if (companyId <= 0 || string.IsNullOrWhiteSpace(costCode))
                return ids;
            DataTable cards;
            try
            {
                cards = BudgetDb.Query("EmptyCostCenterReport", @"
SELECT RecId, LTRIM(RTRIM(ISNULL(CostCenterCode, N''))) AS Code
FROM Erp_CostCenter WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(BudgetReportId, 0) = 0",
                    BudgetDb.Args("C", companyId));
            }
            catch
            {
                return ids;
            }
            string bare = BareCode(costCode);
            foreach (DataRow card in cards.Rows)
            {
                string code = Cell(card, "Code");
                if (!string.Equals(code, costCode, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(BareCode(code), bare, StringComparison.OrdinalIgnoreCase))
                    continue;
                long id;
                if (long.TryParse(Cell(card, "RecId"), out id) && id > 0)
                    ids.Add(id);
            }
            return ids;
        }

        static string BareCode(string code)
        {
            string bare = (code ?? "").Trim().TrimStart('0');
            return bare.Length == 0 ? "0" : bare;
        }

        void ApplyCostCenterReportCards()
        {
            if (_coverFields == null)
                return;
            int companyId = TitleCompanyId();
            if (companyId <= 0)
                return;
            _applyingReportCards = true;
            try
            {
                ApplyCostCenterReportCardsCore(companyId);
            }
            finally
            {
                _applyingReportCards = false;
            }
        }

        void ApplyCostCenterReportCardsCore(int companyId)
        {
            DataTable cards;
            try
            {
                cards = BudgetDb.Query("CostCenterReportCard", @"
SELECT LTRIM(RTRIM(ISNULL(c.CostCenterCode, N''))) AS Code,
       LTRIM(RTRIM(ISNULL(g.BudgetGroupCode, N''))) AS ReportCode
FROM Erp_CostCenter c WITH (NOLOCK)
INNER JOIN Erp_BudgetMainGroup g WITH (NOLOCK)
    ON g.RecId = c.BudgetReportId AND ISNULL(g.IsDeleted, 0) = 0
WHERE c.CompanyId = @C AND ISNULL(c.IsDeleted, 0) = 0
  AND ISNULL(c.BudgetReportId, 0) <> 0",
                    BudgetDb.Args("C", companyId));
            }
            catch
            {
                return;
            }
            Dictionary<string, string> byCode = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow card in cards.Rows)
            {
                string code = Cell(card, "Code");
                string report = Cell(card, "ReportCode");
                if (code.Length == 0 || report.Length == 0)
                    continue;
                byCode[code] = report;
                string bare = code.TrimStart('0');
                if (bare.Length == 0)
                    bare = "0";
                if (!byCode.ContainsKey(bare))
                    byCode[bare] = report;
            }
            HashSet<string> titles = CoverTitleCodes();
            foreach (DataRow row in CurrentRows(_coverFields))
            {
                if (!string.Equals(Cell(row, "Marker"), "MASRAFYERİ", StringComparison.OrdinalIgnoreCase))
                    continue;
                string current = Cell(row, "BudgetField");
                if (current.Length > 0 && titles.Contains(current))
                    continue;
                string code = Cell(row, "Code");
                string report;
                if (!byCode.TryGetValue(code, out report))
                {
                    string bare = code.TrimStart('0');
                    if (bare.Length == 0)
                        bare = "0";
                    if (!byCode.TryGetValue(bare, out report))
                        continue;
                }
                if (titles.Count > 0 && !titles.Contains(report))
                    continue;
                if (!string.Equals(current, report, StringComparison.OrdinalIgnoreCase))
                    row["BudgetField"] = report;
            }
        }
    }
}
