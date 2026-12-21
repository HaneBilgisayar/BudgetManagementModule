using System.Collections.Generic;
using BudgetManagementModule.Services;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class CustomerTonnageCompareEngineTests
    {
        [Fact]
        public void Present_GroupsMatchedCustomersByStatusAndCode()
        {
            CustomerTonnageCompareEngine.Source source = new CustomerTonnageCompareEngine.Source
            {
                Year = 2026,
                PriorYear = 2025,
                Archive = true
            };
            source.Facts.Add(Fact("C02", "Beta", 1, 20m, true));
            source.Facts.Add(Fact("C02", "Beta", 1, 10m, false));
            source.Facts.Add(Fact("C01", "Alfa", 1, 8m, true));
            source.Facts.Add(Fact("C01", "Alfa", 1, 4m, false));

            CustomerTonnageCompareEngine.Page page = CustomerTonnageCompareEngine.Present(
                source,
                new CustomerTonnageCompareEngine.Options
                {
                    Tonaj = true,
                    Amount = false,
                    Price = false,
                    Matched = true,
                    PriorOnly = false,
                    CurrentOnly = false
                });

            List<string> codes = new List<string>();
            foreach (CustomerTonnageCompareEngine.Line line in page.Lines)
            {
                string code;
                if (line.Values.TryGetValue("Kod", out code) && !string.IsNullOrEmpty(code))
                    codes.Add(code);
            }

            Assert.Equal(new[] { "C01", "C02" }, codes);
            Assert.Contains("2 " + AccountReportStatus.NoneText, page.Info);
        }

        static CustomerTonnageCompareEngine.Fact Fact(string code, string name, int month, decimal quantity, bool current)
        {
            return new CustomerTonnageCompareEngine.Fact
            {
                Code = code,
                Name = name,
                Month = month,
                Quantity = quantity,
                Current = current
            };
        }
    }
}
