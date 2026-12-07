using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using BudgetManagementModule.Services;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.Report;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Rapor ekranı: seçenek bağlanır, yıl değişince fiş okunur, diğer kutu ekranı yeniden çizer.
    /// </summary>
    public abstract class BudgetReportScreenPMBase : BudgetPMBase
    {
        protected bool OptionGuard;
        BudgetOptionPolicy _policy;

        public ReportBase ActivePolicy => _policy;

        protected BudgetOptionPolicy Policy => _policy;

        protected BudgetReportScreenPMBase(IContainerExtension container)
            : base(container)
        {
        }

        protected abstract BudgetOptionPolicy CreatePolicy();

        protected abstract string YearOptionName { get; }

        protected abstract void LoadReport();

        protected abstract void PresentReport();

        protected virtual void RefreshBanner()
        {
        }

        /// <summary>İlk yüklemeden sonra. Ay kutularını işaretlemek bu adımdadır.</summary>
        protected virtual void AfterViewLoaded()
        {
        }

        protected void EnsurePolicy()
        {
            if (_policy != null)
                return;
            _policy = CreatePolicy();
            _policy.LoadOptions();
            HashSet<RepOps> hooked = new HashSet<RepOps>();
            _policy.VisitAllOptions(ops =>
            {
                if (ops == null || !hooked.Add(ops))
                    return;
                ops.PropertyChanged += OnReportOption;
            });
            OnPropertyChanged(nameof(ActivePolicy));
        }

        void OnReportOption(object sender, PropertyChangedEventArgs e)
        {
            if (OptionGuard || ActiveViewControl == null)
                return;
            if (e.PropertyName != "selectedItem" && e.PropertyName != "IsChecked" && e.PropertyName != "selindex")
                return;
            RepOps ops = sender as RepOps;
            if (ops != null && string.Equals(ops.Name, YearOptionName, StringComparison.OrdinalIgnoreCase))
            {
                int year = _policy.ReadInt(YearOptionName, Year);
                if (year >= 2000 && year != Year)
                    Year = year;
                return;
            }
            PresentReport();
        }

        protected void ShowOptions()
        {
            LiveLayoutPanel options = FCtrl("WorkListOptionsPanel") as LiveLayoutPanel;
            if (options == null)
                return;
            options.Visibility = Visibility.Visible;
            if (_policy != null)
                _policy.OptionsPanelExpanded = true;
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            ShowOptions();
            LoadReport();
            AfterViewLoaded();
        }

        protected override void OnYearChanged()
        {
            RefreshBanner();
            if (ActiveViewControl != null)
                LoadReport();
        }
    }
}
