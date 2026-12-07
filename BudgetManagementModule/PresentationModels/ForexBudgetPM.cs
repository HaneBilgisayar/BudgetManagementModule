using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Döviz kuru bütçesi (tip 10): bütçede kullanılan döviz kartları için aylık kur ve fiili ortalama kur.
    /// </summary>
    public class ForexBudgetPM : BudgetPMBase
    {
        const string RateGrid = "gridForexBudget";
        const string ActualGrid = "gridForexActual";

        DataTable _rates;
        bool _loading;

        public DataView RateView => _rates?.DefaultView;

        string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { _statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public ForexBudgetPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(3731, "ForexRefreshCommand", Text("Yenile"), p => LoadRates(), null);
            CmdList.AddCmd(3732, "ForexSaveCommand", Text("Kaydet"), p => SaveRates(), null);
            CmdList.AddCmd(3733, "ForexSeedCommand", Text("Başlangıç Kurlarını Doldur"), p => SeedRates(), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Döviz Kuru Bütçesi");
            FCtrl<LiveGridControl>(RateGrid)?.Restore_Layout();
            FCtrl<LiveGridControl>(ActualGrid)?.Restore_Layout();
            LoadRates();
        }

        protected override void OnYearChanged()
        {
            LoadRates();
        }

        void LoadRates()
        {
            _loading = true;
            try
            {
                DataTable table = new DataTable("ForexBudget");
                table.Columns.Add("ForexId", typeof(int));
                table.Columns.Add("ForexName", typeof(string));
                table.Columns.Add("BudgetInUse", typeof(bool));
                for (int m = 1; m <= 12; m++)
                    table.Columns.Add(BudgetManagementConsts.MonthColumn(m), typeof(decimal));
                table.Columns.Add("Average", typeof(decimal));
                for (int m = 1; m <= 12; m++)
                    table.Columns.Add(BudgetManagementConsts.ActualColumn(m), typeof(decimal));
                table.Columns.Add("ActualAverage", typeof(decimal));

                Dictionary<int, decimal[]> budget = ForexBudgetService.Read(Year);
                Dictionary<int, decimal[]> actual = ActualSnapshot.Ensure(BudgetDb.CompanyId, Year)
                    ? BudgetActualService.ForexAverages(Year)
                    : new Dictionary<int, decimal[]>();
                foreach (DataRow forex in BudgetLookupData.Forexes(false).Rows)
                {
                    int forexId = ToInt(forex["RecId"]);
                    DataRow row = table.NewRow();
                    row["ForexId"] = forexId;
                    row["ForexName"] = BudgetDb.Str(forex["Display"]);
                    row["BudgetInUse"] = ToInt(forex["BudgetInUse"]) == 1;
                    budget.TryGetValue(forexId, out decimal[] rates);
                    actual.TryGetValue(forexId, out decimal[] averages);
                    for (int m = 1; m <= 12; m++)
                    {
                        row[BudgetManagementConsts.MonthColumn(m)] = rates != null ? rates[m] : 0m;
                        row[BudgetManagementConsts.ActualColumn(m)] = averages != null ? averages[m] : 0m;
                    }
                    row["Average"] = NonZeroAverage(row, BudgetManagementConsts.MonthColumn);
                    row["ActualAverage"] = NonZeroAverage(row, BudgetManagementConsts.ActualColumn);
                    table.Rows.Add(row);
                }
                table.AcceptChanges();
                table.ColumnChanged += Rates_ColumnChanged;

                _rates = table;
                _rates.DefaultView.Sort = "BudgetInUse DESC, ForexName";
                OnPropertyChanged(nameof(RateView));
                RefreshGrid(RateGrid);
                RefreshGrid(ActualGrid);
                StatusText = Text("Fiili ortalama, bütçede kullanılan dövizlerin o aydaki tüm kur kayıtlarından hesaplanır.");
            }
            finally
            {
                _loading = false;
            }
        }

        static decimal NonZeroAverage(DataRow row, Func<int, string> column)
        {
            List<decimal> values = Enumerable.Range(1, 12).Select(m => BudgetDb.Dec(row[column(m)])).Where(v => v != 0m).ToList();
            return values.Count == 0 ? 0m : decimal.Round(values.Average(), ForexBudgetService.RateDecimals, MidpointRounding.AwayFromZero);
        }

        void Rates_ColumnChanged(object sender, DataColumnChangeEventArgs e)
        {
            if (_loading)
                return;

            if (e.Column.ColumnName == "BudgetInUse")
            {
                bool inUse = !e.Row.IsNull("BudgetInUse") && (bool)e.Row["BudgetInUse"];
                string error = ForexBudgetService.SetBudgetInUse(ToInt(e.Row["ForexId"]), inUse);
                if (error != null)
                    Warn(error);
                return;
            }

            if (!e.Column.ColumnName.StartsWith("M", StringComparison.Ordinal) || e.Column.ColumnName.Length != 3)
                return;
            if (e.Row.IsNull(e.Column) || ToDec(e.Row[e.Column]) < 0m)
            {
                e.Row[e.Column] = 0m;
                return;
            }
            _loading = true;
            try
            {
                e.Row["Average"] = NonZeroAverage(e.Row, BudgetManagementConsts.MonthColumn);
            }
            finally
            {
                _loading = false;
            }
        }

        Dictionary<int, decimal[]> ChangedRates()
        {
            Dictionary<int, decimal[]> changed = new Dictionary<int, decimal[]>();
            foreach (DataRow row in LiveRows(_rates).Where(r => r.RowState == DataRowState.Modified && RatesChanged(r)))
            {
                decimal[] months = new decimal[13];
                for (int m = 1; m <= 12; m++)
                    months[m] = ToDec(row[BudgetManagementConsts.MonthColumn(m)]);
                changed[ToInt(row["ForexId"])] = months;
            }
            return changed;
        }

        static bool RatesChanged(DataRow row)
        {
            for (int m = 1; m <= 12; m++)
            {
                string column = BudgetManagementConsts.MonthColumn(m);
                if (BudgetDb.Dec(row[column, DataRowVersion.Original]) != BudgetDb.Dec(row[column, DataRowVersion.Current]))
                    return true;
            }
            return false;
        }

        void SaveRates()
        {
            if (_rates == null)
                return;
            FCtrl<LiveGridControl>(RateGrid)?.View?.CommitEditing();

            Dictionary<int, decimal[]> changed = ChangedRates();
            if (changed.Count == 0)
            {
                Info(Text("Kaydedilecek satır yok"));
                return;
            }

            string error = ForexBudgetService.Save(Year, changed, Text("Döviz Kuru Bütçesi"));
            if (error != null)
            {
                Warn(error);
                return;
            }
            Info(string.Format(Text("{0} kayıt yazıldı"), changed.Count));
            LoadRates();
        }

        void SeedRates()
        {
            if (_rates == null)
                return;
            if (Year != BudgetManagementConsts.EurSeedYear)
            {
                Warn(string.Format(Text("Başlangıç kurları yalnız {0} yılı için tanımlı."), BudgetManagementConsts.EurSeedYear));
                return;
            }

            DataRow eur = LiveRows(_rates).FirstOrDefault(r => BudgetDb.Str(r["ForexName"]).StartsWith("EUR", StringComparison.OrdinalIgnoreCase));
            if (eur == null)
            {
                Warn(Text("EUR döviz kartı bulunamadı."));
                return;
            }

            int filled = 0;
            for (int m = 1; m <= 12; m++)
            {
                string column = BudgetManagementConsts.MonthColumn(m);
                if (ToDec(eur[column]) != 0m)
                    continue;
                eur[column] = BudgetManagementConsts.EurSeedRates2026[m - 1];
                filled++;
            }
            if (!eur.IsNull("BudgetInUse") && !(bool)eur["BudgetInUse"])
                eur["BudgetInUse"] = true;

            Info(filled == 0
                ? Text("Tüm aylarda kur zaten girilmiş; değişiklik yapılmadı.")
                : string.Format(Text("EUR için {0} aya başlangıç kuru yazıldı. Kalıcı olması için Kaydet'e basın."), filled));
        }
    }
}
