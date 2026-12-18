using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Bütçe Grup Kartları Excel Transfer. Dosya, grup kartı ve bütçe kapak tanımını önizler.
    /// Aktar, hazır grup kartlarını yazar ve kapak sayfası sağlamsa kapak tanımının tamamını değiştirir.
    /// </summary>
    public class GroupExcelImportPM : BudgetPMBase
    {
        const string GroupGrid = "gridGroupExcelImport";
        const string CoverGrid = "gridCoverExcelImport";

        GroupExcelFile _file;
        DataTable _groups;
        DataTable _cover;
        string _page = "Group";
        bool _silent;

        public DataView GroupView => _groups?.DefaultView;

        public DataView CoverView => _cover?.DefaultView;

        public bool IsGroupPage
        {
            get { return _page == "Group"; }
            set { if (value) SetPage("Group"); }
        }

        public bool IsCoverPage
        {
            get { return _page == "Cover"; }
            set { if (value) SetPage("Cover"); }
        }

        public Visibility GroupVisibility => IsGroupPage ? Visibility.Visible : Visibility.Collapsed;

        public Visibility CoverVisibility => IsCoverPage ? Visibility.Visible : Visibility.Collapsed;

        string _filePath;
        public string FilePath
        {
            get { return _filePath; }
            set { _filePath = value; OnPropertyChanged(nameof(FilePath)); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public GroupExcelImportPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(4071, "GroupExcelSelectFileCommand", Text("Dosya Seç"), p => SelectFile(), null);
            CmdList.AddCmd(4072, "GroupExcelTransferCommand", Text("Aktar"), p => Transfer(), null);
            CmdList.AddCmd(4073, "GroupExcelTemplateCommand", Text("Şablon"), p => SaveTemplate(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Grup Kartları Excel Transfer");
            FCtrl<LiveGridControl>(GroupGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(CoverGrid)?.Restore_Layout();
        }

        void SetPage(string page)
        {
            if (_page == page)
                return;
            _page = page;
            OnPropertyChanged(nameof(IsGroupPage));
            OnPropertyChanged(nameof(IsCoverPage));
            OnPropertyChanged(nameof(GroupVisibility));
            OnPropertyChanged(nameof(CoverVisibility));
            FCtrl<LiveGridControl>(page == "Group" ? GroupGrid : CoverGrid)?.Restore_Layout();
        }

        void SelectFile()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
            if (dialog.ShowDialog() != true)
                return;
            FilePath = dialog.FileName;
            _file = GroupExcelImportService.Read(FilePath);
            if (_file.Error != null)
            {
                Warn(_file.Error);
                _file = null;
                _groups = null;
                _cover = null;
                OnPropertyChanged(nameof(GroupView));
                OnPropertyChanged(nameof(CoverView));
                StatusText = string.Empty;
                return;
            }
            if (_file.Cover.Count > 0 && _file.Groups.Count == 0)
                SetPage("Cover");
            else if (_file.Groups.Count > 0 && _file.Cover.Count == 0)
                SetPage("Group");
            BuildPreview();
        }

        void SaveTemplate()
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "Excel (*.xlsx)|*.xlsx",
                FileName = "Bütçe Grup Kartları.xlsx",
                DefaultExt = ".xlsx",
                AddExtension = true
            };
            if (dialog.ShowDialog() != true)
                return;
            try
            {
                GroupExcelImportService.WriteTemplate(dialog.FileName);
                Info(Text("Şablon kaydedildi."));
            }
            catch (IOException ex)
            {
                Warn(ex.Message);
            }
        }

        void BuildPreview()
        {
            _silent = true;
            _groups = GroupTable();
            _cover = CoverTable();
            if (_file != null)
            {
                foreach (GroupExcelCard card in _file.Groups)
                    _groups.Rows.Add(GroupRow(_groups, card));
                foreach (GroupExcelCoverLine line in _file.Cover)
                    _cover.Rows.Add(CoverRow(_cover, line));
            }
            _groups.ColumnChanged += OnPreviewChanged;
            _cover.ColumnChanged += OnPreviewChanged;
            _silent = false;

            OnPropertyChanged(nameof(GroupView));
            OnPropertyChanged(nameof(CoverView));
            BudgetScreenGrid.Apply(FCtrl<LiveGridControl>(GroupGrid), false);
            BudgetScreenGrid.Apply(FCtrl<LiveGridControl>(CoverGrid), false);
            RefreshGrid(GroupGrid);
            RefreshGrid(CoverGrid);
            WriteStatus();
        }

        static DataTable GroupTable()
        {
            DataTable table = new DataTable("GroupExcelImport");
            table.Columns.Add("Row", typeof(int));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("BudgetType", typeof(short));
            table.Columns.Add("CDType", typeof(byte));
            table.Columns.Add("IncomeOrder", typeof(int));
            table.Columns.Add("ExpenseOrder", typeof(int));
            table.Columns.Add("WorkplaceCode", typeof(string));
            table.Columns.Add("Explanation", typeof(string));
            table.Columns.Add("InUse", typeof(bool));
            table.Columns.Add("Status", typeof(string));
            return table;
        }

        static DataTable CoverTable()
        {
            DataTable table = new DataTable("CoverExcelImport");
            table.Columns.Add("Row", typeof(int));
            table.Columns.Add("Sort", typeof(int));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Report", typeof(string));
            table.Columns.Add("Line", typeof(string));
            table.Columns.Add("Status", typeof(string));
            return table;
        }

        static DataRow GroupRow(DataTable table, GroupExcelCard card)
        {
            DataRow row = table.NewRow();
            row["Row"] = card.Row;
            row["Code"] = card.Code;
            row["Name"] = card.Name;
            if (card.BudgetType > 0)
                row["BudgetType"] = card.BudgetType;
            if (card.SideSet)
                row["CDType"] = card.Income ? BudgetManagementConsts.CDTypeIncome : BudgetManagementConsts.CDTypeExpense;
            if (card.IncomeOrder.HasValue)
                row["IncomeOrder"] = card.IncomeOrder.Value;
            if (card.ExpenseOrder.HasValue)
                row["ExpenseOrder"] = card.ExpenseOrder.Value;
            row["WorkplaceCode"] = card.WorkplaceCode;
            row["Explanation"] = card.Explanation;
            row["InUse"] = card.InUse;
            row["Status"] = card.Status;
            return row;
        }

        static DataRow CoverRow(DataTable table, GroupExcelCoverLine line)
        {
            DataRow row = table.NewRow();
            row["Row"] = line.Row;
            if (line.Sort > 0)
                row["Sort"] = line.Sort;
            row["Code"] = line.Code;
            row["Report"] = line.Report;
            row["Line"] = line.Line;
            row["Status"] = line.Status;
            return row;
        }

        void OnPreviewChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_silent || _file == null || e.Column == null || e.Column.ColumnName == "Status")
                return;
            _silent = true;
            try
            {
                Pull();
                GroupExcelImportService.Recheck(_file);
                Push();
                WriteStatus();
            }
            finally
            {
                _silent = false;
            }
        }

        void Pull()
        {
            if (_file == null)
                return;
            foreach (DataRow row in LiveRows(_groups))
            {
                GroupExcelCard card = _file.Groups.FirstOrDefault(item => item.Row == ToInt(row["Row"]));
                if (card == null)
                    continue;
                card.Code = TextOf(row, "Code");
                card.Name = TextOf(row, "Name");
                card.BudgetType = row.IsNull("BudgetType") ? (short)0 : Convert.ToInt16(row["BudgetType"]);
                card.SideSet = !row.IsNull("CDType");
                card.Income = card.SideSet && Convert.ToByte(row["CDType"]) == BudgetManagementConsts.CDTypeIncome;
                card.IncomeOrder = OptionalInt(row, "IncomeOrder");
                card.ExpenseOrder = OptionalInt(row, "ExpenseOrder");
                card.WorkplaceCode = TextOf(row, "WorkplaceCode");
                card.Explanation = TextOf(row, "Explanation");
                card.InUse = !row.IsNull("InUse") && Convert.ToBoolean(row["InUse"]);
            }
            foreach (DataRow row in LiveRows(_cover))
            {
                GroupExcelCoverLine line = _file.Cover.FirstOrDefault(item => item.Row == ToInt(row["Row"]));
                if (line == null)
                    continue;
                line.Sort = row.IsNull("Sort") ? 0 : ToInt(row["Sort"]);
                line.Code = TextOf(row, "Code");
                line.Report = TextOf(row, "Report");
                line.Line = TextOf(row, "Line");
            }
        }

        void Push()
        {
            foreach (DataRow row in LiveRows(_groups))
            {
                GroupExcelCard card = _file.Groups.FirstOrDefault(item => item.Row == ToInt(row["Row"]));
                if (card == null)
                    continue;
                SetOptional(row, "IncomeOrder", card.IncomeOrder);
                SetOptional(row, "ExpenseOrder", card.ExpenseOrder);
                row["Status"] = card.Status ?? string.Empty;
            }
            foreach (DataRow row in LiveRows(_cover))
            {
                GroupExcelCoverLine line = _file.Cover.FirstOrDefault(item => item.Row == ToInt(row["Row"]));
                if (line == null)
                    continue;
                SetOptional(row, "Sort", line.Sort > 0 ? line.Sort : (int?)null);
                row["Status"] = line.Status ?? string.Empty;
            }
        }

        static void SetOptional(DataRow row, string column, int? value)
        {
            if (value.HasValue)
                row[column] = value.Value;
            else if (!row.IsNull(column))
                row[column] = DBNull.Value;
        }

        static string TextOf(DataRow row, string column)
        {
            return row.IsNull(column) ? string.Empty : Convert.ToString(row[column]).Trim();
        }

        static int? OptionalInt(DataRow row, string column)
        {
            if (row.IsNull(column))
                return null;
            int value = ToInt(row[column]);
            return value > 0 ? value : (int?)null;
        }

        void WriteStatus()
        {
            if (_file == null)
            {
                StatusText = string.Empty;
                return;
            }
            int ready = _file.Groups.Count(card => card.Ready);
            int broken = _file.Groups.Count(card => card.Status.Length > 0 && !card.Ready && card.Status != GroupExcelImportService.Written);
            int coverReady = _file.Cover.Count(line => line.Ready);
            StringBuilder text = new StringBuilder();
            if (!string.IsNullOrEmpty(_file.GroupError))
                text.Append(_file.GroupError);
            else if (_file.Groups.Count > 0)
                text.Append(string.Format(Text("{0} grup kartı, {1} yazılacak, {2} eksik."), _file.Groups.Count, ready, broken));
            if (broken > 0)
                text.Append(" ").Append(Text("Eksik alan satırda doldurulur."));

            if (text.Length > 0 && (_file.Cover.Count > 0 || !string.IsNullOrEmpty(_file.CoverError)))
                text.Append(" ");
            if (!string.IsNullOrEmpty(_file.CoverError))
                text.Append(_file.CoverError);
            else if (_file.Cover.Count > 0)
                text.Append(string.Format(Text("{0} kapak kartı, {1} yazılacak."), _file.Cover.Count, coverReady));
            if (_file.Cover.Any(line => line.Status.Length > 0 && !line.Ready && line.Status != GroupExcelImportService.Written))
                text.Append(" ").Append(Text("Eksik alan satırda doldurulur."));
            StatusText = text.ToString();
        }

        void Transfer()
        {
            FCtrl<LiveGridControl>(GroupGrid)?.View?.CommitEditing();
            FCtrl<LiveGridControl>(CoverGrid)?.View?.CommitEditing();
            if (_file == null)
            {
                Warn(Text("Önce Excel dosyası seçin."));
                return;
            }
            _silent = true;
            try
            {
                Pull();
                GroupExcelImportService.Recheck(_file);
                Push();
                WriteStatus();
            }
            finally
            {
                _silent = false;
            }
            int ready = _file.Groups.Count(card => card.Ready);
            int news = _file.Groups.Count(card => card.Status == GroupExcelImportService.NewCard);
            int updates = _file.Groups.Count(card => card.Status == GroupExcelImportService.UpdateCard);
            int broken = _file.Groups.Count - ready - _file.Groups.Count(card => card.Status == GroupExcelImportService.Written);
            int coverReady = _file.Cover.Count(line => line.Ready);
            int coverNew = _file.Cover.Count(line => line.Status == GroupExcelImportService.NewCard);
            int coverUpdate = _file.Cover.Count(line => line.Status == GroupExcelImportService.UpdateCard);
            if (ready == 0 && coverReady == 0)
            {
                Warn(Text("Yazılacak satır yok."));
                return;
            }

            StringBuilder question = new StringBuilder();
            if (ready > 0)
            {
                question.Append(string.Format(Text("{0} grup kartı yazılacak ({1} yeni, {2} güncelleme)."), ready, news, updates));
                if (broken > 0)
                    question.Append(" ").Append(string.Format(Text("{0} grup satırı hatalı, atlanacak."), broken));
            }
            if (coverReady > 0)
                question.Append(" ").Append(string.Format(Text("{0} kapak kartı yazılacak ({1} yeni, {2} güncelleme)."), coverReady, coverNew, coverUpdate));
            question.Append(" ").Append(Text("Devam edilsin mi?"));
            if (!Confirm(question.ToString()))
                return;

            string error = GroupExcelImportService.Write(_file);
            if (_file.Groups.Any(card => card.Status == GroupExcelImportService.Written))
                BudgetLookups.RefreshMainGroups(Lists);
            BuildPreview();
            if (error != null)
                Warn(error);
            else
                Info(Text("Aktarım tamamlandı."));
        }
    }
}
