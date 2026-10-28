using Prism.Ioc;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;

namespace BudgetManagementModule.PresentationModels
{
    public class TahminiButcePM : BudgetReportRunPM
    {
        public TahminiButcePM(IContainerExtension container) : base(container, TahminiButceService.Code) { }

        protected override bool IncludeActual => true;

        public override void Init()
        {
            base.Init();
            PmTitle = Text("Bütçe Raporu");
            string warn = TahminiButceService.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(warn))
                StatusText = warn;
        }
    }

    public class TahminiButceKapakPM : BudgetReportRunPM
    {
        public TahminiButceKapakPM(IContainerExtension container) : base(container, TahminiButceService.CoverCode) { }

        public override void Init()
        {
            base.Init();
            PmTitle = Text("Bütçe Kapak");
            string warn = TahminiButceService.Ensure(BudgetDb.CompanyId, BudgetDb.UserId);
            if (!string.IsNullOrEmpty(warn))
                StatusText = warn;
        }
    }
}
