using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Utils;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class WorkbookMonthChoice : INotifyPropertyChanged
    {
        readonly Action _changed;
        bool _isSelected = true;

        public WorkbookMonthChoice(int number, string name, Action changed)
        {
            Number = number;
            Name = name;
            _changed = changed;
        }

        public int Number { get; }
        public string Name { get; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value)
                    return;
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                _changed();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>
    /// Bütçe Rapor Kitabı: Excel sayfası düzeninde, altta sekmeli bütçe/fiili sayfaları.
    /// Sayfalar ilk açılışta hesaplanır ve seçenekler değişene kadar saklanır.
    /// </summary>
    public class BudgetWorkbookPM : BudgetPMBase
    {
        const string GridName = "gridWorkbook";

        readonly Dictionary<string, WorkbookResult> _cache = new Dictionary<string, WorkbookResult>();
        WorkbookResult _current;

        public IReadOnlyList<WorkbookSheet> Sheets => BudgetWorkbookBuilder.Sheets;

        public List<string> SpanList { get; } = new List<string>();

        public List<string> LayoutList { get; } = new List<string>();

        public ObservableCollection<WorkbookMonthChoice> MonthChoices { get; } = new ObservableCollection<WorkbookMonthChoice>();

        WorkbookSheet _selectedSheet;
        public WorkbookSheet SelectedSheet
        {
            get { return _selectedSheet; }
            set
            {
                if (_selectedSheet == value)
                    return;
                _selectedSheet = value;
                OnPropertyChanged(nameof(SelectedSheet));
                ShowSheet(false);
            }
        }

        int _spanIndex = (int)WorkbookSpan.Monthly;
        public int SpanIndex
        {
            get { return _spanIndex; }
            set
            {
                if (_spanIndex == value)
                    return;
                _spanIndex = value;
                OnPropertyChanged(nameof(SpanIndex));
                OnPropertyChanged(nameof(IsSeasonal));
                OptionsChanged();
            }
        }

        public bool IsSeasonal => _spanIndex == (int)WorkbookSpan.Seasonal;

        int _layoutIndex = (int)WorkbookLayout.Beside;
        public int LayoutIndex
        {
            get { return _layoutIndex; }
            set
            {
                if (_layoutIndex == value)
                    return;
                _layoutIndex = value;
                OnPropertyChanged(nameof(LayoutIndex));
                OptionsChanged();
            }
        }

        bool _hideZeroBudget;
        public bool HideZeroBudget
        {
            get { return _hideZeroBudget; }
            set { _hideZeroBudget = value; OnPropertyChanged(nameof(HideZeroBudget)); OptionsChanged(); }
        }

        bool _hideZeroActual;
        public bool HideZeroActual
        {
            get { return _hideZeroActual; }
            set { _hideZeroActual = value; OnPropertyChanged(nameof(HideZeroActual)); OptionsChanged(); }
        }

        bool _hideIdle = true;
        public bool HideIdle
        {
            get { return _hideIdle; }
            set { _hideIdle = value; OnPropertyChanged(nameof(HideIdle)); OptionsChanged(); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public BudgetWorkbookPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            SpanList.Clear();
            SpanList.Add(Text("Yıllık"));
            SpanList.Add(Text("Aylık"));
            SpanList.Add(Text("Dönemsel"));
            LayoutList.Clear();
            LayoutList.Add(Text("Yanında"));
            LayoutList.Add(Text("Alt satır"));
            MonthChoices.Clear();
            for (int m = 1; m <= 12; m++)
                MonthChoices.Add(new WorkbookMonthChoice(m, Text(BudgetManagementConsts.MonthName(m)), OptionsChanged));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3781, "WorkbookRefreshCommand", Text("Yenile"), p => ShowSheet(true), null);
            CmdList.AddCmd(3782, "WorkbookActualCommand", Text("Veri alma (Fiili)"), p => ReloadAll(), null);
            CmdList.AddCmd(3783, "WorkbookPreviewCommand", Text("Önizleme"), p => Preview(), null);
            CmdList.AddCmd(3784, "WorkbookExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Rapor Kitabı");
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid != null)
            {
                grid.CustomColumnDisplayText -= Grid_CustomColumnDisplayText;
                grid.CustomColumnDisplayText += Grid_CustomColumnDisplayText;
            }
            if (_selectedSheet == null)
            {
                _selectedSheet = Sheets.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedSheet));
            }
            ShowSheet(false);
        }

        protected override void OnYearChanged()
        {
            OptionsChanged();
        }

        WorkbookOptions Options()
        {
            WorkbookOptions options = new WorkbookOptions
            {
                CompanyId = BudgetDb.CompanyId,
                Year = Year,
                Span = (WorkbookSpan)_spanIndex,
                Layout = (WorkbookLayout)_layoutIndex,
                HideZeroBudget = _hideZeroBudget,
                HideZeroActual = _hideZeroActual,
                HideIdle = _hideIdle
            };
            foreach (WorkbookMonthChoice choice in MonthChoices)
                options.Months[choice.Number] = choice.IsSelected;
            return options;
        }

        string Subtitle(WorkbookOptions options)
        {
            string span = SpanList.Count > _spanIndex ? SpanList[_spanIndex] : string.Empty;
            if (options.Span == WorkbookSpan.Seasonal)
                span += " (" + string.Join(", ", MonthChoices.Where(c => c.IsSelected).Select(c => c.Name)) + ")";
            return Text("Yıl") + ": " + Year.ToString(CultureInfo.InvariantCulture) + "   " + Text("Dönem") + ": " + span;
        }

        void OptionsChanged()
        {
            _cache.Clear();
            if (ActiveViewControl != null)
                ShowSheet(false);
        }

        void ReloadAll()
        {
            _cache.Clear();
            ShowSheet(true);
        }

        WorkbookResult Load(WorkbookSheet sheet, bool force)
        {
            if (!force && _cache.TryGetValue(sheet.Key, out WorkbookResult cached))
                return cached;
            WorkbookResult result = BudgetWorkbookBuilder.Build(sheet, Options());
            _cache[sheet.Key] = result;
            return result;
        }

        void ShowSheet(bool force)
        {
            if (_selectedSheet == null || ActiveViewControl == null)
                return;
            WorkbookOptions options = Options();
            if (options.Span == WorkbookSpan.Seasonal && !options.UsedMonths.Skip(1).Any(m => m))
            {
                StatusText = Text("Dönemsel görünüm için en az bir ay seçin.");
                return;
            }

            try
            {
                _current = Load(_selectedSheet, force);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            BindGrid(_current);
            StatusText = string.Format(Text("{0}: {1} satır. {2}"), _selectedSheet.Title, _current.Table.Rows.Count, Subtitle(options));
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
                foreach (WorkbookColumn column in result.Columns)
                {
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        AllowSorting = DefaultBoolean.False,
                        AllowColumnFiltering = DefaultBoolean.False,
                        ReadOnly = true,
                        Fixed = column.IsNumber ? FixedStyle.None : FixedStyle.Left
                    };
                    if (column.IsNumber)
                        gridColumn.EditSettings = new TextEditSettings { HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right };
                    grid.Columns.Add(gridColumn);
                }
                grid.ItemsSource = result.Table.DefaultView;
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (_current == null || e.Value == null || e.Value == DBNull.Value || !(e.Value is decimal value))
                return;
            WorkbookColumn column = _current.Columns.FirstOrDefault(c => c.Field == e.Column.FieldName);
            if (column == null || !column.IsNumber)
                return;
            if (column.IsPercent)
            {
                e.DisplayText = value.ToString("N2", BudgetManagementConsts.Turkish) + " %";
                return;
            }
            DataView view = _current.Table.DefaultView;
            string format = e.ListSourceIndex >= 0 && e.ListSourceIndex < view.Count
                ? BudgetDb.Str(view[e.ListSourceIndex][BudgetWorkbookBuilder.FormatColumn])
                : "N2";
            e.DisplayText = value.ToString(string.IsNullOrEmpty(format) ? "N2" : format, BudgetManagementConsts.Turkish);
        }

        void Preview()
        {
            if (_current == null)
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            if (grid?.View is TableView view)
                view.ShowPrintPreview(ActiveViewControl, _current.Sheet.Title, _current.Sheet.Title + " - " + Subtitle(Options()));
        }

        void ExportExcel()
        {
            if (_selectedSheet == null)
                return;
            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                FileName = Text("Bütçe Rapor Kitabı") + " " + Year.ToString(CultureInfo.InvariantCulture) + ".xlsx"
            };
            if (dialog.ShowDialog() != true)
                return;

            bool all = Confirm(Text("Tüm sayfalar Excel'e aktarılsın mı? Hayır seçilirse yalnız açık sayfa aktarılır."));
            WorkbookOptions options = Options();
            List<WorkbookResult> results = new List<WorkbookResult>();
            try
            {
                foreach (WorkbookSheet sheet in all ? Sheets : new[] { _selectedSheet })
                    results.Add(Load(sheet, false));
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }

            string error = BudgetWorkbookExcel.Save(dialog.FileName, results, Subtitle(options));
            if (error != null)
            {
                Warn(error);
                return;
            }
            if (Confirm(Text("Excel dosyası oluşturuldu. Açılsın mı?")) && File.Exists(dialog.FileName))
                Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
    }
}
