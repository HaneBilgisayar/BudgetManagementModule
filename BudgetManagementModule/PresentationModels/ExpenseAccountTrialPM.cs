using Prism.Ioc;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Gider Hesaplar Mizan. Ekran gelir hesap mizanın aynısıdır. Satır 7 ile başlayan hesaptır.</summary>
    public sealed class ExpenseAccountTrialPM : IncomeAccountTrialPM
    {
        public ExpenseAccountTrialPM(IContainerExtension container)
            : base(container)
        {
        }

        protected override IncomeAccountTrialEngine.Scope ReportScope => IncomeAccountTrialEngine.Scope.Expense;

        protected override IncomeAccountTrialPolicy CreatePolicy()
        {
            return new ExpenseAccountTrialPolicy(_container);
        }
    }
}
