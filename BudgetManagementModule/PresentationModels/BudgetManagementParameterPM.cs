using BudgetManagementModule.Common;
using BudgetManagementModule.Parameters;
using BudgetManagementModule.Services;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Data.Tools;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        public LookupList Lists { get; set; }

        BudgetManagementParameters _parameters;
        public BudgetManagementParameters BudgetManagementParameters
        {
            get { return _parameters; }
            set
            {
                _parameters = value;
                OnPropertyChanged("BudgetManagementParameters");
            }
        }

        DataTable _actualTonnageServices;
        public DataView ActualTonnageServices => _actualTonnageServices?.DefaultView;

        DataTable _actualTonnageUnits;
        public DataView ActualTonnageUnits => _actualTonnageUnits?.DefaultView;

        BudgetManagementParameters _hooked;

        public ObservableCollection<SectionColorRow> SectionColors { get; } = new ObservableCollection<SectionColorRow>();

        public ObservableCollection<ReceiptSeriesRow> ReceiptSeries { get; } = new ObservableCollection<ReceiptSeriesRow>();

        DataTable _formulas;
        readonly HashSet<string> _loadedFormulaCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public DataView FormulaView => _formulas == null ? null : _formulas.DefaultView;

        DataTable _budgetCover;
        DataTable _actualCover;
        DataTable _coverFields;
        DataTable _coverTitles;

        public DataView CoverFieldView => _coverFields == null ? null : _coverFields.DefaultView;

        public DataView CoverTitleExpenseView { get; private set; }
        public DataView CoverTitleIncomeView { get; private set; }
        public DataView CoverTitleHeadingView { get; private set; }
        public DataView CoverTitleTotalView { get; private set; }

        public ICommand PickSectionColorCommand { get; }

        public ICommand PreviewFormulasCommand { get; }

        public ICommand LoadDefaultFormulasCommand { get; }

        public ICommand AppendOperandCommand { get; }

        public ICommand AppendOperatorCommand { get; }

        public ICommand UndoFormulaCommand { get; }

        public ICommand ClearFormulaCommand { get; }

        public ICommand CoverFieldPreviewCommand { get; }
        public ICommand CopyBudgetCoverFieldCommand { get; }

        int _coverFieldPreviewMode;
        public int CoverFieldPreviewMode
        {
            get { return _coverFieldPreviewMode; }
            set
            {
                if (_coverFieldPreviewMode == value)
                    return;
                _coverFieldPreviewMode = value;
                OnPropertyChanged(nameof(CoverFieldPreviewMode));
            }
        }

        public ObservableCollection<FormulaOperand> FormulaOperands { get; } = new ObservableCollection<FormulaOperand>();

        FormulaOperand _selectedOperand;
        public FormulaOperand SelectedOperand
        {
            get { return _selectedOperand; }
            set
            {
                _selectedOperand = value;
                OnPropertyChanged(nameof(SelectedOperand));
            }
        }

        string _formulaDraft = "";
        public string FormulaDraft
        {
            get { return _formulaDraft; }
            private set
            {
                _formulaDraft = value ?? "";
                OnPropertyChanged(nameof(FormulaDraft));
            }
        }

        bool _formulaLocked;
        bool _syncLock;
        public bool FormulaLocked
        {
            get { return _formulaLocked; }
            set
            {
                if (_formulaLocked == value)
                    return;
                _formulaLocked = value;
                OnPropertyChanged(nameof(FormulaLocked));
                OnPropertyChanged(nameof(FormulaOpen));
                if (_syncLock)
                    return;
                DataRow row = CurrentFormulaRow(false);
                if (row != null && row.Table.Columns.Contains("Locked"))
                    row["Locked"] = value;
            }
        }

        public bool FormulaOpen
        {
            get { return !_formulaLocked; }
        }

        Visibility _companyBasedParameterVisibility = Visibility.Collapsed;
        public Visibility CompanyBasedParameterVisibility
        {
            get { return _companyBasedParameterVisibility; }
            set
            {
                _companyBasedParameterVisibility = value;
                OnPropertyChanged("CompanyBasedParameterVisibility");
            }
        }

        int? _parameterCompanyId;
        public int? ParameterCompanyId
        {
            get { return _parameterCompanyId; }
            set
            {
                if (_parameterCompanyId == value) return;
                _parameterCompanyId = value;
                OnPropertyChanged("ParameterCompanyId");
                LoadParameters();
            }
        }

        public BudgetManagementParameterPM(IContainerExtension container)
            : base(container)
        {
            foreach (ReportSectionPaint.Section section in ReportSectionPaint.Catalog)
            {
                SectionColors.Add(new SectionColorRow
                {
                    ParameterId = section.ParameterId,
                    Title = section.Title,
                    Bold = section.Bold,
                    Back = section.Back,
                    Fore = section.Fore
                });
            }
            foreach (BudgetReceiptSeries.Row series in BudgetReceiptSeries.Catalog)
            {
                ReceiptSeries.Add(new ReceiptSeriesRow
                {
                    ParameterId = series.ParameterId,
                    BudgetType = series.BudgetType,
                    Title = series.Title,
                    Series = series.Series
                });
            }
            PickSectionColorCommand = new SectionColorPickCommand(PickSectionColor);
            PreviewFormulasCommand = new SectionColorPickCommand(p => PreviewFormulas());
            LoadDefaultFormulasCommand = new SectionColorPickCommand(p => LoadDefaultFormulas());
            AppendOperandCommand = new SectionColorPickCommand(p => AppendSelectedOperand());
            AppendOperatorCommand = new SectionColorPickCommand(AppendOperator);
            UndoFormulaCommand = new SectionColorPickCommand(p => UndoFormula());
            ClearFormulaCommand = new SectionColorPickCommand(p => ClearFormula());
            CoverFieldPreviewCommand = new SectionColorPickCommand(p => PreviewCoverFields());
            CopyBudgetCoverFieldCommand = new SectionColorPickCommand(p => CopyBudgetCoverFields());
        }

        void PickSectionColor(object parameter)
        {
            string key = parameter as string;
            if (string.IsNullOrEmpty(key))
                return;
            string[] parts = key.Split('|');
            int index;
            if (parts.Length != 2 || !int.TryParse(parts[0], out index) || index < 0 || index >= SectionColors.Count)
                return;

            SectionColorRow row = SectionColors[index];
            bool back = parts[1] == "B";
            Color current = back ? row.BackColor : row.ForeColor;
            using (System.Windows.Forms.ColorDialog dialog = new System.Windows.Forms.ColorDialog())
            {
                dialog.FullOpen = true;
                dialog.AnyColor = true;
                dialog.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
                System.Windows.Forms.IWin32Window owner = ActiveForm();
                System.Windows.Forms.DialogResult result = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
                if (result != System.Windows.Forms.DialogResult.OK)
                    return;
                Color picked = Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B);
                if (back)
                    row.BackColor = picked;
                else
                    row.ForeColor = picked;
            }
        }

        static System.Windows.Forms.IWin32Window ActiveForm()
        {
            Window window = Application.Current == null ? null : Application.Current.MainWindow;
            if (window == null)
                return null;
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
                return null;
            return new FormOwner(handle);
        }

        public override void Init()
        {
            base.Init();
            Lists = ActiveSession.LookupList.GetChild(UtilityFunctions.GetConnection(ActiveSession.dbInfo.DBProvider, ActiveSession.dbInfo.ConnectionString));
            BudgetLookups.Ensure(Lists);
            EnsureYearRuleList();
            EnsurePersonnelEntryModeList();
            EnsureRowRefs();

            InsertContextMenu(AddToMenu(new MenuItemPM(SLanguage.GetString("Kaydet"), "SaveParametersCommand") { ShortcutKey = System.Windows.Input.Key.F5, ShortcutKeyModifier = System.Windows.Input.ModifierKeys.None }, null));

            CompanyBasedParameterVisibility = Visibility.Collapsed;

            int companyId = BudgetDb.CompanyId;
            if (companyId <= 0 && ActiveSession != null && ActiveSession.ActiveCompany != null)
                companyId = Convert.ToInt32(ActiveSession.ActiveCompany.RecId);
            if (companyId > 0)
                _parameterCompanyId = companyId;
            LoadParameters();
            OnPropertyChanged("ParameterCompanyId");
            Application.Current?.Dispatcher.BeginInvoke(new Action(LockYearRules), DispatcherPriority.ContextIdle);
            Application.Current?.Dispatcher.BeginInvoke(new Action(WatchParameterGrids), DispatcherPriority.ContextIdle);
        }

        const string YearRuleListName = "BudgetYearRuleList";
        const string PersonnelEntryModeListName = "PersonnelEntryModeList";
        const string RowRefListName = "BudgetRowRefList";

        static readonly string[][] FixedRowRefs =
        {
            new[] { "TONAJ", "Tonaj" },
            new[] { "KUR", "Kur" },
            new[] { "GLXX", "Gelir grupları" },
            new[] { "GDXX", "GD grupları" },
            new[] { "GÇXX", "Gider grupları" },
            new[] { "GELIR_TOP", "Gelirler toplamı" },
            new[] { "BRUT_KG", "Brüt Kg" },
            new[] { "SATIS_KG", "Satış Kg" },
            new[] { "NET_KG", "Net Kg" },
            new[] { "FX_GELIR", "Döviz gelir" },
            new[] { "GIDER_TOP", "GD giderler toplamı" },
            new[] { "GIDER_TOP_ALT", "Giderler toplamı" },
            new[] { "GIDER_KG", "Gider Kg" },
            new[] { "AMORT_HARIC_KG", "Amortisman hariç Kg" },
            new[] { "EBITDA_KG", "E Bitda Kg" },
            new[] { "FX_GIDER_KG", "Döviz Gider/Kg Başına" },
            new[] { "KAR", "Kar" },
            new[] { "KAR_AMORT", "Amortisman hariç kar" },
            new[] { "EBITDA", "E Bitda" },
            new[] { "EBITDA_EUR", "E Bitda döviz" },
            new[] { "EBITDA_PCT", "E Bitda oran" }
        };

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(901, "SaveParametersCommand", SLanguage.GetString("Parametreleri Kaydet"), OnSaveParametersCommand, null);
            CmdList.AddCmd(902, "RevertParametersCommand", SLanguage.GetString("Geri Al"), OnRevertParametersCommand, null);
            CmdList.AddCmd(903, "DefaultParametersCommand", SLanguage.GetString("Öndeğer"), OnDefaultParametersCommand, null);
            CmdList.AddCmd(904, "CancelParametersCommand", SLanguage.GetString("Vazgeç"), OnCancelParametersCommand, null);
            CmdList.AddCmd(905, "UnlockCoverFieldCommand", SLanguage.GetString("Kilit Aç"), OnUnlockCoverFieldCommand, null);
        }

        LiveGridControl _columnGrid;

        void WatchParameterGrids()
        {
            foreach (string name in new[] { "CoverTitleExpenseGrid", "CoverTitleIncomeGrid", "CoverTitleHeadingGrid", "FormulaGrid", "CoverFieldGrid" })
            {
                LiveGridControl grid = FCtrl(name) as LiveGridControl;
                if (grid == null)
                    continue;
                grid.PreviewMouseDown += (sender, e) => _columnGrid = grid;
                grid.GotKeyboardFocus += (sender, e) => _columnGrid = grid;
            }
            WireTitlePage("CoverTitleExpenseGrid", "Gider", BudgetManagementConsts.CDTypeExpense);
            WireTitlePage("CoverTitleIncomeGrid", "Gelir", BudgetManagementConsts.CDTypeIncome);
            WireTitlePage("CoverTitleHeadingGrid", "Baslik", BudgetManagementConsts.CDTypeExpense);
            LiveGridControl fields = FCtrl("CoverFieldGrid") as LiveGridControl;
            if (fields == null)
                return;
            fields.Loaded -= OnCoverFieldGridLoaded;
            fields.Loaded += OnCoverFieldGridLoaded;
            AllowCostCode(fields);
            TableView view = fields.View as TableView;
            if (view == null)
                return;
            view.ShowingEditor -= OnCoverFieldShowingEditor;
            view.ShowingEditor += OnCoverFieldShowingEditor;
            view.ShownEditor -= OnCoverFieldShownEditor;
            view.ShownEditor += OnCoverFieldShownEditor;
            view.HiddenEditor -= OnCoverFieldHiddenEditor;
            view.HiddenEditor += OnCoverFieldHiddenEditor;
            view.CellValueChanged -= OnCoverFieldValueChanged;
            view.CellValueChanged += OnCoverFieldValueChanged;
        }

        void OnRevertParametersCommand(ISysCommandParam arg)
        {
            if (SysMng.ActWndMng.ShowMsgYesNo(SLanguage.GetString("Yapılan değişiklikler geri alınsın mı?"), ConstantStr.Warning) != Sentez.Common.InformationMessages.MessageBoxResult.Yes)
                return;
            FocusParameterTab();
            LoadParameters();
        }

        void OnDefaultParametersCommand(ISysCommandParam arg)
        {
            LiveGridControl grid = _columnGrid;
            if (grid == null)
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Kolon öndeğeri için önce ızgaraya tıklayın."), ConstantStr.Warning);
                return;
            }
            grid.OnRestoreDefaultColumns();
        }

        void OnUnlockCoverFieldCommand(ISysCommandParam arg)
        {
            LiveGridControl grid = FCtrl("CoverFieldGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.CurrentItem as DataRowView;
            if (item == null || item.Row == null || item.Row.RowState == DataRowState.Detached || item.Row.RowState == DataRowState.Deleted)
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Kilit açmak için satır seçin."), ConstantStr.Warning);
                return;
            }
            if (!LockedOf(item.Row))
                return;
            item.Row["Locked"] = false;
        }

        void OnCancelParametersCommand(ISysCommandParam arg)
        {
            OnCloseCommand(null);
        }

        void FocusParameterTab()
        {
            TabControl focusedTab = FCtrl("TabGenel") as TabControl;
            if (focusedTab != null)
                focusedTab.Focus();
        }

        bool _closingScreen;

        public override void OnCloseCommand(ISysCommandParam obj)
        {
            if (_closingScreen)
            {
                base.OnCloseCommand(obj);
                return;
            }
            if (SysMng?.ActWndMng == null)
            {
                base.OnCloseCommand(obj);
                return;
            }
            if (SysMng.ActWndMng.ShowMsgYesNo(SLanguage.GetString("Gerçekten çıkmak istiyor musunuz?"), ConstantStr.Warning) != Sentez.Common.InformationMessages.MessageBoxResult.Yes)
                return;
            if (SysMng.ActWndMng.ShowMsgYesNo(SLanguage.GetString("Değişiklikleri kayıt edecek misiniz?"), ConstantStr.Warning) == Sentez.Common.InformationMessages.MessageBoxResult.Yes
                && !TrySaveParameters())
                return;
            _closingScreen = true;
            try
            {
                base.OnCloseCommand(obj);
            }
            finally
            {
                _closingScreen = false;
            }
        }
    }
}
