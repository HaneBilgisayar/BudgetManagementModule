using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Kapak kar / zarar, amortisman hariç kar ve E Bitda. Kolon düzeni Yıkama Kg grafiği ile aynıdır.</summary>
    public class ProfitChartPM : WashKgChartPM
    {
        public ProfitChartPM(IContainerExtension container)
            : base(container, true)
        {
        }
    }
}
