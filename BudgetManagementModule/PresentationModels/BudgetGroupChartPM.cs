using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Bütçe grup grafiği. Grafikler menüsünde Kar / Zarar altındaki sayfadır.</summary>
    public class BudgetGroupChartPM : WashKgChartPM
    {
        public BudgetGroupChartPM(IContainerExtension container)
            : base(container, false, true)
        {
        }
    }
}
