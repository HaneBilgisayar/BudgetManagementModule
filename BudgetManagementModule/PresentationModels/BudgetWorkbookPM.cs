using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using DevExpress.Utils;
using DevExpress.Xpf.Editors;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using DevExpress.Xpf.Grid.Themes;
using Microsoft.Win32;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class WorkbookMonthChoice : INotifyPropertyChanged
    {
        readonly Action<WorkbookMonthChoice> _changed;
        bool _isSelected = true;

        public WorkbookMonthChoice(int number, string name, Action<WorkbookMonthChoice> changed)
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
                _changed(this);
            }
        }

        public void SetSilently(bool value)
        {
            if (_isSelected == value)
                return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>
    /// Bütçe Rapor Kitabı: altta sekmeli, Excel sayfası düzeninde bütçe/fiili sayfaları.
    /// Her sekme kendi dönemini, gösterimini, filtrelerini ve alt sekmesini saklar. Veritabanı okumaları yıl değişene veya Yenile'ye kadar bellekte tutulur.
    /// </summary>
    public class BudgetWorkbookPM : BudgetPMBase
    {
        const string GridName = "gridWorkbook";

        readonly Dictionary<string, WorkbookState> _states = new Dictionary<string, WorkbookState>(StringComparer.Ordinal);
        readonly Dictionary<string, object> _cache = new Dictionary<string, object>(StringComparer.Ordinal);
        Dictionary<string, WorkbookColumn> _columns = new Dictionary<string, WorkbookColumn>(StringComparer.Ordinal);
        WorkbookResult _current;
        bool _syncing;

        public IReadOnlyList<IWorkbookPage> Pages => WorkbookPages.All;

        public List<string> SpanList { get; } = new List<string>();

        public List<string> LayoutList { get; } = new List<string>();

        public List<string> CompareTypeList { get; } = new List<string>();

        static readonly int[] CompareTypes = { 1, 2, 5, 10 };

        public ObservableCollection<WorkbookMonthChoice> MonthChoices { get; } = new ObservableCollection<WorkbookMonthChoice>();

        public ObservableCollection<WorkbookSubTab> SubTabs { get; } = new ObservableCollection<WorkbookSubTab>();

        public ObservableCollection<WorkbookFooterLine> FooterLines { get; } = new ObservableCollection<WorkbookFooterLine>();

        IWorkbookPage _selectedPage;
        public IWorkbookPage SelectedPage
        {
            get { return _selectedPage; }
            set
            {
                if (_selectedPage == value)
                    return;
                _selectedPage = value;
                OnPropertyChanged(nameof(SelectedPage));
                SyncFromState();
                Show();
            }
        }

        WorkbookState State
        {
            get
            {
                if (_selectedPage == null)
                    return null;
                return StateOf(_selectedPage);
            }
        }

        WorkbookState StateOf(IWorkbookPage page)
        {
            if (!_states.TryGetValue(page.Key, out WorkbookState state))
            {
                state = new WorkbookState { Span = page.DefaultSpan };
                if ((page.Features & WorkbookFeatures.Editable) == WorkbookFeatures.Editable)
                    state.HideIdle = false;
                _states.Add(page.Key, state);
            }
            return state;
        }

        bool Has(WorkbookFeatures feature)
        {
            return _selectedPage != null && (_selectedPage.Features & feature) == feature;
        }

        public bool HasLayout => Has(WorkbookFeatures.Layout);
        public bool HasRowFilters => Has(WorkbookFeatures.RowFilters);
        public bool HasBalanceFilter => Has(WorkbookFeatures.BalanceFilter);
        public bool HasActualButton => Has(WorkbookFeatures.ActualButton);
        public bool HasAccountToggles => Has(WorkbookFeatures.AccountToggles);
        public bool HasMeasures => Has(WorkbookFeatures.Measures);
        public bool HasCompareType => Has(WorkbookFeatures.CompareType);
        public bool HasExpenseEntry => Has(WorkbookFeatures.ExpenseEntry);
        public bool HasIncomeEntry => Has(WorkbookFeatures.IncomeEntry);
        public bool IsSeasonal => State?.Span == WorkbookSpan.Seasonal;
        public bool HasSubTabs => SubTabs.Count > 0;
        public bool HasFooter => FooterLines.Count > 0;

        public int SpanIndex
        {
            get { return (int)(State?.Span ?? WorkbookSpan.Yearly); }
            set { Update(s => (int)s.Span == value, s => s.Span = (WorkbookSpan)value, nameof(SpanIndex), nameof(IsSeasonal)); }
        }

        public int LayoutIndex
        {
            get { return (int)(State?.Layout ?? WorkbookLayout.Column); }
            set { Update(s => (int)s.Layout == value, s => s.Layout = (WorkbookLayout)value, nameof(LayoutIndex)); }
        }

        public bool HideZeroBudget
        {
            get { return State?.HideZeroBudget ?? false; }
            set { Update(s => s.HideZeroBudget == value, s => s.HideZeroBudget = value, nameof(HideZeroBudget)); }
        }

        public bool HideZeroActual
        {
            get { return State?.HideZeroActual ?? false; }
            set { Update(s => s.HideZeroActual == value, s => s.HideZeroActual = value, nameof(HideZeroActual)); }
        }

        public bool HideIdle
        {
            get { return State?.HideIdle ?? false; }
            set { Update(s => s.HideIdle == value, s => s.HideIdle = value, nameof(HideIdle)); }
        }

        public bool HideZeroBalance
        {
            get { return State?.HideZeroBalance ?? false; }
            set { Update(s => s.HideZeroBalance == value, s => s.HideZeroBalance = value, nameof(HideZeroBalance)); }
        }

        public bool ShowMainGroup
        {
            get { return State?.ShowMainGroup ?? true; }
            set { Update(s => s.ShowMainGroup == value, s => s.ShowMainGroup = value, nameof(ShowMainGroup)); }
        }

        public bool ShowCostCenter
        {
            get { return State?.ShowCostCenter ?? true; }
            set { Update(s => s.ShowCostCenter == value, s => s.ShowCostCenter = value, nameof(ShowCostCenter)); }
        }

        public bool ShowAmount
        {
            get { return State?.ShowAmount ?? true; }
            set { Update(s => s.ShowAmount == value, s => s.ShowAmount = value, nameof(ShowAmount)); }
        }

        public bool ShowQuantity
        {
            get { return State?.ShowQuantity ?? true; }
            set { Update(s => s.ShowQuantity == value, s => s.ShowQuantity = value, nameof(ShowQuantity)); }
        }

        public bool ShowPrice
        {
            get { return State?.ShowPrice ?? true; }
            set { Update(s => s.ShowPrice == value, s => s.ShowPrice = value, nameof(ShowPrice)); }
        }

        public int CompareTypeIndex
        {
            get { return Math.Max(0, Array.IndexOf(CompareTypes, State?.CompareType ?? 2)); }
            set
            {
                int type = value >= 0 && value < CompareTypes.Length ? CompareTypes[value] : 2;
                Update(s => s.CompareType == type, s => s.CompareType = type, nameof(CompareTypeIndex));
            }
        }

        public bool AllMonths
        {
            get { return State != null && State.Months.Skip(1).All(m => m); }
            set
            {
                WorkbookState state = State;
                if (state == null || _syncing)
                    return;
                for (int m = 1; m <= 12; m++)
                    state.Months[m] = value;
                SyncMonths();
                Show();
            }
        }

        WorkbookSubTab _selectedSubTab;
        public WorkbookSubTab SelectedSubTab
        {
            get { return _selectedSubTab; }
            set
            {
                if (_selectedSubTab == value)
                    return;
                _selectedSubTab = value;
                OnPropertyChanged(nameof(SelectedSubTab));
                WorkbookState state = State;
                if (_syncing || state == null || value == null)
                    return;
                state.SubTab = value.Key;
                if (Has(WorkbookFeatures.Editable))
                    state.ActualLoaded = false;
                Show();
            }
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
            LayoutList.Add(Text("Satır"));
            LayoutList.Add(Text("Sütun"));
            CompareTypeList.Clear();
            CompareTypeList.Add(Text("1 - Hizmet / miktar"));
            CompareTypeList.Add(Text("2 - Hesap / proje / masraf yeri / tutar"));
            CompareTypeList.Add(Text("5 - Departman / kişi"));
            CompareTypeList.Add(Text("10 - Döviz / kur"));
            MonthChoices.Clear();
            for (int m = 1; m <= 12; m++)
                MonthChoices.Add(new WorkbookMonthChoice(m, Text(BudgetManagementConsts.MonthName(m)), MonthChanged));
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3781, "WorkbookRefreshCommand", Text("Yenile"), p => Refresh(), null);
            CmdList.AddCmd(3782, "WorkbookActualCommand", Text("Veri alma (Fiili)"), p => LoadActual(), null);
            CmdList.AddCmd(3783, "WorkbookPreviewCommand", Text("Önizleme"), p => Preview(), null);
            CmdList.AddCmd(3784, "WorkbookExcelCommand", Text("Excel'e aktar"), p => ExportExcel(), null);
            CmdList.AddCmd(3785, "WorkbookExpenseEntryCommand", Text("Gider bütçe girişi"), p => OpenScreen("ExpenseBudgetViewW", "ExpenseBudgetPM", "Muhasebe Gider Bütçesi", BudgetManagementModuleSecurityItems.ExpenseBudget), null);
            CmdList.AddCmd(3786, "WorkbookIncomeEntryCommand", Text("Gelir bütçe girişi"), p => OpenScreen("IncomeBudgetViewW", "IncomeBudgetPM", "Muhasebe Gelir Bütçesi", BudgetManagementModuleSecurityItems.IncomeBudget), null);
            CmdList.AddCmd(3787, "WorkbookIncomeSkeletonCommand", Text("İskelet oluştur"), p => OpenSkeleton(), null);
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
                grid.PreviewMouseRightButtonDown -= Grid_PreviewMouseRightButtonDown;
                grid.PreviewMouseRightButtonDown += Grid_PreviewMouseRightButtonDown;
                grid.MouseDoubleClick -= Grid_MouseDoubleClick;
                grid.MouseDoubleClick += Grid_MouseDoubleClick;
                if (grid.View is TableView view)
                {
                    view.ShowingEditor -= View_ShowingEditor;
                    view.ShowingEditor += View_ShowingEditor;
                    view.CellValueChanged -= View_CellValueChanged;
                    view.CellValueChanged += View_CellValueChanged;
                }
                grid.ContextMenu = BuildContextMenu();
            }
            if (_selectedPage == null)
            {
                _selectedPage = Pages.FirstOrDefault();
                OnPropertyChanged(nameof(SelectedPage));
                SyncFromState();
            }
            Show();
        }

        protected override void OnYearChanged()
        {
            _cache.Clear();
            foreach (WorkbookState state in _states.Values)
                state.ActualLoaded = false;
            Show();
        }

        void Update(Func<WorkbookState, bool> same, Action<WorkbookState> apply, params string[] properties)
        {
            WorkbookState state = State;
            if (state == null || same(state))
                return;
            apply(state);
            foreach (string property in properties)
                OnPropertyChanged(property);
            if (!_syncing)
                Show();
        }

        void SyncFromState()
        {
            _syncing = true;
            try
            {
                foreach (string property in new[]
                {
                    nameof(SpanIndex), nameof(LayoutIndex), nameof(HideZeroBudget), nameof(HideZeroActual), nameof(HideIdle), nameof(HideZeroBalance),
                    nameof(ShowMainGroup), nameof(ShowCostCenter), nameof(ShowAmount), nameof(ShowQuantity), nameof(ShowPrice), nameof(CompareTypeIndex),
                    nameof(IsSeasonal), nameof(HasLayout), nameof(HasRowFilters), nameof(HasBalanceFilter), nameof(HasActualButton), nameof(HasAccountToggles),
                    nameof(HasMeasures), nameof(HasCompareType), nameof(HasExpenseEntry), nameof(HasIncomeEntry)
                })
                    OnPropertyChanged(property);
                SyncMonths();
            }
            finally
            {
                _syncing = false;
            }
        }

        void SyncMonths()
        {
            WorkbookState state = State;
            if (state == null)
                return;
            bool old = _syncing;
            _syncing = true;
            foreach (WorkbookMonthChoice choice in MonthChoices)
                choice.SetSilently(state.Months[choice.Number]);
            OnPropertyChanged(nameof(AllMonths));
            _syncing = old;
        }

        void MonthChanged(WorkbookMonthChoice choice)
        {
            WorkbookState state = State;
            if (_syncing || state == null)
                return;
            state.Months[choice.Number] = choice.IsSelected;
            _syncing = true;
            OnPropertyChanged(nameof(AllMonths));
            _syncing = false;
            Show();
        }

        WorkbookContext Context(IWorkbookPage page)
        {
            return new WorkbookContext { CompanyId = BudgetDb.CompanyId, Year = Year, State = StateOf(page), Cache = _cache };
        }

        string Subtitle(WorkbookState state)
        {
            string span = SpanList.Count > (int)state.Span ? SpanList[(int)state.Span] : string.Empty;
            if (state.Span == WorkbookSpan.Seasonal)
                span += " (" + string.Join(", ", Enumerable.Range(1, 12).Where(m => state.Months[m]).Select(m => Text(BudgetManagementConsts.MonthName(m)))) + ")";
            return Text("Yıl") + ": " + Year.ToString(CultureInfo.InvariantCulture) + "   " + Text("Dönem") + ": " + span;
        }

        void Refresh()
        {
            WorkbookState state = State;
            if (state == null)
                return;
            ActualSnapshot.ResetAsk();
            _cache.Clear();
            state.ActualLoaded = false;
            Show();
        }

        void LoadActual()
        {
            if (!CanUpdateActual)
            {
                Warn(Text("Fiili veri güncelleme yetkisi yok."));
                return;
            }
            WorkbookState state = State;
            if (state == null)
                return;
            _cache.Remove(CoverPage.BudgetCacheKey);
            _cache.Remove(CoverPage.ActualCacheKey);
            _cache.Remove(CoverIcmalPage.BudgetCacheKey);
            foreach (string key in _cache.Keys.Where(k => k.StartsWith(MainGroupPage.ActualCacheKey, StringComparison.Ordinal)).ToList())
                _cache.Remove(key);
            state.ActualLoaded = true;
            Show();
        }

        void Show()
        {
            if (_selectedPage == null || ActiveViewControl == null)
                return;
            if (!ActualSnapshot.Ensure(BudgetDb.CompanyId, Year))
            {
                _current = null;
                BindGrid(null);
                SyncSubTabs(null);
                SyncFooter(null);
                StatusText = Text(ActualSnapshot.EmptyText);
                return;
            }
            WorkbookState state = State;
            if (state.NoMonthSelected)
            {
                _current = null;
                BindGrid(null);
                SyncSubTabs(null);
                SyncFooter(null);
                StatusText = Text("Ay seçilmedi.");
                return;
            }

            try
            {
                _current = _selectedPage.Build(Context(_selectedPage));
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }
            SyncSubTabs(_current);
            SyncFooter(_current);
            try
            {
                BindGrid(_current);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                StatusText = Text("Izgara çizilemedi.") + " " + ex.Message;
                return;
            }
            string status = string.Format(Text("{0}: {1} satır. {2}"), _current.Title, _current.Table.Rows.Count, Subtitle(state));
            if (!string.IsNullOrEmpty(_current.Note))
                status += "   " + _current.Note;
            StatusText = status;
        }

        void SyncSubTabs(WorkbookResult result)
        {
            _syncing = true;
            try
            {
                SubTabs.Clear();
                if (result != null)
                    foreach (WorkbookSubTab tab in result.SubTabs)
                        SubTabs.Add(tab);
                WorkbookSubTab selected = SubTabs.FirstOrDefault(t => t.Key == (result?.SubTab ?? string.Empty)) ?? SubTabs.FirstOrDefault();
                _selectedSubTab = null;
                SelectedSubTab = selected;
                if (result != null && State != null)
                    State.SubTab = result.SubTab;
            }
            finally
            {
                _syncing = false;
            }
            OnPropertyChanged(nameof(HasSubTabs));
        }

        void SyncFooter(WorkbookResult result)
        {
            FooterLines.Clear();
            if (result != null)
                foreach (WorkbookFooterLine line in result.Footer)
                    FooterLines.Add(line);
            OnPropertyChanged(nameof(HasFooter));
        }

        #region Grid

        static string Xaml(string body)
        {
            return "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                   "xmlns:dxg=\"http://schemas.devexpress.com/winfx/2008/xaml/grid\" " + body + "</Style>";
        }

        static void AppendSetters(StringBuilder sb, RowLook look, bool withBack = true)
        {
            if (withBack && !string.IsNullOrEmpty(look.Back))
                sb.Append("<Setter Property=\"Background\" Value=\"").Append(look.Back).Append("\"/>");
            if (!string.IsNullOrEmpty(look.Fore))
                sb.Append("<Setter Property=\"Foreground\" Value=\"").Append(look.Fore).Append("\"/>");
            if (!string.IsNullOrEmpty(look.Weight))
                sb.Append("<Setter Property=\"FontWeight\" Value=\"").Append(look.Weight).Append("\"/>");
            if (look.Italic)
                sb.Append("<Setter Property=\"FontStyle\" Value=\"Italic\"/>");
        }

        static void AppendTriggers(StringBuilder sb, WorkbookTheme theme, string prefix)
        {
            foreach (KeyValuePair<string, RowLook> tone in WorkbookPalette.Tones(theme))
            {
                sb.Append("<DataTrigger Binding=\"{Binding ").Append(prefix).Append("Tone}\" Value=\"").Append(tone.Key).Append("\">");
                AppendSetters(sb, tone.Value);
                sb.Append("</DataTrigger>");
            }
            foreach (KeyValuePair<string, RowLook> kind in WorkbookPalette.Kinds(theme))
            {
                sb.Append("<DataTrigger Binding=\"{Binding ").Append(prefix).Append("Kind}\" Value=\"").Append(kind.Key).Append("\">");
                AppendSetters(sb, kind.Value);
                sb.Append("</DataTrigger>");
            }
        }

        static Style RowStyle(WorkbookTheme theme)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("TargetType=\"{x:Type dxg:RowControl}\"><Style.Triggers>");
            AppendTriggers(sb, theme, "Row.");
            sb.Append("</Style.Triggers>");
            return (Style)XamlReader.Parse(Xaml(sb.ToString()));
        }

        /// <summary>Özellik hedef tipte varsa yazılır. FontWeight ekli özelliktir; XAML ayrıştırıcısı LightweightCellEditor üzerinde onu kuramıyordu.</summary>
        static bool CanSet(Type target, DependencyProperty property)
        {
            if (target == null || property == null || property.OwnerType == null)
                return false;
            if (property.OwnerType.IsAssignableFrom(target))
                return true;
            return property.OwnerType.GetMethod("Get" + property.Name, new[] { typeof(DependencyObject) }) != null;
        }

        static void Set(SetterBaseCollection setters, Type target, DependencyProperty property, object value)
        {
            if (value != null && CanSet(target, property))
                setters.Add(new Setter(property, value));
        }

        static void SetLook(SetterBaseCollection setters, Type target, RowLook look)
        {
            if (!string.IsNullOrEmpty(look.Back))
                Set(setters, target, Control.BackgroundProperty, BrushOf(look.Back));
            if (!string.IsNullOrEmpty(look.Fore))
                Set(setters, target, TextElement.ForegroundProperty, BrushOf(look.Fore));
            if (look.Weight == "Bold")
                Set(setters, target, TextElement.FontWeightProperty, FontWeights.Bold);
            else if (look.Weight == "SemiBold")
                Set(setters, target, TextElement.FontWeightProperty, FontWeights.SemiBold);
            if (look.Italic)
                Set(setters, target, TextElement.FontStyleProperty, FontStyles.Italic);
        }

        static void AddLookTriggers(Style style, WorkbookTheme theme, string prefix)
        {
            Type target = style.TargetType;
            foreach (KeyValuePair<string, RowLook> tone in WorkbookPalette.Tones(theme))
            {
                DataTrigger trigger = new DataTrigger { Binding = new Binding(prefix + "Tone"), Value = tone.Key };
                SetLook(trigger.Setters, target, tone.Value);
                if (trigger.Setters.Count > 0)
                    style.Triggers.Add(trigger);
            }
            foreach (KeyValuePair<string, RowLook> kind in WorkbookPalette.Kinds(theme))
            {
                DataTrigger trigger = new DataTrigger { Binding = new Binding(prefix + "Kind"), Value = kind.Key };
                SetLook(trigger.Setters, target, kind.Value);
                if (trigger.Setters.Count > 0)
                    style.Triggers.Add(trigger);
            }
        }

        static Style CellStyle(WorkbookTheme theme, WorkbookColumn column)
        {
            Type target = typeof(LightweightCellEditor);
            Style style = new Style(target);
            if (!string.IsNullOrEmpty(column.CellBack))
                Set(style.Setters, target, Control.BackgroundProperty, BrushOf(column.CellBack));
            if (column.Bold)
                Set(style.Setters, target, TextElement.FontWeightProperty, FontWeights.Bold);
            if (!string.IsNullOrEmpty(column.CellBack))
                AddLookTriggers(style, theme, "RowData.Row.");
            return style;
        }

        /// <summary>
        /// Başlık metni string kalır (alan adı bozulmasın). Renk DataTemplate içinde sabit yazıyla verilir; Binding kullanılmaz.
        /// </summary>
        static DataTemplate HeaderTemplate(string caption, string back, string fore)
        {
            Brush backBrush = BrushOf(string.IsNullOrEmpty(back) ? WorkbookPalette.HeaderBack(WorkbookTheme.Cover) : back);
            Brush foreBrush = BrushOf(string.IsNullOrEmpty(fore) ? WorkbookPalette.HeaderFore(WorkbookTheme.Cover) : fore);

            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, backBrush);
            border.SetValue(Border.PaddingProperty, new Thickness(4, 3, 4, 3));
            border.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);

            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetValue(TextBlock.TextProperty, caption ?? string.Empty);
            text.SetValue(TextBlock.ForegroundProperty, foreBrush);
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            text.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
            text.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            border.AppendChild(text);
            return new DataTemplate { VisualTree = border };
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
                _columns = new Dictionary<string, WorkbookColumn>(StringComparer.Ordinal);
                if (result == null)
                    return;

                WorkbookTheme theme = result.Page.Theme;
                bool editable = result.Page is IWorkbookEditor;
                if (grid.View is TableView view)
                {
                    view.RowStyle = RowStyle(theme);
                    view.AllowEditing = editable;
                }
                grid.ContextMenu = (result.Page.Features & WorkbookFeatures.AccountMenu) == WorkbookFeatures.AccountMenu ? BuildContextMenu() : null;

                bool freeze = result.Columns.Count(c => c.IsNumber) > 4;
                string headerBack = WorkbookPalette.HeaderBack(theme);
                string headerFore = WorkbookPalette.HeaderFore(theme);
                foreach (WorkbookColumn column in result.Columns)
                {
                    _columns[column.Field] = column;
                    string colBack = column.HeaderBack ?? headerBack;
                    string colFore = column.HeaderFore ?? headerFore;
                    GridColumn gridColumn = new GridColumn
                    {
                        FieldName = column.Field,
                        Header = column.Caption,
                        Width = new GridColumnWidth(column.Width),
                        AllowSorting = DefaultBoolean.False,
                        AllowColumnFiltering = DefaultBoolean.False,
                        ReadOnly = !column.Editable,
                        Fixed = column.Fixed && freeze ? FixedStyle.Left : FixedStyle.None
                    };
                    if (column.IsNumber)
                        gridColumn.EditSettings = new TextEditSettings { HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right };
                    try
                    {
                        if (!string.IsNullOrEmpty(column.CellBack) || column.Bold)
                            gridColumn.CellStyle = CellStyle(theme, column);
                        gridColumn.HeaderTemplate = HeaderTemplate(column.Caption, colBack, colFore);
                    }
                    catch (Exception ex)
                    {
                        StatusText = Text("Kolon başlık stili kurulamadı.") + " " + column.Caption + ": " + ex.Message;
                    }
                    grid.Columns.Add(gridColumn);
                }
                BudgetGridMenu.Bind(grid, result.Table.DefaultView);
            }
            finally
            {
                grid.EndDataUpdate();
            }
        }

        DataRow GridRow(int listSourceIndex)
        {
            DataView view = _current?.Table.DefaultView;
            return view != null && listSourceIndex >= 0 && listSourceIndex < view.Count ? view[listSourceIndex].Row : null;
        }

        static readonly HashSet<string> LabelOnlyKinds = new HashSet<string> { WorkbookKinds.Header, WorkbookKinds.Section, WorkbookKinds.Place, WorkbookKinds.Grand };

        void Grid_CustomColumnDisplayText(object sender, CustomColumnDisplayTextEventArgs e)
        {
            if (_current == null || e.Column == null || !_columns.TryGetValue(e.Column.FieldName, out WorkbookColumn column) || !column.IsNumber)
                return;
            DataRow row = GridRow(e.ListSourceIndex);
            if (e.Value == null || e.Value == DBNull.Value)
            {
                string kind = row == null ? string.Empty : BudgetDb.Str(row[WorkbookTable.KindColumn]);
                e.DisplayText = LabelOnlyKinds.Contains(kind) ? string.Empty : column.NullText;
                return;
            }
            if (!(e.Value is decimal value))
                return;
            string format = column.Format;
            if (string.IsNullOrEmpty(format) && row != null)
                format = BudgetDb.Str(row[WorkbookTable.FormatColumn]);
            e.DisplayText = WorkbookFormats.Text(value, format);
        }

        DataRow FocusedRow()
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            return (grid?.CurrentItem as DataRowView)?.Row;
        }

        void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            GridControl grid = sender as GridControl;
            if (!(grid?.View is TableView view))
                return;
            TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
            if (hit != null && hit.InRow)
                view.FocusedRowHandle = hit.RowHandle;
        }

        void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (!(_selectedPage is IWorkbookToggle toggle))
                return;
            DataRow row = FocusedRow();
            if (row != null && toggle.Toggle(Context(_selectedPage), row))
                Show();
        }

        void View_ShowingEditor(object sender, ShowingEditorEventArgs e)
        {
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = (grid?.GetRow(e.RowHandle) as DataRowView)?.Row;
            e.Cancel = !(_selectedPage is IWorkbookEditor editor) || row == null || e.Column == null || !editor.CanEdit(Context(_selectedPage), row, e.Column.FieldName);
        }

        void View_CellValueChanged(object sender, CellValueChangedEventArgs e)
        {
            if (!(_selectedPage is IWorkbookEditor editor) || e.Column == null)
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            DataRow row = (grid?.GetRow(e.RowHandle) as DataRowView)?.Row;
            if (row == null)
                return;
            decimal value;
            try
            {
                value = e.Value == null || e.Value == DBNull.Value ? 0m : Convert.ToDecimal(e.Value, BudgetManagementConsts.Turkish);
            }
            catch
            {
                Warn(Text("Geçerli bir tutar girin."));
                Show();
                return;
            }
            string error = editor.Save(Context(_selectedPage), row, e.Column.FieldName, value);
            if (error != null)
                Warn(error);
            Application.Current?.Dispatcher.BeginInvoke(new Action(Show));
        }

        #endregion

        #region Sağ tık ve ekran açma

        ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            MenuItem card = new MenuItem { Header = Text("Kart tanımı") };
            card.Click += (s, e) => OpenAccount(false);
            MenuItem extre = new MenuItem { Header = Text("Hesap ekstresi") };
            extre.Click += (s, e) => OpenAccount(true);
            menu.Items.Add(card);
            menu.Items.Add(extre);
            menu.Opened += (s, e) =>
            {
                bool enabled = AccountIdOf(FocusedRow()) > 0;
                card.IsEnabled = enabled;
                extre.IsEnabled = enabled;
                if (!enabled)
                    StatusText = Text("Kart ve ekstre için hesap satırı seçin.");
            };
            return menu;
        }

        static int AccountIdOf(DataRow row)
        {
            return row == null ? 0 : BudgetDb.Int(row[WorkbookTable.AccountColumn]);
        }

        void OpenAccount(bool extre)
        {
            int accountId = AccountIdOf(FocusedRow());
            if (accountId <= 0)
                return;
            try
            {
                if (extre)
                {
                    SysMng.Instance.SysCmdList["GLAccountExtreDetailCommand"].Execute(new SysCommandParam { itemID = accountId });
                    return;
                }
                short glModule = (short)Modules.GLModule;
                SysCommandParam param = new SysCommandParam("GLAccount", "GLAccountPM",
                    new PmParam("GLAccountPM", "BOCardContext") { Name = "GLAccountPM", Tag = accountId, Tag2 = accountId },
                    "GLAccountBO", new BoParam { ActiveRecordId = accountId, LogicalModuleId = glModule }, "", "")
                {
                    logicalModuleID = glModule,
                    moduleID = glModule,
                    secID = 1,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void OpenScreen(string viewName, string pmName, string title, BudgetManagementModuleSecurityItems security)
        {
            try
            {
                short module = (short)Modules.ExternalModule37;
                SysCommandParam param = new SysCommandParam(viewName, pmName, "", "", "", Text(title), "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = (short)security,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        void OpenSkeleton()
        {
            OpenScreen("IncomeBudgetViewW", "IncomeBudgetPM", "Muhasebe Gelir Bütçesi", BudgetManagementModuleSecurityItems.IncomeBudget);
            StatusText = Text("Gelir bütçesi iskeleti, açılan ekranda \"Kalemleri Hesapla\" ile oluşturulur.");
        }

        #endregion

        #region Önizleme ve Excel

        sealed class PrintValueConverter : IMultiValueConverter
        {
            readonly Func<DataRowView, string, object> _convert;

            public PrintValueConverter(Func<DataRowView, string, object> convert)
            {
                _convert = convert;
            }

            public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            {
                DataRowView row = values.Length > 0 ? values[0] as DataRowView : null;
                string field = values.Length > 1 ? values[1] as string : null;
                return _convert(row, field) ?? DependencyProperty.UnsetValue;
            }

            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            {
                throw new NotSupportedException();
            }
        }

        static Brush BrushOf(string hex)
        {
            Brush brush = (Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            return brush;
        }

        static MultiBinding PrintBinding(Func<DataRowView, string, object> convert)
        {
            MultiBinding binding = new MultiBinding { Converter = new PrintValueConverter(convert) };
            binding.Bindings.Add(new Binding("RowData.Row"));
            binding.Bindings.Add(new Binding("Column.FieldName"));
            return binding;
        }

        Style PrintStyle(TableView view, WorkbookResult result)
        {
            Style baseStyle = view.TryFindResource(new TableViewThemeKeyExtension { ResourceKey = TableViewThemeKeys.DefaultPrintCellStyle }) as Style;
            Style style = baseStyle == null ? new Style(typeof(TextEdit)) : new Style(typeof(TextEdit), baseStyle);
            WorkbookTheme theme = result.Page.Theme;
            Dictionary<DataRow, bool> stripes = new Dictionary<DataRow, bool>();
            int detail = 0;
            foreach (DataRow row in result.Table.Rows)
            {
                bool isDetail = BudgetDb.Str(row[WorkbookTable.KindColumn]) == WorkbookKinds.Detail;
                stripes[row] = isDetail && detail % 2 == 1;
                if (isDetail)
                    detail++;
            }
            Dictionary<string, WorkbookColumn> columns = result.Columns.ToDictionary(c => c.Field, StringComparer.Ordinal);

            style.Setters.Add(new Setter(Control.BackgroundProperty, PrintBinding((row, field) =>
            {
                if (row == null)
                    return null;
                string kind = BudgetDb.Str(row[WorkbookTable.KindColumn]);
                columns.TryGetValue(field ?? string.Empty, out WorkbookColumn column);
                if (theme == WorkbookTheme.Cover)
                    return BrushOf(WorkbookPalette.CoverPrintBack(kind, column?.IsActual == true, stripes.TryGetValue(row.Row, out bool stripe) && stripe));
                RowLook look = WorkbookPalette.Look(theme, kind, BudgetDb.Str(row[WorkbookTable.ToneColumn]));
                if (look != null)
                    return BrushOf(look.Back);
                if (!string.IsNullOrEmpty(column?.CellBack))
                    return BrushOf(column.CellBack);
                return BrushOf(stripes.TryGetValue(row.Row, out bool band) && band ? "#F5F8FB" : "#FFFFFF");
            })));
            style.Setters.Add(new Setter(Control.ForegroundProperty, PrintBinding((row, field) =>
            {
                if (row == null)
                    return null;
                string kind = BudgetDb.Str(row[WorkbookTable.KindColumn]);
                if (theme == WorkbookTheme.Cover)
                    return BrushOf("#1E293B");
                RowLook look = WorkbookPalette.Look(theme, kind, BudgetDb.Str(row[WorkbookTable.ToneColumn]));
                return BrushOf(string.IsNullOrEmpty(look?.Fore) ? "#1E293B" : look.Fore);
            })));
            style.Setters.Add(new Setter(Control.FontWeightProperty, PrintBinding((row, field) =>
            {
                if (row == null)
                    return null;
                string kind = BudgetDb.Str(row[WorkbookTable.KindColumn]);
                bool bold = theme == WorkbookTheme.Cover
                    ? WorkbookPalette.CoverPrintBold(kind)
                    : WorkbookPalette.Look(theme, kind, BudgetDb.Str(row[WorkbookTable.ToneColumn]))?.IsBold == true;
                return bold ? FontWeights.Bold : FontWeights.Normal;
            })));
            return style;
        }

        void Preview()
        {
            if (_current == null)
                return;
            GridControl grid = FCtrl<GridControl>(GridName);
            if (!(grid?.View is TableView view))
                return;
            try
            {
                view.PrintCellStyle = PrintStyle(view, _current);
            }
            catch
            {
                view.ClearValue(TableView.PrintCellStyleProperty);
            }
            view.ShowPrintPreview(ActiveViewControl, _current.Title, _current.Title + " - " + Subtitle(State));
        }

        void ExportExcel()
        {
            if (_selectedPage == null)
                return;
            bool all = Confirm(Text("Tüm sayfalar Excel'e aktarılsın mı? Hayır seçilirse yalnız açık sayfa aktarılır."));
            string fileName = all || _current == null
                ? Text("Bütçe Rapor Kitabı") + " " + Year.ToString(CultureInfo.InvariantCulture) + ".xlsx"
                : _current.ExcelName ?? _current.Title + " " + Year.ToString(CultureInfo.InvariantCulture) + ".xlsx";
            List<WorkbookResult> results = new List<WorkbookResult>();
            try
            {
                if (all)
                {
                    foreach (IWorkbookPage page in Pages)
                    {
                        WorkbookContext context = Context(page);
                        if (!context.State.NoMonthSelected)
                            results.Add(page.Build(context));
                    }
                }
                else if (_current != null)
                    results.Add(_current);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
                return;
            }

            string path = ExcelWrite.Prepare(fileName);
            string error = BudgetWorkbookExcel.Save(path, results, r => Subtitle(StateOf(r.Page)));
            if (error != null)
            {
                Warn(error);
                return;
            }
            ExcelWrite.Show(path);
        }

        #endregion
    }
}
