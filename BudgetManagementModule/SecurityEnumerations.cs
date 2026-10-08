namespace Sentez.BudgetManagementModule
{
    public enum MenuSubRoots : short
    {
        Descriptions = 1000,
        Transactions,
        Operations,
        Reports,
        Settings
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
        CustomerTonajReport = 20,
        SalesTonajReport = 21,
        MainGroupExpenseReport = 22,
        InvoiceTonajReport = 23,
        DistributionReport = 24,
        Workbook = 25
    }

    public enum BudgetManagementModuleSecuritySubItems : short
    {
        None = 0
    }
}
