using System;
using System.Data;
using System.Windows;
using System.Windows.Input;
using BudgetManagementModule.Common;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;
using Sentez.Common.PresentationModels;
using Sentez.Common.SystemServices;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Tools;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bütçe ana grup kartı. Liste ekranındaki Yeni Kayıt bu kartı açar.</summary>
    public class BudgetMainGroupPM : PMDesktop
    {
        DataTable _accounts;
        bool _wired;
        bool _applyingOrder;
        string _accountStatus = string.Empty;

        public bool IncomeOrderEnabled { get; private set; }

        public bool ExpenseOrderEnabled { get; private set; }

        public LookupList Lists { get; set; }

        public DataView AccountView => _accounts?.DefaultView;

        public string AccountStatus
        {
            get => _accountStatus;
            private set
            {
                _accountStatus = value ?? string.Empty;
                OnPropertyChanged(nameof(AccountStatus));
            }
        }

        public BudgetMainGroupPM(IContainerExtension container)
            : base(container)
        {
            PropertyChanged += (s, ev) =>
            {
                if (ev.PropertyName == "KeyField")
                    LoadAccounts();
            };
        }

        public override void Init()
        {
            base.Init();
            Lists = ActiveSession.LookupList.GetChild(UtilityFunctions.GetConnection(ActiveSession.dbInfo.DBProvider, ActiveSession.dbInfo.ConnectionString));
            BudgetLookups.Ensure(Lists);
            if (ActiveBO == null)
                return;

            int id = RecordId();
            if (id > 0)
            {
                if (ActiveBO.CurrentRow == null || ActiveBO.CurrentRow.Row == null || BudgetDb.Int(ActiveBO.CurrentRow.Row["RecId"]) != id)
                    ActiveBO.Get(id);
            }
            else if (!ActiveBO.IsNewRecord)
            {
                ActiveBO.NewRecord();
            }
            WireGroup();
            LoadAccounts();
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            AllowEmptyOrder("IncomeOrderEdit");
            AllowEmptyOrder("ExpenseOrderEdit");
            if (_wired)
            {
                ShowAccounts();
                ApplyOrderSide();
                return;
            }
            _wired = true;
            if (GetKeyFieldElm() is LiveKeyFieldEdit key)
                key.LostFocus += (s, args) => LoadAccounts();
            LiveGridControl grid = FCtrl<LiveGridControl>("AccountGrid");
            if (grid != null)
                grid.MouseDoubleClick += OpenAccount;
            ShowAccounts();
            ApplyOrderSide();
        }

        public override void OnFirstCommand(ISysCommandParam obj)
        {
            base.OnFirstCommand(obj);
            LoadAccounts();
            ApplyOrderSide();
        }

        public override void OnPreviousCommand(ISysCommandParam obj)
        {
            base.OnPreviousCommand(obj);
            LoadAccounts();
            ApplyOrderSide();
        }

        public override void OnNextCommand(ISysCommandParam obj)
        {
            base.OnNextCommand(obj);
            LoadAccounts();
            ApplyOrderSide();
        }

        public override void OnLastCommand(ISysCommandParam obj)
        {
            base.OnLastCommand(obj);
            LoadAccounts();
            ApplyOrderSide();
        }

        public override void OnNewRecordCommand(ISysCommandParam obj)
        {
            base.OnNewRecordCommand(obj);
            LoadAccounts();
            ApplyOrderSide();
        }

        public override void OnPostDataCommand(ISysCommandParam obj)
        {
            base.OnPostDataCommand(obj);
            LoadAccounts();
        }

        void WireGroup()
        {
            DataTable table = ActiveBO?.Data?.Tables["Erp_BudgetMainGroup"];
            if (table == null)
                return;
            table.ColumnChanged -= Group_ColumnChanged;
            table.ColumnChanged += Group_ColumnChanged;
            ApplyOrderSide();
        }

        void Group_ColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_applyingOrder || e.Column == null || e.Column.ColumnName != "CDType")
                return;
            if (ActiveBO?.CurrentRow?.Row != e.Row)
                return;
            ApplyOrderSide();
        }

        void ApplyOrderSide()
        {
            DataRow row = ActiveBO?.CurrentRow?.Row;
            bool income = false;
            bool expense = false;
            if (row != null && row.Table.Columns.Contains("CDType") && !row.IsNull("CDType"))
            {
                if (BudgetDb.Int(row["CDType"]) == BudgetManagementConsts.CDTypeIncome)
                    income = true;
                else
                    expense = true;
            }
            if (IncomeOrderEnabled != income)
            {
                IncomeOrderEnabled = income;
                OnPropertyChanged(nameof(IncomeOrderEnabled));
            }
            if (ExpenseOrderEnabled != expense)
            {
                ExpenseOrderEnabled = expense;
                OnPropertyChanged(nameof(ExpenseOrderEnabled));
            }
            if (row == null)
                return;
            _applyingOrder = true;
            try
            {
                if (!income)
                    ClearOrder(row, "IncomeOrderNo", "IncomeOrderEdit");
                if (!expense)
                    ClearOrder(row, "ExpenseOrderNo", "ExpenseOrderEdit");
            }
            finally
            {
                _applyingOrder = false;
            }
        }

        void ClearOrder(DataRow row, string column, string editorName)
        {
            if (!row.Table.Columns.Contains(column) || row.IsNull(column))
            {
                ReleaseEditor(editorName);
                return;
            }
            row[column] = DBNull.Value;
            ReleaseEditor(editorName);
        }

        void AllowEmptyOrder(string name)
        {
            object edit = FCtrl(name);
            if (edit == null)
                return;
            var prop = edit.GetType().GetProperty("AllowNullInput");
            if (prop == null || !prop.CanWrite)
                return;
            if (prop.PropertyType == typeof(bool) || prop.PropertyType == typeof(bool?))
                prop.SetValue(edit, true);
        }

        void ReleaseEditor(string name)
        {
            object edit = FCtrl(name);
            if (edit == null)
                return;
            var prop = edit.GetType().GetProperty("EditValue");
            if (prop != null && prop.CanWrite)
                prop.SetValue(edit, null);
        }

        void LoadAccounts()
        {
            int groupId = GroupId();
            if (groupId <= 0)
            {
                _accounts = EmptyAccounts();
                AccountStatus = SLanguage.GetString("Kayıtlı grupta hesap listesi görünür.");
                ShowAccounts();
                return;
            }

            try
            {
                DataTable source = BudgetDb.Query("BudgetGroupAccounts", @"
SELECT a.RecId, a.AccountCode, a.AccountName, ISNULL(a.SpecialCode, N'') AS SpecialCode,
       CASE WHEN ISNULL(a.InUse, 0) = 1 THEN N'Evet' ELSE N'' END AS InUseText
FROM Erp_GLAccount a WITH (NOLOCK)
WHERE a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0 AND a.BudgetGroupId = @GroupId
ORDER BY a.AccountCode", BudgetDb.Args("CompanyId", CompanyOfGroup(), "GroupId", groupId));
                DataTable table = EmptyAccounts();
                foreach (DataRow row in source.Rows)
                    table.Rows.Add(BudgetDb.Int(row["RecId"]), BudgetDb.Str(row["AccountCode"]), BudgetDb.Str(row["AccountName"]), BudgetDb.Str(row["SpecialCode"]), BudgetDb.Str(row["InUseText"]));
                table.AcceptChanges();
                _accounts = table;
                AccountStatus = string.Format(SLanguage.GetString("{0} muhasebe hesabı bu grubu kullanıyor."), table.Rows.Count);
            }
            catch (Exception ex)
            {
                _accounts = EmptyAccounts();
                AccountStatus = ex.Message;
            }
            ShowAccounts();
        }

        void ShowAccounts()
        {
            OnPropertyChanged(nameof(AccountView));
            LiveGridControl grid = FCtrl<LiveGridControl>("AccountGrid");
            if (grid == null || AccountView == null)
                return;
            grid.ItemsSource = AccountView;
            grid.RefreshData();
        }

        void OpenAccount(object sender, MouseButtonEventArgs e)
        {
            LiveGridControl grid = sender as LiveGridControl;
            if (grid?.View is TableView view)
            {
                TableViewHitInfo hit = view.CalcHitInfo(e.OriginalSource as DependencyObject);
                if (hit == null || !hit.InRow)
                    return;
            }
            DataRowView item = grid?.CurrentItem as DataRowView;
            int id = item == null ? 0 : BudgetDb.Int(item["RecId"]);
            if (id <= 0)
                return;
            try
            {
                short module = (short)Modules.GLModule;
                SysCommandParam param = new SysCommandParam("GLAccount", "GLAccountPM",
                    new PmParam("GLAccountPM", "BOCardContext") { Name = "GLAccountPM", Tag = id, Tag2 = id },
                    "GLAccountBO", new BoParam { ActiveRecordId = id, LogicalModuleId = module }, "", "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = 1,
                    subsecID = 0
                };
                SysMng.Instance.GetCmd("CmdGeneralOpen").Execute(param);
            }
            catch (Exception ex)
            {
                AccountStatus = ex.Message;
            }
        }

        static DataTable EmptyAccounts()
        {
            DataTable table = new DataTable("BudgetGroupAccounts");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("SpecialCode", typeof(string));
            table.Columns.Add("InUseText", typeof(string));
            return table;
        }

        int GroupId()
        {
            DataRow row = ActiveBO?.CurrentRow?.Row;
            if (row == null || ActiveBO.IsNewRecord)
                return 0;
            return BudgetDb.Int(row["RecId"]);
        }

        int CompanyOfGroup()
        {
            DataRow row = ActiveBO?.CurrentRow?.Row;
            int company = row != null && row.Table.Columns.Contains("CompanyId") ? BudgetDb.Int(row["CompanyId"]) : 0;
            return company > 0 ? company : BudgetDb.CompanyId;
        }

        int RecordId()
        {
            if (_pmParam == null)
                return 0;
            if (_pmParam.itemID > 0)
                return _pmParam.itemID;
            int tag = AsInt(_pmParam.Tag);
            if (tag > 0)
                return tag;
            return AsInt(_pmParam.Tag2);
        }

        static int AsInt(object value)
        {
            if (value == null || value == DBNull.Value)
                return 0;
            int parsed;
            return int.TryParse(Convert.ToString(value), out parsed) ? parsed : 0;
        }
    }
}
