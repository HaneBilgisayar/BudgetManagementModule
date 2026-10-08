using Sentez.Common.ModuleBase;
using Sentez.Common.Security;
using Sentez.Localization;

namespace Sentez.BudgetManagementModule
{
    class BudgetManagementModuleSecurity
    {
        const Privileges EditPrivileges = Privileges.Select | Privileges.Insert | Privileges.Update | Privileges.Delete;
        const Privileges ScreenPrivileges = Privileges.Select | Privileges.Update;

        public static void RegisterSecurityDefinitions()
        {
            short moduleId = (short)Modules.ExternalModule37;
            short logicalModuleId = moduleId;

            SecurityDefinition mainSecurity = new SecurityDefinition(
                SLanguage.GetString("Bütçe Yönetimi"),
                logicalModuleId, moduleId, 0, 0, Privileges.Select);

            Add(mainSecurity, "Bütçe Ana Grupları", BudgetManagementModuleSecurityItems.BudgetMainGroup, EditPrivileges);
            Add(mainSecurity, "Bütçe Tipleri", BudgetManagementModuleSecurityItems.BudgetTypeList, Privileges.Select);
            Add(mainSecurity, "Bütçe Hesap Listeleri", BudgetManagementModuleSecurityItems.BudgetAccountList, ScreenPrivileges);

            Add(mainSecurity, "Muhasebe Gider Bütçesi", BudgetManagementModuleSecurityItems.ExpenseBudget, EditPrivileges);
            Add(mainSecurity, "Muhasebe Gelir Bütçesi", BudgetManagementModuleSecurityItems.IncomeBudget, EditPrivileges);
            Add(mainSecurity, "Personel Bütçesi", BudgetManagementModuleSecurityItems.PersonnelBudget, EditPrivileges);
            Add(mainSecurity, "Günlük Personel Çizelgesi", BudgetManagementModuleSecurityItems.DailyStaffCheckIn, EditPrivileges);
            Add(mainSecurity, "Ortalama Döviz Kuru Bütçesi", BudgetManagementModuleSecurityItems.ForexBudget, EditPrivileges);
            Add(mainSecurity, "Satış Bütçe Tanımları", BudgetManagementModuleSecurityItems.SalesBudget, EditPrivileges);

            Add(mainSecurity, "Gider Bütçe Excel Aktarımı", BudgetManagementModuleSecurityItems.ExpenseExcelImport, ScreenPrivileges);
            Add(mainSecurity, "Satış Bütçe Excel Aktarımı", BudgetManagementModuleSecurityItems.SalesExcelImport, ScreenPrivileges);

            Add(mainSecurity, "Bütçe Rapor Kitabı", BudgetManagementModuleSecurityItems.Workbook, Privileges.Select);
            Add(mainSecurity, "Bütçe Kapak", BudgetManagementModuleSecurityItems.CoverReport, Privileges.Select);
            Add(mainSecurity, "Bütçe Raporu Grup", BudgetManagementModuleSecurityItems.GroupReport, Privileges.Select);
            Add(mainSecurity, "Bütçe Raporu Masraf Yeri", BudgetManagementModuleSecurityItems.CostCenterReport, Privileges.Select);
            Add(mainSecurity, "Bütçe Raporu Proje", BudgetManagementModuleSecurityItems.ProjectReport, Privileges.Select);
            Add(mainSecurity, "Bütçe Raporu Gider (Hesap)", BudgetManagementModuleSecurityItems.AccountReport, Privileges.Select);
            Add(mainSecurity, "Muhasebe Gelir Bütçesi Raporu", BudgetManagementModuleSecurityItems.IncomeReport, Privileges.Select);
            Add(mainSecurity, "Gider Yerleri Bazında Genel Giderler", BudgetManagementModuleSecurityItems.ExpensePlaceReport, Privileges.Select);
            Add(mainSecurity, "Cari Hesap Tonaj Bütçe Raporu", BudgetManagementModuleSecurityItems.CustomerTonajReport, Privileges.Select);
            Add(mainSecurity, "Satış (Tonaj) Bütçe Raporu", BudgetManagementModuleSecurityItems.SalesTonajReport, Privileges.Select);
            Add(mainSecurity, "Ana Grup Bazında Gider Çeşidi", BudgetManagementModuleSecurityItems.MainGroupExpenseReport, Privileges.Select);
            Add(mainSecurity, "Fatura Tonaj Raporu", BudgetManagementModuleSecurityItems.InvoiceTonajReport, Privileges.Select);
            Add(mainSecurity, "Dağıtım Tablosu", BudgetManagementModuleSecurityItems.DistributionReport, Privileges.Select);

            Add(mainSecurity, "Bütçe Modülü Parametreleri", BudgetManagementModuleSecurityItems.Parameters, ScreenPrivileges);

            PrivilegeInfo.SecurityDefinitions.AddDefinition(mainSecurity);
        }

        static void Add(SecurityDefinition parent, string caption, BudgetManagementModuleSecurityItems item, Privileges privileges)
        {
            short moduleId = (short)Modules.ExternalModule37;
            parent.AddChild(new SecurityDefinition(
                SLanguage.GetString(caption),
                moduleId, moduleId,
                (short)item,
                (short)BudgetManagementModuleSecuritySubItems.None,
                privileges));
        }
    }
}
