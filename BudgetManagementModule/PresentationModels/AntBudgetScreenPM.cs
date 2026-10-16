using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// ANT bütçe menü ekranı: klasik rapor kabuğu yok; tablo + proje sekmeleri (AntBudgetPage).
    /// </summary>
    public abstract class AntBudgetScreenPM : BudgetPMBase
    {
        const string GridName = "gridAntBudget";

        readonly AntBudgetPage _page;
        WorkbookContext _context;
        WorkbookResult _current;
        Dictionary<string, WorkbookColumn> _columns = new Dictionary<string, WorkbookColumn>(StringComparer.Ordinal);
        bool _syncingTabs;

        public ObservableCollection<WorkbookSubTab> SubTabs { get; } = new ObservableCollection<WorkbookSubTab>();

        WorkbookSubTab _selectedTab;
        public WorkbookSubTab SelectedTab
        {
            get { return _selectedTab; }
            set
            {
                if (_selectedTab == value)
                    return;
                _selectedTab = value;
                OnPropertyChanged(nameof(SelectedTab));
                if (_syncingTabs || _context == null || value == null)
                    return;
                _context.State.SubTab = value.Key ?? string.Empty;
                Rebuild(false);
            }
        }

        public bool HasSubTabs => SubTabs.Count > 0;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        protected AntBudgetScreenPM(IContainerExtension container, AntBudgetKind kind)
            : base(container)
        {
            _page = new AntBudgetPage(kind);
        }

        public override void Init()
        {
            base.Init();
            YearList.Clear();
            int max = DateTime.Today.Year + 1;
            for (int y = max; y >= 2015; y--)
                YearList.Add(y);
            Year = DateTime.Today.Year;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3822, "AntBudgetRefreshCommand", Text("Yenile"), p => Rebuild(true), null);
            CmdList.AddCmd(3823, "AntBudgetExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = _page.Title;
            Rebuild(true);
        }

        protected override void OnYearChanged()
        {
            if (ActiveViewControl != null)
                Rebuild(true);
        }

        void Rebuild(bool resetCache)
        {
            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0)
            {
                _current = null;
                SubTabs.Clear();
                OnPropertyChanged(nameof(HasSubTabs));
                BindGrid(null);
                StatusText = Text("Şirket seçili değil.");
                return;
            }

            string keepTab = _context != null && !resetCache
                ? (_context.State.SubTab ?? string.Empty)
                : (_selectedTab?.Key ?? string.Empty);

            if (resetCache || _context == null || _context.CompanyId != companyId || _context.Year != Year)
            {
                _context = new WorkbookContext
                {
                    CompanyId = companyId,
                    Year = Year,
                    State = new WorkbookState
                    {
                        Span = WorkbookSpan.Monthly,
                        SubTab = keepTab
                    }
                };
            }
            else
                _context.State.SubTab = keepTab;

            try
            {
                _current = _page.Build(_context);
            }
            catch (Exception ex)
            {
                StatusText = Text("Veri okunamadı.") + " " + ex.Message;
                Warn(StatusText);
                return;
            }

            _syncingTabs = true;
            try
            {
                SubTabs.Clear();
                foreach (WorkbookSubTab tab in _current.SubTabs)
                    SubTabs.Add(tab);
                OnPropertyChanged(nameof(HasSubTabs));

                WorkbookSubTab selected = SubTabs.FirstOrDefault(t => t.Key == (_current.SubTab ?? string.Empty))
                    ?? SubTabs.FirstOrDefault();
                if (selected != null && (_current.SubTab ?? string.Empty) != (selected.Key ?? string.Empty))
                {
                    _context.State.SubTab = selected.Key ?? string.Empty;
                    _current = _page.Build(_context);
                }
                _selectedTab = selected;
                OnPropertyChanged(nameof(SelectedTab));
            }
            finally
            {
                _syncingTabs = false;
            }

            PmTitle = _current.Title;
            BindGrid(_current);
            StatusText = string.Format(CultureInfo.GetCultureInfo("tr-TR"),
                "{0}: {1} satır. Yıl {2}. GD01 onaylı bütçe; fiili yok.",
                _page.Title, _current.Table?.Rows.Count ?? 0, Year);
            if (!string.IsNullOrWhiteSpace(_current.Note))
                StatusText = StatusText + " " + _current.Note;
        }

        void BindGrid(WorkbookResult result)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid == null)
                return;

            grid.BeginDataUpdate();
            try
            {
                grid.ItemsSource = null;
                grid.Columns.Clear();
                _columns.Clear();
                if (result == null)
                    return;

                if (grid.View is TableView view)
                {
                    view.AllowEditing = false;
                    view.ShowGroupPanel = false;
                    view.NavigationStyle = GridViewNavigationStyle.Row;
                    view.RowStyle = RowStyle(WorkbookTheme.Place);
                }

                string headerBack = WorkbookPalette.HeaderBack(WorkbookTheme.Place);
                string headerFore = WorkbookPalette.HeaderFore(WorkbookTheme.Place);
                foreach (WorkbookColumn column in result.Columns)
                {
                    _columns[column.Field] = column;
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                        AllowColumnFiltering = DevExpress.Utils.DefaultBoolean.False,
                        ReadOnly = true,
                        Fixed = column.Fixed ? FixedStyle.Left : FixedStyle.None
                    };
                    if (column.IsNumber)
                        gridColumn.EditSettings = new TextEditSettings { HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right };
                    try
                    {
                        gridColumn.HeaderTemplate = HeaderTemplateFixed(column.Caption, column.HeaderBack ?? headerBack, column.HeaderFore ?? headerFore);
                    }
                    catch
                    {
                    }
                    grid.Columns.Add(gridColumn);
                }

                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
                grid.ItemsSource = result.Table.DefaultView;
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (_current == null || e.Column == null || !_columns.TryGetValue(e.Column.FieldName, out WorkbookColumn column) || !column.IsNumber)
                return;
            if (e.Value == null || e.Value == DBNull.Value)
            {
                e.DisplayText = string.Empty;
                return;
            }
            e.DisplayText = WorkbookFormats.Text(Convert.ToDecimal(e.Value), column.Format ?? WorkbookFormats.Money2);
        }

        static Style RowStyle(WorkbookTheme theme)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" ");
            sb.Append("xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" ");
            sb.Append("xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" ");
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            foreach (KeyValuePair<string, RowLook> kind in WorkbookPalette.Kinds(theme))
            {
                sb.Append("<DataTrigger Binding=\"{Binding Row.Kind}\" Value=\"").Append(kind.Key).Append("\">");
                if (!string.IsNullOrEmpty(kind.Value.Back))
                    sb.Append("<Setter Property=\"Background\" Value=\"").Append(kind.Value.Back).Append("\"/>");
                if (!string.IsNullOrEmpty(kind.Value.Fore))
                    sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(kind.Value.Fore).Append("\"/>");
                if (kind.Value.IsBold)
                    sb.Append("<Setter Property=\"FontWeight\" Value=\"Bold\"/>");
                sb.Append("</DataTrigger>");
            }
            sb.Append("</Style.Triggers></Style>");
            return (Style)XamlReader.Parse(sb.ToString());
        }

        static DataTemplate HeaderTemplateFixed(string caption, string back, string fore)
        {
            string xaml =
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                "<Border Background=\"" + back + "\" Padding=\"4,2\">" +
                "<TextBlock Text=\"" + Escape(caption) + "\" Foreground=\"" + fore +
                "\" FontWeight=\"SemiBold\" TextWrapping=\"Wrap\" TextAlignment=\"Center\"/></Border></DataTemplate>";
            return (DataTemplate)XamlReader.Parse(xaml);
        }

        static string Escape(string text)
        {
            return (text ?? string.Empty).Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;");
        }

        void ExportExcel()
        {
            if (_current == null)
            {
                Warn(Text("Aktarılacak veri yok. Yenile'ye basın."));
                return;
            }

            MessageBoxResult choice = MessageBox.Show(
                Text("Evet = Bütün sekmeler, Hayır = Aktif sekme, İptal = Vazgeç"),
                Text("Excel'e aktar"),
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (choice == MessageBoxResult.Cancel)
                return;

            List<WorkbookResult> results = new List<WorkbookResult>();
            List<WorkbookResult> savedSheets = null;
            if (choice == MessageBoxResult.Yes)
                results.Add(_page.Build(_context));
            else
            {
                savedSheets = _current.ExcelSheets;
                _current.ExcelSheets = null;
                results.Add(_current);
            }

            string fileName = _current.ExcelName ?? _page.Title + " " + Year.ToString(CultureInfo.InvariantCulture) + ".xlsx";
            SaveFileDialog dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = fileName };
            if (dialog.ShowDialog() != true)
            {
                if (savedSheets != null)
                    _current.ExcelSheets = savedSheets;
                return;
            }

            string error = BudgetWorkbookExcel.Save(dialog.FileName, results, r => Year.ToString(CultureInfo.InvariantCulture));
            if (savedSheets != null)
                _current.ExcelSheets = savedSheets;
            if (error != null)
            {
                Warn(error);
                return;
            }
            if (Confirm(Text("Excel dosyası oluşturuldu. Açılsın mı?")) && File.Exists(dialog.FileName))
                Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
    }

    public sealed class AntGrupBudgetScreenPM : AntBudgetScreenPM
    {
        public AntGrupBudgetScreenPM(IContainerExtension container)
            : base(container, AntBudgetKind.Grup)
        {
        }
    }

    public sealed class AntYonetimBudgetScreenPM : AntBudgetScreenPM
    {
        public AntYonetimBudgetScreenPM(IContainerExtension container)
            : base(container, AntBudgetKind.Yonetim)
        {
        }
    }

    public sealed class AntHizmet740BudgetScreenPM : AntBudgetScreenPM
    {
        public AntHizmet740BudgetScreenPM(IContainerExtension container)
            : base(container, AntBudgetKind.Hizmet740)
        {
        }
    }

    public sealed class AntSatisBudgetScreenPM : AntBudgetScreenPM
    {
        public AntSatisBudgetScreenPM(IContainerExtension container)
            : base(container, AntBudgetKind.Satis)
        {
        }
    }
}
