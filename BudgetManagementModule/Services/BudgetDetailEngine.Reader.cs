namespace BudgetManagementModule.Services
{
    public static partial class BudgetDetailEngine
    {
        public static decimal[] ActualTonnageMonths(int companyId, int year)
        {
            return BudgetDetailReader.ActualTonnageMonths(companyId, year);
        }
    }
}
