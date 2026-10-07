using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Günlük Personel Çizelgesi: departman × gün ızgarası, tek gün girişi ve ay sonu fiili kişi aktarımı.
    /// </summary>
    public class DailyStaffCheckInPM : BudgetPMBase
    {
        const string SheetGrid = "gridStaffSheet";
        const string DayGrid = "gridStaffDay";
        const string TransferGrid = "gridStaffTransfer";

        DataTable _sheet;
        DataTable _day;
        DataTable _transfer;
        List<StaffTransferLine> _transferLines = new List<StaffTransferLine>();

        public List<KeyValuePair<int, string>> MonthList { get; } = Enumerable.Range(1, 12).Select(m => new KeyValuePair<int, string>(m, BudgetManagementConsts.MonthName(m))).ToList();

        int _month = DateTime.Today.Month;
        public int Month
        {
            get { return _month; }
            set
            {
                if (_month == value)
                    return;
                _month = value;
                OnPropertyChanged(nameof(Month));
                LoadSheet();
            }
        }

        DateTime _entryDate = DateTime.Today;
        public DateTime EntryDate
        {
            get { return _entryDate; }
            set
            {
                if (_entryDate == value.Date)
                    return;
                _entryDate = value.Date;
                OnPropertyChanged(nameof(EntryDate));
                LoadDay(true);
            }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public DataView SheetView => _sheet?.DefaultView;
        public DataView DayView => _day?.DefaultView;
        public DataView TransferView => _transfer?.DefaultView;

        public DailyStaffCheckInPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3721, "StaffRefreshCommand", Text("Yenile"), p => LoadSheet(), null);
            CmdList.AddCmd(3722, "StaffSaveSheetCommand", Text("Çizelge kaydet"), p => SaveSheet(), null);
            CmdList.AddCmd(3723, "StaffSaveDayCommand", Text("Kaydet"), p => SaveDay(), null);
            CmdList.AddCmd(3724, "StaffPreviewTransferCommand", Text("Ay Sonu Önizleme"), p => PreviewTransfer(), null);
            CmdList.AddCmd(3725, "StaffTransferCommand", Text("Fiili Kişiyi Aktar"), p => Transfer(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Günlük Personel Çizelgesi");
            FCtrl<LiveGridControl>(SheetGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(DayGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(TransferGrid)?.Restore_Layout();
            LoadSheet();
            LoadDay(false);
        }

        protected override void OnYearChanged()
        {
            LoadSheet();
        }

        void LoadSheet()
        {
            DataTable table = new DataTable("StaffSheet");
            table.Columns.Add("DepartmentId", typeof(int));
            table.Columns.Add("DepartmentName", typeof(string));
            table.Columns.Add("ProjectName", typeof(string));
            for (int d = 1; d <= 31; d++)
                table.Columns.Add(StaffCheckInService.DayColumn(d), typeof(int));
            table.Columns.Add("Total", typeof(int));

            Dictionary<int, DataRow> projects = BudgetLookupData.ById(BudgetLookupData.Projects());
            Dictionary<int, DataRow> saved = new Dictionary<int, DataRow>();
            foreach (DataRow row in StaffCheckInService.ReadMonth(Year, Month).Rows)
                saved[ToInt(row["DepartmentId"])] = row;

            int daysInMonth = DateTime.DaysInMonth(Year, Month);
            foreach (DataRow department in BudgetLookupData.Departments().Rows)
            {
                int departmentId = ToInt(department["RecId"]);
                int projectId = ToInt(department["ProjectId"]);
                DataRow row = table.NewRow();
                row["DepartmentId"] = departmentId;
                row["DepartmentName"] = BudgetDb.Str(department["Display"]);
                row["ProjectName"] = projects.TryGetValue(projectId, out DataRow project) ? BudgetDb.Str(project["Display"]) : Text("proje yok");
                saved.TryGetValue(departmentId, out DataRow values);
                int total = 0;
                for (int d = 1; d <= 31; d++)
                {
                    int value = d <= daysInMonth && values != null ? ToInt(values[StaffCheckInService.DayColumn(d)]) : 0;
                    row[StaffCheckInService.DayColumn(d)] = value;
                    total += value;
                }
                row["Total"] = total;
                table.Rows.Add(row);
            }
            table.AcceptChanges();
            table.ColumnChanged += Sheet_ColumnChanged;

            _sheet = table;
            OnPropertyChanged(nameof(SheetView));
            RefreshGrid(SheetGrid);
            StatusText = string.Format(Text("{0} departman"), table.Rows.Count) + " · " + Text("Toplam adam-gündür, ortalama kişi değildir.");
        }

        void Sheet_ColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (!e.Column.ColumnName.StartsWith("Day", StringComparison.Ordinal))
                return;
            int day = int.Parse(e.Column.ColumnName.Substring(3));
            if (day > DateTime.DaysInMonth(Year, Month) && ToInt(e.Row[e.Column]) != 0)
            {
                e.Row[e.Column] = 0;
                return;
            }
            if (e.Row.IsNull(e.Column) || ToInt(e.Row[e.Column]) < 0)
            {
                e.Row[e.Column] = 0;
                return;
            }
            e.Row["Total"] = Enumerable.Range(1, 31).Sum(d => ToInt(e.Row[StaffCheckInService.DayColumn(d)]));
        }

        void SaveSheet()
        {
            if (_sheet == null)
                return;
            FCtrl<LiveGridControl>(SheetGrid)?.View?.CommitEditing();

            Dictionary<int, int[]> changed = new Dictionary<int, int[]>();
            foreach (DataRow row in LiveRows(_sheet).Where(r => r.RowState == DataRowState.Modified))
                changed[ToInt(row["DepartmentId"])] = Enumerable.Range(1, 31).Select(d => ToInt(row[StaffCheckInService.DayColumn(d)])).ToArray();
            if (changed.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            string error = StaffCheckInService.SaveMonth(Year, Month, changed);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), changed.Count));
            LoadSheet();
        }

        void LoadDay(bool warnIfExists)
        {
            DataTable table = new DataTable("StaffDay");
            table.Columns.Add("DepartmentId", typeof(int));
            table.Columns.Add("DepartmentName", typeof(string));
            table.Columns.Add("Pax", typeof(int));

            Dictionary<int, DataRow> saved = new Dictionary<int, DataRow>();
            foreach (DataRow row in StaffCheckInService.ReadMonth(EntryDate.Year, EntryDate.Month).Rows)
                saved[ToInt(row["DepartmentId"])] = row;

            string column = StaffCheckInService.DayColumn(EntryDate.Day);
            int existingDepartments = 0;
            int existingTotal = 0;
            foreach (DataRow department in BudgetLookupData.Departments().Rows)
            {
                int departmentId = ToInt(department["RecId"]);
                int pax = saved.TryGetValue(departmentId, out DataRow values) ? ToInt(values[column]) : 0;
                if (pax > 0)
                {
                    existingDepartments++;
                    existingTotal += pax;
                }
                table.Rows.Add(departmentId, BudgetDb.Str(department["Display"]), pax);
            }
            table.AcceptChanges();

            _day = table;
            OnPropertyChanged(nameof(DayView));
            RefreshGrid(DayGrid);

            if (warnIfExists && existingTotal > 0)
            {
                Warn(string.Format(Text("{0} tarihinde personel girişi zaten yapılmış."), EntryDate.ToString("d MMMM yyyy", BudgetManagementConsts.Turkish))
                    + Environment.NewLine + Environment.NewLine
                    + string.Format(Text("{0} departmanda toplam {1} kişi kayıtlı."), existingDepartments, existingTotal));
            }
        }

        void SaveDay()
        {
            if (_day == null)
                return;
            FCtrl<LiveGridControl>(DayGrid)?.View?.CommitEditing();

            Dictionary<int, int> counts = LiveRows(_day)
                .Where(r => r.RowState == DataRowState.Modified)
                .ToDictionary(r => ToInt(r["DepartmentId"]), r => Math.Max(0, ToInt(r["Pax"])));
            if (counts.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            string error = StaffCheckInService.SaveDay(EntryDate, counts);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} departman {1} için yazıldı"), counts.Count, EntryDate.ToString("d MMMM yyyy", BudgetManagementConsts.Turkish)));
            LoadDay(false);
            if (EntryDate.Year == Year && EntryDate.Month == Month)
                LoadSheet();
        }

        void PreviewTransfer()
        {
            _transferLines = StaffCheckInService.Preview(Year, Month);

            DataTable table = new DataTable("StaffTransfer");
            table.Columns.Add("ProjectName", typeof(string));
            table.Columns.Add("DepartmentCount", typeof(int));
            table.Columns.Add("ManDays", typeof(int));
            table.Columns.Add("DaysInMonth", typeof(int));
            table.Columns.Add("ActualPax", typeof(int));
            table.Columns.Add("Note", typeof(string));
            foreach (StaffTransferLine line in _transferLines)
                table.Rows.Add(line.ProjectName, line.DepartmentCount, line.ManDays, line.DaysInMonth, line.ProjectId > 0 ? (object)line.ActualPax : DBNull.Value, line.Note);

            _transfer = table;
            OnPropertyChanged(nameof(TransferView));
            RefreshGrid(TransferGrid);
            StatusText = _transferLines.Count == 0
                ? Text("Bu ay için çizelge girişi yok.")
                : Text("Önizleme hazır. Onaylarsanız fiili kişi sayısı projenin kişi sayısı bütçe satırına yazılır.");
        }

        void Transfer()
        {
            if (_transferLines.Count == 0)
            {
                Warn(Text("Önce ay sonu önizlemesini yapın."));
                return;
            }
            string period = BudgetManagementConsts.MonthName(Month) + " " + Year;
            if (!Confirm(string.Format(Text("{0} dönemi fiili kişi sayıları {1} projeye yazılacak. Devam edilsin mi?"), period, _transferLines.Count(l => l.ProjectId > 0))))
                return;

            string error = StaffCheckInService.Transfer(Year, Month, _transferLines);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(Text("Fiili kişi sayıları aktarıldı."));
        }
    }
}
