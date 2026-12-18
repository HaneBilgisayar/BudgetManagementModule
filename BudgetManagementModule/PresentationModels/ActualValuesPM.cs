using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using System.Windows.Threading;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Utils;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Yayınlanmış Erp_BudgetActual kümesini ve seçilen kümenin satırlarını salt okunur gösterir.
    /// </summary>
    public class ActualValuesPM : BudgetPMBase
    {
        public DataTable Headers { get; private set; }

        public DataView HeadersView => Headers?.DefaultView;

        public DataView InvoiceItemsView { get; private set; }

        public DataView DespatchItemsView { get; private set; }

        public DataView CategoryItemsView { get; private set; }

        public DataView IncomeItemsView { get; private set; }

        public DataView ExpenseItemsView { get; private set; }

        public DataView ForexItemsView { get; private set; }

        public DataView AssetItemsView { get; private set; }

        string _statusText = string.Empty;
        public string StatusText
        {
            get { return _statusText; }
            private set
            {
                _statusText = value;
                OnPropertyChanged(nameof(StatusText));
            }
        }

        readonly Dictionary<int, DataTable> _tabLines = new Dictionary<int, DataTable>();
        long _shownId = -1;
        int _shownTab = -1;
        bool _linesReady;
        bool _busy;
        bool _headerWired;
        bool _tabsWired;

        public ActualValuesPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            int high = BudgetSettings.YearHigh(1);
            for (int year = high; year >= BudgetSettings.YearLow(2015); year--)
                YearList.Add(year);
            int session = BudgetSettings.WorkingYear;
            if (YearList.Contains(session))
                Year = session;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(4011, "ActualValuesTakeCommand", Text("Veri Al"), p => Take(), null);
            CmdList.AddCmd(4012, "ActualValuesDeleteCommand", Text("Veri Sil"), p => Delete(), null);
            CmdList.AddCmd(4013, "ActualValuesExcelCommand", Text("Excel aktarma"), p => Export(), null);
            CmdList.AddCmd(4014, "ActualValuesCloseCommand", Text("Çıkış"), p => OnCloseCommand(null), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = SLanguage.GetString("Gerçek Değerler");
            if (!_headerWired)
            {
                LiveGridControl grid = FCtrl<LiveGridControl>("HeaderGrid");
                if (grid != null)
                {
                    grid.CurrentItemChanged += (s, args) => OnHeaderChanged();
                    _headerWired = true;
                }
            }
            WireTabs();
            DressNumbers();
            LoadHeaders();
            if (Headers != null && Headers.Rows.Count > 0)
                StatusText = SLanguage.GetString("Satırlar yükleniyor...");
            Dispatcher dispatcher = (sender as DispatcherObject)?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(() =>
            {
                _linesReady = true;
                ShowActiveTab();
                DressNumbers();
                dispatcher.BeginInvoke(new Action(DressNumbers), DispatcherPriority.ApplicationIdle);
            }), DispatcherPriority.Background);
        }

        void OnHeaderChanged()
        {
            if (!_linesReady || _busy)
                return;
            ShowActiveTab();
        }

        void OnTabChanged()
        {
            if (!_linesReady || _busy)
                return;
            ShowActiveTab();
        }

        void Take()
        {
            if (!CanUpdateActual)
            {
                Warn(Text("Fiili veri güncelleme yetkisi yok."));
                return;
            }
            string ask = string.Format(Text("{0} yılı fiili verisi silinip yeniden yazılacak. Devam edilsin mi?"), Year);
            if (!Confirm(ask))
                return;
            string error = ActualValueStore.Take(BudgetDb.CompanyId, Year, BudgetDb.UserId);
            ActualSnapshot.Forget(BudgetDb.CompanyId, Year);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                return;
            }
            Info(Text("Fiili veri yazıldı."));
            LoadHeaders();
        }

        void Delete()
        {
            if (!CanUpdateActual)
            {
                Warn(Text("Fiili veri güncelleme yetkisi yok."));
                return;
            }
            DataRow row = CurrentGridRow("HeaderGrid");
            if (row == null || row.RowState == DataRowState.Detached || row.RowState == DataRowState.Deleted)
            {
                Warn(Text("Silinecek küme yok."));
                return;
            }
            if (!Confirm(Text("Seçilen fiili küme silinsin mi?")))
                return;
            int deletedYear = Convert.ToInt32(row["FiscalYear"]);
            string error = ActualValueStore.Delete(BudgetDb.CompanyId, Convert.ToInt64(row["RecId"]), BudgetDb.UserId);
            ActualSnapshot.Forget(BudgetDb.CompanyId, deletedYear);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                return;
            }
            Info(Text("Küme silindi."));
            LoadHeaders();
        }

        void Export()
        {
            if (Headers == null || Headers.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            long id = SelectedHeaderId();
            if (id <= 0)
            {
                Warn(Text("Aktarılacak veri yok."));
                return;
            }
            try
            {
                using (XLWorkbook book = new XLWorkbook())
                {
                    ExcelWrite.WriteGrid(book.Worksheets.Add("Kümeler"), WithoutRecId(Headers), (row, column) => ExcelNumberKind.Text);
                    WriteTable(book, "Fatura", Lines(id, 0));
                    WriteTable(book, "İrsaliye", Lines(id, 1));
                    WriteTable(book, "Kategori", Lines(id, 2));
                    WriteTable(book, "Gelir", Lines(id, 3));
                    WriteTable(book, "Gider", Lines(id, 4));
                    WriteTable(book, "Kur", Lines(id, 5));
                    WriteTable(book, "Sabit Kıymet", Lines(id, 6));
                    ExcelWrite.Open(book, "GercekDegerler.xlsx");
                }
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        static DataTable WithoutRecId(DataTable source)
        {
            DataTable copy = source.Copy();
            if (copy.Columns.Contains("RecId"))
                copy.Columns.Remove("RecId");
            return copy;
        }

        static void WriteTable(XLWorkbook book, string name, DataTable table)
        {
            if (table == null || table.Rows.Count == 0)
                return;
            ExcelWrite.WriteGrid(book.Worksheets.Add(name), table, Kind);
        }

        static ExcelNumberKind Kind(DataRow row, string column)
        {
            if (column == "Quantity")
                return ExcelNumberKind.Quantity;
            if (column == "Debit" || column == "Credit" || column == "Amount")
                return ExcelNumberKind.Money;
            if (column == "UnitPrice" || column == "ForexDebit" || column == "ForexCredit" || column == "ForexRate")
                return ExcelNumberKind.Forex;
            return ExcelNumberKind.Text;
        }

        void LoadHeaders()
        {
            _shownId = -1;
            _shownTab = -1;
            _tabLines.Clear();
            try
            {
                Headers = BudgetDb.Query("Erp_BudgetActual", @"
SELECT a.RecId,
       a.BudgetNo,
       a.FiscalYear,
       a.StartDate,
       a.EndDate,
       CASE WHEN ISNULL(a.IsApproved, 0) = 1 THEN N'Hazır' ELSE N'Hazırlanıyor' END AS StateName,
       a.ApprovedAt,
       a.Explanation,
       a.SpecialCode
  FROM Erp_BudgetActual a WITH (NOLOCK)
 WHERE a.CompanyId = @CompanyId
   AND ISNULL(a.IsDeleted, 0) = 0
 ORDER BY a.FiscalYear DESC, a.RecId DESC",
                    BudgetDb.Args("CompanyId", BudgetDb.CompanyId));
            }
            catch (Exception ex)
            {
                Headers = new DataTable("Erp_BudgetActual");
                BlankTabs();
                StatusText = ex.Message;
                OnPropertyChanged(nameof(HeadersView));
                return;
            }

            OnPropertyChanged(nameof(HeadersView));
            if (Headers.Rows.Count == 0)
            {
                BlankTabs();
                StatusText = SLanguage.GetString("Yayınlanmış gerçek değer kaydı yok.");
                return;
            }
            if (_linesReady)
                ShowActiveTab();
        }

        /// <summary>
        /// Açılışta yalnız görünen sekme okunur. Diğer sekmeler ilk seçildiğinde gelir.
        /// </summary>
        void ShowActiveTab()
        {
            if (_busy)
                return;
            if (Headers == null || Headers.Rows.Count == 0)
            {
                BlankTabs();
                StatusText = SLanguage.GetString("Yayınlanmış gerçek değer kaydı yok.");
                return;
            }

            long id = SelectedHeaderId();
            int tab = SelectedTab();
            if (id == _shownId && tab == _shownTab)
                return;

            _busy = true;
            try
            {
                if (id != _shownId)
                {
                    _tabLines.Clear();
                    _shownId = id;
                    _shownTab = -1;
                    BlankTabs();
                }
                if (id <= 0)
                {
                    _shownTab = tab;
                    return;
                }

                DataTable lines = Lines(id, tab);
                _shownTab = tab;
                ApplyTab(tab, lines);
                StatusText = string.Format(
                    SLanguage.GetString("{0} fiili küme. {1}: {2} satır."),
                    Headers.Rows.Count,
                    TabCaption(tab),
                    lines.Rows.Count);
            }
            catch (Exception ex)
            {
                _shownTab = -1;
                StatusText = ex.Message;
                Warn(ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        DataTable Lines(long id, int tab)
        {
            DataTable table;
            if (_shownId == id && _tabLines.TryGetValue(tab, out table))
                return table;
            table = BudgetDb.Query("ActualValueLine", TabSql(tab), BudgetDb.Args(
                "BudgetActualId", id,
                "UnitItemId", BudgetSettings.ActualTonnageUnitItemId));
            if (_shownId == id)
                _tabLines[tab] = table;
            return table;
        }

        long SelectedHeaderId()
        {
            DataRow row = CurrentGridRow("HeaderGrid");
            if ((row == null || row.RowState == DataRowState.Detached || row.RowState == DataRowState.Deleted)
                && Headers != null && Headers.Rows.Count > 0)
                row = Headers.Rows[0];
            if (row == null || row.RowState == DataRowState.Detached || row.RowState == DataRowState.Deleted)
                return 0L;
            return Convert.ToInt64(row["RecId"]);
        }

        int SelectedTab()
        {
            LiveTabControl tabs = FCtrl<LiveTabControl>("LineTabs");
            if (tabs == null || tabs.SelectedIndex < 0)
                return 0;
            return tabs.SelectedIndex;
        }

        void ApplyTab(int tab, DataTable table)
        {
            DataView view = (table ?? new DataTable("ActualValueLine")).DefaultView;
            switch (tab)
            {
                case 0:
                    InvoiceItemsView = view;
                    OnPropertyChanged(nameof(InvoiceItemsView));
                    DressLater("InvoiceGrid");
                    break;
                case 1:
                    DespatchItemsView = view;
                    OnPropertyChanged(nameof(DespatchItemsView));
                    DressLater("DespatchGrid");
                    break;
                case 2:
                    CategoryItemsView = view;
                    OnPropertyChanged(nameof(CategoryItemsView));
                    DressLater("CategoryGrid");
                    break;
                case 3:
                    IncomeItemsView = view;
                    OnPropertyChanged(nameof(IncomeItemsView));
                    DressLater("IncomeGrid");
                    break;
                case 4:
                    ExpenseItemsView = view;
                    OnPropertyChanged(nameof(ExpenseItemsView));
                    DressLater("ExpenseGrid");
                    break;
                case 5:
                    ForexItemsView = view;
                    OnPropertyChanged(nameof(ForexItemsView));
                    DressLater("ForexGrid");
                    break;
                default:
                    AssetItemsView = view;
                    OnPropertyChanged(nameof(AssetItemsView));
                    DressLater("AssetGrid");
                    break;
            }
        }

        void BlankTabs()
        {
            InvoiceItemsView = new DataTable().DefaultView;
            DespatchItemsView = new DataTable().DefaultView;
            CategoryItemsView = new DataTable().DefaultView;
            IncomeItemsView = new DataTable().DefaultView;
            ExpenseItemsView = new DataTable().DefaultView;
            ForexItemsView = new DataTable().DefaultView;
            AssetItemsView = new DataTable().DefaultView;
            OnPropertyChanged(nameof(InvoiceItemsView));
            OnPropertyChanged(nameof(DespatchItemsView));
            OnPropertyChanged(nameof(CategoryItemsView));
            OnPropertyChanged(nameof(IncomeItemsView));
            OnPropertyChanged(nameof(ExpenseItemsView));
            OnPropertyChanged(nameof(ForexItemsView));
            OnPropertyChanged(nameof(AssetItemsView));
        }

        static string TabCaption(int tab)
        {
            switch (tab)
            {
                case 0: return SLanguage.GetString("Fatura");
                case 1: return SLanguage.GetString("İrsaliye");
                case 2: return SLanguage.GetString("Kategori");
                case 3: return SLanguage.GetString("Gelir");
                case 4: return SLanguage.GetString("Gider");
                case 5: return SLanguage.GetString("Kur");
                default: return SLanguage.GetString("Sabit Kıymet");
            }
        }

        static string TabSql(int tab)
        {
            const string where = @"
 WHERE i.BudgetActualId = @BudgetActualId
   AND i.ItemType = {0}
   AND ISNULL(i.IsDeleted, 0) = 0
 ORDER BY i.FiscalMonth, i.ItemOrderNo";
            switch (tab)
            {
                case 1:
                    return @"
SELECT i.ItemOrderNo, i.FiscalMonth, i.ReceiptNo, i.StartDate,
       ISNULL(ca.CurrentAccountCode, N'') AS CurrentAccountCode,
       ISNULL(ca.CurrentAccountName, N'') AS CurrentAccountName,
       ISNULL(cat.CategoryName, N'') AS CategoryName,
       i.ServiceCode, i.Quantity,
       ISNULL(ui.UnitCode, ISNULL(u.SetCode, N'')) AS UnitCode,
       i.Amount, i.UnitPrice, i.BudgetGroupCode
  FROM Erp_BudgetActualItem i WITH (NOLOCK)
  LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId AND ISNULL(ca.IsDeleted, 0) = 0
  LEFT JOIN Erp_Category cat WITH (NOLOCK) ON cat.RecId = i.CategoryId AND ISNULL(cat.IsDeleted, 0) = 0
  LEFT JOIN Meta_UnitSet u WITH (NOLOCK) ON u.RecId = i.UnitId AND ISNULL(u.IsDeleted, 0) = 0
  LEFT JOIN Meta_UnitSetItem ui WITH (NOLOCK) ON ui.RecId = @UnitItemId AND ui.UnitSetId = i.UnitId"
                        + string.Format(where, 5);
                case 2:
                    return @"
SELECT i.FiscalMonth,
       ISNULL(cat.CategoryName, N'') AS CategoryName,
       SUM(ISNULL(i.Quantity, 0)) AS Quantity,
       SUM(ISNULL(i.Amount, 0)) AS Amount
  FROM Erp_BudgetActualItem i WITH (NOLOCK)
  LEFT JOIN Erp_Category cat WITH (NOLOCK) ON cat.RecId = i.CategoryId AND ISNULL(cat.IsDeleted, 0) = 0
 WHERE i.BudgetActualId = @BudgetActualId
   AND i.ItemType = 5
   AND ISNULL(i.IsDeleted, 0) = 0
 GROUP BY i.FiscalMonth, ISNULL(cat.CategoryName, N'')
 ORDER BY i.FiscalMonth, CategoryName";
                case 3:
                    return @"
SELECT i.ItemOrderNo, i.FiscalMonth, i.ReceiptNo, i.StartDate,
       i.AccountCode, i.AccountName, i.Debit, i.Credit, i.BudgetGroupCode
  FROM Erp_BudgetActualItem i WITH (NOLOCK)"
                        + string.Format(where, 2);
                case 4:
                    return @"
SELECT i.ItemOrderNo, i.FiscalMonth, i.ReceiptNo, i.StartDate,
       i.AccountCode, i.CostCenterCode, i.ProjectCode,
       i.Debit, i.Credit, i.BudgetGroupCode, i.AccountGroupCode
  FROM Erp_BudgetActualItem i WITH (NOLOCK)"
                        + string.Format(where, 3);
                case 5:
                    return @"
SELECT i.ItemOrderNo, i.FiscalMonth,
       ISNULL(f.ForexCode, N'') AS ForexCode, i.ForexRate
  FROM Erp_BudgetActualItem i WITH (NOLOCK)
  LEFT JOIN Meta_Forex f WITH (NOLOCK) ON f.RecId = i.ForexId AND ISNULL(f.IsDeleted, 0) = 0"
                        + string.Format(where, 4);
                case 6:
                    return @"
SELECT i.ItemOrderNo, i.FiscalMonth,
       ISNULL(inv.InventoryCode, ISNULL(i.ServiceCode, N'')) AS InventoryCode,
       ISNULL(inv.InventoryName, ISNULL(i.ServiceName, N'')) AS InventoryName,
       i.AccountCode, i.ProjectCode, i.Amount
  FROM Erp_BudgetActualItem i WITH (NOLOCK)
  LEFT JOIN Erp_Inventory inv WITH (NOLOCK) ON inv.RecId = i.InventoryId AND ISNULL(inv.IsDeleted, 0) = 0"
                        + string.Format(where, 6);
                default:
                    return @"
SELECT i.ItemOrderNo, i.FiscalMonth, i.ReceiptNo, i.StartDate,
       ISNULL(ca.CurrentAccountCode, N'') AS CurrentAccountCode,
       ISNULL(ca.CurrentAccountName, N'') AS CurrentAccountName,
       i.ServiceCode, i.Quantity,
       ISNULL(ui.UnitCode, ISNULL(u.SetCode, N'')) AS UnitCode,
       i.Amount, i.UnitPrice, i.BudgetGroupCode
  FROM Erp_BudgetActualItem i WITH (NOLOCK)
  LEFT JOIN Erp_CurrentAccount ca WITH (NOLOCK) ON ca.RecId = i.CurrentAccountId AND ISNULL(ca.IsDeleted, 0) = 0
  LEFT JOIN Meta_UnitSet u WITH (NOLOCK) ON u.RecId = i.UnitId AND ISNULL(u.IsDeleted, 0) = 0
  LEFT JOIN Meta_UnitSetItem ui WITH (NOLOCK) ON ui.RecId = @UnitItemId AND ui.UnitSetId = i.UnitId"
                        + string.Format(where, 1);
            }
        }

        void WireTabs()
        {
            if (_tabsWired)
                return;
            DXTabControl pages = FCtrl<LiveTabControl>("LineTabs");
            if (pages == null)
                return;
            pages.SelectionChanged += (s, e) => OnTabChanged();
            _tabsWired = true;
        }

        void DressNumbers()
        {
            Dress("HeaderGrid");
            Dress("InvoiceGrid");
            Dress("DespatchGrid");
            Dress("CategoryGrid");
            Dress("IncomeGrid");
            Dress("ExpenseGrid");
            Dress("ForexGrid");
            Dress("AssetGrid");
        }

        void Dress(string name)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(name);
            if (grid == null)
                return;
            if (grid.View is TableView view)
            {
                view.AllowColumnFiltering = true;
                view.ShowAutoFilterRow = true;
            }
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                column.AllowColumnFiltering = DefaultBoolean.True;
            }
            grid.CustomColumnDisplayText -= OnNumberDisplay;
            grid.CustomColumnDisplayText += OnNumberDisplay;
            foreach (GridColumn column in grid.Columns)
            {
                string format = NumberFormat(column.FieldName);
                if (format == null || format[0] == 'd')
                    continue;
                column.EditSettings = new TextEditSettings
                {
                    DisplayFormat = format,
                    HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right
                };
            }
        }

        void OnNumberDisplay(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (e.Column == null || e.Value == null || e.Value == DBNull.Value)
                return;
            string format = NumberFormat(e.Column.FieldName);
            if (format == null || format[0] == 'd')
                return;
            if (!(e.Value is decimal value))
            {
                try
                {
                    value = Convert.ToDecimal(e.Value);
                }
                catch (Exception)
                {
                    return;
                }
            }
            e.DisplayText = value.ToString(format, BudgetManagementConsts.Turkish);
        }

        static string NumberFormat(string field)
        {
            if (field == "Quantity")
                return "n3";
            if (field == "Amount" || field == "Debit" || field == "Credit")
                return "n2";
            if (field == "UnitPrice" || field == "ForexRate")
                return "n4";
            if (field == "StartDate" || field == "EndDate")
                return "dd.MM.yyyy";
            if (field == "ApprovedAt")
                return "dd.MM.yyyy HH:mm";
            return null;
        }

        void DressLater(string name)
        {
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(() => Dress(name)), DispatcherPriority.Loaded);
        }
    }
}
