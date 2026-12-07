using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Microsoft.Win32;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public class TonnageExcelMatchPM : BudgetPMBase
    {
        const string GridName = "gridTonnageExcel";
        IReadOnlyList<TonnageExcelSheet> _sheets = new List<TonnageExcelSheet>();

        public List<string> SheetNames { get; } = new List<string>();

        string _selectedSheet;
        public string SelectedSheet
        {
            get { return _selectedSheet; }
            set
            {
                _selectedSheet = value;
                OnPropertyChanged(nameof(SelectedSheet));
                ShowSheet();
            }
        }

        public DataView SheetView { get; private set; }

        string _caption = "Excel dosyası seçin. Sayfalar satır ve sütun olarak açılır. Veritabanına yazılmaz.";
        public string Caption
        {
            get { return _caption; }
            set { _caption = value; OnPropertyChanged(nameof(Caption)); }
        }

        public TonnageExcelMatchPM(IContainerExtension container) : base(container) { }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3951, "TonnageExcelPickCommand", Text("Dosya seç"), p => Pick(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Tonaj Excel Eşleştirme");
        }

        void Pick()
        {
            OpenFileDialog dlg = new OpenFileDialog
            {
                Filter = "Excel|*.xlsx",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() != true)
                return;
            _sheets = TonnageExcelGridReader.Read(dlg.FileName);
            SheetNames.Clear();
            foreach (TonnageExcelSheet sheet in _sheets)
                SheetNames.Add(sheet.Name);
            OnPropertyChanged(nameof(SheetNames));
            SelectedSheet = SheetNames.Count == 0 ? null : SheetNames[0];
            Caption = Path.GetFileName(dlg.FileName) + " — " + _sheets.Count.ToString(CultureInfo.InvariantCulture) + " " + Text("sayfa");
        }

        void ShowSheet()
        {
            TonnageExcelSheet sheet = null;
            foreach (TonnageExcelSheet item in _sheets)
            {
                if (item.Name == _selectedSheet)
                {
                    sheet = item;
                    break;
                }
            }
            if (sheet == null)
            {
                SheetView = null;
                OnPropertyChanged(nameof(SheetView));
                Caption = Text("Dosya seçilmedi.");
                return;
            }
            SheetView = sheet.Table.DefaultView;
            OnPropertyChanged(nameof(SheetView));
            string text = sheet.Name + " — " + sheet.ShownRows.ToString(CultureInfo.InvariantCulture) + " " + Text("satır")
                + " — " + sheet.ShownColumns.ToString(CultureInfo.InvariantCulture) + " " + Text("sütun");
            if (sheet.Truncated)
                text += " — " + Text("kesildi") + " " + sheet.SourceRows + " x " + sheet.SourceColumns
                    + ", " + Text("ilk") + " " + TonnageExcelGridReader.MaxRows + " / " + TonnageExcelGridReader.MaxColumns;
            else if (sheet.ShownRows == 0)
                text += " — " + Text("bu sayfada dolu hücre yok");
            Caption = text;
            FCtrl<LiveGridControl>(GridName)?.RefreshData();
        }
    }
}
