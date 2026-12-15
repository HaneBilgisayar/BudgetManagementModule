using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Muhasebe Gider Bütçe Excel Transfer: dosya seçimi, yıl listesi, önizleme, "Aktar" ve "Satır ekle".
    /// Kayıt yılı listedeki yıldır. Dosya yılı farklıysa o yılın satırları durur, seçilen yıl için yeni başlık ve detay açılır.
    /// </summary>
    public class ExpenseExcelImportPM : BudgetPMBase
    {
        const string GridName = "gridExpenseImport";
        const string AllProjects = "*";

        ExpenseExcelResult _result;
        DataTable _preview;

        public DataView PreviewView => _preview?.DefaultView;

        public List<KeyValuePair<string, string>> ProjectChoices { get; private set; } = new List<KeyValuePair<string, string>>();

        string _selectedProject = AllProjects;
        public string SelectedProject
        {
            get { return _selectedProject; }
            set
            {
                _selectedProject = value ?? AllProjects;
                OnPropertyChanged(nameof(SelectedProject));
                ApplyFilter();
            }
        }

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

        public ExpenseExcelImportPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3761, "ExpenseImportSelectFileCommand", Text("Dosya Seç"), p => SelectFile(), null);
            CmdList.AddCmd(3762, "ExpenseImportTransferCommand", Text("Aktar"), p => Write(true), null);
            CmdList.AddCmd(3763, "ExpenseImportAddRowsCommand", Text("Satır ekle"), p => Write(false), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Muhasebe Gider Bütçe Excel Transfer");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
        }

        void SelectFile()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm", CheckFileExists = true };
            if (dialog.ShowDialog() != true)
                return;
            FilePath = dialog.FileName;

            _result = ExpenseExcelImportService.Read(FilePath);
            if (_result.Error != null)
            {
                Warn(_result.Error);
                _result = null;
                _preview = null;
                OnPropertyChanged(nameof(PreviewView));
                StatusText = string.Empty;
                return;
            }

            if (_result.Year >= 2000)
            {
                KeepYear(_result.Year);
                Year = _result.Year;
            }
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
            if (_result != null && _preview != null)
                WriteStatus();
        }

        void BuildPreview()
        {
            DataTable table = new DataTable("ExpenseImport");
            table.Columns.Add("Row", typeof(int));
            table.Columns.Add("ProjectCode", typeof(string));
            table.Columns.Add("CostCenterCode", typeof(string));
            table.Columns.Add("ExcelAccount", typeof(string));
            table.Columns.Add("AccountCode", typeof(string));
            table.Columns.Add("Name", typeof(string));
            for (int m = 1; m <= 12; m++)
                table.Columns.Add(BudgetManagementConsts.MonthColumn(m), typeof(decimal));
            table.Columns.Add("Total", typeof(decimal));
            table.Columns.Add("Status", typeof(string));

            foreach (ExpenseExcelLine line in _result.Lines)
            {
                DataRow row = table.NewRow();
                row["Row"] = line.Row;
                row["ProjectCode"] = line.ProjectCode;
                row["CostCenterCode"] = line.CostCenterCode;
                row["ExcelAccount"] = line.ExcelAccount;
                row["AccountCode"] = line.AccountCode;
                row["Name"] = string.IsNullOrEmpty(line.Name) ? line.AccountName : line.Name;
                for (int m = 1; m <= 12; m++)
                    row[BudgetManagementConsts.MonthColumn(m)] = line.Months[m];
                row["Total"] = BudgetActualService.Sum(line.Months);
                row["Status"] = line.Status;
                table.Rows.Add(row);
            }
            table.AcceptChanges();
            _preview = table;

            List<KeyValuePair<string, string>> choices = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(AllProjects, Text("(Dosyadaki tüm projeler)"))
            };
            foreach (string code in _result.Lines.Select(l => l.ProjectCode).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase))
                choices.Add(new KeyValuePair<string, string>(code, code));
            ProjectChoices = choices;
            OnPropertyChanged(nameof(ProjectChoices));
            SelectedProject = AllProjects;

            OnPropertyChanged(nameof(PreviewView));
            RefreshGrid(GridName);
            BudgetScreenGrid.Apply(FCtrl<LiveGridControl>(GridName), false);
            WriteStatus();
        }

        void WriteStatus()
        {
            if (_result == null)
            {
                StatusText = string.Empty;
                return;
            }
            int broken = _result.Lines.Count(l => !l.Matched);
            string lead = _result.Year >= 2000 && Year != _result.Year
                ? string.Format(Text("{0} yılına yazılacak. Dosya yılı {1}"), Year, _result.Year)
                : string.Format(Text("{0} yılı"), Year);
            StatusText = string.Format(Text("{0}, {1} satır, {2} satır eşleşmedi, {3} satır hesap kodu boş olduğu için atlandı."),
                lead, _result.Lines.Count, broken, _result.SkippedRows);
        }

        void ApplyFilter()
        {
            if (_preview == null)
                return;
            _preview.DefaultView.RowFilter = SelectedProject == AllProjects ? string.Empty : "ProjectCode = '" + SelectedProject.Replace("'", "''") + "'";
        }

        List<ExpenseExcelLine> SelectedLines()
        {
            if (_result == null)
                return new List<ExpenseExcelLine>();
            return SelectedProject == AllProjects
                ? _result.Lines.ToList()
                : _result.Lines.Where(l => string.Equals(l.ProjectCode, SelectedProject, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        void Write(bool replace)
        {
            List<ExpenseExcelLine> lines = SelectedLines();
            if (lines.Count == 0)
            {
                Warn(Text("Önce Excel dosyası seçin."));
                return;
            }

            string question = replace
                ? string.Format(Text("{0} yılı için Excel'deki {1} hesap satırı yazılacak. Bu yılda aynı satır varsa silinip yeniden yazılır, yoksa yeni bütçe başlığı ve detayı açılır. Diğer yılların satırları durur. Devam edilsin mi?"), Year, lines.Count)
                : string.Format(Text("{0} yılı için Excel'deki {1} satır güncellenecek veya eklenecek. Diğer yılların satırları durur. Devam edilsin mi?"), Year, lines.Count);
            if (!Confirm(question))
                return;

            string error = ExpenseExcelImportService.Write(_result, lines, Year, replace);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), lines.Count));
        }
    }
}
