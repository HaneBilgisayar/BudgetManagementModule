using BudgetManagementModule.Common;
using Prism.Ioc;
using Sentez.BudgetManagementModule;
using Sentez.Common.ModuleBase;
using Sentez.Common.Security;
using Sentez.Common.SystemServices;
using Sentez.Data.BusinessObjects;
using Sentez.Data.Query;
using Sentez.Localization;

namespace BudgetManagementModule.Models
{
    /// <summary>
    /// Bütçe departman kartı. Kayıtlar Erp_Department üzerinde DepartmentType = 100 olarak durur.
    /// </summary>
    [BusinessObjectExplanation("Departman Tanımları")]
    [SecurityModuleId((short)Modules.ExternalModule37)]
    [SecurityItemId((short)BudgetManagementModuleSecurityItems.DepartmentCards)]
    public class BudgetDepartmentBO : BusinessObjectBase
    {
        public const string TableName = "Erp_Department";
        public const string ListName = "BudgetDepartmentCardList";

        public BudgetDepartmentBO(IContainerExtension container)
            : base(container, 0, "DepartmentCode", string.Empty, new[] { TableName })
        {
            EnsureDepartmentType();

            KeyFields.Add(new WhereField(TableName, "CompanyId", _companyId, WhereCondition.Equal));
            KeyFields.Add(new WhereField(TableName, "DepartmentType", BudgetManagementConsts.BudgetDepartmentType, WhereCondition.Equal));
            KeyFields.Add(WhereField.GetIsDeletedRule(TableName));

            ValueFiller.AddRule(TableName, "InUse", 1);
            ValueFiller.AddRule(TableName, "IsDeleted", 0);
            ValueFiller.AddRule(TableName, "IsVirtual", 0);
            ValueFiller.AddRule(TableName, "DepartmentType", BudgetManagementConsts.BudgetDepartmentType);
            if (ActiveSession != null && ActiveSession.Workplace != null && ActiveSession.Workplace.RecId.HasValue)
                ValueFiller.AddRule(TableName, "WorkplaceId", ActiveSession.Workplace.RecId.Value);

            Lookups.AddLookUp(TableName, "ProjectId", true, "Erp_Project", "ProjectCode", "ProjectCode", "ProjectName", "ProjectName");

            SecurityChecker.LogicalModuleID = (short)Modules.ExternalModule37;
        }

        /// <summary>
        /// Platform departman tipi kataloğu 100 değerini tanımazsa kart açılışı "Departman tipi hatalı" der.
        /// Katalog hazır değilse bütçe kartı kendi ValueFiller kuralıyla tipi yazar.
        /// </summary>
        public static void EnsureDepartmentType()
        {
            try
            {
                if (DepartmentType.DepartmentTypes.ContainsKey(BudgetManagementConsts.BudgetDepartmentType))
                    return;
                DepartmentType.DepartmentTypes.Add(BudgetManagementConsts.BudgetDepartmentType, new DepartmentTypeDefinition
                {
                    Type = BudgetManagementConsts.BudgetDepartmentType,
                    TypeName = SLanguage.GetString("Bütçe"),
                    OriginalTypeName = "Bütçe"
                });
            }
            catch (System.Exception)
            {
                // Katalog hazır değilse kart, ValueFiller kuralıyla bütçe departman tipini yazar.
            }
        }
    }
}
