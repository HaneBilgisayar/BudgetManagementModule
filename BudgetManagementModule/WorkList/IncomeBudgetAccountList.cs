using BudgetManagementModule.Common;
using Prism.Ioc;

namespace BudgetManagementModule.WorkList
{
    /// <summary>6 ile başlayan, bütçe grubu atanmış gelir hesap kartları.</summary>
    public class IncomeBudgetAccountList : BudgetAccountCardList
    {
        public const string ListName = "IncomeBudgetAccountList";

        public IncomeBudgetAccountList(IContainerExtension container)
            : base(container, ListName, "Muhasebe Gelir Bütçesi Hesap Kartları")
        {
        }

        protected override string AccountWhere
        {
            get
            {
                string prefix = BudgetSettings.IncomeAccountPrefix;
                if (string.IsNullOrEmpty(prefix))
                    prefix = "6";
                prefix = prefix.Replace("'", "''");
                return " AND a.AccountCode LIKE N'" + prefix + "%'";
            }
        }
    }
}
