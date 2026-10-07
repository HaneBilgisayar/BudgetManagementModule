using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.ModuleBase;
using Sentez.Common.Security;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Query;

namespace BudgetManagementModule.Models
{
    [BusinessObjectExplanation("Muhasebe Gelir Bütçesi Manuel Satırları")]
    [SecurityModuleId((short)Modules.ExternalModule37)]
    [SecurityItemId((short)BudgetManagementModuleSecurityItems.IncomeBudget)]
    public class IncomeBudgetBO : BusinessObjectBase
    {
        public const string TableName = "Erp_IncomeBudget";

        public IncomeBudgetBO(IContainerExtension container)
            : base(container, 0, "LineCode", string.Empty, new[] { TableName })
        {
            KeyFields.Add(new WhereField(TableName, "CompanyId", _companyId, WhereCondition.Equal));
            KeyFields.Add(WhereField.GetIsDeletedRule(TableName));

            ValueFiller.AddRule(TableName, "IsDeleted", 0);

            Lookups.AddLookUp(TableName, "AccountId", true, "Erp_GLAccount", "AccountCode", "AccountCode", "AccountName", "AccountName");

            SecurityChecker.LogicalModuleID = (short)Modules.ExternalModule37;
        }
    }
}
