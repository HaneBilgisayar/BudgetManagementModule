using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Satış (gelir) Bütçe Excel Aktarımı: cari eşleme önizlemesi; ay bazında veya cari bazında satış bütçe fişi (tip 1) yazımı.
    /// </summary>
    public class SalesBudgetImportPM : BudgetPMBase
    {
        const string GridName = "gridSalesImport";
        const string ServiceListName = "BudgetSalesServiceList";

        List<SalesExcelRow> _rows = new List<SalesExcelRow>();
        DataTable _preview;
        Dictionary<int, int> _serviceUnits = new Dictionary<int, int>();

        public DataView PreviewView => _preview?.DefaultView;

        string _filePath;
        public string FilePath
        {
            get { return _filePath; }
            set { _filePath = value; OnPropertyChanged(nameof(FilePath)); }
        }

        int _serviceCardId;
        public int ServiceCardId
        {
            get { return _serviceCardId; }
            set { _serviceCardId = value; OnPropertyChanged(nameof(ServiceCardId)); }
        }

        int _forexId;
        public int ForexId
        {
            get { return _forexId; }
            set { _forexId = value; OnPropertyChanged(nameof(ForexId)); }
        }

        bool _byCustomer;
        public bool ByCustomer
        {
            get { return _byCustomer; }
            set
            {
                _byCustomer = value;
                OnPropertyChanged(nameof(ByCustomer));
                OnPropertyChanged(nameof(ByMonth));
            }
        }

        public bool ByMonth
        {
            get { return !_byCustomer; }
            set { ByCustomer = !value; }
        }

        bool _computeForex;
        public bool ComputeForex
        {
            get { return _computeForex; }
            set { _computeForex = value; OnPropertyChanged(nameof(ComputeForex)); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public SalesBudgetImportPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            DataTable services = SalesExcelImportService.Services();
            _serviceUnits = services.Rows.Cast<DataRow>().ToDictionary(r => ToInt(r["RecId"]), r => ToInt(r["UnitId"]));
            BudgetLookupData.SetStatic(Lists, ServiceListName, services);
            BudgetLookupData.SetStatic(Lists, BudgetLookupData.ForexList, BudgetLookupData.Forexes(true));
            if (services.Rows.Count == 1)
                ServiceCardId = ToInt(services.Rows[0]["RecId"]);
            DataRow eur = BudgetLookupData.Forexes(true).Rows.Cast<DataRow>().FirstOrDefault(r => BudgetDb.Str(r["ForexCode"]).StartsWith("EUR", StringComparison.OrdinalIgnoreCase));
            if (eur != null)
                ForexId = ToInt(eur["RecId"]);
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3771, "SalesImportSelectFileCommand", Text("Dosya Seç"), p => SelectFile(), null);
            CmdList.AddCmd(3772, "SalesImportWriteCommand", Text("Yaz"), p => Write(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Cari Hesap Bütçe Tonaj Transfer");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
        }

        void SelectFile()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
            if (dialog.ShowDialog() != true)
                return;
            FilePath = dialog.FileName;

            _rows = SalesExcelImportService.Read(FilePath, out string error);
            if (error != null)
            {
                Warn(error);
                _rows = new List<SalesExcelRow>();
            }

            DataTable table = new DataTable("SalesImport");
            table.Columns.Add("ExcelCode", typeof(string));
            table.Columns.Add("ExcelName", typeof(string));
            table.Columns.Add("CurrentAccount", typeof(string));
            table.Columns.Add("Status", typeof(string));
            table.Columns.Add("CanTransfer", typeof(bool));
            table.Columns.Add("YearQuantity", typeof(decimal));
            table.Columns.Add("YearAmount", typeof(decimal));
            foreach (SalesExcelRow row in _rows)
            {
                string account = row.CurrentAccountId > 0 ? row.CurrentAccountCode + " - " + row.CurrentAccountName : row.CurrentAccountName;
                table.Rows.Add(row.ExcelCode, row.ExcelName, account, row.Status, row.CanTransfer, row.YearQuantity, row.YearAmount);
            }
            table.AcceptChanges();

            _preview = table;
            OnPropertyChanged(nameof(PreviewView));
            RefreshGrid(GridName);
            BudgetScreenGrid.Apply(FCtrl<LiveGridControl>(GridName), false);
            StatusText = string.Format(Text("{0} satır, {1} cari eşleşti. Eşleşmeyen cari yazılmaz."), _rows.Count, _rows.Count(r => r.CanTransfer));
        }

        void Write()
        {
            if (_rows.Count == 0)
            {
                Warn(Text("Önce Excel dosyası seçin."));
                return;
            }

            SalesImportOptions options = new SalesImportOptions
            {
                Year = Year,
                ServiceCardId = ServiceCardId,
                UnitId = SalesExcelImportService.KgUnitId(),
                ByCustomer = ByCustomer
            };
            if (options.UnitId <= 0 && _serviceUnits.TryGetValue(ServiceCardId, out int serviceUnit))
                options.UnitId = serviceUnit;

            if (ComputeForex)
            {
                if (ForexId <= 0)
                {
                    Warn(Text("Bütçe döviz kuru bulunamadı."));
                    return;
                }
                ForexBudgetService.Read(Year).TryGetValue(ForexId, out decimal[] rates);
                if (rates == null || rates.All(r => r == 0m))
                {
                    Warn(Text("Bütçe döviz kuru bulunamadı."));
                    return;
                }
                options.ForexId = ForexId;
                options.ForexRates = rates;
            }

            int ready = _rows.Count(r => r.CanTransfer);
            string detail = ByCustomer
                ? string.Format(Text("Cari bazında her cari için {0}-cari kodu fişi yazılır ({1} fiş)."), Year, ready)
                : string.Format(Text("Ay bazında 12 fiş ({0}01–{0}12)."), Year);
            if (!Confirm(string.Format(Text("{0} satış bütçesi yazılacak."), Year) + Environment.NewLine + detail + Environment.NewLine
                + Text("Aynı fişte aynı hizmetin satırları önce silinir.")))
                return;

            string error = SalesExcelImportService.Write(_rows, options, out int documents, out int lines);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} fiş, {1} satır yazıldı."), documents, lines));
        }
    }
}
