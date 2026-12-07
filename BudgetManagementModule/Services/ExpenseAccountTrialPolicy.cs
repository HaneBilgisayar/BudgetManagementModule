using Prism.Ioc;

namespace BudgetManagementModule.Services
{
    /// <summary>Gider Hesaplar Mizan. Seçenekler gelir hesap mizan ile aynıdır.</summary>
    public class ExpenseAccountTrialPolicy : IncomeAccountTrialPolicy
    {
        public ExpenseAccountTrialPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "ExpenseAccountTrialPolicy";
        }
    }
}
