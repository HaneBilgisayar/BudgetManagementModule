using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BudgetManagementModule.BoExtensions;
using BudgetManagementModule.Common;
using LiveCore.Desktop.Common;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;
using Sentez.Common.PresentationModels;
using Sentez.Common.Utilities;
using Sentez.Data.BusinessObjects;
using Sentez.Localization;

namespace Sentez.BudgetManagementModule
{
    public partial class BudgetManagementModule
    {
        const string BudgetTabTag = "BudgetManagementModuleTab";

        void RegisterCardHooks()
        {
            BusinessObjectBase.AddCustomExtension("GLAccountBO", typeof(BudgetGroupCardExtension));
            BusinessObjectBase.AddCustomExtension("CostCenterBO", typeof(BudgetGroupCardExtension));
            BusinessObjectBase.AddCustomExtension("BudgetBO", typeof(BudgetItemRulesExtension));

            PMBase.AddCustomViewLoaded("GLAccountPM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_GLAccount", "BudgetGLAccountTabViewW", SLanguage.GetString("Bütçe")));
            PMBase.AddCustomViewLoaded("CostCenterPM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_CostCenter", "BudgetCostCenterTabViewW", SLanguage.GetString("Bütçe")));
            PMBase.AddCustomViewLoaded("CardPM", (sender, e) => AddBudgetTab(sender as PMBase, "Erp_Department", "BudgetDepartmentTabViewW", SLanguage.GetString("Bütçe")));
        }

        static void AddBudgetTab(PMBase pm, string baseTable, string viewName, string header)
        {
            if (pm == null || !(pm.ActiveBO is BusinessObjectBase bo) || bo.BaseTable != baseTable)
                return;

            if (!(pm.FCtrl("GenelTab") is LiveTabControl tabControl))
                return;
            if (tabControl.Items.OfType<LiveTabItem>().Any(i => Equals(i.Tag, BudgetTabTag)))
                return;

            if (pm.GetType().GetProperty("Lists")?.GetValue(pm) is LookupList lists)
                BudgetLookups.Ensure(lists);

            LiveTabItem item = new LiveTabItem { Header = header, Tag = BudgetTabTag };
            var view = pm.container.Resolve<PMDesktop>().LoadXamlRes(viewName);
            if (view?._view is UserControl userControl)
            {
                userControl.DataContext = pm;
                item.Content = userControl;
                tabControl.Items.Add(item);
            }
        }
    }
}
