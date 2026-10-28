using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>GENEL / ICMAL / KAPAK çalıştırma ekranı. ReportCode ctor veya menü pmparam ile gelir.</summary>
    public class BudgetReportRunPM : BudgetPMBase
    {
        const string GridName = "gridBudgetReportRun";

        protected string ReportCode { get; }

        DataTable _result;
        readonly List<BudgetReportResultRow> _exportRows = new List<BudgetReportResultRow>();

        public DataView ResultView { get; private set; }

        bool _showAccount = true;
        public bool ShowAccount
        {
            get { return _showAccount; }
            set
            {
                if (_showAccount == value) return;
                _showAccount = value;
                OnPropertyChanged(nameof(ShowAccount));
                if (IsGenel && ActiveViewControl != null)
                    Rebuild(false);
            }
        }

        bool _showCostCenter = true;
        public bool ShowCostCenter
        {
            get { return _showCostCenter; }
            set
            {
                if (_showCostCenter == value) return;
                _showCostCenter = value;
                OnPropertyChanged(nameof(ShowCostCenter));
                if (IsGenel && ActiveViewControl != null)
                    Rebuild(false);
            }
        }

        bool _groupByReportCard;
        public bool GroupByReportCard
        {
            get { return _groupByReportCard; }
            set
            {
                if (_groupByReportCard == value) return;
                _groupByReportCard = value;
                OnPropertyChanged(nameof(GroupByReportCard));
                if (IsGenel && ActiveViewControl != null)
                    Rebuild(false);
            }
        }

        public bool IsGenel => string.Equals(ReportCode, BudgetReportCodes.Genel, StringComparison.OrdinalIgnoreCase);

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        protected virtual bool IncludeActual => false;

        public BudgetReportRunPM(IContainerExtension container) : this(container, BudgetReportCodes.Genel) { }

        public BudgetReportRunPM(IContainerExtension container, string reportCode) : base(container)
        {
            ReportCode = string.IsNullOrWhiteSpace(reportCode) ? BudgetReportCodes.Genel : reportCode.Trim();
        }

        public override void Init()
        {
            base.Init();
            PmTitle = TitleFor(ReportCode);
            LoadHeaderDefaults();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3911, "BudgetReportRunRefreshCommand", SLanguage.GetString("Yenile"), p => Rebuild(true), null);
            CmdList.AddCmd(3912, "BudgetReportRunExcelCommand", SLanguage.GetString("Excel'e aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            Rebuild(true);
        }

        protected override void OnYearChanged()
        {
            if (ActiveViewControl != null)
                Rebuild(true);
        }

        void LoadHeaderDefaults()
        {
            if (!BudgetReportSeed.TableExists())
                return;
            DataTable t = BudgetDb.Query("Hdr", @"
SELECT TOP 1 ISNULL(ShowAccount,1) ShowAccount, ISNULL(ShowCostCenter,1) ShowCostCenter, ISNULL(GroupByReportCard,0) GroupByReportCard
FROM Erp_BudgetReport WITH (NOLOCK)
WHERE CompanyId=@C AND ReportCode=@Code AND ISNULL(IsDeleted,0)=0",
                BudgetDb.Args("C", BudgetDb.CompanyId, "Code", ReportCode));
            if (t.Rows.Count == 0)
                return;
            _showAccount = Convert.ToBoolean(t.Rows[0]["ShowAccount"]);
            _showCostCenter = Convert.ToBoolean(t.Rows[0]["ShowCostCenter"]);
            _groupByReportCard = Convert.ToBoolean(t.Rows[0]["GroupByReportCard"]);
            OnPropertyChanged(nameof(ShowAccount));
            OnPropertyChanged(nameof(ShowCostCenter));
            OnPropertyChanged(nameof(GroupByReportCard));
        }

        void Rebuild(bool reloadFacts)
        {
            BudgetReportRunResult result = BudgetReportEngine.Run(new BudgetReportRunOptions
            {
                CompanyId = BudgetDb.CompanyId,
                Year = Year,
                ReportCode = ReportCode,
                ShowAccount = IsGenel ? ShowAccount : (bool?)null,
                ShowCostCenter = IsGenel ? ShowCostCenter : (bool?)null,
                GroupByReportCard = IsGenel ? GroupByReportCard : (bool?)null,
                Reload = reloadFacts,
                IncludeActual = IncludeActual
            });

            _exportRows.Clear();
            if (!string.IsNullOrEmpty(result.Error))
            {
                StatusText = result.Error;
                _result = BudgetReportEngine.ToGridTable(null);
            }
            else
            {
                _result = BudgetReportEngine.ToGridTable(result);
                foreach (BudgetReportResultRow row in result.Rows)
                {
                    if (BudgetReportEngine.ShowsOnGrid(row, result.ShowCostCenter))
                        _exportRows.Add(row);
                }
                StatusText = _result.Rows.Count == 0
                    ? SLanguage.GetString("Gösterilecek satır yok. Rapor tanımında satır olmalı: ") + ReportCode
                    : SLanguage.GetString("Satır: ") + _result.Rows.Count + " — " + Year;
            }

            ResultView = _result.DefaultView;
            OnPropertyChanged(nameof(ResultView));
            RefreshGrid(GridName);
            DressGrid(GridName);
            ArrangeMonthColumns();
        }

        void ArrangeMonthColumns()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            if (!IncludeActual)
            {
                for (int month = 1; month <= 12; month++)
                    ShowColumn(grid, "A" + month, BudgetManagementConsts.MonthName(month) + " Fiili", false);
                ShowColumn(grid, "ActualTotal", "Toplam Fiili", false);
                return;
            }

            int index = 0;
            foreach (GridColumn column in grid.Columns)
            {
                if (IsLeading(column.FieldName))
                    index = Math.Max(index, column.VisibleIndex + 1);
            }
            for (int month = 1; month <= 12; month++)
            {
                string name = BudgetManagementConsts.MonthName(month);
                ShowColumn(grid, "M" + month, name + " Bütçe", true, index++);
                ShowColumn(grid, "A" + month, name + " Fiili", true, index++);
            }
            ShowColumn(grid, "Total", "Toplam Bütçe", true, index++);
            ShowColumn(grid, "ActualTotal", "Toplam Fiili", true, index++);
            ShowColumn(grid, "SharePct", "Oran %", true, index);
        }

        static bool IsLeading(string field)
        {
            return string.Equals(field, "Marker", StringComparison.OrdinalIgnoreCase)
                || string.Equals(field, "LineCode", StringComparison.OrdinalIgnoreCase)
                || string.Equals(field, "Label", StringComparison.OrdinalIgnoreCase)
                || string.Equals(field, "Account", StringComparison.OrdinalIgnoreCase)
                || string.Equals(field, "CostCenter", StringComparison.OrdinalIgnoreCase);
        }

        static void ShowColumn(LiveGridControl grid, string field, string header, bool visible, int visibleIndex = -1)
        {
            foreach (GridColumn column in grid.Columns)
            {
                if (!string.Equals(column.FieldName, field, StringComparison.OrdinalIgnoreCase))
                    continue;
                column.Header = header;
                column.Visible = visible;
                column.ShowInColumnChooser = true;
                if (visibleIndex >= 0)
                    column.VisibleIndex = visibleIndex;
                return;
            }
        }

        void ExportExcel()
        {
            if (_exportRows.Count == 0)
            {
                Warn(SLanguage.GetString("Aktarılacak veri yok."));
                return;
            }

            SaveFileDialog dlg = new SaveFileDialog
            {
                Filter = "Excel|*.xlsx",
                FileName = ReportCode + "_" + Year + ".xlsx"
            };
            if (dlg.ShowDialog() != true)
                return;

            using (XLWorkbook wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.Worksheets.Add(ReportCode);
                string[] headers = IncludeActual
                    ? ActualHeaders()
                    : new[] { "Sıra", "Kod", "Kalem", "Hesap", "Masraf", "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık", "Toplam", "Oran %" };
                for (int c = 0; c < headers.Length; c++)
                    ExcelWrite.Header(ws.Cell(1, c + 1), headers[c]);

                int r = 2;
                foreach (BudgetReportResultRow row in _exportRows)
                {
                    ExcelWrite.Cell(ws.Cell(r, 1), row.Marker, ExcelNumberKind.Text);
                    ExcelWrite.Cell(ws.Cell(r, 2), row.LineCode, ExcelNumberKind.Text);
                    ExcelWrite.Cell(ws.Cell(r, 3), row.Label, ExcelNumberKind.Text);
                    ExcelWrite.Cell(ws.Cell(r, 4), row.Account, ExcelNumberKind.Text);
                    ExcelWrite.Cell(ws.Cell(r, 5), row.CostCenter, ExcelNumberKind.Text);
                    ExcelNumberKind kind = ExcelWrite.ForValueKind(row.ValueKind);
                    int col = 6;
                    for (int m = 1; m <= 12; m++)
                    {
                        ExcelWrite.Cell(ws.Cell(r, col++), row.Months[m], kind);
                        if (IncludeActual)
                            ExcelWrite.Cell(ws.Cell(r, col++), row.ActualMonths[m], kind);
                    }
                    ExcelWrite.Cell(ws.Cell(r, col++), row.YearValue, kind);
                    if (IncludeActual)
                        ExcelWrite.Cell(ws.Cell(r, col++), row.ActualYear, kind);
                    ExcelWrite.Cell(ws.Cell(r, col), row.SharePct.HasValue ? (object)row.SharePct.Value : DBNull.Value, ExcelNumberKind.PercentPoints);
                    r++;
                }
                ws.SheetView.FreezeRows(1);
                ws.Columns().AdjustToContents();
                wb.SaveAs(dlg.FileName);
            }
            Info(SLanguage.GetString("Excel aktarıldı."));
        }

        static string[] ActualHeaders()
        {
            List<string> headers = new List<string> { "Sıra", "Kod", "Kalem", "Hesap", "Masraf" };
            for (int month = 1; month <= 12; month++)
            {
                string name = BudgetManagementConsts.MonthName(month);
                headers.Add(name + " Bütçe");
                headers.Add(name + " Fiili");
            }
            headers.Add("Toplam Bütçe");
            headers.Add("Toplam Fiili");
            headers.Add("Oran %");
            return headers.ToArray();
        }

        static string TitleFor(string code)
        {
            if (string.Equals(code, BudgetReportCodes.Icmal, StringComparison.OrdinalIgnoreCase))
                return SLanguage.GetString("Bütçe İcmal Raporu");
            if (string.Equals(code, BudgetReportCodes.Kapak, StringComparison.OrdinalIgnoreCase))
                return SLanguage.GetString("Bütçe Kapak Sunum Raporu");
            return SLanguage.GetString("Genel Gelir Gider Bütçe Raporu");
        }
    }

    public class BudgetReportGenelPM : BudgetReportRunPM
    {
        public BudgetReportGenelPM(IContainerExtension container) : base(container, BudgetReportCodes.Genel) { }
    }

    public class BudgetReportIcmalPM : BudgetReportRunPM
    {
        public BudgetReportIcmalPM(IContainerExtension container) : base(container, BudgetReportCodes.Icmal) { }
    }

    public class BudgetReportKapakPM : BudgetReportRunPM
    {
        public BudgetReportKapakPM(IContainerExtension container) : base(container, BudgetReportCodes.Kapak) { }
    }
}
