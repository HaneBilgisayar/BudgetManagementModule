using BudgetManagementModule.Services;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class BudgetMonthWindowTests
    {
        [Fact]
        public void Yearly_HasNoColumns_AndFullYearTotal()
        {
            Assert.Empty(BudgetMonthWindow.Columns("Yıllık", new[] { 3, 5 }));
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, BudgetMonthWindow.Total("Yıllık", new[] { 3 }));
            Assert.Equal(12, BudgetMonthWindow.TotalEnd("Yıllık", null));
        }

        [Fact]
        public void Monthly_UsesTwelveMonths()
        {
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, BudgetMonthWindow.Columns("Aylık", new[] { 2 }));
            Assert.Equal(12, BudgetMonthWindow.TotalEnd("Aylık", new[] { 2 }));
        }

        [Fact]
        public void Seasonal_ColumnsAreCheckedMonths_TotalRunsFromJanuary()
        {
            int[] selected = { 5, 2, 2, 13, 0 };
            Assert.Equal(new[] { 2, 5 }, BudgetMonthWindow.Columns("Dönemsel", selected));
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, BudgetMonthWindow.Total("Dönemsel", selected));
            Assert.Equal(5, BudgetMonthWindow.TotalEnd("Dönemsel", selected));
        }

        [Fact]
        public void Seasonal_EmptySelection_HasEmptyTotal()
        {
            Assert.Empty(BudgetMonthWindow.Columns("Dönemsel", null));
            Assert.Empty(BudgetMonthWindow.Total("Dönemsel", new int[0]));
            Assert.Equal(0, BudgetMonthWindow.TotalEnd("Dönemsel", null));
        }

        [Fact]
        public void FromFlags_ReadsMonthsOneToTwelve()
        {
            bool[] flags = new bool[13];
            flags[1] = true;
            flags[4] = true;
            flags[12] = true;
            Assert.Equal(new[] { 1, 4, 12 }, BudgetMonthWindow.FromFlags(flags));
            Assert.Empty(BudgetMonthWindow.FromFlags(null));
        }
    }
}
