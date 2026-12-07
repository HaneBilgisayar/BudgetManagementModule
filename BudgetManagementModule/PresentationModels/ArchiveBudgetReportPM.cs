using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using Prism.Ioc;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Sentez.BudgetManagementModule;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Bütçe raporu satır düzeni. Güncel fiili ile seçilen kapanışın fiili satırları yan yanadır.
    /// Kapanmış bütçe kopyası okunmaz. Kapanış, Erp_BudgetActualCloseItem üzerinden gelir.
    /// </summary>
    public class ArchiveBudgetReportPM : BudgetReportRunPM
    {
        bool _closedReady;
        bool _receiptHook;
        string _extra = "";
        string _closeSignature = "";

        public ArchiveBudgetReportPM(IContainerExtension container) : base(container, EstimatedBudgetService.Code)
        {
        }

        protected override string PolicyCode => "arsivbutce";

        protected override int DefaultValueMode => 1;

        protected override bool RequiresLiveActual => false;

        protected override bool ClosedSideReady => _closedReady;

        protected override string BudgetWord => "Güncel Fiili";

        protected override string ActualWord => "Kapanmış Fiili";

        public override bool ShowLiveActualStamp => false;

        protected override string ExtraStatus => _extra;

        protected override string BannerHeading => "ARŞİV BÜTÇE RAPORU";

        protected override string GridTableName => "ArchiveBudgetReportMonth";

        protected override string GridLayoutVersion => "ArchiveBudget1";

        protected override bool PaintColumnHeaders => false;

        public override void Init()
        {
            base.Init();
            PmTitle = SLanguage.GetString("Arşiv Bütçe Raporu");
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            if (_receiptHook)
                return;
            LiveGridControl grid = FCtrl<LiveGridControl>("gridBudgetReportRun");
            if (grid == null)
                return;
            _receiptHook = true;
            grid.MouseDoubleClick += OpenGroupReceipts;
        }

        void OpenGroupReceipts(object sender, MouseButtonEventArgs e)
        {
            ArchiveReceiptDrill.Open(CurrentGridRow("gridBudgetReportRun"), ReadCloseId(), Warn, Info, (short)BudgetManagementModuleSecurityItems.ArchiveBudgetReport);
        }

        protected override void CustomizePolicy()
        {
            _policy.UseArchiveValuePair();
            RefreshCloseChoices();
        }

        protected override void OnYearChanged()
        {
            _closeSignature = "";
            RefreshCloseChoices();
            base.OnYearChanged();
        }

        protected override BudgetReportRunResult CustomReport(bool includeActual)
        {
            BudgetReportRunResult result = new BudgetReportRunResult();
            _closedReady = false;
            _extra = "";
            try
            {
                RefreshCloseChoices();
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                return result;
            }
            long closeId = ReadCloseId();
            PeriodCloseStore.ClosedBudget closed;
            try
            {
                closed = PeriodCloseStore.LoadBudgetReport(BudgetDb.CompanyId, closeId);
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                return result;
            }
            if (!string.IsNullOrEmpty(closed.Error))
            {
                result.Error = closed.Error;
                return result;
            }
            try
            {
                result.Rows.AddRange(BudgetDetailEngine.ReportRows(BudgetDb.CompanyId, Year, true, null));
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                return result;
            }
            MoveActualToFirst(result.Rows);
            if (closeId <= 0 || closed.Version <= 0)
            {
                _extra = SLanguage.GetString("Bu yıl için kapanış yok. Yalnız güncel fiili görünür.");
                return result;
            }
            List<BudgetReportResultRow> closedRows;
            try
            {
                closedRows = BudgetDetailEngine.CloseActualRows(BudgetDb.CompanyId, Year, closeId);
            }
            catch (Exception ex)
            {
                result.Error = ex.Message;
                return result;
            }
            ApplyClosedActual(result.Rows, closedRows);
            _closedReady = true;
            _extra = string.Format(CultureInfo.InvariantCulture, SLanguage.GetString("{0}. Fark, kapanmış fiili eksi güncel fiilidir. Kapanmış taraf 1. aydan {1}. aya kadardır."), CloseCaption(closed), closed.Month);
            return result;
        }

        static void MoveActualToFirst(IList<BudgetReportResultRow> rows)
        {
            foreach (BudgetReportResultRow row in rows)
            {
                if (row == null)
                    continue;
                for (int month = 1; month <= 12; month++)
                {
                    row.Months[month] = row.ActualMonths[month];
                    row.ActualMonths[month] = 0m;
                }
                row.YearValue = row.ActualYear;
                row.ActualYear = 0m;
            }
        }

        static void ApplyClosedActual(List<BudgetReportResultRow> live, IList<BudgetReportResultRow> closed)
        {
            Dictionary<string, BudgetReportResultRow> map = new Dictionary<string, BudgetReportResultRow>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportResultRow row in closed)
            {
                if (row == null || string.IsNullOrEmpty(row.LineCode) || map.ContainsKey(row.LineCode))
                    continue;
                map[row.LineCode] = row;
            }
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BudgetReportResultRow row in live)
            {
                if (row == null || string.IsNullOrEmpty(row.LineCode))
                    continue;
                seen.Add(row.LineCode);
                if (!map.TryGetValue(row.LineCode, out BudgetReportResultRow source))
                    continue;
                CopyActual(source, row);
            }
            int sira = live.Count;
            foreach (BudgetReportResultRow source in closed)
            {
                if (source == null || string.IsNullOrEmpty(source.LineCode) || seen.Contains(source.LineCode))
                    continue;
                seen.Add(source.LineCode);
                BudgetReportResultRow row = new BudgetReportResultRow
                {
                    LineCode = source.LineCode,
                    Label = source.Label,
                    Account = source.Account,
                    CostCenter = source.CostCenter,
                    MainGroupCode = source.MainGroupCode,
                    MainGroupName = source.MainGroupName,
                    Section = source.Section,
                    IncludeInTotal = source.IncludeInTotal,
                    ValueKind = source.ValueKind,
                    YearRule = source.YearRule,
                    Formula = source.Formula,
                    LineKind = source.LineKind,
                    ExpandMode = source.ExpandMode,
                    Tone = source.Tone,
                    Sira = ++sira
                };
                CopyActual(source, row);
                live.Add(row);
            }
        }

        static void CopyActual(BudgetReportResultRow source, BudgetReportResultRow target)
        {
            for (int month = 1; month <= 12; month++)
                target.ActualMonths[month] = source.ActualMonths[month];
            target.ActualYear = source.ActualYear;
        }

        void RefreshCloseChoices()
        {
            if (_policy == null)
                return;
            DataTable table = PeriodCloseStore.Headers(BudgetDb.CompanyId, Year);
            var periods = new List<KeyValuePair<long, string>>();
            var signature = new System.Text.StringBuilder();
            foreach (DataRow row in table.Rows)
            {
                long id = Convert.ToInt64(row["RecId"]);
                if (id <= 0)
                    continue;
                periods.Add(new KeyValuePair<long, string>(id, ChoiceLabel(row)));
                if (signature.Length > 0)
                    signature.Append('|');
                signature.Append(id.ToString(CultureInfo.InvariantCulture));
            }
            string next = signature.Length == 0 ? "empty" : signature.ToString();
            if (next == _closeSignature && _policy.FindOption(BudgetReportRunPolicy.ClosePeriodOption) != null)
                return;
            _closeSignature = next;
            long keep = ReadCloseId();
            RunQuiet(() => _policy.FillClosePeriods(periods, keep));
        }

        long ReadCloseId()
        {
            if (_policy == null)
                return 0;
            string raw = _policy.ReadString(BudgetReportRunPolicy.ClosePeriodOption, "0");
            return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) ? id : 0;
        }

        static string ChoiceLabel(DataRow row)
        {
            int month = BudgetDb.Int(row["FiscalMonth"]);
            int version = BudgetDb.Int(row["VersionNo"]);
            string state = BudgetDb.Str(row["CurrentName"]);
            string note = BudgetDb.Str(row["Note"]);
            string when = row["ArchiveTime"] == DBNull.Value
                ? ""
                : Convert.ToDateTime(row["ArchiveTime"]).ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("tr-TR"));
            string label = string.Format(CultureInfo.InvariantCulture, SLanguage.GetString("{0}. ay, sürüm {1}"), month, version);
            if (state.Length > 0)
                label += ", " + state;
            if (when.Length > 0)
                label += ", " + when;
            if (note.Length > 0)
                label += ", " + note;
            return label;
        }

        static string CloseCaption(PeriodCloseStore.ClosedBudget closed)
        {
            string when = closed.ArchiveTime.HasValue
                ? closed.ArchiveTime.Value.ToString("dd.MM.yyyy HH:mm", CultureInfo.GetCultureInfo("tr-TR"))
                : "";
            string label = string.Format(CultureInfo.InvariantCulture, SLanguage.GetString("{0}. ay, sürüm {1}"), closed.Month, closed.Version);
            if (when.Length > 0)
                label += ", " + when;
            if (!string.IsNullOrEmpty(closed.Note))
                label += ", " + closed.Note;
            return label;
        }
    }
}
