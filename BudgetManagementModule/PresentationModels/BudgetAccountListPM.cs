using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Bütçe hesap listesi: hesap kartlarının bütçe ana grubunu toplu atama ekranı.
    /// </summary>
    public abstract class BudgetAccountListPM : BudgetPMBase
    {
        const string GridName = "gridBudgetAccounts";
        public const string GroupListName = "BudgetAccountGroupList";

        DataTable _accounts;
        Dictionary<int, DataRow> _groups = new Dictionary<int, DataRow>();

        protected abstract string ScreenTitle { get; }
        protected abstract string AccountFilter { get; }
        protected abstract byte CDType { get; }

        public DataView AccountView => _accounts?.DefaultView;

        bool _onlyUnassigned;
        public bool OnlyUnassigned
        {
            get { return _onlyUnassigned; }
            set
            {
                _onlyUnassigned = value;
                OnPropertyChanged(nameof(OnlyUnassigned));
                ApplyFilter();
            }
        }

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
            CmdList.AddCmd(3743, "AccountListBySpecialCodeCommand", Text("Özel koda göre taşı"), p => AssignBySpecialCode(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = ScreenTitle;
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadAccounts();
        }

        void LoadAccounts()
        {
            DataTable groups = BudgetLookupData.MainGroups();
            _groups = BudgetLookupData.ById(groups);
            DataTable sideGroups = groups.Clone();
            foreach (DataRow group in groups.Rows.Cast<DataRow>().Where(g => BudgetCdTypeRules.Normalize(ToInt(g["CDType"])) == CDType))
                sideGroups.ImportRow(group);
            BudgetLookupData.SetStatic(Lists, GroupListName, sideGroups);

            DataTable source = BudgetDb.Query("BudgetAccounts", @"
SELECT a.RecId, a.AccountCode, a.AccountName, ISNULL(a.SpecialCode, N'') AS SpecialCode, ISNULL(a.BudgetGroupId, 0) AS BudgetGroupId,
       CASE WHEN EXISTS (SELECT 1 FROM Erp_GLAccount c WITH (NOLOCK) WHERE c.CompanyId = a.CompanyId AND ISNULL(c.IsDeleted, 0) = 0
                         AND c.RecId <> a.RecId AND c.AccountCode LIKE a.AccountCode + N'%') THEN 1 ELSE 0 END AS IsParent
FROM Erp_GLAccount a WITH (NOLOCK)
WHERE a.CompanyId = @CompanyId AND ISNULL(a.IsDeleted, 0) = 0" + AccountFilter + @"
ORDER BY a.AccountCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));

            DataTable table = new DataTable("BudgetAccounts");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("SpecialCode", typeof(string));
            table.Columns.Add("IsParent", typeof(bool));
            table.Columns.Add("BudgetGroupId", typeof(int));
            foreach (DataRow row in source.Rows)
                table.Rows.Add(ToInt(row["RecId"]), BudgetDb.Str(row["AccountCode"]), BudgetDb.Str(row["AccountName"]), BudgetDb.Str(row["SpecialCode"]),
                    ToInt(row["IsParent"]) == 1, ToInt(row["BudgetGroupId"]));
            table.AcceptChanges();

            _accounts = table;
            ApplyFilter();
            OnPropertyChanged(nameof(AccountView));
            RefreshGrid(GridName);
            StatusText = string.Format(Text("{0} hesap, {1} hesap grupsuz"), table.Rows.Count, table.Rows.Cast<DataRow>().Count(r => ToInt(r["BudgetGroupId"]) == 0));
        }

        void ApplyFilter()
        {
            if (_accounts == null)
                return;
            _accounts.DefaultView.RowFilter = OnlyUnassigned ? "BudgetGroupId = 0" : string.Empty;
        }

        string Validate(DataRow row)
        {
            int groupId = ToInt(row["BudgetGroupId"]);
            if (groupId == 0)
                return null;
            if (!_groups.TryGetValue(groupId, out DataRow group))
                return Text("Seçilen bütçe ana grubu bulunamadı.");
            string code = BudgetDb.Str(row["AccountCode"]);
            int cdType = ToInt(group["CDType"]);
            return BudgetCdTypeRules.Matches(code, cdType) ? null : BudgetCdTypeRules.RejectMessage(code, cdType);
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

            foreach (DataRow row in changed)
            {
                string reject = Validate(row);
                if (reject != null)
                {
                    Warn(reject);
                    return;
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("DECLARE @Map TABLE (AccountId INT, GroupId INT);");
            foreach (IEnumerable<string> chunk in changed
                .Select(r => "(" + ToInt(r["RecId"]) + "," + ToInt(r["BudgetGroupId"]) + ")")
                .Select((v, i) => new { v, i }).GroupBy(x => x.i / 800, x => x.v))
                sb.AppendLine("INSERT INTO @Map (AccountId, GroupId) VALUES " + string.Join(",", chunk) + ";");
            sb.AppendLine(@"
UPDATE a SET BudgetGroupId = NULLIF(m.GroupId, 0), UpdatedAt = GETDATE(), UpdatedBy = @UserId
FROM Erp_GLAccount a
INNER JOIN @Map m ON m.AccountId = a.RecId
WHERE a.CompanyId = @CompanyId;");

            string error = BudgetDb.Execute(sb.ToString(), BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "UserId", BudgetDb.UserId));
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), changed.Count));
            LoadAccounts();
        }

        void AssignBySpecialCode()
        {
            if (_accounts == null)
                return;

            Dictionary<string, int> byCode = _groups.Values
                .Where(g => !string.IsNullOrWhiteSpace(BudgetDb.Str(g["BudgetGroupCode"])))
                .GroupBy(g => BudgetDb.Str(g["BudgetGroupCode"]).Trim(), StringComparer.CurrentCultureIgnoreCase)
                .ToDictionary(x => x.Key, x => ToInt(x.First()["RecId"]), StringComparer.CurrentCultureIgnoreCase);

            int moved = 0;
            int skipped = 0;
            foreach (DataRow row in LiveRows(_accounts))
            {
                string special = BudgetDb.Str(row["SpecialCode"]).Trim();
                if (special.Length == 0 || !byCode.TryGetValue(special, out int groupId) || ToInt(row["BudgetGroupId"]) == groupId)
                    continue;
                int previous = ToInt(row["BudgetGroupId"]);
                row["BudgetGroupId"] = groupId;
                if (Validate(row) != null)
                {
                    row["BudgetGroupId"] = previous;
                    skipped++;
                    continue;
                }
                moved++;
            }

            RefreshGrid(GridName);
            string message = moved == 0
                ? Text("Özel kodu bir bütçe ana grup koduyla eşleşen hesap bulunamadı.")
                : string.Format(Text("{0} hesabın bütçe ana grubu özel koduna göre değiştirildi. Kalıcı olması için Kaydet'e basın."), moved);
            if (skipped > 0)
                message += Environment.NewLine + string.Format(Text("{0} hesap gelir/gider tipi uyuşmadığı için atlandı."), skipped);
            Info(message);
        }
    }

    public class ExpenseAccountListPM : BudgetAccountListPM
    {
        public ExpenseAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Gider Bütçe Hesapları");
        protected override string AccountFilter => BudgetActualService.ExpenseAccountFilter;
        protected override byte CDType => BudgetManagementConsts.CDTypeExpense;
    }

    public class IncomeAccountListPM : BudgetAccountListPM
    {
        public IncomeAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Gelir Bütçe Hesapları");
        protected override string AccountFilter => BudgetActualService.IncomeAccountFilter;
        protected override byte CDType => BudgetManagementConsts.CDTypeIncome;
    }
}
