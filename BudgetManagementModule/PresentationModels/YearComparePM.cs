using System.Collections.Generic;
using System.Data;
using System.Windows;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bu yıl canlı fiş, geçen yıl arşiv. Arşiv yoksa hücre boş kalır.</summary>
    public class YearComparePM : BudgetPMBase
    {
        DataTable _lines;
        public DataView LineView => _lines?.DefaultView;

        public List<KeyValuePair<int, string>> KindList { get; } = new List<KeyValuePair<int, string>>
        {
            new KeyValuePair<int, string>(PriorActualService.Expense, "Muhasebe gider"),
            new KeyValuePair<int, string>(PriorActualService.Income, "Muhasebe gelir"),
            new KeyValuePair<int, string>(PriorActualService.Sales, "Satış"),
            new KeyValuePair<int, string>(PriorActualService.Forex, "Kur")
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
                LoadLines();
            }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public YearComparePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3813, "YearCompareRefreshCommand", Text("Yenile"), p => LoadLines(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Yıl Karşılaştırma");
            FCtrl<LiveGridControl>("gridYearCompare")?.Restore_Layout();
            LoadLines();
        }

        protected override void OnYearChanged()
        {
            LoadLines();
        }

        void LoadLines()
        {
            string error = PriorActualService.Compare(Year, Kind, out DataTable grid);
            _lines = grid;
            OnPropertyChanged(nameof(LineView));
            StatusText = error == null
                ? Text("Bu yıl canlı kayıttan, geçen yıl arşivden okundu. Arşiv yoksa hücre boştur.")
                : Text(error);
            if (error != null)
                Warn(Text(error));
        }
    }
}
