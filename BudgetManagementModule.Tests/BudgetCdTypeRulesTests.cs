using BudgetManagementModule.Common;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class BudgetCdTypeRulesTests
    {
        [Fact]
        public void PrefixChecks_UseDigitHeads()
        {
            Assert.True(BudgetCdTypeRules.IsIncome6("600.01.001"));
            Assert.False(BudgetCdTypeRules.IsIncome6("740.01"));
            Assert.True(BudgetCdTypeRules.IsExpense7("740.10"));
            Assert.False(BudgetCdTypeRules.IsExpense7("600.10"));
        }
    }
}
