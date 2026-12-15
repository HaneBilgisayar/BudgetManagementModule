using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Utils;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Personel bütçe giriş. Satır parametreye göre proje veya departmandır. Kod sırası sabittir.
    /// Kişi sayısı tip 5 fişinin Erp_BudgetItem.Pax alanına yazılır.
    /// </summary>
    public class PersonnelBudgetEntryPM : BudgetPMBase
    {
        const string GridName = "gridPersonnelEntry";

        DataTable _sheet;
        bool _loading;
        bool _byProject;

        string _modeText;
        public string ModeText
        {
            get { return _modeText; }
            set { _modeText = value; OnPropertyChanged(nameof(ModeText)); }
        }

        public DataView SheetView => _sheet?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public PersonnelBudgetEntryPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3751, "PersonnelEntryRefreshCommand", Text("Yenile"), p => LoadSheet(), null);
            CmdList.AddCmd(3752, "PersonnelEntrySaveCommand", Text("Kaydet"), p => SaveSheet(), null);
            CmdList.AddCmd(3753, "PersonnelEntryExcelCommand", Text("Excel Transferi"), p => OpenExcel(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Personel Bütçe Giriş");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadSheet();
        }

        void OpenExcel()
        {
            try
            {
                short module = (short)Modules.ExternalModule37;
                SysCommandParam param = new SysCommandParam(
                    "PersonnelBudgetExcelViewW",
                    "PersonnelBudgetExcelPM",
                    "",
                    "",
                    "",
                    Text("Personel Bütçe Excel Aktarımı"),
                    "")
                {
                    logicalModuleID = module,
                    moduleID = module,
                    secID = (short)BudgetManagementModuleSecurityItems.PersonnelBudgetEntry,
                    subsecID = 0
                };
                SysMng.Instance.OnCmdGeneralOpen(param);
            }
            catch (Exception ex)
            {
                Warn(ex.Message);
            }
        }

        protected override void OnYearChanged()
        {
            LoadSheet();
        }

        void LoadSheet()
        {
            _loading = true;
            try
            {
                _byProject = BudgetSettings.PersonnelEntryByProject;
                ModeText = Text(_byProject ? "Proje Bazında" : "Departman Bazında");
                string readError = null;
                Dictionary<int, int[]> saved = new Dictionary<int, int[]>();
                try
                {
                    foreach (DataRow row in PersonnelBudgetEntryService.Read(Year, _byProject).Rows)
                    {
                        int lineId = BudgetDb.Int(row["LineId"]);
                        int month = BudgetDb.Int(row["Mon"]);
                        if (month < 1 || month > 12)
                            continue;
                        if (!saved.TryGetValue(lineId, out int[] pax))
                        {
                            pax = new int[13];
                            saved[lineId] = pax;
                        }
                        pax[month] = BudgetDb.Int(row["Pax"]);
                    }
                }
                catch (Exception ex)
                {
                    readError = ReadFailure(ex);
                }

                DataTable table = new DataTable("PersonnelBudgetEntry");
                table.Columns.Add("LineId", typeof(int));
                table.Columns.Add("DepartmentCode", typeof(string));
                table.Columns.Add("ProjectName", typeof(string));
                table.Columns.Add("DepartmentName", typeof(string));
                table.Columns.Add("IsTotal", typeof(bool));
                table.Columns.Add("SortKey", typeof(string));
                for (int month = 1; month <= 12; month++)
                    table.Columns.Add(BudgetManagementConsts.MonthColumn(month), typeof(int));
                table.Columns.Add("Total", typeof(int));

                DataTable lines = _byProject ? BudgetLookupData.Projects() : BudgetLookupData.Departments();
                foreach (DataRow source in lines.Rows)
                {
                    if (!_byProject && IsSummary(source))
                        continue;
                    if (_byProject && IsTotalName(BudgetDb.Str(source["ProjectName"])))
                        continue;
                    int lineId = BudgetDb.Int(source["RecId"]);
                    string code = BudgetDb.Str(source[_byProject ? "ProjectCode" : "DepartmentCode"]);
                    string name = BudgetDb.Str(source[_byProject ? "ProjectName" : "DepartmentName"]);
                    DataRow row = table.NewRow();
                    row["LineId"] = lineId;
                    row["DepartmentCode"] = code;
                    row["ProjectName"] = _byProject ? name : string.Empty;
                    row["DepartmentName"] = _byProject ? string.Empty : name;
                    row["IsTotal"] = false;
                    row["SortKey"] = code;
                    saved.TryGetValue(lineId, out int[] values);
                    int total = 0;
                    for (int month = 1; month <= 12; month++)
                    {
                        int pax = values == null ? 0 : values[month];
                        row[BudgetManagementConsts.MonthColumn(month)] = pax;
                        total += pax;
                    }
                    row["Total"] = total;
                    table.Rows.Add(row);
                }

                DataRow sum = table.NewRow();
                sum["LineId"] = 0;
                sum["DepartmentCode"] = string.Empty;
                sum["ProjectName"] = Text("TOPLAM");
                sum["DepartmentName"] = Text("TOPLAM");
                sum["IsTotal"] = true;
                sum["SortKey"] = "\uFFFF";
                table.Rows.Add(sum);
                FillTotal(table);

                table.DefaultView.Sort = "SortKey";
                table.AcceptChanges();
                table.ColumnChanged += Sheet_ColumnChanged;
                _sheet = table;
                OnPropertyChanged(nameof(SheetView));
                RefreshGrid(GridName);
                LockOrder();
                int count = table.Rows.Count - 1;
                string unit = Text(_byProject ? "proje" : "departman");
                string order = Text(_byProject ? "Sıra proje kodudur." : "Sıra departman kodudur.");
                StatusText = readError ?? count + " " + unit + ". " + order + " " + Text("Alt satır ayların toplamıdır.");
            }
            finally
            {
                _loading = false;
            }
        }

        void Sheet_ColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_loading || !e.Column.ColumnName.StartsWith("M", StringComparison.Ordinal) || e.Column.ColumnName.Length != 3)
                return;
            if (IsTotal(e.Row))
            {
                _loading = true;
                try
                {
                    FillTotal(e.Row.Table);
                }
                finally
                {
                    _loading = false;
                }
                return;
            }
            if (e.Row.IsNull(e.Column) || BudgetDb.Int(e.Row[e.Column]) < 0)
            {
                e.Row[e.Column] = 0;
                return;
            }
            _loading = true;
            try
            {
                int total = 0;
                for (int month = 1; month <= 12; month++)
                    total += BudgetDb.Int(e.Row[BudgetManagementConsts.MonthColumn(month)]);
                e.Row["Total"] = total;
                FillTotal(e.Row.Table);
            }
            finally
            {
                _loading = false;
            }
        }

        static void FillTotal(DataTable table)
        {
            DataRow sum = table.Rows.Cast<DataRow>().FirstOrDefault(IsTotal);
            if (sum == null)
                return;
            int grand = 0;
            for (int month = 1; month <= 12; month++)
            {
                string column = BudgetManagementConsts.MonthColumn(month);
                int monthTotal = 0;
                foreach (DataRow row in table.Rows)
                {
                    if (IsTotal(row))
                        continue;
                    monthTotal += BudgetDb.Int(row[column]);
                }
                sum[column] = monthTotal;
                grand += monthTotal;
            }
            sum["Total"] = grand;
        }

        void SaveSheet()
        {
            if (_sheet == null)
                return;
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();
            List<PersonnelBudgetEntryService.Entry> changed = new List<PersonnelBudgetEntryService.Entry>();
            foreach (DataRow row in LiveRows(_sheet).Where(row => !IsTotal(row) && row.RowState == DataRowState.Modified))
            {
                int[] pax = new int[12];
                for (int month = 1; month <= 12; month++)
                    pax[month - 1] = Math.Max(0, BudgetDb.Int(row[BudgetManagementConsts.MonthColumn(month)]));
                changed.Add(new PersonnelBudgetEntryService.Entry
                {
                    LineId = BudgetDb.Int(row["LineId"]),
                    Pax = pax
                });
            }
            if (changed.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }
            string error = PersonnelBudgetEntryService.Save(Year, changed, _byProject);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), changed.Count));
            LoadSheet();
        }

        void LockOrder()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            if (grid.View is TableView view)
                view.AllowSorting = false;
            grid.SortInfo.Clear();
            foreach (GridColumn column in grid.Columns)
            {
                column.AllowSorting = DefaultBoolean.False;
                string field = column.FieldName ?? string.Empty;
                if (field.Length == 0)
                    field = Convert.ToString(column.Header) ?? string.Empty;
                if (field == "ProjectName" || field == "Proje")
                    column.Visible = _byProject;
                else if (field == "DepartmentName" || field == "Departman")
                    column.Visible = !_byProject;
            }
        }

        static bool IsTotal(DataRow row)
        {
            return row != null && row["IsTotal"] != DBNull.Value && Convert.ToBoolean(row["IsTotal"]);
        }

        static bool IsSummary(DataRow department)
        {
            string code = BudgetDb.Str(department["DepartmentCode"]);
            string name = BudgetDb.Str(department["DepartmentName"]);
            return string.Equals(code, "DEP.019", StringComparison.OrdinalIgnoreCase)
                || IsTotalName(name);
        }

        static bool IsTotalName(string name)
        {
            return string.Equals(name, "TOPLAM", StringComparison.OrdinalIgnoreCase);
        }
    }
}
