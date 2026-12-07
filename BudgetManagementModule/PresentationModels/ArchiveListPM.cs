using System.Collections.Generic;
using System.Data;
using System.Windows;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Satış, muhasebe gider, muhasebe gelir ve kur fiilinin salt okunur listesi.</summary>
    public class ArchiveListPM : BudgetPMBase
    {
        DataTable _lines;
        public DataView LineView => _lines?.DefaultView;

        public List<KeyValuePair<int, string>> KindList { get; } = new List<KeyValuePair<int, string>>
        {
            new KeyValuePair<int, string>(PriorActualService.Sales, "Satış fiili"),
            new KeyValuePair<int, string>(PriorActualService.Expense, "Muhasebe gider fiili"),
            new KeyValuePair<int, string>(PriorActualService.Income, "Muhasebe gelir fiili"),
            new KeyValuePair<int, string>(PriorActualService.Forex, "Kur fiili")
        };

        int _kind;
        public int Kind
        {
            get { return _kind; }
            set
            {
                if (_kind == value)
                    return;
                _kind = value;
                OnPropertyChanged(nameof(Kind));
                LoadLines();
            }
        }

        public ArchiveListPM(IContainerExtension container)
            : this(container, PriorActualService.Sales)
        {
        }

        protected ArchiveListPM(IContainerExtension container, int kind)
            : base(container)
        {
            _kind = kind;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3812, "ArchiveRefreshCommand", Text("Yenile"), p => LoadLines(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Arşiv Fiili");
            FCtrl<LiveGridControl>("gridArchive")?.Restore_Layout();
            LoadLines();
        }

        protected override void OnYearChanged()
        {
            LoadLines();
        }

        void LoadLines()
        {
            _lines = PriorActualService.Archive(Year, Kind);
            OnPropertyChanged(nameof(LineView));
            DressGrid("gridArchive");
        }
    }
}
