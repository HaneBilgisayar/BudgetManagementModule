using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public class FixedAssetBudgetPM : BudgetPMBase
    {
        const string GridName = "gridFixedAssetBudget";
        DataTable _preview;

        public DataView PreviewView => _preview?.DefaultView;
        public List<KeyValuePair<int, string>> AccountList { get; } = new List<KeyValuePair<int, string>>();
        public List<KeyValuePair<int, string>> CostCenterList { get; } = new List<KeyValuePair<int, string>>();
        public List<KeyValuePair<int, string>> ProjectList { get; } = new List<KeyValuePair<int, string>>();

        int _accountId;
        public int AccountId
        {
            get { return _accountId; }
            set { _accountId = value; OnPropertyChanged(nameof(AccountId)); }
        }

        int _costCenterId;
        public int CostCenterId
        {
            get { return _costCenterId; }
            set { _costCenterId = value; OnPropertyChanged(nameof(CostCenterId)); }
        }

        int _projectId;
        public int ProjectId
        {
            get { return _projectId; }
            set { _projectId = value; OnPropertyChanged(nameof(ProjectId)); }
        }

        decimal _annual;
        public decimal Annual
        {
            get { return _annual; }
            set { _annual = value; OnPropertyChanged(nameof(Annual)); }
        }

        DateTime? _startDate;
        public DateTime? StartDate
        {
            get { return _startDate; }
            set { _startDate = value; OnPropertyChanged(nameof(StartDate)); }
        }

        DateTime? _endDate;
        public DateTime? EndDate
        {
            get { return _endDate; }
            set { _endDate = value; OnPropertyChanged(nameof(EndDate)); }
        }

        DateTime? _soldDate;
        public DateTime? SoldDate
        {
            get { return _soldDate; }
            set { _soldDate = value; OnPropertyChanged(nameof(SoldDate)); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public FixedAssetBudgetPM(IContainerExtension container) : base(container) { }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3961, "FixedAssetPreviewCommand", Text("Dağıt"), p => Preview(), null);
            CmdList.AddCmd(3962, "FixedAssetSaveCommand", Text("Kaydet"), p => Save(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Sabit Kıymet Bütçe");
            LoadChoices();
            Preview();
        }

        void LoadChoices()
        {
            try
            {
                Fill(AccountList, "SELECT TOP 400 RecId, AccountCode AS Code, AccountName AS Name FROM Erp_GLAccount WITH (NOLOCK) WHERE CompanyId=@C AND AccountCode LIKE N'7%' AND ISNULL(IsDeleted,0)=0 ORDER BY AccountCode");
                Fill(CostCenterList, "SELECT TOP 400 RecId, CostCenterCode AS Code, CostCenterName AS Name FROM Erp_CostCenter WITH (NOLOCK) WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0 ORDER BY CostCenterCode");
                Fill(ProjectList, "SELECT TOP 400 RecId, ProjectCode AS Code, ProjectName AS Name FROM Erp_Project WITH (NOLOCK) WHERE CompanyId=@C AND ISNULL(IsDeleted,0)=0 ORDER BY ProjectCode");
            }
            catch (Exception ex)
            {
                StatusText = ex.Message;
            }
            OnPropertyChanged(nameof(AccountList));
            OnPropertyChanged(nameof(CostCenterList));
            OnPropertyChanged(nameof(ProjectList));
        }

        void Fill(List<KeyValuePair<int, string>> target, string sql)
        {
            target.Clear();
            target.Add(new KeyValuePair<int, string>(0, Text("Seçiniz")));
            DataTable table = BudgetDb.Query("FaChoice", sql, BudgetDb.Args("C", BudgetDb.CompanyId));
            foreach (DataRow row in table.Rows)
                target.Add(new KeyValuePair<int, string>(BudgetDb.Int(row["RecId"]), BudgetDb.Str(row["Code"]) + " " + BudgetDb.Str(row["Name"])));
        }

        void Preview()
        {
            decimal[] months = DepreciationBudgetMath.Months(Annual, StartDate, EndDate, SoldDate, Year);
            _preview = new DataTable("FixedAssetPreview");
            _preview.Columns.Add("MonthName", typeof(string));
            _preview.Columns.Add("Amount", typeof(decimal));
            for (int month = 1; month <= 12; month++)
            {
                DataRow row = _preview.NewRow();
                row["MonthName"] = BudgetManagementConsts.MonthName(month);
                row["Amount"] = months[month];
                _preview.Rows.Add(row);
            }
            OnPropertyChanged(nameof(PreviewView));
            StatusText = Text("Önizleme fiş yazmaz.");
            RefreshGrid(GridName);
            DressGrid(GridName);
        }

        void Save()
        {
            if (!Confirm(Text("Sabit kıymet tutarı tip 2 gider fişine yazılacak. Aynı ayın duran satırı güncellenir. Devam?")))
                return;
            string error = FixedAssetBudgetService.Save(Year, AccountId, CostCenterId, ProjectId, Annual, StartDate, EndDate, SoldDate);
            if (error != null)
                Warn(Text(error));
            else
                Info(Text("Sabit kıymet bütçesi yazıldı."));
            StatusText = error ?? Text("Kayıt tamam.");
        }
    }

    public class FixedAssetBudgetReportPM : BudgetPMBase
    {
        const string GridName = "gridFixedAssetReport";
        DataTable _lines;
        public DataView LineView => _lines?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public FixedAssetBudgetReportPM(IContainerExtension container) : base(container) { }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3963, "FixedAssetReportRefreshCommand", Text("Getir"), p => LoadLines(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Sabit Kıymet Bütçe Raporu");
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
            _lines = FixedAssetBudgetService.Report(BudgetDb.CompanyId, Year);
            OnPropertyChanged(nameof(LineView));
            StatusText = Text("Satır: ") + _lines.Rows.Count;
            RefreshGrid(GridName);
            DressGrid(GridName);
        }
    }
}
