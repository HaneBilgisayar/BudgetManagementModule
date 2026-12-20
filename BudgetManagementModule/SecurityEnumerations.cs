namespace Sentez.BudgetManagementModule
{
    public enum MenuSubRoots : short
    {
        Descriptions = 1000,
        Transactions,
        Operations,
        Reports,
        Settings,
        FixedDefinitions,
        BudgetDefinitions,
        BudgetReports,
        FutureBudget,
        CompareReports,
        SystemDefinitions,
        SalesMarketingReports,
        Charts,
        PersonnelBudgetMenu,
        ExcelTransfer
    }

    public enum BudgetManagementModuleSecurityItems : short
    {
        None = 0,
        BudgetMainGroup = 1,
        Parameters = 2,
        BudgetTypeList = 3,
        ExpenseBudget = 4,
        IncomeBudget = 5,
        PersonnelBudget = 6,
        DailyStaffCheckIn = 7,
        ForexBudget = 8,
        BudgetAccountList = 9,
        SalesBudget = 10,
        ExpenseExcelImport = 11,
        SalesExcelImport = 12,
        CoverReport = 13,
        GroupReport = 14,
        CostCenterReport = 15,
        ProjectReport = 16,
        AccountReport = 17,
        IncomeReport = 18,
        ExpensePlaceReport = 19,
        CustomerTonnageReport = 20,
        SalesTonnageReport = 21,
        MainGroupExpenseReport = 22,
        InvoiceTonnageReport = 23,
        DistributionReport = 24,
        Workbook = 25,
        ActualEntry = 26,
        IncomeBreakdown = 27,
        PriorYearTransfer = 28, // ekran kaldırıldı; numara boşta durur
        ArchiveList = 29,
        YearCompare = 30,
        DistributionSummary = 31,
        AntManagementReport = 32,
        AntService740Report = 33,
        AntSalesReport = 34,
        ExpenseSummaryCompare = 35,
        PlaceActualReport = 36,
        CoverTemplate = 37,
        AntGroupReport = 38,
        BudgetReport = 39,
        BudgetDetailReport = 40,
        ControlReport = 41,
        EstimatedBudget = 42, // ekran kaldırıldı; numara boşta durur
        EstimatedBudgetCover = 43, // ekran kaldırıldı; numara boşta durur
        FixedAssetBudget = 44,
        FixedAssetReport = 45,
        TonnageExcelMatch = 46, // ekran kaldırıldı; numara boşta durur
        ProjectCards = 48,
        ServiceCards = 49,
        IncomeAccountCards = 50,
        LaundryGroupReport = 51,
        ExpenseBudgetReviewReport = 52,
        MonthlyBudgetActualReport = 53,
        IncomeAccountTrialReport = 54,
        MonthlyIncomeStatementReport = 55,
        RevenueBudgetCompareReport = 56,
        YearlyIncomeCompare = 57,
        EstimatedForecast = 58, // ekran kaldırıldı; numara boşta durur
        ActualValues = 59,
        ActualIcmal = 60,
        FixedAssetBudgetDefinition = 61,
        BudgetArchive = 62,
        SalesCategoryReport = 63,
        ExpenseAccountTrialReport = 64,
        YearlyExpenseCompare = 65,
        WashKgChart = 66,
        ProfitChart = 67,
        BudgetGroupChart = 68,
        ArchiveDataUpdate = 69,
        ActualDataUpdate = 70,
        PeriodClose = 71,
        ActualArchiveCompare = 72,
        ArchiveBudgetReport = 73,
        DepartmentCards = 74,
        PersonnelBudgetEntry = 75,
        IncomeExcelImport = 76,
        PriorYearActualReport = 77,
        GroupExcelImport = 78,
        CoverFieldReport = 79,
        CurrentAccountContractList = 80,
        ExpenseAccountControl = 81
    }

    public enum BudgetManagementModuleSecuritySubItems : short
    {
        None = 0
    }
}
