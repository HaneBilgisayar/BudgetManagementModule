using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Cari hesap sözleşme listesi. Ticari grubu dolu cariler gelir. Satırda başlangıç, bitiş ve sözleşme durumu değişir.</summary>
    public class CurrentAccountContractListPM : BudgetPMBase
    {
        const string GridName = "gridCurrentAccountContracts";
        public const string StatusListName = "CurrentAccountContractStatusList";

        DataTable _accounts;
        bool _loading;

        public DataView AccountView => _accounts?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public CurrentAccountContractListPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3991, "ContractListRefreshCommand", Text("Yenile"), p => LoadAccounts(), null);
            CmdList.AddCmd(3992, "ContractListSaveCommand", Text("Kaydet"), p => SaveAccounts(), null);
            CmdList.AddCmd(3993, "ContractListExcelCommand", Text("Excel Aktar"), p => ExportExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Cari Hesap Sözleşme Listesi");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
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
            string ready = AccountReportStatus.EnsureReady();
            if (ready != null)
            {
                Warn(ready);
                return;
            }

            DataTable lookup = new DataTable("Lookup");
            lookup.Columns.Add("RecId", typeof(int));
            lookup.Columns.Add("Display", typeof(string));
            lookup.Rows.Add(AccountReportStatus.Open, AccountReportStatus.OpenText);
            lookup.Rows.Add(AccountReportStatus.Ending, AccountReportStatus.EndingText);
            lookup.Rows.Add(AccountReportStatus.Ended, AccountReportStatus.EndedText);
            lookup.Rows.Add(AccountReportStatus.None, AccountReportStatus.NoneText);
            if (Lists != null && Lists.Contains(StatusListName))
                Lists.ClearValues(StatusListName);
            BudgetLookupData.SetStatic(Lists, StatusListName, lookup);

            bool hasStatus = HasColumn("ContractStatus");
            bool hasStart = HasColumn("ContractStartDate");
            bool hasEnd = HasColumn("ContractEndDate");
            string statusSql = hasStatus ? "ContractStatus" : "CAST(NULL AS tinyint) AS ContractStatus";
            string startSql = hasStart ? "ContractStartDate" : "CAST(NULL AS datetime) AS ContractStartDate";
            string endSql = hasEnd ? "ContractEndDate" : "CAST(NULL AS datetime) AS ContractEndDate";
            DataTable source = BudgetDb.QueryLive("CurrentAccountContracts", @"
SELECT RecId, ISNULL(CurrentAccountCode, N'') AS AccountCode, ISNULL(CurrentAccountName, N'') AS AccountName,
       " + startSql + @", " + endSql + @", " + statusSql + @"
FROM Erp_CurrentAccount WITH (NOLOCK)
WHERE CompanyId = @CompanyId AND ISNULL(IsDeleted, 0) = 0 AND ISNULL(TradingGroupId, 0) <> 0
ORDER BY CurrentAccountCode", BudgetDb.Args("CompanyId", BudgetDb.CompanyId));

            DataTable table = new DataTable("CurrentAccountContracts");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("AccountName", typeof(string));
            table.Columns.Add("ContractStartDate", typeof(DateTime));
            table.Columns.Add("ContractEndDate", typeof(DateTime));
            table.Columns.Add("ContractStatus", typeof(int));
            int year = BudgetSettings.WorkingYear;
            int[] window = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
            foreach (DataRow row in source.Rows)
            {
                DateTime? start = DateOf(row, "ContractStartDate");
                DateTime? end = DateOf(row, "ContractEndDate");
                int stored = row.IsNull("ContractStatus") ? AccountReportStatus.All : BudgetDb.Int(row["ContractStatus"]);
                int shown = stored > AccountReportStatus.All
                    ? stored
                    : AccountReportStatus.Code(AccountReportStatus.Resolve(stored, start, end, year, window));
                DataRow line = table.NewRow();
                line["RecId"] = BudgetDb.Int(row["RecId"]);
                line["AccountCode"] = BudgetDb.Str(row["AccountCode"]);
                line["AccountName"] = BudgetDb.Str(row["AccountName"]);
                line["ContractStartDate"] = start == null ? (object)DBNull.Value : start.Value;
                line["ContractEndDate"] = end == null ? (object)DBNull.Value : end.Value;
                line["ContractStatus"] = shown;
                table.Rows.Add(line);
            }
            table.AcceptChanges();
            table.ColumnChanged += OnColumnChanged;
            _accounts = table;
            OnPropertyChanged(nameof(AccountView));
            BindGrid();
            StatusText = string.Format(Text("{0} cari"), table.Rows.Count);
        }

        void OnColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_loading || e.Row == null || e.Row.RowState == DataRowState.Detached)
                return;
            if (e.Column.ColumnName == "ContractStartDate" || e.Column.ColumnName == "ContractEndDate" || e.Column.ColumnName == "ContractStatus")
                StatusText = Text("Değişiklikler Kaydet ile yazılır");
        }

        void BindGrid()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null || AccountView == null)
                return;
            grid.ItemsSource = AccountView;
            object statuses = Lists != null && Lists.Contains(StatusListName) ? Lists[StatusListName] : null;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                if (column.FieldName == "RecId")
                    column.Visible = false;
                if (column.FieldName == "ContractStartDate" || column.FieldName == "ContractEndDate")
                {
                    column.ReadOnly = false;
                    column.EditSettings = new DateEditSettings
                    {
                        Mask = "dd.MM.yyyy",
                        MaskUseAsDisplayFormat = true
                    };
                }
                if (column.FieldName == "ContractStatus")
                {
                    column.ReadOnly = false;
                    ComboBoxEditSettings combo = column.EditSettings as ComboBoxEditSettings ?? new ComboBoxEditSettings();
                    combo.IsTextEditable = false;
                    combo.DisplayMember = "Display";
                    combo.ValueMember = "Value";
                    combo.ItemsSource = statuses;
                    column.EditSettings = combo;
                }
            }
            if (grid.View is TableView view)
                view.AllowEditing = true;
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

            string ready = AccountReportStatus.EnsureReady();
            if (ready != null)
            {
                Warn(ready);
                return;
            }

            StringBuilder sb = new StringBuilder();
            Dictionary<string, object> args = BudgetDb.Args("CompanyId", BudgetDb.CompanyId, "UserId", BudgetDb.UserId);
            int index = 0;
            foreach (DataRow row in changed)
            {
                index++;
                string startName = "S" + index.ToString(CultureInfo.InvariantCulture);
                string endName = "E" + index.ToString(CultureInfo.InvariantCulture);
                string statusName = "T" + index.ToString(CultureInfo.InvariantCulture);
                string idName = "I" + index.ToString(CultureInfo.InvariantCulture);
                args[startName] = DateArg(row, "ContractStartDate");
                args[endName] = DateArg(row, "ContractEndDate");
                args[statusName] = BudgetDb.Int(row["ContractStatus"]);
                args[idName] = BudgetDb.Int(row["RecId"]);
                sb.Append("UPDATE Erp_CurrentAccount SET ContractStartDate = @").Append(startName)
                    .Append(", ContractEndDate = @").Append(endName)
                    .Append(", ContractStatus = @").Append(statusName)
                    .Append(", UpdatedAt = GETDATE(), UpdatedBy = @UserId WHERE RecId = @").Append(idName)
                    .AppendLine(" AND CompanyId = @CompanyId;");
            }

            string error = BudgetDb.Execute(sb.ToString(), args);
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
            DataTable sheet = new DataTable("Sözleşme");
            sheet.Columns.Add("Cari Hesap Kodu", typeof(string));
            sheet.Columns.Add("Cari Hesap Adı", typeof(string));
            sheet.Columns.Add("Sözleşme Başlangıç Tarihi", typeof(string));
            sheet.Columns.Add("Sözleşme Bitiş Tarihi", typeof(string));
            sheet.Columns.Add("Sözleşme durumu", typeof(string));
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
            else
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
                ExcelWrite.WriteGrid(book.Worksheets.Add("Sözleşme"), sheet, (row, column) => ExcelNumberKind.Text);
                ExcelWrite.Open(book, Text("Cari Hesap Sözleşme Listesi"));
            }
        }

        static void AddExportRow(DataTable sheet, DataRow row)
        {
            sheet.Rows.Add(
                BudgetDb.Str(row["AccountCode"]),
                BudgetDb.Str(row["AccountName"]),
                DateText(row, "ContractStartDate"),
                DateText(row, "ContractEndDate"),
                AccountReportStatus.Text(BudgetDb.Int(row["ContractStatus"])));
        }

        static object DateArg(DataRow row, string column)
        {
            DateTime? value = DateOf(row, column);
            return value == null ? (object)DBNull.Value : value.Value.Date;
        }

        static string DateText(DataRow row, string column)
        {
            DateTime? value = DateOf(row, column);
            return value == null ? "" : value.Value.ToString("dd.MM.yyyy", CultureInfo.GetCultureInfo("tr-TR"));
        }

        static DateTime? DateOf(DataRow row, string column)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(column) || row.IsNull(column))
                return null;
            if (row[column] is DateTime date)
                return date;
            DateTime parsed;
            return DateTime.TryParse(Convert.ToString(row[column]), CultureInfo.GetCultureInfo("tr-TR"), DateTimeStyles.None, out parsed)
                ? parsed
                : (DateTime?)null;
        }

        static bool HasColumn(string column)
        {
            object value = BudgetDb.Scalar("SELECT COL_LENGTH(N'Erp_CurrentAccount', N'" + column.Replace("'", "") + "')");
            return value != null && value != DBNull.Value;
        }
    }
}
