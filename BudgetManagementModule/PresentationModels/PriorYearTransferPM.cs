using System.Collections.Generic;
using System.Data;
using System.Windows;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Geçmiş yıl fiili aktarımı. Önce önizleme, sonra tip 20, 21 veya 30.</summary>
    public class PriorYearTransferPM : BudgetPMBase
    {
        DataTable _lines;

        public DataView LineView => _lines?.DefaultView;

        public List<KeyValuePair<int, string>> KindList { get; } = new List<KeyValuePair<int, string>>
        {
            new KeyValuePair<int, string>(PriorActualService.Expense, "Muhasebe gider fiili"),
            new KeyValuePair<int, string>(PriorActualService.Income, "Muhasebe gelir fiili"),
            new KeyValuePair<int, string>(PriorActualService.Sales, "Satış fiili"),
            new KeyValuePair<int, string>(PriorActualService.Forex, "Kur fiili")
        };

        int _kind = PriorActualService.Expense;
        public int Kind
        {
            get { return _kind; }
            set
            {
                if (_kind == value)
                    return;
                _kind = value;
                OnPropertyChanged(nameof(Kind));
                _lines = null;
                OnPropertyChanged(nameof(LineView));
                StatusText = Text("Önizleme henüz alınmadı.");
            }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public PriorYearTransferPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3810, "PriorPreviewCommand", Text("Önizle"), p => Preview(), null);
            CmdList.AddCmd(3811, "PriorWriteCommand", Text("Yaz"), p => Write(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Geçmiş Yıl Fiili Aktarımı");
            StatusText = Text("Önizleme henüz alınmadı.");
            FCtrl<LiveGridControl>("gridPriorActual")?.Restore_Layout();
        }

        void Preview()
        {
            PriorActualBatch batch = PriorActualService.Build(Year, Kind);
            if (batch.Error != null)
            {
                Warn(Text(batch.Error));
                return;
            }
            _lines = batch.Preview;
            OnPropertyChanged(nameof(LineView));
            StatusText = string.Format(Text("{0} satır önizlendi. Yaz, bu yılı arşive kaydeder."), batch.Lines.Count);
        }

        void Write()
        {
            if (!Confirm(Text("Önizlenen kaynak bu yılın fiili arşivine yazılacak. Aynı ayın aynı tipi yenilenir. Devam edilsin mi?")))
                return;
            string error = PriorActualService.Write(Year, Kind);
            if (error != null)
            {
                Warn(Text(error));
                return;
            }
            Info(Text("Fiili arşive yazıldı."));
            Preview();
        }
    }
}
