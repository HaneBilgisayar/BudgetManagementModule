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
    /// Gider Bütçe Excel Aktarımı: dosya seçimi, önizleme, "Aktar" (seçilen projeyi silip yaz) ve "Satır ekle" (güncelle/ekle).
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
            PmTitle = Text("Gider Bütçe Excel Aktarımı");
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

            BuildPreview();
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
            DressGrid(GridName);

            int broken = _result.Lines.Count(l => !l.Matched);
            StatusText = string.Format(Text("{0} yılı, {1} satır, {2} satır eşleşmedi, {3} satır hesap kodu boş olduğu için atlandı."),
                _result.Year, _result.Lines.Count, broken, _result.SkippedRows);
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

            List<int> projects = lines.Select(l => l.ProjectId).Where(id => id > 0).Distinct().ToList();
            string scope = string.Join(", ", lines.Select(l => l.ProjectCode).Distinct(StringComparer.OrdinalIgnoreCase));
            string question = replace
                ? string.Format(Text("{0} yılı için {1} projelerinin gider bütçe satırları silinip Excel'deki {2} satır yazılacak. Devam edilsin mi?"), _result.Year, scope, lines.Count)
                : string.Format(Text("{0} yılı için Excel'deki {1} satır güncellenecek veya eklenecek. Devam edilsin mi?"), _result.Year, lines.Count);
            if (!Confirm(question))
                return;

            string error = ExpenseExcelImportService.Write(_result, lines, replace ? projects : null);
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), lines.Count));
        }
    }
}
