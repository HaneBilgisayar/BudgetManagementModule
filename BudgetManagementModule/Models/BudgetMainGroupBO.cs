using BudgetManagementModule.BoExtensions;
using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.ModuleBase;
using Sentez.Common.Security;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Query;

namespace BudgetManagementModule.Models
{
    [BusinessObjectExplanation("Bütçe Ana Grup Tanımları")]
    [SecurityModuleId((short)Modules.ExternalModule37)]
    [SecurityItemId((short)BudgetManagementModuleSecurityItems.BudgetMainGroup)]
    public class BudgetMainGroupBO : BusinessObjectBase
    {
        public const string TableName = "Erp_BudgetMainGroup";
        public const string ListName = "Erp_BudgetMainGroupBudgetGroupCodeList";

        public BudgetMainGroupBO(IContainerExtension container)
            : base(container, 0, "BudgetGroupCode", string.Empty, new[] { TableName })
        {
            KeyFields.Add(new WhereField(TableName, "CompanyId", _companyId, WhereCondition.Equal));
            KeyFields.Add(WhereField.GetIsDeletedRule(TableName));

            ValueFiller.AddRule(TableName, "InUse", 1);
            ValueFiller.AddRule(TableName, "IsDeleted", 0);
            ValueFiller.AddRule(TableName, "BudgetType", BudgetManagementConsts.GLAccountBudgetType);
            ValueFiller.AddRule(TableName, "CDType", BudgetManagementConsts.CDTypeExpense);
            if (ActiveSession != null && ActiveSession.Workplace != null && ActiveSession.Workplace.RecId.HasValue)
                ValueFiller.AddRule(TableName, "WorkplaceId", ActiveSession.Workplace.RecId.Value);

            Lookups.AddLookUp(TableName, "WorkplaceId", true, "Erp_Workplace", "WorkplaceCode", "WorkplaceCode", "WorkplaceName", "WorkplaceName");

            SecurityChecker.LogicalModuleID = (short)Modules.ExternalModule37;

            new BudgetMainGroupValidationExtension(this);
        }
    }
}
