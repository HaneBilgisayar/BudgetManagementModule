using System.Data;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public class ControlReportPM : BudgetPMBase
    {
        const string GridName = "gridControlReport";
        readonly string _projectCode;
        readonly string _projectName;
        DataTable _result;

        public DataView ResultView => _result?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public ControlReportPM(IContainerExtension container, string projectCode, string projectName) : base(container)
        {
            _projectCode = projectCode;
            _projectName = projectName;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3931, "ControlReportRefreshCommand", Text("Getir"), p => LoadLines(), null);
            CmdList.AddCmd(3932, "ControlReportExcelCommand", Text("Excel'e aktar"), p => Export(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("KONTROL ") + _projectCode + " " + _projectName;
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadLines();
        }

        protected override void OnYearChanged()
        {
            if (ActiveViewControl != null)
                LoadLines();
        }

        void LoadLines()
        {
            _result = ControlReportService.Load(BudgetDb.CompanyId, Year, _projectCode);
            OnPropertyChanged(nameof(ResultView));
            StatusText = Year + " " + _projectName + " — " + ControlReportCatalog.BudgetNo(Year, _projectCode) + " — " + Text("Satır: ") + _result.Rows.Count;
            RefreshGrid(GridName);
            DressGrid(GridName);
        }

        void Export()
        {
            if (_result == null || _result.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            using (XLWorkbook wb = new XLWorkbook())
            {
                IXLWorksheet ws = wb.Worksheets.Add(_projectCode);
                ExcelWrite.WriteGrid(ws, _result, (row, column) => ExcelWrite.KindForAmountRow(column));
                ExcelWrite.Open(wb, "Control" + _projectCode + "_" + Year + ".xlsx");
            }
        }
    }

    public class Control6100PM : ControlReportPM { public Control6100PM(IContainerExtension c) : base(c, "6100", "Yönetim") { } }
    public class Control6200PM : ControlReportPM { public Control6200PM(IContainerExtension c) : base(c, "6200", "Yıkama") { } }
    public class Control6300PM : ControlReportPM { public Control6300PM(IContainerExtension c) : base(c, "6300", "Kuru Temizleme") { } }
    public class Control6400PM : ControlReportPM { public Control6400PM(IContainerExtension c) : base(c, "6400", "Dış Çamaşırhane") { } }
    public class Control6500PM : ControlReportPM { public Control6500PM(IContainerExtension c) : base(c, "6500", "Üretim Destek") { } }
    public class Control6600PM : ControlReportPM { public Control6600PM(IContainerExtension c) : base(c, "6600", "Arıtma") { } }
    public class Control6700PM : ControlReportPM { public Control6700PM(IContainerExtension c) : base(c, "6700", "Pazarlama Satış") { } }
    public class Control6800PM : ControlReportPM { public Control6800PM(IContainerExtension c) : base(c, BudgetManagementConsts.CanteenProjectCode, "Yemekhane") { } }
    public class Control6900PM : ControlReportPM { public Control6900PM(IContainerExtension c) : base(c, "6900", "Genel Yönetim") { } }
}
