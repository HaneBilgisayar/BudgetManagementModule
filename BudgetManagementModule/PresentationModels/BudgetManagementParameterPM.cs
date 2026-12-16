using BudgetManagementModule.Common;
using BudgetManagementModule.Parameters;
using BudgetManagementModule.Services;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Data.Tools;
using Sentez.Localization;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Data;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;

namespace BudgetManagementModule.PresentationModels
{
    public class BudgetManagementParameterPM : PMDesktop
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

        public DataView BudgetCoverView => _budgetCover == null ? null : _budgetCover.DefaultView;

        public DataView ActualCoverView => _actualCover == null ? null : _actualCover.DefaultView;

        public DataView CoverFieldView => _coverFields == null ? null : _coverFields.DefaultView;

        public ICommand PickSectionColorCommand { get; }

        public ICommand PreviewFormulasCommand { get; }

        public ICommand LoadDefaultFormulasCommand { get; }

        public ICommand AppendOperandCommand { get; }

        public ICommand AppendOperatorCommand { get; }

        public ICommand UndoFormulaCommand { get; }

        public ICommand ClearFormulaCommand { get; }

        public ICommand InsertBudgetCoverRowCommand { get; }

        public ICommand InsertActualCoverRowCommand { get; }

        public ICommand CoverFieldPreviewCommand { get; }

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
            InsertBudgetCoverRowCommand = new SectionColorPickCommand(p => InsertCoverRow(true));
            InsertActualCoverRowCommand = new SectionColorPickCommand(p => InsertCoverRow(false));
            CoverFieldPreviewCommand = new SectionColorPickCommand(p => PreviewCoverFields());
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
            EnsureYearRuleList();
            EnsureCoverRowLists();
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

