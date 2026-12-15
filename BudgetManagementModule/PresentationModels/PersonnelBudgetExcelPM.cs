using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Utils;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Personel bütçe Excel aktarımı. Dosya seçilir, satır kartla eşlenir, Aktar kişi sayısını yazar.
    /// Dosya adının sağındaki yıl listesi kayıt yılını tutar. Dosya açılınca listedeki yıl dosyadaki yıl olur.
    /// Eşleşmeyen satırda proje veya departman listeden seçilir. Eşleşen satır yeşil, eşleşmeyen kırmızıdır.
    /// </summary>
    public class PersonnelBudgetExcelPM : BudgetPMBase
    {
        const string GridName = "gridPersonnelExcel";
        const string CardListName = "PersonnelExcelCardList";

        static readonly SolidColorBrush MatchedBrush = Freeze(Color.FromRgb(200, 230, 201));
        static readonly SolidColorBrush OpenBrush = Freeze(Color.FromRgb(254, 202, 202));

        PersonnelExcelResult _result;
        DataTable _preview;
        Dictionary<int, PersonnelExcelLine> _byRow = new Dictionary<int, PersonnelExcelLine>();
        Dictionary<int, PersonnelCard> _cards = new Dictionary<int, PersonnelCard>();
        bool _applying;
        int _duplicateRow;

        public DataView PreviewView => _preview?.DefaultView;

        string _filePath;
        public string FilePath
        {
            get { return _filePath; }
            set { _filePath = value; OnPropertyChanged(nameof(FilePath)); }
        }

        string _modeText;
        public string ModeText
        {
            get { return _modeText; }
            set { _modeText = value; OnPropertyChanged(nameof(ModeText)); }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public PersonnelBudgetExcelPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            PublishCards(new List<PersonnelCard>());
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3754, "PersonnelExcelSelectCommand", Text("Dosya Seç"), p => SelectFile(), null);
            CmdList.AddCmd(3755, "PersonnelExcelTransferCommand", Text("Aktar"), p => Transfer(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Personel Bütçe Excel Aktarımı");
            ModeText = Text(BudgetSettings.PersonnelEntryByProject ? "Proje Bazında" : "Departman Bazında");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            Dress();
        }

        void SelectFile()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
            if (dialog.ShowDialog() != true)
                return;
            FilePath = dialog.FileName;
            bool byProject = BudgetSettings.PersonnelEntryByProject;
            ModeText = Text(byProject ? "Proje Bazında" : "Departman Bazında");
            _result = PersonnelBudgetExcelService.Read(FilePath, byProject);
            if (_result.Error != null)
            {
                Warn(_result.Error);
                _result = null;
                ClearPreview();
                StatusText = string.Empty;
                return;
            }
            PublishCards(_result.Cards);
            KeepYear(_result.Year);
            Year = _result.Year;
            BuildPreview();
        }

        void KeepYear(int year)
        {
            if (year < 2000 || year > 2100 || YearList.Contains(year))
                return;
            int index = 0;
            while (index < YearList.Count && YearList[index] > year)
                index++;
            YearList.Insert(index, year);
            OnPropertyChanged(nameof(YearList));
        }

        protected override void OnYearChanged()
        {
            if (_result != null)
                WriteStatus();
        }

        void BuildPreview()
        {
            DataTable table = new DataTable("PersonnelExcel");
            table.Columns.Add("Row", typeof(int));
            table.Columns.Add("ExcelName", typeof(string));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("LineId", typeof(int));
            for (int month = 1; month <= 12; month++)
                table.Columns.Add(BudgetManagementConsts.MonthColumn(month), typeof(int));
            table.Columns.Add("Total", typeof(int));
            table.Columns.Add("Status", typeof(string));
            table.Columns.Add("Matched", typeof(bool));
            _byRow = new Dictionary<int, PersonnelExcelLine>();
            foreach (PersonnelExcelLine line in _result.Lines)
            {
                DataRow row = table.NewRow();
                row["Row"] = line.Row;
                row["ExcelName"] = line.ExcelName;
                row["Code"] = line.Code;
                row["Name"] = line.Name;
                row["LineId"] = line.LineId;
                int total = 0;
                for (int month = 1; month <= 12; month++)
                {
                    row[BudgetManagementConsts.MonthColumn(month)] = line.Pax[month];
                    total += line.Pax[month];
                }
                row["Total"] = total;
                row["Status"] = line.Status;
                row["Matched"] = line.Matched;
                table.Rows.Add(row);
                _byRow[line.Row] = line;
            }
            table.AcceptChanges();
            if (_preview != null)
                _preview.ColumnChanged -= OnPreviewChanged;
            table.ColumnChanged += OnPreviewChanged;
            _preview = table;
            OnPropertyChanged(nameof(PreviewView));
            RefreshGrid(GridName);
            Dress();
            WriteStatus();
        }

        void ClearPreview()
        {
            if (_preview != null)
                _preview.ColumnChanged -= OnPreviewChanged;
            _preview = null;
            _byRow = new Dictionary<int, PersonnelExcelLine>();
            OnPropertyChanged(nameof(PreviewView));
            RefreshGrid(GridName);
        }

        void OnPreviewChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_applying || _result == null || e.Row == null || e.Row.RowState == DataRowState.Detached)
                return;
            if (e.Column.ColumnName != "LineId")
                return;
            int rowNo = BudgetDb.Int(e.Row["Row"]);
            if (!_byRow.TryGetValue(rowNo, out PersonnelExcelLine line))
                return;
            int chosen = BudgetDb.Int(e.Row["LineId"]);
            if (chosen == line.LineId)
                return;
            if (chosen > 0 && _result.Lines.Any(item => !ReferenceEquals(item, line) && item.LineId == chosen))
            {
                _applying = true;
                try
                {
                    e.Row["LineId"] = line.LineId;
                }
                finally
                {
                    _applying = false;
                }
                QueueDuplicate(line.Row, line.LineId);
                return;
            }
            _applying = true;
            try
            {
                if (chosen > 0 && _cards.TryGetValue(chosen, out PersonnelCard card))
                {
                    line.LineId = card.Id;
                    line.Code = card.Code;
                    line.Name = card.Name;
                    line.Status = Text("Eşleşti");
                }
                else
                {
                    line.LineId = 0;
                    line.Code = string.Empty;
                    line.Name = string.Empty;
                    line.Status = Text(_result.ByProject ? "Proje kartı yok" : "Departman kartı yok");
                }
                e.Row["LineId"] = line.LineId;
                e.Row["Code"] = line.Code;
                e.Row["Name"] = line.Name;
                e.Row["Status"] = line.Status;
                e.Row["Matched"] = line.Matched;
            }
            finally
            {
                _applying = false;
            }
            WriteStatus();
            TouchRow();
        }

        void QueueDuplicate(int excelRow, int lineId)
        {
            if (_duplicateRow == excelRow)
                return;
            _duplicateRow = excelRow;
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                _duplicateRow = 0;
                Restore(excelRow, lineId);
                Warn(Text("Bu kart başka satırda."));
            }));
        }

        void Restore(int excelRow, int lineId)
        {
            if (_preview == null)
                return;
            foreach (DataRow row in _preview.Rows)
            {
                if (row.RowState == DataRowState.Deleted || BudgetDb.Int(row["Row"]) != excelRow)
                    continue;
                if (BudgetDb.Int(row["LineId"]) == lineId)
                    return;
                _applying = true;
                try
                {
                    row["LineId"] = lineId;
                }
                finally
                {
                    _applying = false;
                }
                return;
            }
        }

        void TouchRow()
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
                if (grid?.View is TableView view)
                    grid.RefreshRow(view.FocusedRowHandle);
            }));
        }

        void PublishCards(IList<PersonnelCard> cards)
        {
            _cards = new Dictionary<int, PersonnelCard>();
            DataTable table = new DataTable("PersonnelExcelCards");
            table.Columns.Add("RecId", typeof(int));
            table.Columns.Add("Display", typeof(string));
            if (cards != null)
            {
                foreach (PersonnelCard card in cards)
                {
                    if (card == null || card.Id <= 0 || _cards.ContainsKey(card.Id))
                        continue;
                    _cards[card.Id] = card;
                    table.Rows.Add(card.Id, card.Display);
                }
            }
            if (Lists != null && Lists.Contains(CardListName))
                Lists.ClearValues(CardListName);
            BudgetLookupData.SetStatic(Lists, CardListName, table);
        }

        void Dress()
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(GridName);
            if (grid == null)
                return;
            bool byProject = _result != null ? _result.ByProject : BudgetSettings.PersonnelEntryByProject;
            string caption = Text(byProject ? "Proje" : "Departman");
            GridColumn project = null;
            GridColumn card = null;
            foreach (GridColumn column in grid.Columns)
            {
                if (column == null)
                    continue;
                if (column.FieldName == "Matched")
                    column.Visible = false;
                if (column.FieldName == "LineId")
                    project = column;
                if (column.FieldName == "Name")
                    card = column;
                column.AllowEditing = column.FieldName == "LineId" ? DefaultBoolean.True : DefaultBoolean.False;
            }
            if (project != null)
            {
                project.Header = caption;
                project.Visible = true;
                project.AllowEditing = DefaultBoolean.True;
                if (card != null)
                    project.VisibleIndex = card.VisibleIndex + 1;
                ComboBoxEditSettings combo = project.EditSettings as ComboBoxEditSettings;
                if (combo == null)
                {
                    combo = new ComboBoxEditSettings();
                    project.EditSettings = combo;
                }
                combo.IsTextEditable = false;
                combo.ImmediatePopup = true;
                combo.DisplayMember = "Display";
                combo.ValueMember = "Value";
                if (Lists != null && Lists.Contains(CardListName))
                    combo.ItemsSource = Lists[CardListName];
            }
            if (grid.View is TableView view)
            {
                view.AllowEditing = true;
                view.ShowingEditor -= OnShowingEditor;
                view.ShowingEditor += OnShowingEditor;
                view.FormatConditions.Clear();
                view.FormatConditions.Add(new FormatCondition
                {
                    ApplyToRow = true,
                    Expression = "[Matched] = True",
                    Format = new Format { Background = MatchedBrush }
                });
                view.FormatConditions.Add(new FormatCondition
                {
                    ApplyToRow = true,
                    Expression = "[Matched] = False",
                    Format = new Format { Background = OpenBrush }
                });
            }
        }

        void OnShowingEditor(object sender, ShowingEditorEventArgs e)
        {
            e.Cancel = e.Column == null || e.Column.FieldName != "LineId";
        }

        void WriteStatus()
        {
            if (_result == null)
            {
                StatusText = string.Empty;
                return;
            }
            int missed = _result.Lines.Count(line => !line.Matched);
            string grain = Text(_result.ByProject ? "proje" : "departman");
            StatusText = string.Format(Text("{0} yılı, {1} satır, {2} satır eşleşmedi. Eşleşmeyeni listeden seçin. Yeşil eşleşen, kırmızı eşleşmeyen satırdır. Kayıt {3} kartınadır."),
                Year, _result.Lines.Count, missed, grain);
        }

        void Transfer()
        {
            FCtrl<LiveGridControl>(GridName)?.View?.CommitEditing();
            if (_result == null || _result.Lines.Count == 0)
            {
                Warn(Text("Önce Excel dosyası seçin."));
                return;
            }
            List<PersonnelExcelLine> matched = _result.Lines.Where(line => line.Matched).ToList();
            if (matched.Count == 0)
            {
                Warn(Text("Eşleşen satır yok."));
                return;
            }
            int missed = _result.Lines.Count - matched.Count;
            string question = string.Format(Text("{0} yılı için eşleşen {1} satırın kişi sayısı yazılacak. Eşleşmeyen {2} satır atlanır. Devam edilsin mi?"),
                Year, matched.Count, missed);
            if (!Confirm(question))
                return;
            List<PersonnelBudgetEntryService.Entry> rows = new List<PersonnelBudgetEntryService.Entry>();
            foreach (PersonnelExcelLine line in matched)
            {
                int[] pax = new int[12];
                for (int month = 1; month <= 12; month++)
                    pax[month - 1] = line.Pax[month];
                rows.Add(new PersonnelBudgetEntryService.Entry { LineId = line.LineId, Pax = pax });
            }
            string error = PersonnelBudgetEntryService.Save(Year, rows, _result.ByProject);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı. Personel Bütçe Giriş ekranında Yenile ile görünür."), rows.Count));
        }

        static SolidColorBrush Freeze(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
