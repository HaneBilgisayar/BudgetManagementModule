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

    public abstract partial class BudgetAccountListPM : BudgetPMBase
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
    }
}
