using System;
using System.Data;
using System.Globalization;
using System.Windows;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir tablosu dökümü: seçilen tablonun kalemi, altında alt hesap ve detay hesap.
    /// </summary>
    public class IncomeBreakdownPM : BudgetPMBase
    {
        const string GridName = "gridIncomeBreakdown";

        DataTable _tables;
        DataTable _lines;

        public DataView TableView => _tables?.DefaultView;
        public DataView LineView => _lines?.DefaultView;

        long _tableId;
        public long TableId
        {
            get { return _tableId; }
            set
            {
                if (_tableId == value)
                    return;
                _tableId = value;
                OnPropertyChanged(nameof(TableId));
                LoadLines();
            }
        }

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public IncomeBreakdownPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3794, "IncomeBreakdownRefreshCommand", Text("Yenile"), p => LoadLines(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Gelir Tablosu");
            FCtrl<LiveGridControl>(GridName)?.Restore_Layout();
            _tables = IncomeBreakdownService.Tables();
            OnPropertyChanged(nameof(TableView));
            if (_tables.Rows.Count > 0)
                TableId = Convert.ToInt64(_tables.Rows[0]["RecId"], CultureInfo.InvariantCulture);
            else
                StatusText = Text("Kayıtlı gelir tablosu yok.");
        }

        void LoadLines()
        {
            if (TableId <= 0)
                return;
            if (!PrepareActuals())
            {
                _lines = new DataTable();
                OnPropertyChanged(nameof(LineView));
                StatusText = Text(ActualSnapshot.EmptyText);
                return;
            }
            _lines = IncomeBreakdownService.Build(TableId);
            OnPropertyChanged(nameof(LineView));
            StatusText = string.Format(Text("{0} satır. Tutar, tablonun başlangıç ve bitiş tarihleri arasındaki fiş bakiyesidir."), _lines.Rows.Count);
            DressGrid(GridName);
        }
    }
}
