using System.Data;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Fiili giriş: yıl ve gider/gelir seçilir, aylık tutarlar tip 20 bütçe satırına yazılır.
    /// </summary>
    public class ActualEntryPM : BudgetPMBase
    {
        const string GridName = "gridActualEntry";

        DataTable _lines;
        bool _loading;

        public DataView LineView => _lines?.DefaultView;

        public bool IncomeSide
        {
            get { return _incomeSide; }
            set
            {
                if (_incomeSide == value)
                    return;
                _incomeSide = value;
                OnPropertyChanged(nameof(IncomeSide));
                OnPropertyChanged(nameof(ExpenseSide));
                if (!_loading)
                    LoadLines();
            }
        }
        bool _incomeSide;

        public bool ExpenseSide
        {
            get { return !_incomeSide; }
            set { IncomeSide = !value; }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public ActualEntryPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3791, "ActualRefreshCommand", Text("Yenile"), p => LoadLines(), null);
            CmdList.AddCmd(3792, "ActualSaveCommand", Text("Kaydet"), p => SaveLines(), null);
            CmdList.AddCmd(3793, "ActualFillCommand", Text("Fişten doldur"), p => FillFromReceipts(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Fiili Girişi");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            LoadLines();
        }

        protected override void OnYearChanged()
        {
            LoadLines();
        }

        void LoadLines()
        {
            _loading = true;
            try
            {
                _lines = ActualEntryService.Load(Year, IncomeSide);
                OnPropertyChanged(nameof(LineView));
                StatusText = string.Format(Text("{0} satır. Tutarlar fiili kaydından gelir."), _lines.Rows.Count);
            }
            finally
            {
                _loading = false;
            }
        }

        void SaveLines()
        {
            string error = ActualEntryService.Save(Year, _lines, IncomeSide);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                return;
            }
            Info(Text("Fiili tutarlar kaydedildi."));
            LoadLines();
        }

        void FillFromReceipts()
        {
            if (!PrepareActuals())
                return;
            if (!Confirm(Text("Seçilen yıl ve taraf için onaylı fiş toplamları fiili satırlarına yazılacak. Aynı satırdaki tutar güncellenir. Devam edilsin mi?")))
                return;
            string error = ActualEntryService.FillFromReceipts(Year, IncomeSide);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                return;
            }
            Info(Text("Fiş toplamları fiili satırlarına yazıldı. Gerekirse düzeltip kaydedin."));
            LoadLines();
        }
    }
}