        void EnsureRowRefs()
        {
            if (Lists == null)
                return;
            List<string> displays = new List<string> { "" };
            List<string> values = new List<string> { "" };
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] pair in FixedRowRefs)
                AddRowRef(displays, values, seen, pair[0], pair[1]);
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId > 0)
            {
                DataTable groups = BudgetDb.Query("ParameterRowRefs", @"
SELECT BudgetGroupCode, BudgetGroupName
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode", BudgetDb.Args("C", companyId));
                foreach (DataRow group in groups.Rows)
                    AddRowRef(displays, values, seen, BudgetDb.Str(group["BudgetGroupCode"]), BudgetDb.Str(group["BudgetGroupName"]));
            }
            TakeRowRefs(_formulas, displays, values, seen);
            if (Lists.Contains(RowRefListName))
                Lists.ClearValues(RowRefListName);
            Lists.AddLookupList(RowRefListName, "Display", typeof(string), displays.ToArray(), "Value", typeof(string), values.ToArray());
            FillFormulaOperands();
        }

        void FillFormulaOperands()
        {
            List<FormulaOperand> next = new List<FormulaOperand>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string[] pair in FixedRowRefs)
                AddOperand(next, seen, pair[0], pair[1]);
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId > 0)
            {
                DataTable groups = BudgetDb.Query("FormulaOperands", @"
SELECT BudgetGroupCode, BudgetGroupName
FROM Erp_BudgetMainGroup WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
ORDER BY BudgetGroupCode", BudgetDb.Args("C", companyId));
                foreach (DataRow group in groups.Rows)
                    AddOperand(next, seen, BudgetDb.Str(group["BudgetGroupCode"]), BudgetDb.Str(group["BudgetGroupName"]));
            }
            if (_formulas != null)
            {
                foreach (DataRow row in _formulas.Rows)
                {
                    if (row.RowState == DataRowState.Deleted)
                        continue;
                    AddOperand(next, seen, Cell(row, "Code"), Cell(row, "Name"));
                }
            }
            FormulaOperands.Clear();
            foreach (FormulaOperand operand in next)
                FormulaOperands.Add(operand);
        }

        static void AddOperand(List<FormulaOperand> list, HashSet<string> seen, string code, string name)
        {
            code = (code ?? "").Trim();
            string key = Fold(code);
            if (key.Length == 0 || !seen.Add(key))
                return;
            name = (name ?? "").Trim();
            list.Add(new FormulaOperand
            {
                Code = code,
                Display = name.Length == 0 || Fold(name) == key ? code : code + " — " + name
            });
        }

        void AppendSelectedOperand()
        {
            if (SelectedOperand == null)
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Detay satır seçin."), ConstantStr.Warning);
                return;
            }
            AppendFormulaPiece(SelectedOperand.Code);
        }

        void AppendOperator(object parameter)
        {
            string symbol = parameter as string;
            if (symbol != "+" && symbol != "-" && symbol != "*" && symbol != "/" && symbol != "(" && symbol != ")")
                return;
            AppendFormulaPiece(symbol);
        }

        void UndoFormula()
        {
            DataRow row = CurrentFormulaRow(true);
            if (row == null || FormulaIsLocked(row))
                return;
            row["Formula"] = DropLastToken(Cell(row, "Formula"));
            ShowFormulaDraft(row);
        }

        void ClearFormula()
        {
            DataRow row = CurrentFormulaRow(true);
            if (row == null || FormulaIsLocked(row))
                return;
            row["Formula"] = "";
            ShowFormulaDraft(row);
        }

        void AppendFormulaPiece(string piece)
        {
            DataRow row = CurrentFormulaRow(true);
            if (row == null || FormulaIsLocked(row))
                return;
            row["Formula"] = Cell(row, "Formula") + piece;
            ShowFormulaDraft(row);
        }

        bool FormulaIsLocked(DataRow row)
        {
            if (!LockedOf(row))
                return false;
            SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Formül kilitli. Tanım değiştirilemez."), ConstantStr.Warning);
            return true;
        }

        DataRow CurrentFormulaRow(bool warn)
        {
            LiveGridControl grid = FCtrl("FormulaGrid") as LiveGridControl;
            DataRowView item = grid == null ? null : grid.CurrentItem as DataRowView;
            if (item != null && item.Row != null && item.Row.RowState != DataRowState.Detached && item.Row.RowState != DataRowState.Deleted)
                return item.Row;
            if (warn)
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Formül satırı seçin."), ConstantStr.Warning);
            return null;
        }

        void OnFormulaCurrentChanged(object sender, EventArgs e)
        {
            ShowFormulaDraft(CurrentFormulaRow(false));
        }

        void OnOperandDoubleClick(object sender, MouseButtonEventArgs e)
        {
            AppendSelectedOperand();
        }

        void ShowFormulaDraft(DataRow row)
        {
            FormulaDraft = row == null ? "" : Cell(row, "Formula");
            PaintOperands(FormulaDraft);
            _syncLock = true;
            try
            {
                FormulaLocked = LockedOf(row);
            }
            finally
            {
                _syncLock = false;
            }
        }

        void PaintOperands(string formula)
        {
            HashSet<string> tokens = FormulaTokens(formula);
            foreach (FormulaOperand operand in FormulaOperands)
                operand.Used = operand != null && tokens.Contains(Fold(operand.Code));
        }

        static HashSet<string> FormulaTokens(string formula)
        {
            HashSet<string> tokens = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(formula))
                return tokens;
            StringBuilder word = new StringBuilder();
            foreach (char character in formula)
            {
                if (char.IsLetterOrDigit(character))
                {
                    word.Append(character);
                    continue;
                }
                if (word.Length > 0)
                {
                    tokens.Add(Fold(word.ToString()));
                    word.Clear();
                }
            }
            if (word.Length > 0)
                tokens.Add(Fold(word.ToString()));
            return tokens;
        }

        static bool LockedOf(DataRow row)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains("Locked") || row.IsNull("Locked"))
                return false;
            object value = row["Locked"];
            if (value is bool bit)
                return bit;
            string text = Convert.ToString(value).Trim();
            return text == "1" || text.Equals("True", StringComparison.OrdinalIgnoreCase);
        }

        static string DropLastToken(string formula)
        {
            string text = (formula ?? "").TrimEnd();
            if (text.Length == 0)
                return "";
            int index = text.Length - 1;
            if (!char.IsLetterOrDigit(text[index]))
                return text.Substring(0, index).TrimEnd();
            while (index >= 0 && char.IsLetterOrDigit(text[index]))
                index--;
            return text.Substring(0, index + 1).TrimEnd();
        }

        static void TakeRowRefs(DataTable table, List<string> displays, List<string> values, HashSet<string> seen)
        {
            if (table == null)
                return;
            bool parent = table.Columns.Contains("ParentCode");
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted)
                    continue;
                AddRowRef(displays, values, seen, Cell(row, "Code"), Cell(row, "Name"));
                AddRowRef(displays, values, seen, Cell(row, "LineCode"), "");
                if (parent)
                    AddRowRef(displays, values, seen, Cell(row, "ParentCode"), "");
            }
        }

        static void AddRowRef(List<string> displays, List<string> values, HashSet<string> seen, string code, string name)
        {
            code = (code ?? "").Trim();
            string key = Fold(code);
            if (key.Length == 0 || !seen.Add(key))
                return;
            name = (name ?? "").Trim();
            displays.Add(name.Length == 0 || Fold(name) == key ? code : code + " — " + name);
            values.Add(code);
        }

        void OnFormulaChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (e.Column == null)
                return;
            if (e.Column.ColumnName != "Locked" && e.Column.ColumnName != "Formula")
                return;
            if (e.Row == CurrentFormulaRow(false))
                ShowFormulaDraft(e.Row);
        }

        void EnsureYearRuleList()
        {
            if (Lists == null || Lists.Contains(YearRuleListName))
                return;
            Lists.AddLookupList(YearRuleListName, "Display", typeof(string),
                new object[] { "Toplam", "Yeniden Hesap", "Sıfır Hariç Ortalama" },
                "Value", typeof(string),
                new object[] { "Sum", "Recompute", "AverageNonZero" });
        }

        const string CoverKindListName = "CoverLineKindList";
        const string CoverSectionListName = "CoverSectionList";

        void EnsureCoverRowLists()
        {
            if (Lists == null)
                return;
            if (!Lists.Contains(CoverKindListName))
            {
                Lists.AddLookupList(CoverKindListName, "Display", typeof(string),
                    new object[] { "Başlık", "Kalem", "Formül" },
                    "Value", typeof(string),
                    new object[] { "Header", "Detail", "Formula" });
            }
            if (!Lists.Contains(CoverSectionListName))
            {
                Lists.AddLookupList(CoverSectionListName, "Display", typeof(string),
                    new object[] { "Tonaj", "Kur", "Gelir", "Gider", "Sonuç" },
                    "Value", typeof(string),
                    new object[] { "Tonaj", "Kur", "Gelir", "Gider", "Sonuc" });
            }
        }

        void EnsurePersonnelEntryModeList()
        {
            if (Lists == null || Lists.Contains(PersonnelEntryModeListName))
                return;
            Lists.AddLookupList(PersonnelEntryModeListName, "Display", typeof(string),
                new object[] { SLanguage.GetString("Proje Bazında"), SLanguage.GetString("Departman Bazında") },
                "Value", typeof(int),
                new object[] { 1, 2 });
        }

        int _yearRuleTries;

        void LockYearRules()
        {
            _yearRuleTries++;
            bool formula = LockYearRule("FormulaGrid");
            bool budgetCover = LockYearRule("BudgetCoverGrid");
            bool actualCover = LockYearRule("ActualCoverGrid");
            WireFormulaBuilder();
            if ((!formula || !budgetCover || !actualCover) && _yearRuleTries < 6)
                Application.Current?.Dispatcher.BeginInvoke(new Action(LockYearRules), DispatcherPriority.Background);
        }

        void WireFormulaBuilder()
        {
            LiveGridControl grid = FCtrl("FormulaGrid") as LiveGridControl;
            if (grid != null)
            {
                grid.CurrentItemChanged -= OnFormulaCurrentChanged;
                grid.CurrentItemChanged += OnFormulaCurrentChanged;
            }
            ListBox list = FCtrl("FormulaOperandList") as ListBox;
            if (list != null)
            {
                list.MouseDoubleClick -= OnOperandDoubleClick;
                list.MouseDoubleClick += OnOperandDoubleClick;
            }
        }

        bool LockYearRule(string name)
        {
            LiveGridControl grid = FCtrl(name) as LiveGridControl;
            if (grid == null)
                return false;
            if (ApplyYearRuleLock(grid))
                return true;
            grid.Loaded -= OnYearRuleGridLoaded;
            grid.Loaded += OnYearRuleGridLoaded;
            return false;
        }

        void OnYearRuleGridLoaded(object sender, RoutedEventArgs e)
        {
            ApplyYearRuleLock(sender as LiveGridControl);
        }

        bool ApplyYearRuleLock(LiveGridControl grid)
        {
            if (grid == null || grid.Columns == null)
                return false;
            bool found = false;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                ComboBoxEditSettings combo = column.EditSettings as ComboBoxEditSettings;
                if (combo != null)
                    combo.IsTextEditable = false;
                if (column.FieldName != "YearRule")
                    continue;
                found = true;
                ComboBoxEditSettings settings = combo;
                if (settings == null && column.EditSettings != null)
                {
                    var editable = column.EditSettings.GetType().GetProperty("IsTextEditable");
                    if (editable != null && editable.CanWrite)
                        editable.SetValue(column.EditSettings, false);
                    continue;
                }
                if (settings == null)
                {
                    settings = new ComboBoxEditSettings();
                    column.EditSettings = settings;
                    if (Lists != null && Lists.Contains(YearRuleListName))
                        settings.ItemsSource = Lists[YearRuleListName];
                    settings.DisplayMember = "Display";
                    settings.ValueMember = "Value";
                }
                settings.IsTextEditable = false;
            }
            return found;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(901, "SaveParametersCommand", SLanguage.GetString("Parametreleri Kaydet"), OnSaveParametersCommand, null);
        }

        void LoadParameters()
        {
            LoadActualTonnageServices();
            var parameters = SysMng.Instance.getSession().ParamService.GetParameterClass<BudgetManagementParameters>();
            if (parameters == null)
                return;

            parameters.Load(ParameterCompanyId, null, null, SysMng.Instance.getSession().dbInfo.Connection);
            if (_hooked != null)
                _hooked.PropertyChanged -= OnParameterChanged;
            _hooked = parameters;
            _hooked.PropertyChanged += OnParameterChanged;
            if (parameters.WorkingYear < 2000 || parameters.WorkingYear > 2100)
                parameters.WorkingYear = DateTime.Today.Year;
            if (parameters.PersonnelBudgetEntryMode != 1 && parameters.PersonnelBudgetEntryMode != 2)
                parameters.PersonnelBudgetEntryMode = 1;
            BudgetManagementParameters = parameters;
            LoadActualTonnageUnits();
            LoadSectionColors();
            LoadReceiptSeries();
            LoadFormulas();
            LoadCoverRows();
            LoadCoverFields();
        }

        void LoadReceiptSeries()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            List<BudgetReceiptSeries.Row> loaded = BudgetReceiptSeries.Load(companyId);
            for (int i = 0; i < loaded.Count && i < ReceiptSeries.Count; i++)
            {
                ReceiptSeries[i].ParameterId = loaded[i].ParameterId;
                ReceiptSeries[i].BudgetType = loaded[i].BudgetType;
                ReceiptSeries[i].Title = loaded[i].Title;
                ReceiptSeries[i].Series = loaded[i].Series;
            }
        }

        void LoadSectionColors()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            List<ReportSectionPaint.Section> loaded = ReportSectionPaint.Load(companyId);
            for (int i = 0; i < loaded.Count && i < SectionColors.Count; i++)
            {
                SectionColors[i].ParameterId = loaded[i].ParameterId;
                SectionColors[i].Title = loaded[i].Title;
                SectionColors[i].Back = loaded[i].Back;
                SectionColors[i].Fore = loaded[i].Fore;
            }
        }

        void OnParameterChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "ActualTonnageServiceCode")
                LoadActualTonnageUnits();
        }

        void LoadActualTonnageUnits()
        {
            string serviceCode = BudgetManagementParameters?.ActualTonnageServiceCode ?? string.Empty;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            _actualTonnageUnits = BudgetDb.Query("ActualTonnageUnitList", @"
SELECT CAST(ui.RecId AS INT) AS UnitItemId,
       ISNULL(us.SetCode, N'') + N' - ' + ISNULL(ui.UnitCode, N'') + N' - ' + ISNULL(ui.UnitName, N'') AS Display
FROM Erp_Service s WITH (NOLOCK)
INNER JOIN Erp_ServiceUnitItemSize z WITH (NOLOCK) ON z.ServiceId = s.RecId AND ISNULL(z.IsDeleted, 0) = 0 AND ISNULL(z.InUse, 1) = 1
INNER JOIN Meta_UnitSetItem ui WITH (NOLOCK) ON ui.RecId = z.UnitItemId
INNER JOIN Meta_UnitSet us WITH (NOLOCK) ON us.RecId = ui.UnitSetId AND ISNULL(us.IsDeleted, 0) = 0
WHERE s.CompanyId = @CompanyId
  AND ISNULL(s.IsDeleted, 0) = 0
  AND s.ServiceCode = @ServiceCode
ORDER BY us.SetCode, ui.UnitCode", BudgetDb.Args("CompanyId", companyId, "ServiceCode", serviceCode.Trim()));
            OnPropertyChanged("ActualTonnageUnits");
            if (BudgetManagementParameters == null)
                return;
            int selected = BudgetManagementParameters.ActualTonnageUnitItemId;
            bool found = false;
            foreach (DataRow row in _actualTonnageUnits.Rows)
            {
                if (BudgetDb.Int(row["UnitItemId"]) == selected)
                {
                    found = true;
                    break;
                }
            }
            if (!found && selected != 0)
                BudgetManagementParameters.ActualTonnageUnitItemId = 0;
        }

        void LoadActualTonnageServices()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            _actualTonnageServices = BudgetDb.Query("ActualTonnageServiceList", @"
SELECT s.ServiceCode,
       ISNULL(s.ServiceCode, N'') + N' - ' + ISNULL(s.ServiceName, N'') AS Display
FROM Erp_Service s WITH (NOLOCK)
WHERE s.CompanyId = @CompanyId
  AND ISNULL(s.IsDeleted, 0) = 0
  AND LTRIM(RTRIM(ISNULL(s.SpecialCode, N''))) IN (N'Bütçe', N'Budget')
ORDER BY s.ServiceCode", BudgetDb.Args("CompanyId", companyId));
            OnPropertyChanged("ActualTonnageServices");
        }

        void OnSaveParametersCommand(ISysCommandParam arg)
        {
            TabControl focusedTab = FCtrl("TabGenel") as TabControl;
            if (focusedTab != null) focusedTab.Focus();

            if (BudgetManagementParameters == null)
                return;
            string typeError = ValidateFieldTypes();
            if (!string.IsNullOrEmpty(typeError))
            {
                SysMng.ActWndMng.ShowMsg(typeError, ConstantStr.Warning);
                return;
            }
            string formulaError = ValidateFormulas();
            if (!string.IsNullOrEmpty(formulaError))
            {
                SysMng.ActWndMng.ShowMsg(formulaError, ConstantStr.Warning);
                return;
            }
            string coverError = ValidateCoverRows();
            if (!string.IsNullOrEmpty(coverError))
            {
                SysMng.ActWndMng.ShowMsg(coverError, ConstantStr.Warning);
                return;
            }
            string fieldError = ValidateCoverFields();
            if (!string.IsNullOrEmpty(fieldError))
            {
                SysMng.ActWndMng.ShowMsg(fieldError, ConstantStr.Warning);
                return;
            }

            if (BudgetManagementParameters.PersonnelBudgetEntryMode != 1 && BudgetManagementParameters.PersonnelBudgetEntryMode != 2)
                BudgetManagementParameters.PersonnelBudgetEntryMode = 1;

            foreach (ReceiptSeriesRow row in ReceiptSeries)
            {
                if (row.ParameterId == 10)
                    BudgetManagementParameters.IncomeBudgetSeries = row.Series;
                else if (row.ParameterId == 11)
                    BudgetManagementParameters.ExpenseBudgetSeries = row.Series;
            }
            StoreCoverRows();
            StoreCoverFields();
            BudgetManagementParameters.Save(ParameterCompanyId, null, null, SysMng.Instance.getSession().dbInfo.Connection);
            WriteFieldExplanations();
            SaveSectionColors();
            SaveReceiptSeries();
            if (!SaveFormulas())
                return;
        }

        string ValidateFieldTypes()
        {
            string editor = EditorTypeError("WorkingYearEdit", "Çalışma Yılı");
            if (editor != null)
                return editor;
            editor = EditorTypeError("ReceiptTypeEdit", "Fatura Tonaj Fiş Tipi");
            if (editor != null)
                return editor;
            editor = EditorTypeError("TradingGroupEdit", "Fatura Tonaj Cari Ticari Grup No");
            if (editor != null)
                return editor;

            BudgetManagementParameters parameters = BudgetManagementParameters;
            int year = parameters.WorkingYear;
            if (year != 0 && (year < 2000 || year > 2100))
                return SLanguage.GetString("Çalışma yılı 0 veya 2000 ile 2100 arasında bir sayı olmalı. 0 bugünün yılıdır.");
            if (parameters.InvoiceTonnageReceiptType < 0)
                return SLanguage.GetString("Fatura Tonaj Fiş Tipi sayı olmalı.");
            if (parameters.InvoiceTonnageTradingGroupId < 0)
                return SLanguage.GetString("Fatura Tonaj Cari Ticari Grup No sayı olmalı.");
            if (!DigitsOnly(parameters.IncomeAccountPrefix))
                return SLanguage.GetString("Gelir Bütçe Hesap Öneki yalnız rakam olmalı.");
            string expense = ExpensePrefixError(parameters.ExpenseAccountPrefixes);
            if (expense != null)
                return expense;
            if (!ColumnName(parameters.InvoiceLineKgColumn))
                return SLanguage.GetString("Fatura Satırı Kg Kolonu harf ile başlar; harf, rakam ve alt çizgi kullanılır.");
            return null;
        }

        string EditorTypeError(string name, string label)
        {
            LiveTextEdit edit = FCtrl(name) as LiveTextEdit;
            if (edit == null)
                return null;
            System.Reflection.MethodInfo method = edit.GetType().GetMethod("DoValidate", Type.EmptyTypes);
            if (method == null)
                return null;
            object ok = method.Invoke(edit, null);
            if (ok is bool valid && !valid)
                return SLanguage.GetString(label) + " " + SLanguage.GetString("sayı olmalı.");
            return null;
        }

        static bool DigitsOnly(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return true;
            foreach (char character in text.Trim())
            {
                if (character < '0' || character > '9')
                    return false;
            }
            return true;
        }

        static string ExpensePrefixError(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            string[] parts = text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return SLanguage.GetString("Gider Bütçe Hesap Önekleri üç haneli 7xx sayılardır.");
            foreach (string part in parts)
            {
                string token = part.Trim();
                int prefix;
                if (token.Length != 3 || !int.TryParse(token, out prefix) || prefix < 700 || prefix > 799)
                    return SLanguage.GetString("Gider Bütçe Hesap Önekleri üç haneli 7xx sayılardır. Örnek: 710,720,730");
            }
            return null;
        }

        static bool ColumnName(string text)
        {
            string value = (text ?? string.Empty).Trim();
            if (value.Length == 0 || value.Length > 40)
                return value.Length == 0;
            if (!(char.IsLetter(value[0]) || value[0] == '_'))
                return false;
            for (int i = 1; i < value.Length; i++)
            {
                char character = value[i];
                if (!(char.IsLetterOrDigit(character) || character == '_'))
                    return false;
            }
            return true;
        }

        void PreviewFormulas()
        {
            string error = ValidateFormulas();
            if (!string.IsNullOrEmpty(error))
            {
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                return;
            }
            List<BudgetReportFormulas.Spec> specs = new List<BudgetReportFormulas.Spec>();
            foreach (DataRow row in CurrentFormulaRows())
            {
                string code = Cell(row, "Code");
                string formula = Cell(row, "Formula");
                if (code.Length == 0 && formula.Length == 0)
                    continue;
                int sort = 0;
                int.TryParse(Cell(row, "SortOrder"), out sort);
                specs.Add(new BudgetReportFormulas.Spec
                {
                    Code = code,
                    Name = Cell(row, "Name"),
                    Formula = formula,
                    YearRule = YearRuleOf(Cell(row, "YearRule")),
                    LineCode = Cell(row, "LineCode"),
                    SortOrder = sort
                });
            }
            specs.Sort((left, right) => left.SortOrder.CompareTo(right.SortOrder));
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            int year = BudgetSettings.WorkingYear;
            string note;
            DataTable table;
            try
            {
                table = BudgetDetailEngine.FormulaPreview(companyId, year, specs, out note);
            }
            catch (Exception ex)
            {
                SysMng.ActWndMng.ShowMsg(ex.Message, ConstantStr.Warning);
                return;
            }
            DataGrid grid = new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            grid.Columns.Add(new DataGridTextColumn { Header = "Sıra", Binding = new System.Windows.Data.Binding("Sira"), Width = 50 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Kod", Binding = new System.Windows.Data.Binding("Kod"), Width = 90 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Kalem", Binding = new System.Windows.Data.Binding("Kalem"), Width = 180 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Hesaplama", Binding = new System.Windows.Data.Binding("Formul"), Width = 280 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Bütçe", Binding = new System.Windows.Data.Binding("Butce"), Width = 120 });
            grid.Columns.Add(new DataGridTextColumn { Header = "Fiili", Binding = new System.Windows.Data.Binding("Fiili"), Width = 120 });
            DockPanel panel = new DockPanel();
            TextBlock caption = new TextBlock { Text = note, Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(caption, Dock.Top);
            panel.Children.Add(caption);
            panel.Children.Add(grid);
            Window window = new Window
            {
                Title = "Hesaplama önizleme",
                Width = 920,
                Height = 560,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = panel
            };
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != window)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }

        void PreviewCoverFields()
        {
            string error = ValidateCoverRows();
            if (string.IsNullOrEmpty(error))
                error = ValidateCoverFields();
            if (!string.IsNullOrEmpty(error))
            {
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                return;
            }
            bool actual = CoverFieldPreviewMode == 1;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            int year = BudgetSettings.WorkingYear;
            string note;
            DataTable table;
            try
            {
                DataTable cover = actual ? _actualCover : _budgetCover;
                table = CoverFieldPreview.Build(companyId, year, actual, CoverRowXml.FromTable(cover), CoverFieldMap.FromTable(_coverFields), out note);
            }
            catch (Exception ex)
            {
                SysMng.ActWndMng.ShowMsg(ex.Message, ConstantStr.Warning);
                return;
            }
            string heading = actual ? "FİİLİ KAPAK" : "BÜTÇE KAPAK";
            string company = CoverCompanyName();
            string banner = BudgetTitle.Words(string.IsNullOrEmpty(company)
                ? year + " " + heading
                : year + " " + company + " " + heading);
            LiveGridControl grid = new LiveGridControl
            {
                AutoGenerateColumns = AutoGenerateColumnsMode.None,
                ItemsSource = table.DefaultView,
                ShowBorder = false,
                AllowNewRow = false,
                AllowDeleteRow = false,
                EnableSaveLayout = false
            };
            TableView view = new TableView
            {
                AllowEditing = false,
                ShowGroupPanel = false,
                NavigationStyle = GridViewNavigationStyle.Row,
                ShowColumnHeaders = true
            };
            grid.View = view;
            AddCoverColumn(grid, "Sira", "Sıra", 70, true);
            AddCoverColumn(grid, "Kod", "Kod", 110, true);
            AddCoverColumn(grid, "Kalem", "Kalem", 240, true);
            for (int month = 1; month <= 12; month++)
                AddCoverColumn(grid, "M" + month.ToString(System.Globalization.CultureInfo.InvariantCulture), CoverFieldPreview.MonthCaption(month), 110, false);
            AddCoverColumn(grid, "Total", "Toplam", 120, false);
            BudgetScreenGrid.Apply(grid, false);

            Grid panel = new Grid { Margin = new Thickness(6, 4, 6, 6) };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock title = new TextBlock
            {
                Text = banner,
                FontWeight = FontWeights.Bold,
                FontSize = 16,
                Margin = new Thickness(0, 0, 0, 4),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(title, 0);
            Grid.SetRow(grid, 1);
            TextBlock caption = new TextBlock
            {
                Text = note,
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(caption, 2);
            panel.Children.Add(title);
            panel.Children.Add(grid);
            panel.Children.Add(caption);
            Window window = new Window
            {
                Title = banner,
                Width = 1280,
                Height = 720,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = panel
            };
            if (Application.Current != null && Application.Current.MainWindow != null && Application.Current.MainWindow != window)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }

        static void AddCoverColumn(LiveGridControl grid, string field, string caption, double width, bool frozen)
        {
            grid.Columns.Add(new GridColumn
            {
                FieldName = field,
                Header = caption,
                Width = new GridColumnWidth(width),
                AllowSorting = DevExpress.Utils.DefaultBoolean.False,
                ReadOnly = true,
                Fixed = frozen ? FixedStyle.Left : FixedStyle.None
            });
        }

        static string CoverCompanyName()
        {
            object company = BudgetDb.Session?.ActiveCompany;
            if (company == null)
                return "";
            System.Reflection.PropertyInfo property = company.GetType().GetProperty("CompanyName")
                ?? company.GetType().GetProperty("Name");
            string name = property?.GetValue(company) as string;
            return string.IsNullOrWhiteSpace(name) ? "" : name.Trim();
        }

        void LoadFormulas()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            _loadedFormulaCodes.Clear();
            _formulas = new DataTable();
            _formulas.Columns.Add("SortOrder", typeof(int));
            _formulas.Columns.Add("Code", typeof(string));
            _formulas.Columns.Add("Name", typeof(string));
            _formulas.Columns.Add("Description", typeof(string));
            _formulas.Columns.Add("Formula", typeof(string));
            _formulas.Columns.Add("YearRule", typeof(string));
            _formulas.Columns.Add("LineCode", typeof(string));
            _formulas.Columns.Add("Section", typeof(string));
            _formulas.Columns.Add("InUse", typeof(bool));
            _formulas.Columns.Add("Locked", typeof(bool));
            _formulas.Columns.Add("OriginalCode", typeof(string));
            _formulas.Columns["InUse"].DefaultValue = true;
            _formulas.Columns["Locked"].DefaultValue = false;
            _formulas.ColumnChanged += OnFormulaChanged;
            if (!BudgetReportFormulas.TableExists())
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı."), ConstantStr.Warning);
            else if (companyId > 0)
            {
                string seeded = BudgetReportFormulaSeed.Apply(companyId, BudgetDb.UserId);
                if (!string.IsNullOrEmpty(seeded))
                    SysMng.ActWndMng.ShowMsg(seeded, ConstantStr.Warning);
                DataTable loaded = BudgetDb.Query("ParameterFormulas", @"
SELECT Code, Name, Description, Formula, YearRule, LineCode, Section, ISNULL(InUse, 1) AS InUse, ISNULL(Locked, 0) AS Locked, ISNULL(SortOrder, 0) AS SortOrder
FROM Erp_BudgetReportTotalFormula WITH (NOLOCK)
WHERE CompanyId = @C AND ISNULL(IsDeleted, 0) = 0
ORDER BY SortOrder, Code", BudgetDb.Args("C", companyId));
                foreach (DataRow source in loaded.Rows)
                {
                    DataRow row = _formulas.NewRow();
                    string code = BudgetDb.Str(source["Code"]).Trim();
                    row["SortOrder"] = BudgetDb.Int(source["SortOrder"]);
                    row["Code"] = code;
                    row["Name"] = BudgetDb.Str(source["Name"]).Trim();
                    row["Description"] = BudgetDb.Str(source["Description"]).Trim();
                    row["Formula"] = BudgetDb.Str(source["Formula"]).Trim();
                    row["YearRule"] = BudgetDb.Str(source["YearRule"]).Trim();
                    row["LineCode"] = BudgetDb.Str(source["LineCode"]).Trim();
                    row["Section"] = BudgetDb.Str(source["Section"]).Trim();
                    row["InUse"] = BudgetDb.Int(source["InUse"]) != 0;
                    row["Locked"] = source.Table.Columns.Contains("Locked") && BudgetDb.Int(source["Locked"]) != 0;
                    row["OriginalCode"] = code;
                    _formulas.Rows.Add(row);
                    if (code.Length > 0)
                        _loadedFormulaCodes.Add(code);
                }
            }
            _formulas.AcceptChanges();
            OnPropertyChanged(nameof(FormulaView));
            EnsureRowRefs();
        }

        void LoadDefaultFormulas()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId <= 0)
                return;
            if (!BudgetReportFormulas.TableExists())
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Bütçe modülü veritabanı güncellemesi yapılmamış; hesaplama formül tablosu (Erp_BudgetReportTotalFormula) eksik. Uygulama yeniden açılıp veritabanı güncellemesi çalıştırılmalı."), ConstantStr.Warning);
                return;
            }
            if (BudgetReportFormulas.Count(companyId) > 0)
            {
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Formül kayıtları duruyor. Varsayılan yüklenmedi."), ConstantStr.Warning);
                return;
            }
            string seeded = BudgetReportFormulaSeed.Apply(companyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(seeded))
            {
                SysMng.ActWndMng.ShowMsg(seeded, ConstantStr.Warning);
                return;
            }
            LoadFormulas();
        }

        string ValidateFormulas()
        {
            if (_formulas == null)
                return null;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool gelir = false;
            bool gd = false;
            bool gc = false;
            foreach (DataRow row in CurrentFormulaRows())
            {
                string code = Cell(row, "Code");
                string name = Cell(row, "Name");
                string line = Cell(row, "LineCode");
                string formula = Cell(row, "Formula");
                string description = Cell(row, "Description");
                string section = Cell(row, "Section");
                string year = YearRuleOf(Cell(row, "YearRule"));
                if (code.Length == 0 && name.Length == 0 && line.Length == 0 && formula.Length == 0 && description.Length == 0 && section.Length == 0)
                    continue;
                if (code.Length == 0 || name.Length == 0 || line.Length == 0 || formula.Length == 0)
                    return SLanguage.GetString("Hesaplama satırında kod, kalem, ızgara ve formül dolu olmalıdır.");
                if (year == null)
                    return SLanguage.GetString("Yıl kuralı Toplam, Yeniden Hesap veya Sıfır Hariç Ortalama olmalıdır.");
                if (!seen.Add(Fold(code)))
                    return SLanguage.GetString("Aynı hesaplama kodu iki satırda duramaz: ") + code;
                if (Fold(code) == "GGTOP") gelir = true;
                if (Fold(code) == "GDTOP") gd = true;
                if (Fold(code) == "GCTOP") gc = true;
            }
            if (_loadedFormulaCodes.Count > 0 && (!gelir || !gd || !gc))
                return SLanguage.GetString("GGTOP, GDTOP ve GÇTOP silinmez.");
            return null;
        }

        bool SaveFormulas()
        {
            if (_formulas == null)
                return true;
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            if (companyId <= 0)
                return true;
            if (!BudgetReportFormulas.TableExists())
                return true;

            HashSet<string> kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in CurrentFormulaRows())
            {
                string code = Cell(row, "Code");
                string name = Cell(row, "Name");
                string line = Cell(row, "LineCode");
                string formula = Cell(row, "Formula");
                string description = Cell(row, "Description");
                string section = Cell(row, "Section");
                if (code.Length == 0 && name.Length == 0 && line.Length == 0 && formula.Length == 0 && description.Length == 0 && section.Length == 0)
                    continue;
                string year = YearRuleOf(Cell(row, "YearRule"));
                int sort = 0;
                int.TryParse(Cell(row, "SortOrder"), out sort);
                string original = Cell(row, "OriginalCode");
                string key = original.Length > 0 ? original : code;
                Dictionary<string, object> args = BudgetDb.Args(
                    "C", companyId,
                    "Code", code,
                    "Key", key,
                    "Name", name,
                    "Description", description,
                    "Line", line,
                    "Formula", formula,
                    "Year", year,
                    "Section", section.Length == 0 ? "Formulas" : section,
                    "Sort", sort,
                    "InUse", Flag(row, "InUse") ? 1 : 0,
                    "Locked", LockedOf(row) ? 1 : 0,
                    "User", BudgetDb.UserId);
                string error = BudgetDb.Execute(@"
UPDATE Erp_BudgetReportTotalFormula
SET Code=@Code, Name=@Name, Description=@Description, LineCode=@Line, Formula=@Formula, YearRule=@Year, Section=@Section, SortOrder=@Sort, InUse=@InUse, Locked=@Locked, UpdatedAt=GETDATE(), UpdatedBy=@User
WHERE CompanyId=@C AND Code=@Key AND ISNULL(IsDeleted,0)=0;
IF @@ROWCOUNT = 0
INSERT INTO Erp_BudgetReportTotalFormula (CompanyId, Code, Name, Description, Formula, YearRule, LineCode, Section, SortOrder, InUse, Locked, InsertedAt, InsertedBy, IsDeleted)
VALUES (@C, @Code, @Name, @Description, @Formula, @Year, @Line, @Section, @Sort, @InUse, @Locked, GETDATE(), @User, 0);", args);
                if (!string.IsNullOrEmpty(error))
                {
                    SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                    return false;
                }
                Dictionary<string, object> totalArgs = BudgetDb.Args(
                    "C", companyId,
                    "Code", code,
                    "Key", key,
                    "Name", name,
                    "Description", description,
                    "Line", line,
                    "Formula", formula,
                    "Year", year,
                    "Section", section.Length == 0 ? "Formulas" : section,
                    "Sort", sort,
                    "Step", MirrorStep(code),
                    "Kind", MirrorKind(code, line),
                    "InUse", Flag(row, "InUse") ? 1 : 0,
                    "User", BudgetDb.UserId);
                string totalError = BudgetDb.Execute(@"
IF OBJECT_ID(N'Erp_BudgetReportTotal', N'U') IS NOT NULL
BEGIN
UPDATE Erp_BudgetReportTotal
SET Code=@Code, Name=@Name, Description=@Description, LineCode=@Line, Formula=@Formula, YearRule=@Year, Section=@Section, SortOrder=@Sort, Step=@Step, ValueKind=@Kind, InUse=@InUse, UpdatedAt=GETDATE(), UpdatedBy=@User
WHERE CompanyId=@C AND Code=@Key AND ISNULL(IsDeleted,0)=0;
IF @@ROWCOUNT = 0
INSERT INTO Erp_BudgetReportTotal (CompanyId, Code, Name, Description, Formula, Step, ParentCode, Section, ValueKind, SortOrder, YearRule, LineCode, InUse, InsertedAt, InsertedBy, IsDeleted)
VALUES (@C, @Code, @Name, @Description, @Formula, @Step, N'', @Section, @Kind, @Sort, @Year, @Line, @InUse, GETDATE(), @User, 0);
END", totalArgs);
                if (!string.IsNullOrEmpty(totalError))
                {
                    SysMng.ActWndMng.ShowMsg(totalError, ConstantStr.Warning);
                    return false;
                }
                kept.Add(code);
            }

            foreach (string old in _loadedFormulaCodes)
            {
                if (kept.Contains(old) || IsSystemCode(old))
                    continue;
                string error = BudgetDb.Execute(@"
UPDATE Erp_BudgetReportTotalFormula SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@User WHERE CompanyId=@C AND Code=@Code AND ISNULL(IsDeleted,0)=0;
IF OBJECT_ID(N'Erp_BudgetReportTotal', N'U') IS NOT NULL
UPDATE Erp_BudgetReportTotal SET IsDeleted=1, DeletedAt=GETDATE(), DeletedBy=@User WHERE CompanyId=@C AND Code=@Code AND Step IN (0, 4) AND ISNULL(IsDeleted,0)=0;
",
                    BudgetDb.Args("C", companyId, "Code", old, "User", BudgetDb.UserId));
                if (!string.IsNullOrEmpty(error))
                {
                    SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
                    return false;
                }
            }
            LoadFormulas();
            return true;
        }

        void LoadCoverRows()
        {
            string budgetError;
            string actualError;
            _budgetCover = CoverRowXml.Table(CoverRowXml.Open(BudgetManagementParameters.BudgetCoverRowXml, "Bütçe Kapak", out budgetError));
            _actualCover = CoverRowXml.Table(CoverRowXml.Open(BudgetManagementParameters.ActualCoverRowXml, "Fiili Kapak", out actualError));
            if (!string.IsNullOrEmpty(budgetError))
                SysMng.ActWndMng.ShowMsg(budgetError, ConstantStr.Warning);
            if (!string.IsNullOrEmpty(actualError))
                SysMng.ActWndMng.ShowMsg(actualError, ConstantStr.Warning);
            WatchCoverFields(_budgetCover);
            WatchCoverFields(_actualCover);
            RefreshCoverFieldLookups();
            OnPropertyChanged(nameof(BudgetCoverView));
            OnPropertyChanged(nameof(ActualCoverView));
        }

        void WatchCoverFields(DataTable table)
        {
            if (table == null)
                return;
            table.ColumnChanged += OnCoverFieldSourceChanged;
            table.RowDeleted += OnCoverFieldSourceChanged;
            table.RowChanged += OnCoverRowAdded;
        }

        bool _coverSortLock;

        void OnCoverRowAdded(object sender, DataRowChangeEventArgs e)
        {
            if (_coverSortLock || e.Action != DataRowAction.Add)
                return;
            DataRow row = e.Row;
            List<DataRow> order = new List<DataRow>();
            foreach (DataRow item in row.Table.Rows)
            {
                if (item.RowState == DataRowState.Deleted || item.RowState == DataRowState.Detached)
                    continue;
                order.Add(item);
            }
            int index = order.IndexOf(row);
            if (index < 0)
                return;
            int previous = index == 0 ? 0 : SortValue(order[index - 1]);
            int following = index + 1 < order.Count ? SortValue(order[index + 1]) : int.MaxValue;
            int current = SortValue(row);
            bool copied = index > 0 && current == previous && current != 0;
            if (current > 0 && !copied && current < following)
                return;
            int slot = previous + 1;
            if (following <= slot)
            {
                DataTable table = row.Table;
                Application.Current?.Dispatcher.BeginInvoke(new Action(() => ShiftCoverSort(table, row, slot)));
                return;
            }
            _coverSortLock = true;
            try
            {
                row["SortOrder"] = slot;
            }
            finally
            {
                _coverSortLock = false;
            }
        }

        void ShiftCoverSort(DataTable table, DataRow row, int slot)
        {
            if (table == null || row == null || row.RowState == DataRowState.Detached)
                return;
            _coverSortLock = true;
            try
            {
                List<DataRow> order = new List<DataRow>();
                foreach (DataRow item in table.Rows)
                {
                    if (item == row || item.RowState == DataRowState.Deleted || item.RowState == DataRowState.Detached)
                        continue;
                    if (SortValue(item) >= slot)
                        order.Add(item);
                }
                order.Sort((left, right) => SortValue(right).CompareTo(SortValue(left)));
                foreach (DataRow item in order)
                    item["SortOrder"] = SortValue(item) + 1;
                row["SortOrder"] = slot;
            }
            finally
            {
                _coverSortLock = false;
            }
        }

        void InsertCoverRow(bool budget)
        {
            DataTable table = budget ? _budgetCover : _actualCover;
            if (table == null)
                return;
            LiveGridControl grid = FCtrl(budget ? "BudgetCoverGrid" : "ActualCoverGrid") as LiveGridControl;
            List<DataRow> order = new List<DataRow>();
            foreach (DataRow item in table.Rows)
            {
                if (item.RowState == DataRowState.Deleted || item.RowState == DataRowState.Detached)
                    continue;
                order.Add(item);
            }
            DataRow current = null;
            DataRowView view = grid == null ? null : grid.CurrentItem as DataRowView;
            if (view != null && view.Row != null && view.Row.Table == table
                && view.Row.RowState != DataRowState.Deleted && view.Row.RowState != DataRowState.Detached)
                current = view.Row;
            int index = current == null ? order.Count : order.IndexOf(current) + 1;
            if (index < 0)
                index = order.Count;
            int previous = index == 0 ? 0 : SortValue(order[index - 1]);
            int slot = previous + 1;
            _coverSortLock = true;
            try
            {
                List<DataRow> shift = new List<DataRow>();
                foreach (DataRow item in order)
                {
                    if (SortValue(item) >= slot)
                        shift.Add(item);
                }
                shift.Sort((left, right) => SortValue(right).CompareTo(SortValue(left)));
                foreach (DataRow item in shift)
                    item["SortOrder"] = SortValue(item) + 1;
                DataRow row = table.NewRow();
                row["SortOrder"] = slot;
                row["InUse"] = true;
                if (current != null)
                {
                    row["Kind"] = current["Kind"];
                    row["Section"] = current["Section"];
                    row["YearRule"] = current["YearRule"];
                    row["IncludeInTotal"] = current["IncludeInTotal"];
                }
                int tableIndex = current == null ? table.Rows.Count : table.Rows.IndexOf(current) + 1;
                if (tableIndex < 0 || tableIndex > table.Rows.Count)
                    tableIndex = table.Rows.Count;
                table.Rows.InsertAt(row, tableIndex);
            }
            finally
            {
                _coverSortLock = false;
            }
        }

        static int SortValue(DataRow row)
        {
            if (row == null || row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                return 0;
            if (!row.Table.Columns.Contains("SortOrder") || row.IsNull("SortOrder"))
                return 0;
            int number;
            if (int.TryParse(Convert.ToString(row["SortOrder"]), out number))
                return number;
            return 0;
        }

        void OnCoverFieldSourceChanged(object sender, EventArgs e)
        {
            RefreshCoverFieldLookups();
        }

        void RefreshCoverFieldLookups()
        {
            SetCoverFieldLookup("BudgetCoverFieldList", _budgetCover);
            SetCoverFieldLookup("ActualCoverFieldList", _actualCover);
        }

        void SetCoverFieldLookup(string name, DataTable table)
        {
            if (Lists == null)
                return;
            List<string> displays = new List<string>();
            List<string> values = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            displays.Add("");
            values.Add("");
            seen.Add("");
            if (table != null)
            {
                foreach (DataRow row in CurrentRows(table))
                {
                    string code = Cell(row, "Code");
                    if (code.Length == 0 || !seen.Add(code))
                        continue;
                    string label = Cell(row, "Name");
                    displays.Add(label.Length == 0 ? code : code + " — " + label);
                    values.Add(code);
                }
            }
            if (Lists.Contains(name))
                Lists.ClearValues(name);
            Lists.AddLookupList(name, "Display", typeof(string), displays.ToArray(), "Value", typeof(string), values.ToArray());
        }

        void LoadCoverFields()
        {
            string error;
            _coverFields = CoverFieldMap.Table(CoverFieldMap.Open(BudgetManagementParameters.CoverFieldMapXml, out error));
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
            OnPropertyChanged(nameof(CoverFieldView));
        }

        string ValidateCoverFields()
        {
            return CoverFieldMap.Validate(_coverFields, CoverCodes(_budgetCover), CoverCodes(_actualCover));
        }

        void StoreCoverFields()
        {
            if (BudgetManagementParameters == null)
                return;
            BudgetManagementParameters.CoverFieldMapXml = CoverFieldMap.Write(CoverFieldMap.FromTable(_coverFields));
        }

        static List<string> CoverCodes(DataTable table)
        {
            List<string> codes = new List<string>();
            foreach (DataRow row in CurrentRows(table))
            {
                string code = Cell(row, "Code");
                if (code.Length > 0)
                    codes.Add(code);
            }
            return codes;
        }

        string ValidateCoverRows()
        {
            string error = CoverRowXml.Validate(_budgetCover, "Bütçe Kapak");
            if (!string.IsNullOrEmpty(error))
                return error;
            return CoverRowXml.Validate(_actualCover, "Fiili Kapak");
        }

        void StoreCoverRows()
        {
            if (BudgetManagementParameters == null)
                return;
            BudgetManagementParameters.BudgetCoverRowXml = CoverRowXml.Write(CoverRowXml.FromTable(_budgetCover), CoverRowXml.Budget);
            BudgetManagementParameters.ActualCoverRowXml = CoverRowXml.Write(CoverRowXml.FromTable(_actualCover), CoverRowXml.Actual);
        }

        List<DataRow> CurrentFormulaRows()
        {
            return CurrentRows(_formulas);
        }

        static List<DataRow> CurrentRows(DataTable table)
        {
            List<DataRow> list = new List<DataRow>();
            if (table == null)
                return list;
            foreach (DataRow row in table.Rows)
            {
                if (row.RowState == DataRowState.Deleted || row.RowState == DataRowState.Detached)
                    continue;
                list.Add(row);
            }
            return list;
        }

        static string Cell(DataRow row, string column)
        {
            if (row == null || row.IsNull(column))
                return "";
            return Convert.ToString(row[column]).Trim();
        }

        static string YearRuleOf(string value)
        {
            if (value.Length == 0 || value.Equals("Sum", StringComparison.OrdinalIgnoreCase))
                return "Sum";
            if (value.Equals("Recompute", StringComparison.OrdinalIgnoreCase))
                return "Recompute";
            if (value.Equals("AverageNonZero", StringComparison.OrdinalIgnoreCase))
                return "AverageNonZero";
            return null;
        }


        static bool Flag(DataRow row, string column)
        {
            if (row == null || row.IsNull(column))
                return true;
            object value = row[column];
            if (value is bool bit)
                return bit;
            string text = Convert.ToString(value).Trim();
            return text != "0" && !text.Equals("False", StringComparison.OrdinalIgnoreCase);
        }

        static byte MirrorStep(string code)
        {
            string key = Fold(code);
            return key == "TONAJ" || key == "KUR" ? (byte)0 : (byte)4;
        }

        static string MirrorKind(string code, string lineCode)
        {
            string key = Fold(code);
            string line = Fold(lineCode);
            if (key == "KUR" || key == "FX_GELIR" || key == "EBDVZ" || key == "DGKG" || line == "KUR" || line == "FX_GELIR" || line == "EBITDA_EUR" || line == "FX_GIDER_KG")
                return "ForexRate";
            if (key == "EBORAN" || line == "EBITDA_PCT")
                return "Rate";
            if (key == "TONAJ" || line.EndsWith("_KG", StringComparison.Ordinal))
                return "Quantity";
            return "Amount";
        }

        static string Fold(string code)
        {
            return (code ?? "").Trim().ToUpperInvariant().Replace('Ç', 'C').Replace('ç', 'C');
        }

        static bool IsSystemCode(string code)
        {
            string key = Fold(code);
            return key == "GGTOP" || key == "GDTOP" || key == "GCTOP";
        }

        void SaveReceiptSeries()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            List<BudgetReceiptSeries.Row> rows = new List<BudgetReceiptSeries.Row>();
            foreach (ReceiptSeriesRow row in ReceiptSeries)
            {
                rows.Add(new BudgetReceiptSeries.Row
                {
                    ParameterId = row.ParameterId,
                    BudgetType = row.BudgetType,
                    Title = row.Title,
                    Series = row.Series
                });
            }
            string error = BudgetReceiptSeries.SaveCompany(companyId, rows);
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
        }

        void SaveSectionColors()
        {
            int companyId = ParameterCompanyId ?? BudgetDb.CompanyId;
            bool repaired = false;
            List<ReportSectionPaint.Section> rows = new List<ReportSectionPaint.Section>();
            foreach (SectionColorRow row in SectionColors)
            {
                ReportSectionPaint.Section catalog = null;
                foreach (ReportSectionPaint.Section section in ReportSectionPaint.Catalog)
                {
                    if (section.ParameterId == row.ParameterId)
                        catalog = section;
                }
                if (catalog == null)
                    continue;
                if (ReportSectionPaint.ColorOf(row.Back) == null)
                {
                    row.Back = catalog.Back;
                    repaired = true;
                }
                if (ReportSectionPaint.ColorOf(row.Fore) == null)
                {
                    row.Fore = catalog.Fore;
                    repaired = true;
                }
                rows.Add(new ReportSectionPaint.Section
                {
                    ParameterId = row.ParameterId,
                    Back = row.Back,
                    Fore = row.Fore
                });
            }
            if (repaired)
                SysMng.ActWndMng.ShowMsg(SLanguage.GetString("Bozuk renk kataloğun öndeğerine alındı. Renk # ile başlar ve altı hanedir."), ConstantStr.Warning);
            string error = ReportSectionPaint.SaveCompany(companyId, rows);
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
        }

        void WriteFieldExplanations()
        {
            Dictionary<string, object> args = new Dictionary<string, object>();
            args["PrmGroup"] = (int)Modules.ExternalModule37;
            args["CompanyId"] = (object)ParameterCompanyId ?? System.DBNull.Value;

            StringBuilder sql = new StringBuilder();
            sql.AppendLine("UPDATE Erp_Parameter");
            sql.AppendLine("SET Explanation = CASE PrmId");
            for (int id = 1; id <= 30; id++)
            {
                string label = BudgetManagementParameters.FieldLabel(id);
                if (label == null)
                    continue;
                sql.AppendLine("WHEN " + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + " THEN @L" + id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                args["L" + id.ToString(System.Globalization.CultureInfo.InvariantCulture)] = SLanguage.GetString(label);
            }
            sql.AppendLine("ELSE Explanation END");
            sql.AppendLine("WHERE PrmGroup = @PrmGroup");
            sql.AppendLine("  AND ISNULL(IsDeleted, 0) = 0");
            sql.AppendLine("  AND WorkplaceId IS NULL");
            sql.AppendLine("  AND ((@CompanyId IS NULL AND CompanyId IS NULL) OR CompanyId = @CompanyId);");

            string error = BudgetDb.Execute(sql.ToString(), args);
            if (!string.IsNullOrEmpty(error))
                SysMng.ActWndMng.ShowMsg(error, ConstantStr.Warning);
        }

        public sealed class ReceiptSeriesRow : INotifyPropertyChanged
        {
            public int ParameterId { get; set; }
            public short BudgetType { get; set; }

            string _title;
            public string Title
            {
                get { return _title; }
                set { _title = value; Changed(); }
            }

            string _series;
            public string Series
            {
                get { return _series; }
                set { _series = value; Changed(); }
            }

            public string TypeText
            {
                get { return BudgetType.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            }

            public event PropertyChangedEventHandler PropertyChanged;

            void Changed([CallerMemberName] string name = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public sealed class SectionColorRow : INotifyPropertyChanged
        {
            public int ParameterId { get; set; }

            public bool Bold { get; set; }

            public FontWeight SampleWeight
            {
                get { return Bold ? FontWeights.Bold : FontWeights.Normal; }
            }

            string _title;
            public string Title
            {
                get { return _title; }
                set
                {
                    _title = value;
                    Changed();
                }
            }

            string _back;
            public string Back
            {
                get { return _back; }
                set { SetColor(ref _back, value, nameof(Back), nameof(BackColor), nameof(BackBrush)); }
            }

            string _fore;
            public string Fore
            {
                get { return _fore; }
                set { SetColor(ref _fore, value, nameof(Fore), nameof(ForeColor), nameof(ForeBrush)); }
            }

            public Brush BackBrush { get { return BrushOf(_back); } }

            public Brush ForeBrush { get { return BrushOf(_fore); } }

            bool _sync;

            public Color BackColor
            {
                get { return Media(_back); }
                set { Apply(value, nameof(BackColor), hex => Back = hex); }
            }

            public Color ForeColor
            {
                get { return Media(_fore); }
                set { Apply(value, nameof(ForeColor), hex => Fore = hex); }
            }

            void Apply(Color value, string colorName, Action<string> store)
            {
                if (_sync)
                    return;
                if (value.A == 0)
                {
                    _sync = true;
                    Changed(colorName);
                    _sync = false;
                    return;
                }
                store(Hex(value));
            }

            void SetColor(ref string field, string value, string textName, string colorName, string brushName)
            {
                if (field == value)
                    return;
                field = value;
                Changed(textName);
                Changed(colorName);
                Changed(brushName);
            }

            static Brush BrushOf(string hex)
            {
                SolidColorBrush brush = new SolidColorBrush(Media(hex));
                brush.Freeze();
                return brush;
            }

            static Color Media(string hex)
            {
                string color = ReportSectionPaint.ColorOf(hex) ?? "#FFFFFF";
                return (Color)ColorConverter.ConvertFromString(color);
            }

            static string Hex(Color color)
            {
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
            }

            public event PropertyChangedEventHandler PropertyChanged;

            void Changed([CallerMemberName] string name = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public sealed class FormulaOperand : INotifyPropertyChanged
        {
            public string Code { get; set; }
            public string Display { get; set; }

            bool _used;
            public bool Used
            {
                get { return _used; }
                set
                {
                    if (_used == value)
                        return;
                    _used = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Used)));
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;
        }

        sealed class SectionColorPickCommand : ICommand
        {
            readonly Action<object> _execute;

            public SectionColorPickCommand(Action<object> execute)
            {
                _execute = execute;
            }

            public bool CanExecute(object parameter)
            {
                return true;
            }

            public void Execute(object parameter)
            {
                _execute(parameter);
            }

            public event EventHandler CanExecuteChanged { add { } remove { } }
        }

        sealed class FormOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; }

            public FormOwner(IntPtr handle)
            {
                Handle = handle;
            }
        }
    }
}
