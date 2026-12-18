using Prism.Ioc;

namespace BudgetManagementModule.Services
{
    /// <summary>Geçmiş yıl fiili karşılaştırması. Seçenekler aylık bütçe-fiili ile aynıdır, kayıt adı ayrıdır.</summary>
    public sealed class PriorYearActualPolicy : MonthlyBudgetActualPolicy
    {
        public PriorYearActualPolicy(IContainerExtension container)
            : base(container)
        {
            Name = "PriorYearActualPolicy";
        }
    }
}
