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

            SecurityDefinition main = new SecurityDefinition(
                SLanguage.GetString("Bütçe Yönetimi"),
                moduleId, moduleId, 0, 0, Privileges.Select);

            SecurityDefinition budget = Group("Bütçe", MenuSubRoots.Transactions);

            SecurityDefinition fixedDefinitions = Group("Sabit Tanımlamalar", MenuSubRoots.FixedDefinitions);
            Add(fixedDefinitions, "Satış (Tonaj) bütçesi — Hizmet kartları", BudgetManagementModuleSecurityItems.ServiceCards, EditPrivileges);
            Add(fixedDefinitions, "Muhasebe Gider Bütçesi Hesap Kartları", BudgetManagementModuleSecurityItems.BudgetAccountList, ScreenPrivileges);
            Add(fixedDefinitions, "Muhasebe Gelir Bütçesi Hesap Kartları", BudgetManagementModuleSecurityItems.IncomeAccountCards, ScreenPrivileges);
            budget.AddChild(fixedDefinitions);

            SecurityDefinition budgetDefinitions = Group("Bütçe Tanımları", MenuSubRoots.BudgetDefinitions);
            Add(budgetDefinitions, "Muhasebe Gider Bütçesi", BudgetManagementModuleSecurityItems.ExpenseBudget, EditPrivileges);
            Add(budgetDefinitions, "Muhasebe Gelir Bütçesi", BudgetManagementModuleSecurityItems.IncomeBudget, EditPrivileges);
            Add(budgetDefinitions, "Ortalama Döviz Kuru Bütçesi", BudgetManagementModuleSecurityItems.ForexBudget, EditPrivileges);
            Add(budgetDefinitions, "Sabit Kıymet Bütçe Tanımı", BudgetManagementModuleSecurityItems.FixedAssetBudgetDefinition, Privileges.Select);
            Add(budgetDefinitions, "Gerçek Değerler", BudgetManagementModuleSecurityItems.ActualValues, Privileges.Select);
            Add(budgetDefinitions, "Arşiv Bütçe Raporu", BudgetManagementModuleSecurityItems.ArchiveBudgetReport, Privileges.Select);
            budget.AddChild(budgetDefinitions);

            SecurityDefinition personnelBudget = Group("Personel Bütçe", MenuSubRoots.PersonnelBudgetMenu);
            Add(personnelBudget, "Günlük Puantaj", BudgetManagementModuleSecurityItems.DailyStaffCheckIn, EditPrivileges);
            Add(personnelBudget, "Personel Bütçe Giriş", BudgetManagementModuleSecurityItems.PersonnelBudgetEntry, EditPrivileges);
            budget.AddChild(personnelBudget);

            SecurityDefinition reports = Group("Raporlar", MenuSubRoots.Reports);

            SecurityDefinition budgetReports = Group("Bütçe Raporları", MenuSubRoots.BudgetReports);
            Add(budgetReports, "Bütçe Kapak", BudgetManagementModuleSecurityItems.EstimatedBudgetCover, Privileges.Select);
            Add(budgetReports, "Kapak Alan Raporu", BudgetManagementModuleSecurityItems.CoverFieldReport, Privileges.Select);
            Add(budgetReports, "Tahmini Bütçe Raporu", BudgetManagementModuleSecurityItems.EstimatedForecast, Privileges.Select);
            Add(budgetReports, "Bütçe Raporu", BudgetManagementModuleSecurityItems.EstimatedBudget, Privileges.Select);
            Add(budgetReports, "Fiili İcmal Raporu", BudgetManagementModuleSecurityItems.ActualIcmal, Privileges.Select);
            Add(budgetReports, "Bütçe Detay Raporu", BudgetManagementModuleSecurityItems.BudgetDetailReport, Privileges.Select);
            Add(budgetReports, "Laundry Grup Bütçe Raporu", BudgetManagementModuleSecurityItems.LaundryGroupReport, Privileges.Select);
            Add(budgetReports, "Gider Bütçe Raporu", BudgetManagementModuleSecurityItems.ExpenseBudgetReviewReport, Privileges.Select);
            Add(budgetReports, "Aylık Karşılaştırma Bütçe Fiili Raporu", BudgetManagementModuleSecurityItems.MonthlyBudgetActualReport, Privileges.Select);
            Add(budgetReports, "Gelir Bütçe Raporu", BudgetManagementModuleSecurityItems.IncomeReport, Privileges.Select);
            Add(budgetReports, "Gelir Hesaplar Mizan Raporu", BudgetManagementModuleSecurityItems.IncomeAccountTrialReport, Privileges.Select);
            Add(budgetReports, "Gider Hesaplar Mizan Raporu", BudgetManagementModuleSecurityItems.ExpenseAccountTrialReport, Privileges.Select);
            Add(budgetReports, "Gelir Tablosu Aylık Bütçe", BudgetManagementModuleSecurityItems.MonthlyIncomeStatementReport, Privileges.Select);
            reports.AddChild(budgetReports);

            SecurityDefinition salesMarketing = Group("Satış Pazarlama Bütçeleri", MenuSubRoots.SalesMarketingReports);
            Add(salesMarketing, "Cari Hesap Satış Yıkama Bütçe", BudgetManagementModuleSecurityItems.SalesTonnageReport, Privileges.Select);
            Add(salesMarketing, "Cari Hesap Tonaj Karşılaştırma Raporu", BudgetManagementModuleSecurityItems.CustomerTonnageReport, Privileges.Select);
            Add(salesMarketing, "Satış Kategori (İrsaliye)", BudgetManagementModuleSecurityItems.SalesCategoryReport, Privileges.Select);
            reports.AddChild(salesMarketing);

            SecurityDefinition future = Group("Gelecek Dönem Bütçe Çalışmaları", MenuSubRoots.FutureBudget);
            Add(future, "Gelir Bütçe Karşılaştırma", BudgetManagementModuleSecurityItems.RevenueBudgetCompareReport, Privileges.Select);
            Add(future, "Sabit Kıymet Bütçe", BudgetManagementModuleSecurityItems.FixedAssetBudget, EditPrivileges);
            reports.AddChild(future);

            SecurityDefinition compare = Group("Geçmiş yıl Karşılaştırma Raporları", MenuSubRoots.CompareReports);
            Add(compare, "Karşılaştırma Sonuçları", BudgetManagementModuleSecurityItems.YearCompare, Privileges.Select);
            Add(compare, "Aylık Karşılaştırma Fiili (Geçmiş Yıl) Raporu", BudgetManagementModuleSecurityItems.PriorYearActualReport, Privileges.Select);
            Add(compare, "Yıllık Gelir Karşılaştırma", BudgetManagementModuleSecurityItems.YearlyIncomeCompare, Privileges.Select);
            Add(compare, "Yıllık Gider Karşılaştırma", BudgetManagementModuleSecurityItems.YearlyExpenseCompare, Privileges.Select);
            reports.AddChild(compare);

            SecurityDefinition charts = Group("Grafikler", MenuSubRoots.Charts);
            Add(charts, "Yıkama Kg", BudgetManagementModuleSecurityItems.WashKgChart, Privileges.Select);
            Add(charts, "Kar / Zarar", BudgetManagementModuleSecurityItems.ProfitChart, Privileges.Select);
            Add(charts, "Bütçe Grup", BudgetManagementModuleSecurityItems.BudgetGroupChart, Privileges.Select);
            reports.AddChild(charts);

            budget.AddChild(reports);

            SecurityDefinition parameters = Group("Parametreler", MenuSubRoots.Settings);

            SecurityDefinition descriptions = Group("Tanımlamalar", MenuSubRoots.Descriptions);
            Add(descriptions, "Bütçe Modülü Parametreleri", BudgetManagementModuleSecurityItems.Parameters, ScreenPrivileges);
            SecurityDefinition system = Group("Sistem Tanımları", MenuSubRoots.SystemDefinitions);
            Add(system, "Proje Tanımları", BudgetManagementModuleSecurityItems.ProjectCards, EditPrivileges);
            Add(system, "Departman Tanımları", BudgetManagementModuleSecurityItems.DepartmentCards, EditPrivileges);
            Add(system, "Bütçe Ana Grup", BudgetManagementModuleSecurityItems.BudgetMainGroup, EditPrivileges);
            Add(system, "Bütçe Tip Tanımları", BudgetManagementModuleSecurityItems.BudgetTypeList, Privileges.Select);
            descriptions.AddChild(system);
            parameters.AddChild(descriptions);

            SecurityDefinition operations = Group("Servis İşlemleri", MenuSubRoots.Operations);
            SecurityDefinition excelTransfer = Group("Excel Transfer", MenuSubRoots.ExcelTransfer);
            Add(excelTransfer, "Muhasebe Gelir Bütçe Excel Transfer", BudgetManagementModuleSecurityItems.IncomeExcelImport, ScreenPrivileges);
            Add(excelTransfer, "Muhasebe Gider Bütçe Excel Transfer", BudgetManagementModuleSecurityItems.ExpenseExcelImport, ScreenPrivileges);
            Add(excelTransfer, "Cari Hesap Bütçe Tonaj Transfer", BudgetManagementModuleSecurityItems.SalesExcelImport, ScreenPrivileges);
            Add(excelTransfer, "Bütçe Grup Kartları Excel Transfer", BudgetManagementModuleSecurityItems.GroupExcelImport, ScreenPrivileges);
            operations.AddChild(excelTransfer);
            Add(operations, "Bütçe Arşiv İşlemleri", BudgetManagementModuleSecurityItems.BudgetArchive, EditPrivileges);
            Add(operations, "Bütçe Dönem Kapama", BudgetManagementModuleSecurityItems.PeriodClose, Privileges.Select);
            Add(operations, "Arşiv Fiili Karşılaştırma", BudgetManagementModuleSecurityItems.ActualArchiveCompare, Privileges.Select);
            Add(operations, "Arşiv Veri Güncelleme", BudgetManagementModuleSecurityItems.ArchiveDataUpdate, Privileges.Select);
            Add(operations, "Fiili Veri Güncelleme", BudgetManagementModuleSecurityItems.ActualDataUpdate, Privileges.Select);
            budget.AddChild(operations);
            budget.AddChild(parameters);
            main.AddChild(budget);
            PrivilegeInfo.SecurityDefinitions.AddDefinition(main);
        }

        static SecurityDefinition Group(string caption, MenuSubRoots item)
        {
            short moduleId = (short)Modules.ExternalModule37;
            return new SecurityDefinition(
                SLanguage.GetString(caption),
                moduleId, moduleId,
                (short)item,
                (short)BudgetManagementModuleSecuritySubItems.None,
                Privileges.Select);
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
