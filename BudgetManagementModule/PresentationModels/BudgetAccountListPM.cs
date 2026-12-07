using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir ve gider hesap kartları: bütçe grup kodu ve etiket kodu satırda açılır listeden değişir.
    /// Kolon süzgeci kimlik yerine kod ve ad kolonlarını listeler. İki ekran da bu sınıfı kullanır.
    /// </summary>
    public abstract class BudgetAccountListPM : BudgetPMBase
    {
        const string GridName = "gridBudgetAccounts";
        public const string GroupListName = "BudgetAccountGroupList";
        public const string TagListName = "BudgetAccountTagList";

        DataTable _accounts;
        Dictionary<int, DataRow> _groups = new Dictionary<int, DataRow>();
        Dictionary<int, DataRow> _tags = new Dictionary<int, DataRow>();
        bool _loading;
        bool _applying;
        bool _tagColumn;
        bool _filterHooked;
        string _tagReadFailure;

        protected abstract string ScreenTitle { get; }
        protected abstract string AccountFilter { get; }

        /// <summary>Gelir listesinde bütçe grup kodu ile etiket kodu farklı satırlar açık yeşil olur.</summary>
        protected virtual bool HighlightCodeMismatch => false;

        public DataView AccountView => _accounts?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        protected BudgetAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3741, "AccountListRefreshCommand", Text("Yenile"), p => LoadAccounts(), null);
            CmdList.AddCmd(3742, "AccountListSaveCommand", Text("Kaydet"), p => SaveAccounts(), null);
            CmdList.AddCmd(3743, "AccountListExcelCommand", Text("Excel Aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = ScreenTitle;
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadAccounts();
        }

        public override void _view_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            base._view_IsVisibleChanged(sender, e);
            if (e.NewValue is bool visible && visible)
                LoadAccounts();
        }

        public override void ReInit()
        {
            base.ReInit();
            LoadAccounts();
        }

        void LoadAccounts()
        {
            if (_loading)
                return;
            _loading = true;
            try
            {
                LoadAccountsCore();
            }
            finally
            {
                _loading = false;
            }
        }

        void LoadAccountsCore()
        {
            DataTable groups = BudgetLookupData.MainGroups();
            _groups = BudgetLookupData.ById(groups);
            DataTable groupLookup = LookupTable();
            groupLookup.Rows.Add(0, "");
            foreach (DataRow group in groups.Rows)
                groupLookup.Rows.Add(ToInt(group["RecId"]), BudgetDb.Str(group["BudgetGroupCode"]));
            ReplaceLookup(GroupListName, groupLookup);

            _tagColumn = HasColumn("Erp_GLAccount", "UD_ButceEtiket");
            DataTable tags = LoadTags();
            _tags = BudgetLookupData.ById(tags);
            DataTable tagLookup = LookupTable();
            tagLookup.Rows.Add(0, "");
            foreach (DataRow tag in tags.Rows)
                tagLookup.Rows.Add(ToInt(tag["RecId"]), BudgetDb.Str(tag["CodeValue"]));
            ReplaceLookup(TagListName, tagLookup);

            string tagSelect = _tagColumn
                ? ", ISNULL(TRY_CAST(a.UD_ButceEtiket AS int), 0) AS TagId, ISNULL(v.Explanation, N'') AS TagName"
                : ", CAST(0 AS int) AS TagId, CAST(N'' AS nvarchar(250)) AS TagName";
            string tagJoin = _tagColumn
                ? "\r\nLEFT JOIN Meta_DataFieldValue v WITH (NOLOCK) ON a.UD_ButceEtiket = v.RecId"
                : string.Empty;
            DataTable source = BudgetDb.QueryLive("BudgetAccounts", @"
SELECT a.RecId, a.AccountCode, a.AccountName, ISNULL(a.BudgetGroupId, 0) AS BudgetGroupId, ISNULL(g.BudgetGroupName, N'') AS BudgetGroupName" + tagSelect + @"
FROM Erp_GLAccount a WITH (NOLOCK)
INNER JOIN Erp_BudgetMainGroup g WITH (NOLOCK) ON a.BudgetGroupId = g.RecId AND ISNULL(g.IsDeleted, 0) = 0" + tagJoin + @"
WHERE a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0" + AccountFilter + @"
ORDER BY a.AccountCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));

            DataTable table = new DataTable("BudgetAccounts");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("BudgetGroupId", typeof(int));
            table.Columns.Add("BudgetGroupCode", typeof(string));
            table.Columns.Add("BudgetGroupName", typeof(string));
            table.Columns.Add("TagId", typeof(int));
            table.Columns.Add("TagCode", typeof(string));
            table.Columns.Add("TagName", typeof(string));
            table.Columns.Add("CodeDiffers", typeof(bool));
            table.ColumnChanged += OnColumnChanged;
            foreach (DataRow row in source.Rows)
            {
                int groupId = ToInt(row["BudgetGroupId"]);
                int tagId = ToInt(row["TagId"]);
                string groupCode = GroupCode(groupId);
                string tagCode = TagCode(tagId);
                table.Rows.Add(ToInt(row["RecId"]), BudgetDb.Str(row["AccountCode"]), BudgetDb.Str(row["AccountName"]),
                    groupId, groupCode, BudgetDb.Str(row["BudgetGroupName"]), tagId, tagCode, BudgetDb.Str(row["TagName"]),
                    CodesDiffer(groupCode, tagCode));
            }
            table.AcceptChanges();

            _accounts = table;
            OnPropertyChanged(nameof(AccountView));
            BindGrid();
            StatusText = _tagReadFailure == null
                ? string.Format(Text("{0} hesap"), table.Rows.Count)
                : string.Format(Text("{0} hesap"), table.Rows.Count) + " " + _tagReadFailure;
        }

        void OnColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_loading || _applying || e.Row == null || e.Row.RowState == DataRowState.Detached)
                return;
            string column = e.Column.ColumnName;
            if (column != "BudgetGroupId" && column != "TagId")
                return;

            _applying = true;
            try
            {
                ApplyNames(e.Row);
                StatusText = Text("Değişiklikler Kaydet ile yazılır");
            }
            finally
            {
                _applying = false;
            }
        }

        void SaveAccounts()
        {
            if (_accounts == null)
                return;
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();

            List<DataRow> changed = LiveRows(_accounts).Where(r => r.RowState == DataRowState.Modified).ToList();
            if (changed.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            StringBuilder sb = new StringBuilder();
            foreach (DataRow row in changed)
            {
                int groupId = ToInt(row["BudgetGroupId"]);
                int tagId = ToInt(row["TagId"]);
                sb.Append("UPDATE Erp_GLAccount SET BudgetGroupId = ").Append(groupId == 0 ? "NULL" : groupId.ToString());
                if (_tagColumn)
                    sb.Append(", UD_ButceEtiket = ").Append(tagId == 0 ? "NULL" : tagId.ToString());
                sb.Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = ").Append(ToInt(row["RecId"])).AppendLine(" AND CompanyId = @CompanyId;");
            }

            string error = BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "UserId", BudgetDb.UserId));
            if (error != null)
            {
                Warn(error);
                return;
            }
            foreach (DataRow row in changed)
                row.AcceptChanges();
            Info(string.Format(Text("{0} kayıt yazıldı"), changed.Count));
            StatusText = string.Format(Text("{0} kayıt yazıldı"), changed.Count);
        }

        void ExportExcel()
        {
            if (_accounts == null || LiveRows(_accounts).Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }

            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            grid?.View?.CommitEditing();

            DataTable sheet = ExportTable();
            bool filtered = grid != null && !ReferenceEquals(grid.FilterCriteria, null);
            if (grid != null && grid.VisibleRowCount > 0)
            {
                for (int i = 0; i < grid.VisibleRowCount; i++)
                {
                    DataRowView view = grid.GetRow(grid.GetRowHandleByVisibleIndex(i)) as DataRowView;
                    if (view?.Row == null || view.Row.RowState == DataRowState.Deleted || view.Row.RowState == DataRowState.Detached)
                        continue;
                    AddExportRow(sheet, view.Row);
                }
            }
            else if (!filtered)
            {
                foreach (DataRow row in LiveRows(_accounts))
                    AddExportRow(sheet, row);
            }

            if (sheet.Rows.Count == 0)
            {
                Warn(Text("Aktarılacak satır yok."));
                return;
            }

            using (XLWorkbook book = new XLWorkbook())
            {
                ExcelWrite.WriteGrid(book.Worksheets.Add("Hesaplar"), sheet, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.Open(book, ScreenTitle);
            }
        }

        DataTable ExportTable()
        {
            DataTable sheet = new DataTable("Hesaplar");
            sheet.Columns.Add("Hesap Kodu", typeof(string));
            sheet.Columns.Add("Hesap Adı", typeof(string));
            sheet.Columns.Add("Bütçe Grup Kodu", typeof(string));
            sheet.Columns.Add("Bütçe Grup Adı", typeof(string));
            if (_tagColumn)
            {
                sheet.Columns.Add("Etiket Kodu", typeof(string));
                sheet.Columns.Add("Etiket Adı", typeof(string));
            }
            return sheet;
        }

        void AddExportRow(DataTable sheet, DataRow row)
        {
            if (_tagColumn)
            {
                sheet.Rows.Add(
                    BudgetDb.Str(row["AccountCode"]),
                    BudgetDb.Str(row["AccountName"]),
                    BudgetDb.Str(row["BudgetGroupCode"]),
                    BudgetDb.Str(row["BudgetGroupName"]),
                    BudgetDb.Str(row["TagCode"]),
                    BudgetDb.Str(row["TagName"]));
                return;
            }
            sheet.Rows.Add(
                BudgetDb.Str(row["AccountCode"]),
                BudgetDb.Str(row["AccountName"]),
                BudgetDb.Str(row["BudgetGroupCode"]),
                BudgetDb.Str(row["BudgetGroupName"]));
        }

        void ApplyNames(DataRow row)
        {
            int groupId = ToInt(row["BudgetGroupId"]);
            int tagId = ToInt(row["TagId"]);
            row["BudgetGroupCode"] = GroupCode(groupId);
            row["BudgetGroupName"] = _groups.TryGetValue(groupId, out DataRow group) ? BudgetDb.Str(group["BudgetGroupName"]) : "";
            row["TagCode"] = TagCode(tagId);
            row["TagName"] = _tags.TryGetValue(tagId, out DataRow tag) ? BudgetDb.Str(tag["Explanation"]) : "";
            row["CodeDiffers"] = CodesDiffer(GroupCode(groupId), TagCode(tagId));
        }

        string GroupCode(int groupId)
        {
            return _groups.TryGetValue(groupId, out DataRow group) ? BudgetDb.Str(group["BudgetGroupCode"]) : "";
        }

        string TagCode(int tagId)
        {
            return _tags.TryGetValue(tagId, out DataRow tag) ? BudgetDb.Str(tag["CodeValue"]) : "";
        }

        static bool CodesDiffer(string groupCode, string tagCode)
        {
            return !string.Equals((groupCode ?? "").Trim(), (tagCode ?? "").Trim(), StringComparison.CurrentCultureIgnoreCase);
        }

        void BindGrid()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null || AccountView == null)
                return;

            grid.ItemsSource = AccountView;
            if (!_filterHooked)
            {
                grid.SubstituteFilter += OnSubstituteFilter;
                _filterHooked = true;
            }
            object groups = Lists != null && Lists.Contains(GroupListName) ? Lists[GroupListName] : null;
            object tags = Lists != null && Lists.Contains(TagListName) ? Lists[TagListName] : null;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                if (column.FieldName == "BudgetGroupCode" || column.FieldName == "TagCode")
                    column.Visible = false;
                if (column.FieldName == "TagId" || column.FieldName == "TagName")
                    column.Visible = _tagColumn;
                if (column.FieldName == "BudgetGroupId" || column.FieldName == "TagId")
                    UseCodeNameFilter(column);
                object source = column.FieldName == "BudgetGroupId" ? groups : column.FieldName == "TagId" ? tags : null;
                if (source == null || column.EditSettings == null)
                    continue;
                var itemsSource = column.EditSettings.GetType().GetProperty("ItemsSource");
                if (itemsSource != null && itemsSource.CanWrite)
                    itemsSource.SetValue(column.EditSettings, source);
            }
            if (grid.View is TableView view)
            {
                view.CustomFilterDisplayText -= OnFilterDisplayText;
                view.CustomFilterDisplayText += OnFilterDisplayText;
                view.FormatConditions.Clear();
                if (HighlightCodeMismatch)
                {
                    SolidColorBrush green = new SolidColorBrush(Color.FromRgb(200, 230, 201));
                    green.Freeze();
                    view.FormatConditions.Add(new FormatCondition
                    {
                        ApplyToRow = true,
                        Expression = "[CodeDiffers] = True",
                        Format = new Format { Background = green }
                    });
                }
            }
            grid.RefreshData();
        }

        /// <summary>
        /// Süzgeç listesi kod ve ad kolonlarıdır. Seçim kimlik alanına yazılır.
        /// Metin araması kod sütununa uygulanır; kimlik karşılaştırması olduğu gibi kalır.
        /// </summary>
        void UseCodeNameFilter(GridColumn column)
        {
            column.ColumnFilterMode = ColumnFilterMode.Value;
            column.FilterPopupMode = FilterPopupMode.Custom;
            FrameworkElementFactory factory = new FrameworkElementFactory(typeof(AccountLookupFilterPopup));
            factory.SetValue(AccountLookupFilterPopup.HostProperty, this);
            factory.SetValue(AccountLookupFilterPopup.FieldNameProperty, column.FieldName);
            column.CustomColumnFilterPopupTemplate = new DataTemplate { VisualTree = factory };
        }

        internal List<AccountFilterChoice> LookupChoices(string field)
        {
            string codeColumn = field == "TagId" ? "TagCode" : "BudgetGroupCode";
            string nameColumn = field == "TagId" ? "TagName" : "BudgetGroupName";
            Dictionary<int, AccountFilterChoice> map = new Dictionary<int, AccountFilterChoice>();
            foreach (DataRow row in LiveRows(_accounts))
            {
                int id = ToInt(row[field]);
                if (map.ContainsKey(id))
                    continue;
                string code = BudgetDb.Str(row[codeColumn]);
                string name = BudgetDb.Str(row[nameColumn]);
                if (string.IsNullOrWhiteSpace(code))
                    code = Text("(Boş)");
                map[id] = new AccountFilterChoice(id, code, name);
            }
            return map.Values
                .OrderBy(choice => choice.Code, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(choice => choice.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        internal HashSet<int> SelectedLookupIds(string field)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            CriteriaOperator criteria = grid?.GetColumnFilterCriteria(field);
            if (ReferenceEquals(criteria, null))
                return null;
            HashSet<int> ids = new HashSet<int>();
            return CollectIds(criteria, ids) ? ids : null;
        }

        internal void ApplyLookupFilter(string field, IReadOnlyList<int> ids, int total)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            if (ids == null || ids.Count >= total)
            {
                grid.ClearColumnFilter(field);
                return;
            }
            if (ids.Count == 0)
            {
                grid.MergeColumnFilters(new BinaryOperator(field, -1, BinaryOperatorType.Equal));
                return;
            }
            CriteriaOperator[] values = ids.Select(id => (CriteriaOperator)new OperandValue(id)).ToArray();
            grid.MergeColumnFilters(new InOperator(new OperandProperty(field), values));
        }

        void OnFilterDisplayText(object sender, CustomFilterDisplayTextEventArgs e)
        {
            if (!TryFilterId(e.Value, out int id))
                return;
            if (id < 0)
            {
                e.Value = Text("Seçim yok");
                return;
            }
            if (id == 0)
                return;
            string label = FilteredLabel(id);
            if (!string.IsNullOrEmpty(label))
                e.Value = label;
        }

        string FilteredLabel(int id)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return null;
            if (CriteriaHasId(grid.GetColumnFilterCriteria("BudgetGroupId"), id))
                return LookupChoices("BudgetGroupId").FirstOrDefault(choice => choice.Id == id)?.Label;
            if (CriteriaHasId(grid.GetColumnFilterCriteria("TagId"), id))
                return LookupChoices("TagId").FirstOrDefault(choice => choice.Id == id)?.Label;
            return null;
        }

        static bool CriteriaHasId(CriteriaOperator criteria, int id)
        {
            HashSet<int> ids = new HashSet<int>();
            return CollectIds(criteria, ids) && ids.Contains(id);
        }

        static bool CollectIds(CriteriaOperator criteria, HashSet<int> ids)
        {
            if (ReferenceEquals(criteria, null))
                return false;
            if (criteria is InOperator set)
            {
                if (set.Operands == null || set.Operands.Count == 0)
                    return false;
                foreach (CriteriaOperator item in set.Operands)
                {
                    if (!(item is OperandValue value) || !TryFilterId(value.Value, out int id))
                        return false;
                    ids.Add(id);
                }
                return true;
            }
            if (criteria is BinaryOperator binary && binary.OperatorType == BinaryOperatorType.Equal)
            {
                OperandValue value = binary.RightOperand as OperandValue ?? binary.LeftOperand as OperandValue;
                if (ReferenceEquals(value, null) || !TryFilterId(value.Value, out int id))
                    return false;
                ids.Add(id);
                return true;
            }
            if (criteria is GroupOperator group && group.OperatorType == GroupOperatorType.Or)
            {
                if (group.Operands == null || group.Operands.Count == 0)
                    return false;
                foreach (CriteriaOperator item in group.Operands)
                {
                    if (!CollectIds(item, ids))
                        return false;
                }
                return true;
            }
            return false;
        }

        static bool TryFilterId(object value, out int id)
        {
            switch (value)
            {
                case int number:
                    id = number;
                    return true;
                case short number:
                    id = number;
                    return true;
                case byte number:
                    id = number;
                    return true;
                case long number when number <= int.MaxValue && number >= int.MinValue:
                    id = (int)number;
                    return true;
                default:
                    id = 0;
                    return false;
            }
        }

        static void OnSubstituteFilter(object sender, SubstituteFilterEventArgs e)
        {
            if (ReferenceEquals(e.Filter, null))
                return;
            e.Filter = new CodeFilterRewriter().Rewrite(e.Filter);
        }

        sealed class CodeFilterRewriter : ClientCriteriaVisitorBase
        {
            public CriteriaOperator Rewrite(CriteriaOperator filter)
            {
                return Process(filter);
            }

            protected override CriteriaOperator Visit(BinaryOperator theOperator)
            {
                if (theOperator.RightOperand is OperandValue value && value.Value is string && CodeField(theOperator.LeftOperand, out string field))
                    return new BinaryOperator(field, (string)value.Value, theOperator.OperatorType);
                return base.Visit(theOperator);
            }

            protected override CriteriaOperator Visit(FunctionOperator theOperator)
            {
                if (theOperator.Operands.Count > 1 && CodeField(theOperator.Operands[0], out string field) && HasText(theOperator))
                {
                    CriteriaOperator[] operands = new CriteriaOperator[theOperator.Operands.Count];
                    operands[0] = new OperandProperty(field);
                    for (int i = 1; i < operands.Length; i++)
                        operands[i] = theOperator.Operands[i];
                    return new FunctionOperator(theOperator.OperatorType, operands);
                }
                return base.Visit(theOperator);
            }

            protected override CriteriaOperator Visit(InOperator theOperator)
            {
                if (CodeField(theOperator.LeftOperand, out string field) && theOperator.Operands != null && theOperator.Operands.Count > 0 && theOperator.Operands.All(item => item is OperandValue value && value.Value is string))
                    return new InOperator(field, theOperator.Operands.Cast<OperandValue>().Select(item => item.Value).ToArray());
                return base.Visit(theOperator);
            }

            static bool HasText(FunctionOperator theOperator)
            {
                for (int i = 1; i < theOperator.Operands.Count; i++)
                {
                    if (theOperator.Operands[i] is OperandValue value && value.Value is string)
                        return true;
                }
                return false;
            }

            static bool CodeField(CriteriaOperator operand, out string field)
            {
                field = null;
                if (!(operand is OperandProperty property))
                    return false;
                if (property.PropertyName == "BudgetGroupId")
                {
                    field = "BudgetGroupCode";
                    return true;
                }
                if (property.PropertyName == "TagId")
                {
                    field = "TagCode";
                    return true;
                }
                return false;
            }
        }

        DataTable LoadTags()
        {
            _tagReadFailure = null;
            if (!_tagColumn)
                return EmptyTags();
            try
            {
                return BudgetDb.QueryLive("BudgetTags", @"
SELECT v.RecId, ISNULL(v.CodeValue, N'') AS CodeValue, ISNULL(v.Explanation, N'') AS Explanation
FROM Meta_DataFieldValue v WITH (NOLOCK)
INNER JOIN Meta_DataField f WITH (NOLOCK) ON f.RecId = v.FieldId
WHERE f.TableName = N'Erp_GLAccount' AND f.FieldName = N'UD_ButceEtiket'
ORDER BY v.CodeValue");
            }
            catch (Exception ex)
            {
                _tagReadFailure = ReadFailure(ex);
                Warn(_tagReadFailure);
                return EmptyTags();
            }
        }

        static DataTable EmptyTags()
        {
            DataTable table = new DataTable("BudgetTags");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("CodeValue", typeof(string));
            table.Columns.Add("Explanation", typeof(string));
            return table;
        }

        static DataTable LookupTable()
        {
            DataTable table = new DataTable("Lookup");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("Display", typeof(string));
            return table;
        }

        void ReplaceLookup(string name, DataTable table)
        {
            if (Lists != null && Lists.Contains(name))
                Lists.ClearValues(name);
            BudgetLookupData.SetStatic(Lists, name, table);
        }

        static bool HasColumn(string table, string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(@T, @C)", BudgetDb.Args("T", table, "C", column));
            return value != null && value != DBNull.Value;
        }

        internal static string Caption(string key)
        {
            return Text(key);
        }
    }

    public class ExpenseAccountListPM : BudgetAccountListPM
    {
        public ExpenseAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Muhasebe Gider Bütçesi Hesap Kartları");
        protected override string AccountFilter => BudgetActualService.ExpenseAccountFilter;
    }

    public class IncomeAccountListPM : BudgetAccountListPM
    {
        public IncomeAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Muhasebe Gelir Bütçesi Hesap Kartları");
        protected override string AccountFilter => BudgetActualService.IncomeAccountFilter;
        protected override bool HighlightCodeMismatch => true;
    }

    public sealed class AccountFilterChoice : INotifyPropertyChanged
    {
        readonly int _id;
        readonly string _code;
        readonly string _name;
        bool _isChecked;

        public AccountFilterChoice(int id, string code, string name)
        {
            _id = id;
            _code = code ?? "";
            _name = name ?? "";
        }

        public int Id { get { return _id; } }
        public string Code { get { return _code; } }
        public string Name { get { return _name; } }

        public string Label
        {
            get
            {
                if (string.IsNullOrWhiteSpace(_name))
                    return _code;
                if (string.IsNullOrWhiteSpace(_code))
                    return _name;
                return _code + "  " + _name;
            }
        }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked == value)
                    return;
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>Bütçe grup ve etiket süzgeci: kod ve ad yan yana.</summary>
    public sealed class AccountLookupFilterPopup : UserControl
    {
        public static readonly DependencyProperty HostProperty = DependencyProperty.Register(
            nameof(Host), typeof(BudgetAccountListPM), typeof(AccountLookupFilterPopup), new PropertyMetadata(null));

        public static readonly DependencyProperty FieldNameProperty = DependencyProperty.Register(
            nameof(FieldName), typeof(string), typeof(AccountLookupFilterPopup), new PropertyMetadata(null));

        List<AccountFilterChoice> _choices = new List<AccountFilterChoice>();
        CheckBox _master;
        TextBox _search;
        bool _mute;
        bool _built;

        public AccountLookupFilterPopup()
        {
            Loaded += OnLoaded;
        }

        public BudgetAccountListPM Host
        {
            get { return (BudgetAccountListPM)GetValue(HostProperty); }
            set { SetValue(HostProperty, value); }
        }

        public string FieldName
        {
            get { return (string)GetValue(FieldNameProperty); }
            set { SetValue(FieldNameProperty, value); }
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!ReferenceEquals(e.OriginalSource, this))
                return;
            Ensure(Host, FieldName);
        }

        public void Ensure(BudgetAccountListPM host, string field)
        {
            if (_built || host == null || string.IsNullOrEmpty(field))
                return;
            _built = true;
            Build(host, field);
        }

        void Build(BudgetAccountListPM host, string field)
        {
            _choices = host.LookupChoices(field);
            HashSet<int> selected = host.SelectedLookupIds(field);
            foreach (AccountFilterChoice choice in _choices)
                choice.IsChecked = selected == null || selected.Contains(choice.Id);

            _search = new TextBox { Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
            _search.ToolTip = BudgetAccountListPM.Caption("Kod veya ad");
            _master = new CheckBox
            {
                Width = 28,
                VerticalAlignment = VerticalAlignment.Center,
                IsThreeState = true,
                ToolTip = BudgetAccountListPM.Caption("Hepsi")
            };

            DockPanel searchRow = new DockPanel { Margin = new Thickness(8, 8, 8, 4), LastChildFill = true };
            TextBlock searchLabel = new TextBlock
            {
                Text = BudgetAccountListPM.Caption("Ara"),
                Width = 36,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            DockPanel.SetDock(searchLabel, Dock.Left);
            searchRow.Children.Add(searchLabel);
            searchRow.Children.Add(_search);

            DockPanel header = new DockPanel { LastChildFill = true, Margin = new Thickness(8, 0, 16, 0), Height = 28, Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)) };
            DockPanel.SetDock(_master, Dock.Left);
            TextBlock codeHeader = Header(BudgetAccountListPM.Caption("Kod"), 120);
            TextBlock nameHeader = Header(BudgetAccountListPM.Caption("Ad"), double.NaN);
            header.Children.Add(_master);
            header.Children.Add(codeHeader);
            header.Children.Add(nameHeader);

            ListBox list = new ListBox { BorderThickness = new Thickness(0), MaxHeight = 320, Padding = new Thickness(0) };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.ItemContainerStyle = ItemStyle();
            list.ItemTemplate = ItemTemplate();
            ICollectionView view = CollectionViewSource.GetDefaultView(_choices);
            view.Filter = MatchSearch;
            list.ItemsSource = view;

            DockPanel panel = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(searchRow, Dock.Top);
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(searchRow);
            panel.Children.Add(header);
            panel.Children.Add(list);

            Content = new Border
            {
                MinWidth = 480,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(214, 214, 214)),
                BorderThickness = new Thickness(1),
                Child = panel
            };

            foreach (AccountFilterChoice choice in _choices)
                choice.PropertyChanged += OnChoiceChanged;
            _search.TextChanged += (s, e) => view.Refresh();
            _master.Click += OnMasterClick;
            _mute = true;
            SyncMaster();
            _mute = false;
            _search.Focus();
        }

        static TextBlock Header(string text, double width)
        {
            TextBlock block = new TextBlock
            {
                Text = text,
                Width = width,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(block, Dock.Left);
            return block;
        }

        Style ItemStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 2, 8, 2)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnItemClick)));
            return style;
        }

        static DataTemplate ItemTemplate()
        {
            FrameworkElementFactory dock = new FrameworkElementFactory(typeof(DockPanel));
            dock.SetValue(DockPanel.LastChildFillProperty, true);

            FrameworkElementFactory box = new FrameworkElementFactory(typeof(CheckBox));
            box.SetValue(DockPanel.DockProperty, Dock.Left);
            box.SetValue(FrameworkElement.WidthProperty, 28d);
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(AccountFilterChoice.IsChecked))
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });

            FrameworkElementFactory code = new FrameworkElementFactory(typeof(TextBlock));
            code.SetValue(DockPanel.DockProperty, Dock.Left);
            code.SetValue(FrameworkElement.WidthProperty, 120d);
            code.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            code.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            code.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            code.SetBinding(TextBlock.TextProperty, new Binding(nameof(AccountFilterChoice.Code)));
            code.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(AccountFilterChoice.Code)));

            FrameworkElementFactory name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(AccountFilterChoice.Name)));
            name.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(AccountFilterChoice.Name)));

            dock.AppendChild(box);
            dock.AppendChild(code);
            dock.AppendChild(name);
            return new DataTemplate { VisualTree = dock };
        }

        bool MatchSearch(object item)
        {
            AccountFilterChoice choice = item as AccountFilterChoice;
            if (choice == null)
                return false;
            string text = _search?.Text?.Trim() ?? "";
            if (text.Length == 0)
                return true;
            return choice.Code.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                || choice.Name.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        void OnChoiceChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_mute || e.PropertyName != nameof(AccountFilterChoice.IsChecked))
                return;
            SyncMaster();
            Apply();
        }

        void OnMasterClick(object sender, RoutedEventArgs e)
        {
            if (_mute)
                return;
            bool check = false;
            foreach (AccountFilterChoice choice in _choices)
            {
                if (!choice.IsChecked)
                {
                    check = true;
                    break;
                }
            }
            SetAll(check);
        }

        void OnItemClick(object sender, MouseButtonEventArgs e)
        {
            if (InsideCheckBox(e.OriginalSource as DependencyObject))
                return;
            ListBoxItem item = sender as ListBoxItem;
            AccountFilterChoice choice = item?.DataContext as AccountFilterChoice;
            if (choice == null)
                return;
            choice.IsChecked = !choice.IsChecked;
            e.Handled = true;
        }

        static bool InsideCheckBox(DependencyObject source)
        {
            while (source != null)
            {
                if (source is CheckBox)
                    return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        void SetAll(bool check)
        {
            _mute = true;
            foreach (AccountFilterChoice choice in _choices)
                choice.IsChecked = check;
            SyncMaster();
            _mute = false;
            Apply();
        }

        void SyncMaster()
        {
            bool all = _choices.Count > 0;
            bool none = true;
            foreach (AccountFilterChoice choice in _choices)
            {
                if (choice.IsChecked)
                    none = false;
                else
                    all = false;
            }
            _mute = true;
            _master.IsChecked = all ? true : none ? false : (bool?)null;
            _mute = false;
        }

        void Apply()
        {
            BudgetAccountListPM host = Host;
            if (host == null || string.IsNullOrEmpty(FieldName))
                return;
            List<int> ids = new List<int>();
            foreach (AccountFilterChoice choice in _choices)
            {
                if (choice.IsChecked)
                    ids.Add(choice.Id);
            }
            host.ApplyLookupFilter(FieldName, ids, _choices.Count);
        }
    }
}
