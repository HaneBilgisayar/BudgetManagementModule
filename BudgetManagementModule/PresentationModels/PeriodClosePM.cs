using System;
using System.Collections.Generic;
using System.Data;
using System.Windows;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using DevExpress.Xpf.Editors.Settings;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Fiili kümenin ay kapanışını yazar ve arşivleri başlık ile detay gösterir.</summary>
    public class PeriodClosePM : BudgetPMBase
    {
        public List<int> MonthList { get; } = new List<int>();

        int _month = DateTime.Today.Month;
        public int Month
        {
            get { return _month; }
            set
            {
                if (_month == value)
                    return;
                _month = value;
                OnPropertyChanged(nameof(Month));
            }
        }

        string _note = string.Empty;
        public string Note
        {
            get { return _note; }
            set
            {
                _note = value ?? string.Empty;
                OnPropertyChanged(nameof(Note));
            }
        }

        public DataTable Headers { get; private set; }

        public DataView HeadersView => Headers?.DefaultView;

        public DataTable Items { get; private set; }

        public DataView ItemsView => Items?.DefaultView;

        string _statusText = string.Empty;
        public string StatusText
        {
            get { return _statusText; }
            private set
            {
                _statusText = value;
                OnPropertyChanged(nameof(StatusText));
            }
        }

        long _selectedId;

        public PeriodClosePM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            MonthList.Clear();
            for (int month = 1; month <= 12; month++)
                MonthList.Add(month);
            if (Month < 1 || Month > 12)
                Month = DateTime.Today.Month;
        }

        public override void LoadCommands()
        {
            base.LoadCommands();
            CmdList.AddCmd(4061, "PeriodCloseRunCommand", Text("Dönemi kapat"), p => ClosePeriod(), null);
            CmdList.AddCmd(4062, "PeriodCloseRefreshCommand", Text("Yenile"), p => LoadHeaders(), null);
            CmdList.AddCmd(4063, "PeriodCloseExitCommand", Text("Çıkış"), p => OnCloseCommand(null), null);
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Dönem Kapama");
            LiveGridControl grid = FCtrl<LiveGridControl>("HeaderGrid");
            if (grid != null)
                grid.CurrentItemChanged += (s, args) => ShowSelected();
            Dress("HeaderGrid");
            Dress("DetailGrid");
            LoadHeaders();
        }

        protected override void OnYearChanged()
        {
            LoadHeaders();
        }

        void ClosePeriod()
        {
            string ready = PeriodCloseStore.Ensure();
            if (!string.IsNullOrEmpty(ready))
            {
                Warn(ready);
                return;
            }
            string ask = string.Format(Text("{0} yılı {1}. aya kadar olan fiili satırlar arşivlensin mi? Eski sürüm durur."), Year, Month);
            if (!Confirm(ask))
                return;
            string error = PeriodCloseStore.Close(BudgetDb.CompanyId, Year, Month, BudgetDb.UserId, Environment.MachineName, Note);
            if (!string.IsNullOrEmpty(error))
            {
                Warn(error);
                return;
            }
            Info(Text("Dönem arşivi yazıldı."));
            LoadHeaders();
        }

        void LoadHeaders()
        {
            _selectedId = -1;
            string ready = PeriodCloseStore.Ensure();
            if (!string.IsNullOrEmpty(ready))
            {
                Headers = new DataTable("Erp_BudgetActualClose");
                Items = new DataTable("Erp_BudgetActualCloseItem");
                StatusText = ready;
                OnPropertyChanged(nameof(HeadersView));
                OnPropertyChanged(nameof(ItemsView));
                return;
            }
            try
            {
                Headers = PeriodCloseStore.Headers(BudgetDb.CompanyId, Year);
            }
            catch (Exception ex)
            {
                Headers = new DataTable("Erp_BudgetActualClose");
                Items = new DataTable("Erp_BudgetActualCloseItem");
                StatusText = ex.Message;
                OnPropertyChanged(nameof(HeadersView));
                OnPropertyChanged(nameof(ItemsView));
                return;
            }
            OnPropertyChanged(nameof(HeadersView));
            StatusText = Headers.Rows.Count == 0
                ? Text("Bu yıl için dönem arşivi yok.")
                : string.Format(Text("{0} dönem arşivi."), Headers.Rows.Count);
            ShowSelected();
        }

        void ShowSelected()
        {
            DataRow row = CurrentGridRow("HeaderGrid");
            if ((row == null || row.RowState == DataRowState.Detached || row.RowState == DataRowState.Deleted)
                && Headers != null && Headers.Rows.Count > 0)
                row = Headers.Rows[0];
            long id = row == null || !row.Table.Columns.Contains("RecId") ? 0L : Convert.ToInt64(row["RecId"]);
            if (id == _selectedId && Items != null)
                return;
            _selectedId = id;
            if (id <= 0)
            {
                Items = new DataTable("Erp_BudgetActualCloseItem");
                OnPropertyChanged(nameof(ItemsView));
                return;
            }
            Items = PeriodCloseStore.Items(id);
            OnPropertyChanged(nameof(ItemsView));
            StatusText = string.Format(Text("{0} arşiv, seçilen arşivde {1} satır."), Headers.Rows.Count, Items.Rows.Count);
            RefreshGrid("DetailGrid");
        }

        void Dress(string name)
        {
            LiveGridControl grid = FCtrl<LiveGridControl>(name);
            if (grid == null)
                return;
            foreach (GridColumn column in grid.Columns)
            {
                string format = NumberFormat(column.FieldName);
                if (format == null)
                    continue;
                column.EditSettings = new TextEditSettings
                {
                    DisplayFormat = format,
                    HorizontalContentAlignment = EditSettingsHorizontalAlignment.Right
                };
            }
        }

        static string NumberFormat(string field)
        {
            if (field == "Quantity")
                return "n3";
            if (field == "Amount" || field == "Debit" || field == "Credit")
                return "n2";
            if (field == "ForexRate")
                return "n4";
            if (field == "ArchiveTime")
                return "dd.MM.yyyy HH:mm";
            if (field == "StartDate")
                return "dd.MM.yyyy";
            return null;
        }
    }
}
