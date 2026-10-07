using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.ModuleBase;
using Sentez.Common.Security;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Query;

namespace BudgetManagementModule.Models
{
    [BusinessObjectExplanation("Günlük Personel Çizelgesi")]
    [SecurityModuleId((short)Modules.ExternalModule37)]
    [SecurityItemId((short)BudgetManagementModuleSecurityItems.DailyStaffCheckIn)]
    public class DailyStaffCheckInBO : BusinessObjectBase
    {
        public const string TableName = "Erp_DailyStaffCheckIn";

        public DailyStaffCheckInBO(IContainerExtension container)
            : base(container, 0, "FiscalYear", string.Empty, new[] { TableName })
        {
            KeyFields.Add(new WhereField(TableName, "CompanyId", _companyId, WhereCondition.Equal));
            KeyFields.Add(WhereField.GetIsDeletedRule(TableName));

            ValueFiller.AddRule(TableName, "IsDeleted", 0);

            Lookups.AddLookUp(TableName, "DepartmentId", true, "Erp_Department", "DepartmentCode", "DepartmentCode", "DepartmentName", "DepartmentName");

            SecurityChecker.LogicalModuleID = (short)Modules.ExternalModule37;
        }
    }
}
