using System;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using DevExpress.Xpf.Grid.Themes;
using Prism.Ioc;
using Sentez.Common.Commands;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class AssetBudgetTab
    {
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public Geometry Icon { get; set; }
    }

    public class AssetBudgetBoardPM : BudgetPMBase
    {
        const string GridName = "gridAssetBudget";
        const string FootName = "gridAssetBudgetFoot";
        AssetBudgetEngine.Raw _raw = new AssetBudgetEngine.Raw();
        AssetBudgetEngine.Result _result = new AssetBudgetEngine.Result();
        AssetBudgetEngine.Page _page = new AssetBudgetEngine.Page();
        DataTable _body = new DataTable();
        bool _ready;
        bool _tabGuard;
        bool _hooked;
        bool _syncing;
        decimal? _rate;
        bool _shared;
        ScrollViewer _bodyScroll;
        ScrollViewer _footScroll;

        public ObservableCollection<AssetBudgetTab> Tabs { get; } = new ObservableCollection<AssetBudgetTab>();
        public string TitleYear { get; private set; } = "";
        public string InfoText { get; private set; } = "";

        AssetBudgetTab _tab;
        public AssetBudgetTab SelectedTab
        {
            get { return _tab; }
            set
            {
                if (_tabGuard || ReferenceEquals(_tab, value))
                    return;
                _tab = value;
                OnPropertyChanged(nameof(SelectedTab));
                Present();
            }
        }

        string _rateText = "";
        public string RateText
        {
            get { return _rateText; }
            set
            {
                if (_rateText == value)
                    return;
                _rateText = value ?? "";
                OnPropertyChanged(nameof(RateText));
            }
        }

        public AssetBudgetBoardPM(IContainerExtension container) : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            for (int year = BudgetSettings.YearHigh(1); year >= BudgetSettings.YearLow(2015); year--)
                YearList.Add(year);
            Year = BudgetSettings.WorkingYear;
            PmTitle = Text(AssetBudgetEngine.Menu);
            TitleYear = Year.ToString(CultureInfo.InvariantCulture);
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3911, "AssetBudgetRevalueCommand", Text("Değerleme Hesapla"), p => Revalue(), null);
            CmdList.AddCmd(3914, "AssetBudgetShareCommand", Text("Gider Dağılımlarını Yap"), p => Share(), null);
            CmdList.AddCmd(3918, "AssetBudgetCreateCommand", Text("Bütçe oluştur"), p => CreateBudget(), null);
            CmdList.AddCmd(3916, "AssetBudgetBackCommand", Text("Önceki ekran"), p => OnCloseCommand(null), null);
            CmdList.AddCmd(3913, "AssetBudgetPreviewCommand", Text("Önizleme"), p => Preview(), null);
            CmdList.AddCmd(3915, "AssetBudgetPrintCommand", Text("Yazdır"), p => Preview(), null);
            CmdList.AddCmd(3917, "AssetBudgetShareTableCommand", Text("Ortak Gider Dağılım Tablosu"), p => ShowShare(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            _ready = true;
            Load();
        }

        protected override void OnYearChanged()
        {
            TitleYear = Year.ToString(CultureInfo.InvariantCulture);
            OnPropertyChanged(nameof(TitleYear));
            if (_ready)
                Load();
        }

        void Load()
        {
            try
            {
                _raw = AssetBudgetEngine.Load(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                _raw = new AssetBudgetEngine.Raw { Note = ex.Message };
            }
            Rebuild();
        }

        void Rebuild()
        {
            _result = AssetBudgetEngine.Build(_raw, Year, _rate, _shared);
            FillTabs();
        }

        void FillTabs()
        {
            string keep = _tab == null || string.IsNullOrEmpty(_tab.Key) ? "budget" : _tab.Key;
            _tabGuard = true;
            Tabs.Clear();
            foreach (AssetBudgetEngine.Page page in _result.Pages)
                Tabs.Add(new AssetBudgetTab { Key = page.Key, Title = page.Title, Icon = TabIcon(page.Key) });
            AssetBudgetTab next = Tabs.FirstOrDefault(tab => tab.Key == keep);
            if (next == null)
                next = Tabs.FirstOrDefault(tab => tab.Key == "total") ?? Tabs.FirstOrDefault();
            _tab = next;
            OnPropertyChanged(nameof(SelectedTab));
            _tabGuard = false;
            Present();
        }

        static Geometry TabIcon(string key)
        {
            switch (key)
            {
                case "budget": return IconBudget;
                case "report": return IconReport;
                case "account": return IconAccount;
                case "place": return IconPlace;
                case "life": return IconLife;
                case "total": return IconTotal;
                case "ending": return IconEnding;
                case "forex": return IconForex;
                default:
                    return key != null && key.Length > 0 && char.IsDigit(key[0]) ? IconAsset : IconReport;
            }
        }

        static Geometry Mark(string data)
        {
            Geometry geometry = Geometry.Parse(data);
            geometry.Freeze();
            return geometry;
        }

        static readonly Geometry IconBudget = Mark("M2,14 V9 H5.2 V14 M6.4,14 V6 H9.6 V14 M10.8,14 V3 H14 V14");
        static readonly Geometry IconReport = Mark("M3.5,2 H9.2 L13,5.8 V14 H3.5 Z M9.2,2 V5.8 H13 M5.5,8.2 H11 M5.5,11 H11");
        static readonly Geometry IconAccount = Mark("M2.5,2.5 H13.5 V13.5 H2.5 Z M2.5,6 H13.5 M6,6 V13.5");
        static readonly Geometry IconPlace = Mark("M8,1.6 C5.1,1.6 2.8,3.8 2.8,6.5 C2.8,9.8 8,14.6 8,14.6 C8,14.6 13.2,9.8 13.2,6.5 C13.2,3.8 10.9,1.6 8,1.6 Z M8,6.5 m-1.6,0 a1.6,1.6 0 1 0 3.2,0 a1.6,1.6 0 1 0 -3.2,0");
        static readonly Geometry IconLife = Mark("M3,4 H13 V14 H3 Z M3,7 H13 M5.5,2.2 V5.2 M10.5,2.2 V5.2");
        static readonly Geometry IconTotal = Mark("M2,5 L8,2 L14,5 L8,8 Z M2.5,9.2 L8,12.2 L13.5,9.2 M2.5,12 L8,15 L13.5,12");
        static readonly Geometry IconEnding = Mark("M8,2.2 A5.8,5.8 0 1 1 7.9,2.2 M8,4.8 V8.4 L10.7,10.3");
        static readonly Geometry IconForex = Mark("M2,4.8 H12.2 M9.2,2.2 L12.4,4.8 L9.2,7.4 M14,11.2 H3.8 M6.8,8.6 L3.6,11.2 L6.8,13.8");
        static readonly Geometry IconAsset = Mark("M2.2,14.2 V7.2 L8,2.6 L13.8,7.2 V14.2 H2.2 M6,14.2 V9.6 H10 V14.2");

        void Revalue()
        {
            decimal? rate;
            string error;
            if (!AssetBudgetEngine.TryRate(RateText, out rate, out error))
            {
                Warn(error);
                return;
            }
            _rate = rate;
            Rebuild();
        }

        void Share()
        {
            if (_raw.Shares == null || _raw.Shares.Count == 0)
            {
                Warn(string.IsNullOrEmpty(_raw.ShareNote) ? "812 hesap için dağıtım başlığı yok." : _raw.ShareNote);
                return;
            }
            _shared = true;
            Rebuild();
        }

        void CreateBudget()
        {
            var lines = AssetBudgetEngine.ReceiptLines(_raw, Year, _rate, _shared);
            if (lines.Count == 0)
            {
                Warn(Year.ToString(CultureInfo.InvariantCulture) + " için yazılacak amortisman tutarı yok.");
                return;
            }
            if (FixedAssetBudgetReceipt.Exists(BudgetDb.CompanyId, Year))
            {
                string ask = string.Format(CultureInfo.InvariantCulture, "Mevcutta {0} Yılına tanımlı bütçe oluşturulmuştur. Silmek istermisiniz.", Year);
                if (!Confirm(ask))
                    return;
            }
            string error = FixedAssetBudgetReceipt.Write(BudgetDb.CompanyId, Year, BudgetDb.UserId, lines);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                return;
            }
            Info(Year.ToString(CultureInfo.InvariantCulture) + " sabit kıymet bütçesi yazıldı. " + lines.Count.ToString("N0", CultureInfo.GetCultureInfo("tr-TR")) + " aylık satır. Bütçe tipi 33.");
        }

        void Present()
        {
            if (!_ready)
                return;
            string key = _tab == null ? "budget" : _tab.Key;
            _page = _result.Pages.FirstOrDefault(page => page.Key == key) ?? _result.Pages.FirstOrDefault() ?? new AssetBudgetEngine.Page();
            InfoText = string.IsNullOrEmpty(_page.Note) ? (_raw.Note ?? "") : _page.Note;
            OnPropertyChanged(nameof(InfoText));
            Bind();
        }

        void Bind()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            GridControl foot = FCtrl<GridControl>(FootName);
            if (grid == null || _page == null || _page.Columns == null)
                return;
            UseSelection(grid);
            UseSelection(foot);
            _bodyScroll = null;
            _footScroll = null;
            _body = TableOf(_page, false);
            DataTable footer = TableOf(_page, true);
            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.AutoWidth = false;
                    view.AllowColumnFiltering = true;
                    view.ShowAutoFilterRow = true;
                }
                grid.Columns.Add(SequenceColumn());
                foreach (AssetBudgetEngine.Column column in _page.Columns)
                    grid.Columns.Add(DataColumn(column));
                BudgetGridMenu.Bind(grid, _body.DefaultView);
                Hook(grid);
            }
            finally
            {
                grid.EndDataUpdate();
            }
            if (foot != null)
            {
                foot.Visibility = _page.HasFooter ? Visibility.Visible : Visibility.Collapsed;
                foot.BeginDataUpdate();
                try
                {
                    foot.ItemsSource = null;
                    foot.Columns.Clear();
                    if (foot.View is TableView footView)
                    {
                        footView.AllowEditing = false;
                        footView.ShowGroupPanel = false;
                        footView.ShowColumnHeaders = false;
                        footView.NavigationStyle = GridViewNavigationStyle.None;
                        footView.AutoWidth = false;
                        footView.AllowColumnFiltering = false;
                    }
                    foot.Columns.Add(new GridColumn
                    {
                        FieldName = "Sira",
                        Width = new GridColumnWidth(56),
                        Fixed = FixedStyle.Left,
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        CellStyle = Cell(false)
                    });
                    foreach (AssetBudgetEngine.Column column in _page.Columns)
                        foot.Columns.Add(DataColumn(column));
                    foot.ItemsSource = footer.DefaultView;
                }
                finally
                {
                    foot.EndDataUpdate();
                }
            }
            RefreshFooter();
        }

        void Hook(GridControl grid)
        {
            if (_hooked)
                return;
            _hooked = true;
            grid.FilterChanged += (sender, args) => RefreshFooter();
            grid.CustomUnboundColumnData += OnUnbound;
            grid.LayoutUpdated += (sender, args) => SyncFooter();
        }

        void OnUnbound(object sender, GridColumnDataEventArgs e)
        {
            if (!e.IsGetData || e.Column == null || e.Column.FieldName != "Sira")
                return;
            GridControl grid = sender as GridControl;
            if (grid == null)
                return;
            int handle = grid.GetRowHandleByListIndex(e.ListSourceRowIndex);
            if (!grid.IsValidRowHandle(handle))
            {
                e.Value = "";
                return;
            }
            int visible = grid.GetRowVisibleIndexByHandle(handle);
            e.Value = visible < 0 ? "" : (visible + 1).ToString(CultureInfo.InvariantCulture);
        }

        DataTable TableOf(AssetBudgetEngine.Page page, bool footer)
        {
            DataTable table = new DataTable();
            table.Columns.Add("Look");
            table.Columns.Add("InTotal", typeof(int));
            table.Columns.Add("Sira");
            foreach (AssetBudgetEngine.Column column in page.Columns)
            {
                if (!table.Columns.Contains(column.Field))
                    table.Columns.Add(column.Field);
                if (column.Amount && !table.Columns.Contains("N_" + column.Field))
                    table.Columns.Add("N_" + column.Field, typeof(decimal));
            }
            if (footer)
            {
                DataRow row = table.NewRow();
                row["Look"] = "Footer";
                row["InTotal"] = 0;
                row["Sira"] = "";
                if (table.Columns.Contains(page.FooterField))
                    row[page.FooterField] = page.FooterText ?? "";
                table.Rows.Add(row);
                return table;
            }
            foreach (AssetBudgetEngine.Line line in page.Lines)
            {
                DataRow row = table.NewRow();
                row["Look"] = line.Look ?? "";
                row["InTotal"] = line.Count ? 1 : 0;
                foreach (AssetBudgetEngine.Column column in page.Columns)
                {
                    string text;
                    row[column.Field] = line.Values != null && line.Values.TryGetValue(column.Field, out text) ? text : "";
                    if (column.Amount)
                    {
                        decimal number;
                        row["N_" + column.Field] = line.Numbers != null && line.Numbers.TryGetValue(column.Field, out number) ? number : 0m;
                    }
                }
                table.Rows.Add(row);
            }
            return table;
        }

        void RefreshFooter()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            GridControl foot = FCtrl<GridControl>(FootName);
            if (grid == null || foot == null || _page == null || !_page.HasFooter)
                return;
            DataView view = foot.ItemsSource as DataView;
            if (view == null || view.Count == 0)
                return;
            DataRow row = view[0].Row;
            bool filtered = !ReferenceEquals(grid.FilterCriteria, null);
            foreach (AssetBudgetEngine.Column column in _page.Columns)
            {
                if (!column.Amount)
                    continue;
                decimal total = 0m;
                if (!filtered)
                {
                    foreach (DataRow source in _body.Rows)
                    {
                        if (ToInt(source["InTotal"]) == 0)
                            continue;
                        total += ToDec(source["N_" + column.Field]);
                    }
                }
                else
                {
                    for (int i = 0; i < grid.VisibleRowCount; i++)
                    {
                        DataRowView source = grid.GetRow(grid.GetRowHandleByVisibleIndex(i)) as DataRowView;
                        if (source == null || ToInt(source["InTotal"]) == 0)
                            continue;
                        total += ToDec(source["N_" + column.Field]);
                    }
                }
                row[column.Field] = total == 0m ? "" : total.ToString("N2", CultureInfo.GetCultureInfo("tr-TR"));
            }
            if (_body.Columns.Contains(_page.FooterField))
                row[_page.FooterField] = _page.FooterText ?? "";
            row["Sira"] = "";
            foot.RefreshData();
        }

        void SyncFooter()
        {
            if (_syncing)
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            GridControl foot = FCtrl<GridControl>(FootName);
            if (grid == null || foot == null || foot.Visibility != Visibility.Visible || foot.Columns.Count != grid.Columns.Count)
                return;
            _syncing = true;
            try
            {
                for (int i = 0; i < grid.Columns.Count; i++)
                {
                    if (foot.Columns[i].Width != grid.Columns[i].Width)
                        foot.Columns[i].Width = grid.Columns[i].Width;
                }
                _bodyScroll = _bodyScroll ?? FindScroll(grid);
                _footScroll = _footScroll ?? FindScroll(foot);
                if (_bodyScroll != null && _footScroll != null && Math.Abs(_footScroll.HorizontalOffset - _bodyScroll.HorizontalOffset) > 0.5)
                    _footScroll.ScrollToHorizontalOffset(_bodyScroll.HorizontalOffset);
                if (_bodyScroll != null)
                {
                    double bar = _bodyScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0d;
                    if (Math.Abs(foot.Margin.Right - bar) > 0.5)
                        foot.Margin = new Thickness(0, 0, bar, 0);
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        static ScrollViewer FindScroll(DependencyObject root)
        {
            ScrollViewer best = null;
            double width = -1;
            Walk(root, ref best, ref width);
            return best;
        }

        static void Walk(DependencyObject node, ref ScrollViewer best, ref double width)
        {
            if (node == null)
                return;
            int count = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(node, i);
                ScrollViewer viewer = child as ScrollViewer;
                if (viewer != null && viewer.ActualWidth > width)
                {
                    best = viewer;
                    width = viewer.ActualWidth;
                }
                Walk(child, ref best, ref width);
            }
        }

        static GridColumn SequenceColumn()
        {
            return new GridColumn
            {
                FieldName = "Sira",
                Header = "Sıra",
                UnboundType = UnboundColumnType.String,
                Width = new GridColumnWidth(56),
                Fixed = FixedStyle.Left,
                AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                ReadOnly = true,
                CellStyle = Cell(false)
            };
        }

        static GridColumn DataColumn(AssetBudgetEngine.Column column)
        {
            return new GridColumn
            {
                FieldName = column.Field,
                Header = column.Caption,
                Width = new GridColumnWidth(column.Width),
                Fixed = column.Frozen ? FixedStyle.Left : FixedStyle.None,
                AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                ReadOnly = true,
                CellStyle = Cell(column.Amount)
            };
        }

        static Style Cell(bool amount)
        {
            Style style = new Style(typeof(LightweightCellEditor));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, amount ? HorizontalAlignment.Right : HorizontalAlignment.Left));
            Paint(style, "End", "#FDE68A", "#111827", FontWeights.Normal);
            Paint(style, "Share", "#BBF7D0", "#111827", FontWeights.Normal);
            Paint(style, "Group", "#F1F5F9", "#111827", FontWeights.SemiBold);
            Paint(style, "Footer", "#DBEAFE", "#111827", FontWeights.Bold);
            Paint(style, "Navy", "#1E3A5F", "#FFFFFF", FontWeights.SemiBold);
            foreach (SelectionState state in new[] { SelectionState.Focused, SelectionState.Selected, SelectionState.FocusedAndSelected })
            {
                Trigger selected = new Trigger { Property = LightweightCellEditor.SelectionStateProperty, Value = state };
                selected.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#93C5FD")));
                selected.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#0F172A")));
                style.Triggers.Add(selected);
            }
            return style;
        }

        static void UseSelection(GridControl grid)
        {
            if (grid == null)
                return;
#pragma warning disable CS0618
            string theme = ThemeManager.ApplicationThemeName;
#pragma warning restore CS0618
            SolidColorBrush fill = Brush("#93C5FD");
            SolidColorBrush text = Brush("#0F172A");
            foreach (GridRowThemeKeys key in new[]
            {
                GridRowThemeKeys.BorderFocusedBrush,
                GridRowThemeKeys.BorderSelectedBrush,
                GridRowThemeKeys.BorderUnfocusedBrush,
                GridRowThemeKeys.CellBorderFocusedBrush,
                GridRowThemeKeys.HoverBackground,
                GridRowThemeKeys.SelectionRectangleBackground
            })
                grid.Resources[ThemeKey(key, theme)] = fill;
            foreach (GridRowThemeKeys key in new[]
            {
                GridRowThemeKeys.TextFocusedBrush,
                GridRowThemeKeys.TextRowSelectedBrush,
                GridRowThemeKeys.CellTextFocusedBrush,
                GridRowThemeKeys.HoverForeground
            })
                grid.Resources[ThemeKey(key, theme)] = text;
            grid.Resources[ThemeKey(GridRowThemeKeys.CellBorderFocusedBorderBrush, theme)] = Brush("#2563EB");
            if (grid.View is TableView view)
                view.RowStyle = SelectedRowStyle;
        }

        static readonly Style SelectedRowStyle = BuildSelectedRowStyle();

        static Style BuildSelectedRowStyle()
        {
            Style style = new Style(typeof(RowControl));
            foreach (SelectionState state in new[] { SelectionState.Focused, SelectionState.Selected, SelectionState.FocusedAndSelected })
            {
                Trigger selected = new Trigger { Property = RowControl.SelectionStateProperty, Value = state };
                selected.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#93C5FD")));
                selected.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#0F172A")));
                style.Triggers.Add(selected);
            }
            return style;
        }

        static object ThemeKey(GridRowThemeKeys key, string theme)
        {
            return new GridRowThemeKeyExtension { ResourceKey = key, ThemeName = theme }.ProvideValue(null);
        }

        static void Paint(Style style, string key, string back, string fore, FontWeight weight)
        {
            DataTrigger trigger = new DataTrigger { Binding = new Binding("RowData.Row.Look"), Value = key };
            trigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(back)));
            trigger.Setters.Add(new Setter(Control.ForegroundProperty, Brush(fore)));
            trigger.Setters.Add(new Setter(Control.FontWeightProperty, weight));
            style.Triggers.Add(trigger);
        }

        static SolidColorBrush Brush(string hex)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        void ShowShare()
        {
            AssetBudgetEngine.Page page = _result.Distribution ?? new AssetBudgetEngine.Page();
            GridControl grid = new GridControl { SelectionMode = MultiSelectMode.Row };
            grid.View = new TableView { AllowEditing = false, ShowGroupPanel = false, NavigationStyle = GridViewNavigationStyle.Row, AutoWidth = false };
            UseSelection(grid);
            DataTable table = TableOf(page, false);
            foreach (AssetBudgetEngine.Column column in page.Columns)
                grid.Columns.Add(DataColumn(column));
            grid.ItemsSource = table.DefaultView;
            Window window = new Window
            {
                Title = "Ortak Gider Dağılım Tablosu",
                Width = 1100,
                Height = 640,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new DockPanel()
            };
            DockPanel panel = (DockPanel)window.Content;
            TextBlock note = new TextBlock { Margin = new Thickness(12, 8, 12, 8), TextWrapping = TextWrapping.Wrap, Foreground = Brush("#1D4ED8"), Text = page.Note ?? "" };
            DockPanel.SetDock(note, Dock.Top);
            panel.Children.Add(note);
            panel.Children.Add(grid);
            window.ShowDialog();
        }

        void Preview()
        {
            if (_page == null || _page.Lines == null || _page.Lines.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }
            GridControl grid = FCtrl<GridControl>(GridName);
            string path = ExcelWrite.Prepare("Sabit Kıymet Bütçe");
            using (XLWorkbook book = new XLWorkbook())
            {
                string sheet = string.IsNullOrEmpty(_page.Title) ? "Sayfa" : _page.Title;
                foreach (char bad in new[] { '\\', '/', '*', '?', ':', '[', ']' })
                    sheet = sheet.Replace(bad, ' ');
                if (sheet.Length > 31)
                    sheet = sheet.Substring(0, 31);
                IXLWorksheet ws = book.Worksheets.Add(sheet);
                ws.Cell(1, 1).Value = "Sıra";
                for (int c = 0; c < _page.Columns.Count; c++)
                    ws.Cell(1, c + 2).Value = _page.Columns[c].Caption ?? "";
                int rowNo = 2;
                if (grid == null)
                {
                    int sira = 1;
                    foreach (AssetBudgetEngine.Line line in _page.Lines)
                        WriteExcel(ws, rowNo++, sira++, line);
                }
                else
                {
                    for (int i = 0; i < grid.VisibleRowCount; i++)
                    {
                        int handle = grid.GetRowHandleByVisibleIndex(i);
                        int list = grid.GetListIndexByRowHandle(handle);
                        if (list < 0 || list >= _page.Lines.Count)
                            continue;
                        WriteExcel(ws, rowNo++, i + 1, _page.Lines[list]);
                    }
                }
                if (_page.HasFooter)
                {
                    ws.Cell(rowNo, 2 + ColumnIndex(_page.FooterField)).Value = _page.FooterText ?? "";
                    for (int c = 0; c < _page.Columns.Count; c++)
                    {
                        if (!_page.Columns[c].Amount)
                            continue;
                        decimal total = 0m;
                        if (grid != null && !ReferenceEquals(grid.FilterCriteria, null))
                        {
                            for (int i = 0; i < grid.VisibleRowCount; i++)
                            {
                                DataRowView source = grid.GetRow(grid.GetRowHandleByVisibleIndex(i)) as DataRowView;
                                if (source == null || ToInt(source["InTotal"]) == 0)
                                    continue;
                                total += ToDec(source["N_" + _page.Columns[c].Field]);
                            }
                        }
                        else
                        {
                            foreach (AssetBudgetEngine.Line line in _page.Lines)
                            {
                                if (!line.Count)
                                    continue;
                                decimal number;
                                if (line.Numbers != null && line.Numbers.TryGetValue(_page.Columns[c].Field, out number))
                                    total += number;
                            }
                        }
                        IXLCell cell = ws.Cell(rowNo, c + 2);
                        WriteAmount(cell, total);
                        cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DBEAFE");
                        cell.Style.Font.Bold = true;
                    }
                }
                ReportStamp.Save(book, path);
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        void WriteExcel(IXLWorksheet ws, int rowNo, int sira, AssetBudgetEngine.Line line)
        {
            ws.Cell(rowNo, 1).Value = sira;
            for (int c = 0; c < _page.Columns.Count; c++)
            {
                IXLCell cell = ws.Cell(rowNo, c + 2);
                if (_page.Columns[c].Amount)
                {
                    decimal number;
                    WriteAmount(cell, line.Numbers != null && line.Numbers.TryGetValue(_page.Columns[c].Field, out number) ? number : 0m);
                }
                else
                {
                    string value;
                    cell.Value = line.Values != null && line.Values.TryGetValue(_page.Columns[c].Field, out value) ? value : "";
                }
                if (line.Look == "Footer")
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DBEAFE");
                else if (line.Look == "End")
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FDE68A");
                else if (line.Look == "Share")
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#BBF7D0");
                else if (line.Look == "Group")
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F1F5F9");
                else if (line.Look == "Navy")
                {
                    cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#1E3A5F");
                    cell.Style.Font.FontColor = XLColor.White;
                    cell.Style.Font.Bold = true;
                }
            }
        }

        static void WriteAmount(IXLCell cell, decimal number)
        {
            if (number == 0m)
                return;
            cell.Style.NumberFormat.Format = "#,##0.00";
            cell.Value = number;
        }

        int ColumnIndex(string field)
        {
            for (int i = 0; i < _page.Columns.Count; i++)
            {
                if (_page.Columns[i].Field == field)
                    return i;
            }
            return 0;
        }
    }
}
