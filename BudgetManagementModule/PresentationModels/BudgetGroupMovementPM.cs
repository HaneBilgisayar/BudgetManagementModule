using System;
using System.Data;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        const string VoucherGridName = "gridBudgetGroupVoucher";
        static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        static int _year;
        static int _month;
        static bool _actual;
        static string _group = "";
        static string _title = "";
        static BudgetGroupMovementPM _open;

        DataTable _lines;
        DataTable _voucher;
        bool _voucherHook;
        public DataView LineView => _lines?.DefaultView;
        public DataView VoucherView => _voucher?.DefaultView;

        string _voucherCaption = SLanguage.GetString("Hareket Detayı");
        public string VoucherCaption
        {
            get { return _voucherCaption; }
            set { _voucherCaption = value; OnPropertyChanged(nameof(VoucherCaption)); }
        }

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
            PrepareGrid(GridName);
            PrepareGrid(VoucherGridName);
            AttachExtreMenu();
            if (!_voucherHook)
            {
                LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
                if (grid != null)
                {
                    _voucherHook = true;
                    grid.CurrentItemChanged += (s, args) => ShowVoucher();
                }
            }
            LoadCurrent();
        }

        void PrepareGrid(string name)
        {
            if (!(FCtrl<LiveGridControl>(name)?.View is TableView view))
                return;
            view.AllowSorting = true;
            view.AllowColumnFiltering = true;
            view.AllowGrouping = true;
            view.AllowColumnMoving = true;
            view.AllowResizing = true;
            view.IsColumnMenuEnabled = true;
            view.AllowConditionalFormattingMenu = true;
            view.ShowGroupPanel = false;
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
                ClearVoucher(SLanguage.GetString("Hareket Detayı"));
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
                ClearVoucher(SLanguage.GetString("Hareket Detayı"));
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
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid != null && _lines != null && _lines.Rows.Count > 0)
            {
                try
                {
                    grid.CurrentItem = _lines.DefaultView[0];
                }
                catch (InvalidOperationException)
                {
                    // Izgara henüz satırı göstermiyorsa ilk satır seçimi bir sonraki yenilemede yapılır.
                }
            }
            ShowVoucher();
        }

        void ShowVoucher()
        {
            if (!_actual)
            {
                ClearVoucher(SLanguage.GetString("Hareket Detayı — bütçe satırının muhasebe fişi yoktur."));
                return;
            }
            DataRow row = CurrentGridRow(GridName);
            if (row == null)
            {
                ClearVoucher(SLanguage.GetString("Hareket Detayı"));
                return;
            }
            string no = BudgetDb.Str(row.Table.Columns.Contains("FisNo") ? row["FisNo"] : null).Trim();
            string dateText = BudgetDb.Str(row.Table.Columns.Contains("Tarih") ? row["Tarih"] : null).Trim();
            string account = BudgetDb.Str(row.Table.Columns.Contains("Hesap") ? row["Hesap"] : null).Trim();
            if (no.Length == 0 || !DateTime.TryParseExact(dateText, "dd.MM.yyyy", Tr, DateTimeStyles.None, out DateTime date))
            {
                ClearVoucher(SLanguage.GetString("Hareket Detayı"));
                return;
            }
            try
            {
                _voucher = BudgetGroupMovement.Voucher(BudgetDb.CompanyId, no, date, account);
            }
            catch (Exception ex)
            {
                ClearVoucher(SLanguage.GetString("Hareket Detayı"));
                StatusText = ex.Message;
                return;
            }
            int lines = _voucher?.Rows.Count ?? 0;
            VoucherCaption = lines == 0
                ? string.Format(Tr, SLanguage.GetString("Hareket Detayı — {0} {1}  muhasebe fişi yok"), no, dateText)
                : string.Format(Tr, SLanguage.GetString("Hareket Detayı — {0} {1}  {2} fiş satırı"), no, dateText, lines);
            OnPropertyChanged(nameof(VoucherView));
            RefreshGrid(VoucherGridName);
            DressGrid(VoucherGridName);
        }

        void AttachExtreMenu()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null || grid.ContextMenu != null)
                return;
            grid.PreviewMouseRightButtonDown += FocusClickedRow;
            MenuItem extre = new MenuItem { Header = SLanguage.GetString("Hesap ekstresi") };
            extre.Click += (s, e) => OpenExtre();
            grid.ContextMenu = new ContextMenu { Items = { extre } };
        }

        static void FocusClickedRow(object sender, MouseButtonEventArgs e)
        {
            if (!(sender is GridControl grid) || !(grid.View is TableView view))
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit != null && hit.InRow)
                view.FocusedRowHandle = hit.RowHandle;
        }

        void OpenExtre()
        {
            DataRow row = CurrentGridRow(GridName);
            int accountId = row != null && row.Table.Columns.Contains("AccountId") ? BudgetDb.Int(row["AccountId"]) : 0;
            if (accountId <= 0 && row != null)
                accountId = AccountByCode(BudgetDb.Str(row.Table.Columns.Contains("Hesap") ? row["Hesap"] : null));
            if (accountId <= 0)
            {
                StatusText = SLanguage.GetString("Hesap ekstresi için hesap satırı seçin.");
                return;
            }
            try
            {
                SysMng.Instance.SysCmdList["GLAccountExtreDetailCommand"].Execute(new SysCommandParam { itemID = accountId });
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        static int AccountByCode(string code)
        {
            string account = (code ?? "").Trim();
            if (account.Length == 0)
                return 0;
            object id = BudgetDb.Scalar(@"
SELECT TOP 1 RecId
FROM Erp_GLAccount WITH (NOLOCK)
WHERE ISNULL(IsDeleted, 0) = 0
  AND LTRIM(RTRIM(ISNULL(AccountCode, N''))) = @Code
  AND (CompanyId = @C OR CompanyId IS NULL)
ORDER BY CASE WHEN CompanyId = @C THEN 0 ELSE 1 END",
                BudgetDb.Args("Code", account, "C", BudgetDb.CompanyId));
            return BudgetDb.Int(id);
        }

        void ClearVoucher(string caption)
        {
            _voucher = new DataTable();
            VoucherCaption = caption;
            OnPropertyChanged(nameof(VoucherView));
            RefreshGrid(VoucherGridName);
        }
    }
}
