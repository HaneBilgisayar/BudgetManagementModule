using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.BudgetManagementModule;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Sabit kıymet bütçe tanımı. Aylık başlıklar. Çift tıklama o ayın satırlarını açar.</summary>
    public class FixedAssetBudgetDefinitionPM : BudgetPMBase
    {
        const string HeaderGrid = "gridFixedAssetBudgetHeaders";
        DataTable _headers;

        public DataView HeaderView => _headers?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public FixedAssetBudgetDefinitionPM(IContainerExtension container) : base(container) { }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3964, "FixedAssetDefinitionRefreshCommand", Text("Getir"), p => LoadHeaders(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Sabit Kıymet Bütçe Tanımı");
            LiveGridControl grid = FCtrl<LiveGridControl>(HeaderGrid);
            if (grid != null)
            {
                grid.MouseDoubleClick -= OnHeaderDoubleClick;
                grid.MouseDoubleClick += OnHeaderDoubleClick;
            }
            LoadHeaders();
        }

        protected override void OnYearChanged()
        {
            if (ActiveViewControl != null)
                LoadHeaders();
        }

        void LoadHeaders()
        {
            _headers = FixedAssetBudgetDefinition.Headers(BudgetDb.CompanyId, Year);
            OnPropertyChanged(nameof(HeaderView));
            StatusText = _headers.Rows.Count == 0
                ? Year.ToString(CultureInfo.InvariantCulture) + " yılı için sabit kıymet bütçe tanımı yok. Sabit Kıymet Bütçe ekranında Bütçe oluştur ile yazılır."
                : Year.ToString(CultureInfo.InvariantCulture) + " — " + _headers.Rows.Count.ToString(CultureInfo.InvariantCulture) + " aylık başlık. Satırları açmak için başlığa çift tıklayın.";
            RefreshGrid(HeaderGrid);
            DressGrid(HeaderGrid);
        }

        void OnHeaderDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (CurrentGridRow(HeaderGrid) == null)
                return;
            OpenLines();
        }

        void OpenLines()
        {
            DataRow row = CurrentGridRow(HeaderGrid);
            if (row == null)
                return;
            int id = BudgetDb.Int(row["RecId"]);
            if (id <= 0)
                return;
            try
            {
                short module = (short)Modules.ExternalModule37;
                string title = BudgetDb.Str(row["BudgetNo"]);
                PmParam lines = new PmParam("FixedAssetBudgetLinePM", "FixedAssetBudgetLine")
                {
                    Name = "FixedAssetBudgetLinePM",
                    itemID = id
                };
                SysCommandParam param = new SysCommandParam("FixedAssetBudgetLineViewW", "FixedAssetBudgetLinePM", lines, null, (BoParam)null, title, "")
                {
                    itemID = id,
                    logicalModuleID = module,
                    moduleID = module,
                    secID = (short)BudgetManagementModuleSecurityItems.FixedAssetBudgetDefinition,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }
    }

    /// <summary>Seçilen aylık sabit kıymet bütçe başlığının proje ve hesap satırları.</summary>
    public class FixedAssetBudgetLinePM : BudgetPMBase
    {
        const string LineGrid = "gridFixedAssetBudgetLines";
        DataTable _lines;

        public DataView LineView => _lines?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public FixedAssetBudgetLinePM(IContainerExtension container) : base(container) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            int id = BudgetId();
            _lines = FixedAssetBudgetDefinition.Lines(BudgetDb.CompanyId, id);
            OnPropertyChanged(nameof(LineView));
            string number = _lines.Rows.Count == 0 ? "" : BudgetDb.Str(_lines.Rows[0]["BudgetNo"]);
            PmTitle = string.IsNullOrEmpty(number) ? Text("Sabit Kıymet Bütçe") : number;
            StatusText = _lines.Rows.Count == 0
                ? "Satır yok."
                : number + " — " + _lines.Rows.Count.ToString("N0", CultureInfo.GetCultureInfo("tr-TR")) + " satır.";
            RefreshGrid(LineGrid);
            DressGrid(LineGrid);
        }

        int BudgetId()
        {
            if (_pmParam == null || _pmParam.itemID <= 0)
                return 0;
            return _pmParam.itemID;
        }
    }
}
