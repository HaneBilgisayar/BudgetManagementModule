using System;
using System.Data;
using System.Globalization;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Ana grupta güncel fiili ile kapanmış fiili tutmayan fişler. Live liste ekranı.</summary>
    public class ArchiveGroupReceiptPM : BudgetPMBase
    {
        const string GridName = "gridArchiveGroupReceipt";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static long _closeId;
        static string _group = "";
        static string _title = "";
        static ArchiveGroupReceiptPM _open;

        DataTable _lines;
        public DataView LineView => _lines?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public ArchiveGroupReceiptPM(IContainerExtension container) : base(container)
        {
        }

        public static void Remember(long closeId, string group, string title)
        {
            _closeId = closeId;
            _group = group ?? "";
            _title = title ?? "";
        }

        public static bool RefreshOpen()
        {
            ArchiveGroupReceiptPM pm = _open;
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

        public static void OpenScreen(string title, short securityId)
        {
            short module = (short)Modules.ExternalModule37;
            int id = _closeId > 0 && _closeId <= int.MaxValue ? (int)_closeId : 1;
            SysCommandParam param = new SysCommandParam("ArchiveGroupReceiptViewW", "ArchiveGroupReceiptPM", "", "", "", title ?? "", "")
            {
                itemID = id,
                logicalModuleID = module,
                moduleID = module,
                secID = securityId,
                subsecID = 0
            };
            SysMng.Instance.OnCmdGeneralOpen(param);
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
            long closeId = _closeId;
            string group = _group ?? "";
            if (closeId <= 0 && _pmParam != null)
            {
                long.TryParse(Convert.ToString(_pmParam.Tag, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out closeId);
                if (closeId <= 0)
                    closeId = _pmParam.itemID;
                if (string.IsNullOrWhiteSpace(group))
                    group = Convert.ToString(_pmParam.Tag2) ?? "";
            }
            string title = string.IsNullOrWhiteSpace(_title) ? SLanguage.GetString("Farklı fişler") : _title;
            PmTitle = title;
            if (closeId <= 0 || string.IsNullOrWhiteSpace(group))
            {
                _lines = new DataTable();
                OnPropertyChanged(nameof(LineView));
                StatusText = SLanguage.GetString("Fiş listesi açılamadı.");
                return;
            }
            try
            {
                _lines = PeriodCloseStore.GroupReceipts(BudgetDb.CompanyId, closeId, group);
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
            if (_lines != null)
            {
                foreach (DataRow row in _lines.Rows)
                    sum += BudgetDb.Dec(row["Fark"]);
            }
            int count = _lines?.Rows.Count ?? 0;
            StatusText = string.Format(Tr, SLanguage.GetString("{0} fiş. Fark toplamı {1:N2}. Fark, kapanmış fiili eksi güncel fiilidir."), count, sum);
            RefreshGrid(GridName);
        }
    }
}
