using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.WorkList
{
    /// <summary>7'li gider öneklerine uyan, bütçe grubu atanmış hesap kartları.</summary>
    public class ExpenseBudgetAccountList : BudgetAccountCardList
    {
        public const string ListName = "ExpenseBudgetAccountList";

        public ExpenseBudgetAccountList(IContainerExtension container)
            : base(container, ListName, "Muhasebe Gider Bütçesi Hesap Kartları")
        {
        }

        protected override string AccountWhere => BudgetActualService.ExpenseAccountFilter;
    }
}
