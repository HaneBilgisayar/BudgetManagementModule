using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir ve gider hesap kartları: bütçe grup kodu ve etiket kodu satırda açılır listeden değişir.
    /// Kolon süzgeci kimlik yerine kod ve ad kolonlarını listeler. İki ekran da bu sınıfı kullanır.
    /// </summary>

    public class ExpenseAccountListPM : BudgetAccountListPM
    {
        public ExpenseAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Muhasebe Gider Bütçesi Hesap Kartları");
        protected override string AccountFilter => BudgetActualService.ExpenseAccountFilter;
    }

    public class IncomeAccountListPM : BudgetAccountListPM
    {
        public IncomeAccountListPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override string ScreenTitle => Text("Muhasebe Gelir Bütçesi Hesap Kartları");
        protected override string AccountFilter => BudgetActualService.IncomeAccountFilter;
        protected override bool HighlightCodeMismatch => true;
    }
}
