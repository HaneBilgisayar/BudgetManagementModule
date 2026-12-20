using System;
using BudgetManagementModule.Services;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class DepreciationBudgetMathTests
    {
        [Fact]
        public void FullYear_SplitsAnnualIntoTwelveMonths()
        {
            decimal[] months = DepreciationBudgetMath.Months(1200m, null, null, null, 2026);
            for (int month = 1; month <= 12; month++)
                Assert.Equal(100m, months[month]);
            Assert.Equal(1200m, Sum(months));
        }

        [Fact]
        public void ZeroAnnual_ReturnsEmptyMonths()
        {
            decimal[] months = DepreciationBudgetMath.Months(0m, null, null, null, 2026);
            Assert.Equal(0m, Sum(months));
        }

        [Fact]
        public void StartInYear_BeginsAtStartMonth_AndKeepsMonthlyShare()
        {
            decimal[] months = DepreciationBudgetMath.Months(1200m, new DateTime(2026, 4, 15), null, null, 2026);
            Assert.Equal(0m, months[1]);
            Assert.Equal(0m, months[3]);
            Assert.Equal(100m, months[4]);
            Assert.Equal(100m, months[12]);
            Assert.Equal(900m, Sum(months));
        }

        [Fact]
        public void SoldInYear_StopsAtSaleMonth_AndPutsRemainderOnLastMonth()
        {
            decimal[] months = DepreciationBudgetMath.Months(1000m, null, null, new DateTime(2026, 3, 10), 2026);
            Assert.Equal(83.33m, months[1]);
            Assert.Equal(83.33m, months[2]);
            Assert.Equal(83.34m, months[3]);
            Assert.Equal(0m, months[4]);
            Assert.Equal(250.00m, Sum(months));
        }

        [Fact]
        public void StartAfterYear_OrSoldBeforeYear_ReturnsEmpty()
        {
            Assert.Equal(0m, Sum(DepreciationBudgetMath.Months(1200m, new DateTime(2027, 1, 1), null, null, 2026)));
            Assert.Equal(0m, Sum(DepreciationBudgetMath.Months(1200m, null, null, new DateTime(2025, 12, 1), 2026)));
        }

        static decimal Sum(decimal[] months)
        {
            decimal total = 0m;
            for (int month = 1; month <= 12; month++)
                total += months[month];
            return total;
        }
    }
}
