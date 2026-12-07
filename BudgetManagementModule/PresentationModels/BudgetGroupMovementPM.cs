using System;
using System.Data;
using System.Globalization;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using Sentez.BudgetManagementModule;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bütçe raporu ay hücresinden, o ana grubun o aydaki hareketi.</summary>
    public class BudgetGroupMovementPM : BudgetPMBase
    {
        const string GridName = "gridBudgetGroupMovement";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static int _year;
        static int _month;
        static bool _actual;
        static string _group = "";
        static string _title = "";
        static BudgetGroupMovementPM _open;

        DataTable _lines;
        public DataView LineView => _lines?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public BudgetGroupMovementPM(IContainerExtension container) : base(container)
        {
        }

        public static void Open(DataRow row, int month, bool actual, int year, Action<string> warn, Action<string> info)
        {
            if (row == null || month < 1 || month > 12)
                return;
            string group = BudgetDb.Str(row.Table.Columns.Contains("GroupCode") ? row["GroupCode"] : null);
            if (!BudgetGroupMovement.IsMainGroup(group))
            {
                info?.Invoke(SLanguage.GetString("Hareket, ana grup satırının ay tutarından açılır."));
                return;
            }
            string label = BudgetDb.Str(row.Table.Columns.Contains("Label") ? row["Label"] : null);
            string side = actual ? SLanguage.GetString("Fiili") : SLanguage.GetString("Bütçe");
            string title = group.Trim() + (string.IsNullOrWhiteSpace(label) ? "" : " " + label.Trim());
            title = title + " — " + BudgetManagementConsts.MonthName(month) + " " + side;
            _year = year;
            _month = month;
            _actual = actual;
            _group = group.Trim();
            _title = title;
            if (RefreshOpen())
                return;
            try
            {
                short module = (short)Modules.ExternalModule37;
                SysCommandParam param = new SysCommandParam("BudgetGroupMovementViewW", "BudgetGroupMovementPM", "", "", "", title, "")
                {
                    itemID = month,
                    logicalModuleID = module,
                    moduleID = module,
                    secID = (short)BudgetManagementModuleSecurityItems.EstimatedBudget,
                    subsecID = 0
                };
                SysMng.Instance.OnCmdGeneralOpen(param);
            }
            catch (Exception ex)
            {
                warn?.Invoke(ex.Message);
            }
        }

        static bool RefreshOpen()
        {
            BudgetGroupMovementPM pm = _open;
            if (pm == null)
                return false;
            FrameworkElement view = pm.ActiveViewControl as FrameworkElement;
            if (view == null || !view.IsLoaded)
            {
                _open = null;
                return false;
            }
            pm.LoadCurrent();
            view.Focus();
            Window window = Window.GetWindow(view);
            if (window != null)
            {
                if (window.WindowState == WindowState.Minimized)
                    window.WindowState = WindowState.Normal;
                window.Activate();
            }
            return true;
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            _open = this;
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid?.View is TableView view)
            {
                view.AllowSorting = true;
                view.AllowColumnFiltering = true;
                view.AllowGrouping = true;
                view.AllowColumnMoving = true;
                view.AllowResizing = true;
                view.IsColumnMenuEnabled = true;
                view.AllowConditionalFormattingMenu = true;
                view.ShowGroupPanel = false;
            }
            LoadCurrent();
        }

        void LoadCurrent()
        {
            string title = string.IsNullOrWhiteSpace(_title) ? SLanguage.GetString("Hareket") : _title;
            PmTitle = title;
            if (_year <= 0 || _month < 1 || string.IsNullOrWhiteSpace(_group))
            {
                _lines = new DataTable();
                OnPropertyChanged(nameof(LineView));
                StatusText = SLanguage.GetString("Hareket açılamadı.");
                return;
            }
            try
            {
                _lines = BudgetGroupMovement.Lines(BudgetDb.CompanyId, _year, _group, _month, _actual);
            }
            catch (Exception ex)
            {
                _lines = new DataTable();
                OnPropertyChanged(nameof(LineView));
                StatusText = ex.Message;
                return;
            }
            OnPropertyChanged(nameof(LineView));
            decimal sum = 0m;
            if (_lines != null && _lines.Columns.Contains("Tutar"))
            {
                foreach (DataRow row in _lines.Rows)
                    sum += BudgetDb.Dec(row["Tutar"]);
            }
            int count = _lines?.Rows.Count ?? 0;
            string side = _actual ? SLanguage.GetString("Fiili") : SLanguage.GetString("Bütçe");
            StatusText = string.Format(Tr, SLanguage.GetString("{0} hareket. {1} toplamı {2:N2}. Tutar, rapordaki ay hücresine giren işarettir."), count, side, sum);
            RefreshGrid(GridName);
        }
    }
}
