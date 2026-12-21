using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Data.BusinessObjects;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Ocak–Aralık + Toplam + Fiili + Fark ızgaralı muhasebe bütçesi giriş ekranlarının tabanı.
    /// Satır anahtarı: hesap + masraf yeri + proje + departman + satır türü (tutar / kişi).
    /// Grup satırları salt okunur toplamdır.
    /// </summary>
    public abstract class BudgetMatrixPMBase : BudgetPMBase
    {
        public const string GridName = "gridBudgetMatrix";
        public const string HeaderGridName = "gridBudgetHeaders";

        DataTable _matrix;
        bool _internalChange;

        public DataTable Matrix
        {
            get { return _matrix; }
            private set
            {
                if (_matrix != null)
                    _matrix.ColumnChanged -= Matrix_ColumnChanged;
                _matrix = value;
                if (_matrix != null)
                    _matrix.ColumnChanged += Matrix_ColumnChanged;
                OnPropertyChanged(nameof(Matrix));
                OnPropertyChanged(nameof(MatrixView));
            }
        }

        public DataView MatrixView => _matrix?.DefaultView;

        int? _projectFilterId;
        public int? ProjectFilterId
        {
            get { return _projectFilterId; }
            set { _projectFilterId = value; OnPropertyChanged(nameof(ProjectFilterId)); }
        }

        int? _costCenterFilterId;
        public int? CostCenterFilterId
        {
            get { return _costCenterFilterId; }
            set { _costCenterFilterId = value; OnPropertyChanged(nameof(CostCenterFilterId)); }
        }

        int? _groupFilterId;
        public int? GroupFilterId
        {
            get { return _groupFilterId; }
            set { _groupFilterId = value; OnPropertyChanged(nameof(GroupFilterId)); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        protected Dictionary<int, DataRow> AccountMap { get; private set; } = new Dictionary<int, DataRow>();
        protected Dictionary<int, DataRow> CostCenterMap { get; private set; } = new Dictionary<int, DataRow>();
        protected Dictionary<int, DataRow> ProjectMap { get; private set; } = new Dictionary<int, DataRow>();
        protected Dictionary<int, DataRow> DepartmentMap { get; private set; } = new Dictionary<int, DataRow>();
        protected Dictionary<int, DataRow> GroupMap { get; private set; } = new Dictionary<int, DataRow>();

        protected BudgetMatrixPMBase(IContainerExtension container)
            : base(container)
        {
        }

        protected abstract string ScreenTitle { get; }

        /// <summary>Hesap süzgeci (alias a).</summary>
        protected abstract string AccountFilter { get; }

        protected abstract string AccountListName { get; }

        protected abstract byte CDType { get; }

        protected virtual bool ExpenseSide => CDType == BudgetManagementConsts.CDTypeExpense;

        /// <summary>Fiili eşleşmesinde masraf yeri ve proje dikkate alınmaz.</summary>
        protected virtual bool ActualIgnoresDimensions => false;

        protected virtual bool AddUnbudgetedActualRows => true;

        /// <summary>Doğruysa ekran kalem matrisi değildir. Erp_Budget fişleri listelenir, çift tıklama satır kartını açar.</summary>
        protected virtual bool ShowBudgetHeaders => false;

        DataTable _headers;
        public DataView HeaderView => _headers?.DefaultView;

        public override void Init()
        {
            base.Init();
            if (ShowBudgetHeaders)
                return;
            LoadDimensionLists();
            Matrix = CreateMatrix();
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            if (ShowBudgetHeaders)
            {
                CmdList.AddCmd(3701, "BudgetRefreshCommand", Text("Yenile"), p => LoadBudgetHeaders(), null);
                return;
            }
            CmdList.AddCmd(3701, "BudgetRefreshCommand", Text("Yenile"), p => LoadMatrix(), null);
            CmdList.AddCmd(3702, "BudgetSaveCommand", Text("Kaydet"), p => SaveMatrix(), null);
            CmdList.AddCmd(3703, "BudgetActualCommand", Text("Veri alma (Fiili)"), p => LoadActual(), null);
            CmdList.AddCmd(3704, "BudgetDeleteRowCommand", Text("Satır Sil"), p => DeleteCurrentRow(), null);
            CmdList.AddCmd(3705, "BudgetSkeletonCommand", Text("İskelet Oluştur"), p => CreateSkeleton(), null);
            CmdList.AddCmd(3706, "BudgetAddRowCommand", Text("Satır Ekle"), p => AddRow(), null);
        }

        public virtual void AddRow()
        {
            if (Matrix == null)
                return;
            DataRow row = Matrix.NewRow();
            Matrix.Rows.Add(row);
            RefreshGrid(GridName);
            StatusText = Text("Yeni satırda hesap, masraf yeri ve projeyi seçip ay tutarlarını girin.");
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = ScreenTitle;
            if (ShowBudgetHeaders)
            {
                LiveGridControl headers = FCtrl<LiveGridControl>(HeaderGridName);
                if (headers != null)
                {
                    headers.MouseDoubleClick -= OnHeaderDoubleClick;
                    headers.MouseDoubleClick += OnHeaderDoubleClick;
                    headers.Restore_Layout();
                    ShowHeaderSideColumn();
                    headers.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(ShowHeaderSideColumn));
                }
                LoadBudgetHeaders();
                return;
            }
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadMatrix();
            if (string.IsNullOrEmpty(StatusText))
            {
                StatusText = ExpenseSide
                    ? Text("Gider listesi: gider tarafı veya seçilmemiş 00000001. Taraf fiş kartındaki Gelir / Gider kutusundan seçilir.")
                    : Text("Gelir listesi: gelir tarafı veya seçilmemiş 00000001. Taraf fiş kartındaki Gelir / Gider kutusundan seçilir.");
            }
        }

        protected override void OnYearChanged()
        {
            if (ShowBudgetHeaders)
            {
                LoadBudgetHeaders();
                return;
            }
            if (Matrix != null)
                LoadMatrix();
        }

        protected virtual void AfterHeaderLoad()
        {
        }

        void LoadBudgetHeaders()
        {
            string side = ExpenseSide ? LedgerBudgetSide.ListExpenseSql("b") : LedgerBudgetSide.ListIncomeSql("b");
            DataTable source = BudgetDb.QueryLive("LedgerBudgetHeaders", @"
SELECT b.RecId, b.BudgetNo,
       CONVERT(varchar(10), b.StartDate, 104) AS StartDate,
       CONVERT(varchar(10), b.EndDate, 104) AS EndDate,
       b.CDType,
       ISNULL(b.Explanation, N'') AS Explanation,
       (SELECT COUNT(1) FROM Erp_BudgetItem i WITH (NOLOCK) WHERE i.BudgetId = b.RecId AND ISNULL(i.IsDeleted, 0) = 0) AS ItemCount,
       (SELECT ISNULL(SUM(ISNULL(i.Amount, 0)), 0) FROM Erp_BudgetItem i WITH (NOLOCK) WHERE i.BudgetId = b.RecId AND ISNULL(i.IsDeleted, 0) = 0) AS Amount
FROM Erp_Budget b WITH (NOLOCK)
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)
  AND ISNULL(b.IsDeleted, 0) = 0
  AND " + side + @"
ORDER BY b.BudgetNo", BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.GLAccountBudgetType, "Year", Year));

            DataTable table = new DataTable("LedgerBudgetHeaders");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("BudgetNo", typeof(string));
            table.Columns.Add("StartDate", typeof(string));
            table.Columns.Add("EndDate", typeof(string));
            table.Columns.Add("CDTypeName", typeof(string));
            table.Columns.Add("Explanation", typeof(string));
            table.Columns.Add("ItemCount", typeof(int));
            table.Columns.Add("Amount", typeof(decimal));
            foreach (DataRow row in source.Rows)
            {
                table.Rows.Add(ToInt(row["RecId"]), BudgetDb.Str(row["BudgetNo"]), BudgetDb.Str(row["StartDate"]), BudgetDb.Str(row["EndDate"]),
                    SideName(row["CDType"]), BudgetDb.Str(row["Explanation"]), ToInt(row["ItemCount"]), ToDec(row["Amount"]));
            }
            table.AcceptChanges();
            _headers = table;
            OnPropertyChanged(nameof(HeaderView));
            LiveGridControl grid = FCtrl<LiveGridControl>(HeaderGridName);
            if (grid != null)
                grid.ItemsSource = HeaderView;
            StatusText = string.Format(Text("{0} fiş. Çift tıklama satır ekranını açar."), table.Rows.Count);
            ShowHeaderSideColumn();
            AfterHeaderLoad();
        }

        string SideName(object value)
        {
            if (value == null || value == DBNull.Value)
                return "";
            return Convert.ToInt32(value) == BudgetManagementConsts.CDTypeIncome ? Text("Gelir") : Text("Gider");
        }

        void ShowHeaderSideColumn()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(HeaderGridName);
            if (grid?.Columns == null)
                return;
            GridColumn side = null;
            GridColumn explanation = null;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                if (string.Equals(column.FieldName, "CDTypeName", StringComparison.OrdinalIgnoreCase))
                    side = column;
                else if (explanation == null && string.Equals(column.FieldName, "Explanation", StringComparison.OrdinalIgnoreCase))
                    explanation = column;
            }
            if (side == null)
            {
                side = new GridColumn
                {
                    FieldName = "CDTypeName",
                    Header = Text("Gelir / Gider"),
                    Visible = true,
                    Width = 120
                };
                int at = explanation == null ? grid.Columns.Count : grid.Columns.IndexOf(explanation);
                if (at < 0)
                    at = grid.Columns.Count;
                grid.Columns.Insert(at, side);
            }
            side.Visible = true;
            side.Header = Text("Gelir / Gider");
            side.Width = 120;
            if (explanation != null && explanation.VisibleIndex >= 0)
                side.VisibleIndex = explanation.VisibleIndex;
        }

        void OnHeaderDoubleClick(object sender, MouseButtonEventArgs e)
        {
            DataRow row = CurrentGridRow(HeaderGridName);
            if (row == null)
                return;
            int id = ToInt(row["RecId"]);
            if (id <= 0)
                return;
            try
            {
                short module = (short)Modules.GLModule;
                string title = BudgetDb.Str(row["BudgetNo"]);
                PmParam pmParam = new PmParam("BudgetPM", "BOCardContext")
                {
                    Name = "BudgetPM",
                    Tag = id,
                    Tag2 = id,
                    itemID = id
                };
                BoParam boParam = new BoParam { ActiveRecordId = id, LogicalModuleId = module };
                SysCommandParam param = new SysCommandParam("Budget", "BudgetPM", pmParam, "BudgetBO", boParam, title, "RecId")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = 0,
                    subsecID = 0,
                    itemID = id
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        protected virtual void LoadDimensionLists()
        {
            DataTable accounts = BudgetLookupData.Accounts(AccountFilter);
            DataTable costCenters = BudgetLookupData.CostCenters();
            DataTable projects = BudgetLookupData.Projects();
            DataTable departments = BudgetLookupData.Departments();
            DataTable groups = BudgetLookupData.MainGroups();

            AccountMap = BudgetLookupData.ById(accounts);
            CostCenterMap = BudgetLookupData.ById(costCenters);
            ProjectMap = BudgetLookupData.ById(projects);
            DepartmentMap = BudgetLookupData.ById(departments);
            GroupMap = BudgetLookupData.ById(groups);

            BudgetLookupData.SetStatic(Lists, AccountListName, accounts);
            BudgetLookupData.SetStatic(Lists, BudgetLookupData.CostCenterList, costCenters);
            BudgetLookupData.SetStatic(Lists, BudgetLookupData.ProjectCodeList, projects);
            BudgetLookupData.SetStatic(Lists, BudgetLookupData.DepartmentList, departments);
        }

        protected virtual DataTable CreateMatrix()
        {
            DataTable table = new DataTable("BudgetMatrix");
            table.Columns.Add("RowKey", typeof(string));
            table.Columns.Add("OrigKey", typeof(string));
            table.Columns.Add("Ancestors", typeof(string));
            table.Columns.Add("IsGroup", typeof(bool));
            table.Columns.Add("SortKey", typeof(string));
            table.Columns.Add("GroupName", typeof(string));
            table.Columns.Add("AccountId", typeof(int));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("CostCenterId", typeof(int));
            table.Columns.Add("ProjectId", typeof(int));
            table.Columns.Add("DepartmentId", typeof(int));
            table.Columns.Add("Kind", typeof(int));
            table.Columns.Add("Label", typeof(string));
            for (int m = 1; m <= 12; m++)
                table.Columns.Add(BudgetManagementConsts.MonthColumn(m), typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            table.Columns.Add("Actual", typeof(decimal));
            table.Columns.Add("Diff", typeof(decimal));
            table.Columns.Add("ActualPax", typeof(decimal));
            for (int m = 1; m <= 12; m++)
                table.Columns.Add(BudgetManagementConsts.ActualColumn(m), typeof(decimal));
            table.TableNewRow += (s, e) =>
            {
                e.Row["IsGroup"] = false;
                e.Row["Kind"] = (int)BudgetLineKind.Amount;
                e.Row["AccountId"] = 0;
                e.Row["CostCenterId"] = CostCenterFilterId ?? 0;
                e.Row["ProjectId"] = ProjectFilterId ?? 0;
                e.Row["DepartmentId"] = 0;
                e.Row["Ancestors"] = string.Empty;
                e.Row["SortKey"] = "~";
                ResetNumbers(e.Row);
            };
            return table;
        }

        protected static void ResetNumbers(DataRow row)
        {
            for (int m = 1; m <= 12; m++)
            {
                row[BudgetManagementConsts.MonthColumn(m)] = 0m;
                row[BudgetManagementConsts.ActualColumn(m)] = 0m;
            }
            row["Total"] = 0m;
            row["Actual"] = 0m;
            row["Diff"] = 0m;
            row["ActualPax"] = 0m;
        }

        protected string LineKey(DataRow row)
        {
            return LineKey(ToInt(row["AccountId"]), ToInt(row["CostCenterId"]), ToInt(row["ProjectId"]), ToInt(row["DepartmentId"]), ToInt(row["Kind"]));
        }

        protected static string LineKey(int accountId, int costCenterId, int projectId, int departmentId, int kind)
        {
            return accountId + "|" + costCenterId + "|" + projectId + "|" + departmentId + "|" + kind;
        }

        /// <summary>Kayıtlı bütçe satırları (tip 2). Kolonlar: AccountId, CostCenterId, ProjectId, DepartmentId, Kind, Mon, Amount, Pax, ActualPax.</summary>
        protected virtual DataTable ReadBudget()
        {
            string sideFilter = ExpenseSide
                ? " AND " + LedgerBudgetSide.ListExpenseSql("b")
                : " AND " + LedgerBudgetSide.ListIncomeSql("b");
            string sql = @"
SELECT ISNULL(i.AccountId, 0) AS AccountId, ISNULL(i.CostCenterId, 0) AS CostCenterId, ISNULL(i.ProjectId, 0) AS ProjectId,
       ISNULL(i.DepartmentId, 0) AS DepartmentId, CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END AS Kind,
       MONTH(b.StartDate) AS Mon, SUM(ISNULL(i.Amount, 0)) AS Amount, SUM(ISNULL(i.Pax, 0)) AS Pax, SUM(ISNULL(i.ActualPax, 0)) AS ActualPax
FROM Erp_BudgetItem i WITH (NOLOCK)
INNER JOIN Erp_Budget b WITH (NOLOCK) ON b.RecId = i.BudgetId
INNER JOIN Erp_GLAccount a WITH (NOLOCK) ON a.RecId = i.AccountId
WHERE b.CompanyId = @CompanyId AND b.BudgetType = @BudgetType
  AND b.StartDate >= DATEFROMPARTS(@Year, 1, 1) AND b.StartDate < DATEFROMPARTS(@Year + 1, 1, 1)" + BudgetWriter.ActiveBudgetFilter + sideFilter + AccountFilter + ExtraBudgetFilter() + @"
GROUP BY ISNULL(i.AccountId, 0), ISNULL(i.CostCenterId, 0), ISNULL(i.ProjectId, 0), ISNULL(i.DepartmentId, 0),
         CASE WHEN i.Pax IS NULL THEN 0 ELSE 1 END, MONTH(b.StartDate)";
            return BudgetDb.Query("Budget", sql, BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "BudgetType", BudgetManagementConsts.GLAccountBudgetType, "Year", Year));
        }

        protected virtual string ExtraBudgetFilter()
        {
            string filter = string.Empty;
            if (ProjectFilterId.HasValue && ProjectFilterId.Value > 0)
                filter += " AND ISNULL(i.ProjectId, 0) = " + ProjectFilterId.Value;
            if (CostCenterFilterId.HasValue && CostCenterFilterId.Value > 0)
                filter += " AND ISNULL(i.CostCenterId, 0) = " + CostCenterFilterId.Value;
            if (GroupFilterId.HasValue && GroupFilterId.Value > 0)
                filter += " AND ISNULL(a.BudgetGroupId, 0) = " + GroupFilterId.Value;
            return filter;
        }

        public virtual void LoadMatrix()
        {
            DataTable table = CreateMatrix();
            Dictionary<string, DataRow> lines = new Dictionary<string, DataRow>();
            foreach (DataRow source in ReadBudget().Rows)
            {
                int month = ToInt(source["Mon"]);
                if (month < 1 || month > 12)
                    continue;
                int kind = ToInt(source["Kind"]);
                string key = LineKey(ToInt(source["AccountId"]), ToInt(source["CostCenterId"]), ToInt(source["ProjectId"]), ToInt(source["DepartmentId"]), kind);
                if (!lines.TryGetValue(key, out DataRow row))
                {
                    row = NewLine(table, ToInt(source["AccountId"]), ToInt(source["CostCenterId"]), ToInt(source["ProjectId"]), ToInt(source["DepartmentId"]), kind);
                    row["OrigKey"] = key;
                    lines[key] = row;
                }
                decimal value = kind == (int)BudgetLineKind.Pax ? ToDec(source["Pax"]) : ToDec(source["Amount"]);
                row[BudgetManagementConsts.MonthColumn(month)] = ToDec(row[BudgetManagementConsts.MonthColumn(month)]) + value;
                if (kind == (int)BudgetLineKind.Pax)
                    row[BudgetManagementConsts.ActualColumn(month)] = ToDec(source["ActualPax"]);
            }

            AfterBudgetLoaded(table, lines);
            Rebuild(table);
            table.AcceptChanges();
            Matrix = table;
            string help = ExpenseSide
                ? Text("Gider listesi: gider tarafı veya seçilmemiş 00000001. Taraf fiş kartındaki Gelir / Gider kutusundan seçilir.")
                : Text("Gelir listesi: gelir tarafı veya seçilmemiş 00000001. Taraf fiş kartındaki Gelir / Gider kutusundan seçilir.");
            StatusText = string.Format(Text("{0} satır"), LiveRows(table).Count(r => !(bool)r["IsGroup"])) + " — " + help;
            RefreshGrid(GridName);
        }

        /// <summary>Kayıtlı veri yoksa da gösterilecek satırlar (ör. personel hesapları) bu noktada eklenir.</summary>
        protected virtual void AfterBudgetLoaded(DataTable table, Dictionary<string, DataRow> lines)
        {
        }

        protected DataRow NewLine(DataTable table, int accountId, int costCenterId, int projectId, int departmentId, int kind)
        {
            DataRow row = table.NewRow();
            row["AccountId"] = accountId;
            row["CostCenterId"] = costCenterId;
            row["ProjectId"] = projectId;
            row["DepartmentId"] = departmentId;
            row["Kind"] = kind;
            table.Rows.Add(row);
            return row;
        }

        /// <summary>Grup satırlarını yeniden kurar, sıralama ve toplamları günceller. Değişiklik durumları korunur.</summary>
        protected void Rebuild(DataTable table)
        {
            _internalChange = true;
            try
            {
                foreach (DataRow group in LiveRows(table).Where(r => (bool)r["IsGroup"]).ToList())
                {
                    table.Rows.Remove(group);
                }

                List<DataRow> lines = LiveRows(table);
                List<DataRow> unchanged = lines.Where(r => r.RowState == DataRowState.Unchanged).ToList();
                foreach (DataRow row in lines)
                    DescribeLine(row);

                foreach (KeyValuePair<string, string> group in BuildGroups(lines))
                {
                    DataRow groupRow = table.NewRow();
                    groupRow["IsGroup"] = true;
                    groupRow["RowKey"] = group.Key;
                    groupRow["GroupName"] = group.Value;
                    groupRow["Label"] = group.Value;
                    groupRow["SortKey"] = GroupSortKey(group.Key);
                    groupRow["Ancestors"] = GroupAncestors(group.Key);
                    table.Rows.Add(groupRow);
                    groupRow.AcceptChanges();
                }

                foreach (DataRow row in LiveRows(table))
                    RecalculateRow(row);
                RecalculateGroups(table);
                foreach (DataRow row in unchanged)
                    row.AcceptChanges();
                table.DefaultView.Sort = "SortKey ASC";
            }
            finally
            {
                _internalChange = false;
            }
        }

        /// <summary>Satırın görünür bilgilerini (ad, grup, sıralama anahtarı, ata grup listesi) doldurur.</summary>
        protected virtual void DescribeLine(DataRow row)
        {
            int accountId = ToInt(row["AccountId"]);
            AccountMap.TryGetValue(accountId, out DataRow account);
            int groupId = account != null ? ToInt(account["BudgetGroupId"]) : 0;
            if (groupId == 0 && CostCenterMap.TryGetValue(ToInt(row["CostCenterId"]), out DataRow costCenter))
                groupId = ToInt(costCenter["BudgetGroupId"]);

            string groupKey = "G" + groupId;
            string groupName = GroupMap.TryGetValue(groupId, out DataRow group) ? BudgetDb.Str(group["Display"]) : Text("(Grupsuz)");
            string accountCode = account != null ? BudgetDb.Str(account["AccountCode"]) : string.Empty;

            row["RowKey"] = LineKey(row);
            row["GroupName"] = groupName;
            row["AccountName"] = account != null ? BudgetDb.Str(account["AccountName"]) : string.Empty;
            row["Ancestors"] = "|" + groupKey + "|";
            row["SortKey"] = GroupSortKey(groupKey) + "|" + accountCode + "|" + Code(ProjectMap, row["ProjectId"], "ProjectCode") + "|" + Code(CostCenterMap, row["CostCenterId"], "CostCenterCode") + "|" + ToInt(row["Kind"]);
            row["Label"] = accountCode;
        }

        /// <summary>Anahtar: grup satırı anahtarı, değer: gösterim adı.</summary>
        protected virtual IEnumerable<KeyValuePair<string, string>> BuildGroups(List<DataRow> lines)
        {
            return lines
                .GroupBy(r => BudgetDb.Str(r["Ancestors"]).Trim('|'))
                .Where(g => !string.IsNullOrEmpty(g.Key))
                .Select(g => new KeyValuePair<string, string>(g.Key, BudgetDb.Str(g.First()["GroupName"])));
        }

        protected virtual string GroupSortKey(string groupKey)
        {
            int groupId = ToInt(groupKey.TrimStart('G'));
            if (!GroupMap.TryGetValue(groupId, out DataRow group))
                return BudgetGroupOrder.KeyText(null) + "|~#" + groupKey;
            string orderColumn = BudgetGroupOrder.Column(!ExpenseSide);
            object orderNo = group.Table.Columns.Contains(orderColumn) ? group[orderColumn] : null;
            return BudgetGroupOrder.KeyText(orderNo) + "|" + BudgetDb.Str(group["BudgetGroupCode"]) + "#" + groupKey;
        }

        protected virtual string GroupAncestors(string groupKey)
        {
            return string.Empty;
        }

        protected static string Code(Dictionary<int, DataRow> map, object id, string column)
        {
            return map.TryGetValue(BudgetDb.Int(id), out DataRow row) ? BudgetDb.Str(row[column]) : string.Empty;
        }

        protected void RecalculateRow(DataRow row)
        {
            decimal total = 0m;
            decimal actual = 0m;
            for (int m = 1; m <= 12; m++)
            {
                total += ToDec(row[BudgetManagementConsts.MonthColumn(m)]);
                actual += ToDec(row[BudgetManagementConsts.ActualColumn(m)]);
            }
            row["Total"] = total;
            if (ToInt(row["Kind"]) == (int)BudgetLineKind.Pax)
            {
                row["ActualPax"] = actual;
                row["Actual"] = actual;
            }
            else
            {
                row["Actual"] = actual;
            }
            row["Diff"] = ToDec(row["Actual"]) - total;
        }

        protected void RecalculateGroups(DataTable table)
        {
            List<DataRow> rows = LiveRows(table);
            List<DataRow> lines = rows.Where(r => !(bool)r["IsGroup"] && ToInt(r["Kind"]) == (int)BudgetLineKind.Amount).ToList();
            foreach (DataRow group in rows.Where(r => (bool)r["IsGroup"]))
            {
                string token = "|" + BudgetDb.Str(group["RowKey"]) + "|";
                List<DataRow> members = lines.Where(r => BudgetDb.Str(r["Ancestors"]).Contains(token)).ToList();
                for (int m = 1; m <= 12; m++)
                {
                    group[BudgetManagementConsts.MonthColumn(m)] = members.Sum(r => ToDec(r[BudgetManagementConsts.MonthColumn(m)]));
                    group[BudgetManagementConsts.ActualColumn(m)] = members.Sum(r => ToDec(r[BudgetManagementConsts.ActualColumn(m)]));
                }
                RecalculateRow(group);
                group.AcceptChanges();
            }
        }

        void Matrix_ColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_internalChange || e.Row.RowState == DataRowState.Detached)
                return;

            string column = e.Column.ColumnName;
            bool isMonth = column.Length == 3 && column[0] == 'M' && char.IsDigit(column[1]);
            _internalChange = true;
            try
            {
                if (e.Row["IsGroup"] is bool isGroup && isGroup)
                {
                    e.Row.RejectChanges();
                    Warn(Text("Grup satırı toplamdı. Tutarı alttaki hesap satırına yazın."));
                    return;
                }

                if (isMonth)
                {
                    if (e.Row.IsNull(column))
                        e.Row[column] = 0m;
                    RecalculateRow(e.Row);
                    RecalculateGroups(e.Row.Table);
                }
                else if (column == "AccountId" || column == "CostCenterId" || column == "ProjectId" || column == "DepartmentId")
                {
                    if (e.Row.IsNull(column))
                        e.Row[column] = 0;
                    if (column == "AccountId" && !ValidateAccount(e.Row))
                        return;
                    DescribeLine(e.Row);
                }
            }
            finally
            {
                _internalChange = false;
            }
        }

        protected virtual bool ValidateAccount(DataRow row)
        {
            int accountId = ToInt(row["AccountId"]);
            if (accountId > 0 && !AccountMap.ContainsKey(accountId))
            {
                row["AccountId"] = 0;
                Warn(Text("Bu alanda hesap kodu yok."));
                return false;
            }
            return true;
        }

        protected virtual string ValidateLine(DataRow row)
        {
            if (ToInt(row["AccountId"]) <= 0)
                return Text("Bu satırda hesap kartı yok.");
            return null;
        }

        protected virtual BudgetLineKind KindOf(DataRow row)
        {
            return (BudgetLineKind)ToInt(row["Kind"]);
        }

        public virtual void SaveMatrix()
        {
            if (Matrix == null)
                return;

            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();

            List<DataRow> dirty = LiveRows(Matrix)
                .Where(r => !(bool)r["IsGroup"] && (r.RowState == DataRowState.Added || r.RowState == DataRowState.Modified))
                .ToList();
            if (dirty.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            List<BudgetCell> cells = new List<BudgetCell>();
            foreach (DataRow row in dirty)
            {
                string error = ValidateLine(row);
                if (error != null)
                {
                    Warn(error);
                    return;
                }

                string origKey = BudgetDb.Str(row["OrigKey"]);
                if (!string.IsNullOrEmpty(origKey) && origKey != LineKey(row))
                {
                    string[] parts = origKey.Split('|');
                    string deleteError = BudgetWriter.DeleteLine(Year, int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]), (BudgetLineKind)int.Parse(parts[4]));
                    if (deleteError != null)
                    {
                        Warn(deleteError);
                        return;
                    }
                }

                BudgetLineKind kind = KindOf(row);
                for (int m = 1; m <= 12; m++)
                {
                    decimal value = ToDec(row[BudgetManagementConsts.MonthColumn(m)]);
                    cells.Add(new BudgetCell
                    {
                        Month = m,
                        AccountId = ToInt(row["AccountId"]),
                        CostCenterId = ToInt(row["CostCenterId"]),
                        ProjectId = ToInt(row["ProjectId"]),
                        DepartmentId = ToInt(row["DepartmentId"]),
                        Kind = kind,
                        Amount = kind == BudgetLineKind.Amount ? value : 0m,
                        Pax = kind == BudgetLineKind.Pax ? (int)decimal.Round(value, 0, MidpointRounding.AwayFromZero) : 0,
                        CDType = CDType
                    });
                }
            }

            string saveError = BudgetWriter.Save(Year, cells, ScreenTitle);
            if (saveError != null)
            {
                Warn(saveError);
                return;
            }

            Info(string.Format(Text("{0} kayıt yazıldı"), dirty.Count));
            LoadMatrix();
        }

        public virtual void LoadActual()
        {
            if (!CanUpdateActual)
            {
                Warn(Text("Fiili veri güncelleme yetkisi yok."));
                return;
            }
            if (Matrix == null)
                return;

            Dictionary<string, decimal[]> actual = ReadActualMap();
            List<DataRow> lines = LiveRows(Matrix).Where(r => !(bool)r["IsGroup"] && ToInt(r["Kind"]) == (int)BudgetLineKind.Amount).ToList();
            HashSet<string> matched = new HashSet<string>();

            _internalChange = true;
            try
            {
                foreach (DataRow row in lines)
                {
                    string key = ActualKeyOf(ToInt(row["AccountId"]), ToInt(row["CostCenterId"]), ToInt(row["ProjectId"]));
                    actual.TryGetValue(key, out decimal[] months);
                    bool wasUnchanged = row.RowState == DataRowState.Unchanged;
                    for (int m = 1; m <= 12; m++)
                        row[BudgetManagementConsts.ActualColumn(m)] = months != null ? months[m] : 0m;
                    RecalculateRow(row);
                    if (wasUnchanged)
                        row.AcceptChanges();
                    if (months != null)
                        matched.Add(key);
                }

                if (AddUnbudgetedActualRows)
                {
                    foreach (KeyValuePair<string, decimal[]> item in actual.Where(a => !matched.Contains(a.Key)))
                    {
                        string[] parts = item.Key.Split('|');
                        int accountId = int.Parse(parts[0]);
                        int costCenterId = int.Parse(parts[1]);
                        int projectId = int.Parse(parts[2]);
                        if (!AccountMap.ContainsKey(accountId) || !AcceptsActualKey(accountId, costCenterId, projectId))
                            continue;
                        DataRow row = NewLine(Matrix, accountId, costCenterId, projectId, 0, (int)BudgetLineKind.Amount);
                        for (int m = 1; m <= 12; m++)
                            row[BudgetManagementConsts.ActualColumn(m)] = item.Value[m];
                        row.AcceptChanges();
                    }
                }
            }
            finally
            {
                _internalChange = false;
            }

            Rebuild(Matrix);
            OnPropertyChanged(nameof(MatrixView));
            RefreshGrid(GridName);
            try
            {
                StatusText = ActualSnapshot.HasData(BudgetDb.CompanyId, Year)
                    ? Text("Fiili kümeden alındı.")
                    : Text(ActualSnapshot.GateText);
            }
            catch (Exception ex)
            {
                StatusText = string.IsNullOrEmpty(ActualSnapshot.LastError)
                    ? Text(ActualSnapshot.ReadFailText) + " " + ex.Message
                    : Text(ActualSnapshot.LastError);
            }
        }

        /// <summary>Anahtar: AccountId|CostCenterId|ProjectId; değer 13 elemanlı aylık fiili.</summary>
        protected virtual Dictionary<string, decimal[]> ReadActualMap()
        {
            if (!ActualSnapshot.Ensure(BudgetDb.CompanyId, Year))
                return new Dictionary<string, decimal[]>();
            return BudgetActualService.ByDimension(Year, AccountFilter, ExpenseSide, ActualIgnoresDimensions);
        }

        protected virtual string ActualKeyOf(int accountId, int costCenterId, int projectId)
        {
            return ActualIgnoresDimensions
                ? BudgetActualService.Key(accountId, 0, 0)
                : BudgetActualService.Key(accountId, costCenterId, projectId);
        }

        protected virtual bool AcceptsActualKey(int accountId, int costCenterId, int projectId)
        {
            if (ProjectFilterId.HasValue && ProjectFilterId.Value > 0 && projectId != ProjectFilterId.Value)
                return false;
            if (CostCenterFilterId.HasValue && CostCenterFilterId.Value > 0 && costCenterId != CostCenterFilterId.Value)
                return false;
            if (GroupFilterId.HasValue && GroupFilterId.Value > 0)
            {
                AccountMap.TryGetValue(accountId, out DataRow account);
                if (account == null || ToInt(account["BudgetGroupId"]) != GroupFilterId.Value)
                    return false;
            }
            return true;
        }

        public virtual void DeleteCurrentRow()
        {
            DataRow row = CurrentGridRow(GridName);
            if (row == null)
            {
                Warn(Text("Satır seçin."));
                return;
            }
            if ((bool)row["IsGroup"])
            {
                Warn(Text("Grup satırı toplamdı. Tutarı alttaki hesap satırına yazın."));
                return;
            }

            string origKey = BudgetDb.Str(row["OrigKey"]);
            if (!string.IsNullOrEmpty(origKey))
            {
                if (!Confirm(Text("Seçilen satırın yıl içindeki bütün bütçe tutarları silinecek. Devam edilsin mi?")))
                    return;
                string[] parts = origKey.Split('|');
                string error = BudgetWriter.DeleteLine(Year, int.Parse(parts[0]), int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]), (BudgetLineKind)int.Parse(parts[4]));
                if (error != null)
                {
                    Warn(error);
                    return;
                }
            }

            _internalChange = true;
            try
            {
                Matrix.Rows.Remove(row);
            }
            finally
            {
                _internalChange = false;
            }
            Rebuild(Matrix);
            RefreshGrid(GridName);
        }

        /// <summary>Kayıtlı satırı olmayan hesap kombinasyonlarını boş satır olarak ekler.</summary>
        public virtual void CreateSkeleton()
        {
        }

        protected int AddSkeletonRows(IEnumerable<Tuple<int, int, int, int, int>> keys)
        {
            HashSet<string> existing = new HashSet<string>(LiveRows(Matrix).Where(r => !(bool)r["IsGroup"]).Select(LineKey));
            int added = 0;
            _internalChange = true;
            try
            {
                foreach (Tuple<int, int, int, int, int> key in keys)
                {
                    string lineKey = LineKey(key.Item1, key.Item2, key.Item3, key.Item4, key.Item5);
                    if (existing.Contains(lineKey))
                        continue;
                    NewLine(Matrix, key.Item1, key.Item2, key.Item3, key.Item4, key.Item5);
                    existing.Add(lineKey);
                    added++;
                }
            }
            finally
            {
                _internalChange = false;
            }
            Rebuild(Matrix);
            RefreshGrid(GridName);
            return added;
        }
    }
}
