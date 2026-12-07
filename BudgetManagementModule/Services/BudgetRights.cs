using Sentez.BudgetManagementModule;
using Sentez.Common;
using Sentez.Common.Commands;
using Sentez.Common.ModuleBase;

namespace BudgetManagementModule.Services
{
    /// <summary>Servis işlemlerindeki arşiv ve fiili güncelleme yetkisi.</summary>
    public static class BudgetRights
    {
        public static bool CanUpdateArchive => Allowed(BudgetManagementModuleSecurityItems.ArchiveDataUpdate);

        public static bool CanUpdateActual => Allowed(BudgetManagementModuleSecurityItems.ActualDataUpdate);

        static bool Allowed(BudgetManagementModuleSecurityItems item)
        {
            SysMng sys = SysMng.Instance;
            if (sys == null)
                return true;
            short module = (short)Modules.ExternalModule37;
            return sys.CheckRights(OperationType.Select, module, module, (short)item, (short)BudgetManagementModuleSecuritySubItems.None);
        }
    }
}
