using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Data.Tools;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Bütçe modülü genel ekranlarının ortak tabanı: yıl seçimi, açılır listeler ve mesajlar.
    /// </summary>
    public abstract class BudgetPMBase : PMDesktop
    {
        public LookupList Lists { get; set; }

        public List<int> YearList { get; } = new List<int>();

        int _year = BudgetSettings.WorkingYear;
        public int Year
        {
            get { return _year; }
            set
            {
                if (_year == value)
                    return;
                _year = value;
                OnPropertyChanged(nameof(Year));
                OnYearChanged();
            }
        }

        protected BudgetPMBase(IContainerExtension container)
            : base(container)
        {
        }

        public bool CanUpdateArchive => BudgetRights.CanUpdateArchive;

        public bool CanUpdateActual => BudgetRights.CanUpdateActual;

        public override void _view_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            OnPropertyChanged(nameof(CanUpdateArchive));
            OnPropertyChanged(nameof(CanUpdateActual));
            BudgetOptionChrome.ApplyLater(sender);
        }

        public override void Init()
        {
            base.Init();
            Lists = ActiveSession.LookupList.GetChild(UtilityFunctions.GetConnection(ActiveSession.dbInfo.DBProvider, ActiveSession.dbInfo.ConnectionString));
            BudgetLookups.Ensure(Lists);

            YearList.Clear();
            for (int y = BudgetSettings.YearHigh(1); y >= BudgetSettings.YearLow(DateTime.Today.Year - 5); y--)
                YearList.Add(y);
            Year = BudgetSettings.WorkingYear;
        }

        protected virtual void OnYearChanged()
        {
        }

        /// <summary>Fiili ekranı açılmadan küme var mı bakar. Hayırda hesaplama yapılmaz.</summary>
        protected bool PrepareActuals()
        {
            ActualSnapshot.ResetAsk();
            return ActualSnapshot.Ensure(BudgetDb.CompanyId, Year);
        }

        protected static string ReadFailure(Exception ex)
        {
            return Text("Veri okunamadı.") + " " + ex.Message;
        }

        protected void Warn(string message)
        {
            SysMng.ActWndMng.ShowMsg(message, ConstantStr.Warning);
        }

        protected void Info(string message)
        {
            SysMng.ActWndMng.ShowMsg(message, ConstantStr.Information);
        }

        protected bool Confirm(string message)
        {
            return SysMng.ActWndMng.ShowMsgYesNo(message, ConstantStr.Warning) == MessageBoxResult.Yes;
        }

        protected void RefreshGrid(string gridName)
        {
            FCtrl<LiveGridControl>(gridName)?.RefreshData();
        }

        /// <summary>Sayı biçimi, satır tonu ve kolon başlığı. Veri bağlandıktan sonra çağrılır.</summary>
        protected void DressGrid(string gridName)
        {
            BudgetScreenGrid.Apply(FCtrl<LiveGridControl>(gridName));
        }

        protected DataRow CurrentGridRow(string gridName)
        {
            return (FCtrl<LiveGridControl>(gridName)?.CurrentItem as DataRowView)?.Row;
        }

        protected static List<DataRow> LiveRows(DataTable table)
        {
            if (table == null)
                return new List<DataRow>();
            return table.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted && r.RowState != DataRowState.Detached).ToList();
        }

        protected static int ToInt(object value)
        {
            return BudgetDb.Int(value);
        }

        protected static decimal ToDec(object value)
        {
            return BudgetDb.Dec(value);
        }

        protected static string Text(string key)
        {
            return SLanguage.GetString(key);
        }
    }
}
