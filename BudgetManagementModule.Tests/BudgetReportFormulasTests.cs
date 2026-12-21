using System.Collections.Generic;
using BudgetManagementModule.Services;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class BudgetReportFormulasTests
    {
        [Fact]
        public void Apply_AddsDetailRows_AndSumsYear()
        {
            List<BudgetReportFormulas.Slot> rows = new List<BudgetReportFormulas.Slot>
            {
                Slot("GL01", "Detail", 10m, 20m),
                Slot("GL02", "Detail", 5m, 7m)
            };
            List<BudgetReportFormulas.Spec> specs = new List<BudgetReportFormulas.Spec>
            {
                new BudgetReportFormulas.Spec { Code = "TOP", LineCode = "GELIR", Formula = "GL01+GL02", YearRule = "Sum" }
            };
            List<BudgetReportFormulas.Outcome> outcomes = BudgetReportFormulas.Apply(rows, specs);
            Assert.Single(outcomes);
            Assert.Equal("TOP", outcomes[0].Code);
            Assert.Equal(42m, outcomes[0].Budget);
        }

        [Fact]
        public void Apply_DividesByZeroAsZero()
        {
            List<BudgetReportFormulas.Slot> rows = new List<BudgetReportFormulas.Slot>
            {
                Slot("GL01", "Detail", 10m, 0m),
                Slot("GL02", "Detail", 0m, 0m)
            };
            List<BudgetReportFormulas.Spec> specs = new List<BudgetReportFormulas.Spec>
            {
                new BudgetReportFormulas.Spec { Code = "ORN", LineCode = "ORAN", Formula = "GL01/GL02", YearRule = "Sum" }
            };
            List<BudgetReportFormulas.Outcome> outcomes = BudgetReportFormulas.Apply(rows, specs);
            Assert.Equal(0m, outcomes[0].Budget);
        }

        [Fact]
        public void Apply_EmptyInput_ReturnsEmpty()
        {
            Assert.Empty(BudgetReportFormulas.Apply(null, null));
            Assert.Empty(BudgetReportFormulas.Apply(new List<BudgetReportFormulas.Slot>(), new List<BudgetReportFormulas.Spec>()));
        }

        [Fact]
        public void Apply_NormalizesUnicodeOperators()
        {
            List<BudgetReportFormulas.Slot> rows = new List<BudgetReportFormulas.Slot>
            {
                Slot("GL01", "Detail", 10m, 20m),
                Slot("GL02", "Detail", 4m, 5m)
            };
            List<BudgetReportFormulas.Spec> specs = new List<BudgetReportFormulas.Spec>
            {
                new BudgetReportFormulas.Spec { Code = "FARK", LineCode = "FARK", Formula = "GL01−GL02", YearRule = "Sum" },
                new BudgetReportFormulas.Spec { Code = "CARP", LineCode = "CARP", Formula = "GL01×GL02", YearRule = "Sum" },
                new BudgetReportFormulas.Spec { Code = "BOL", LineCode = "BOL", Formula = "GL01÷GL02", YearRule = "Sum" }
            };
            List<BudgetReportFormulas.Outcome> outcomes = BudgetReportFormulas.Apply(rows, specs);
            Assert.Equal(21m, outcomes[0].Budget);
            Assert.Equal(140m, outcomes[1].Budget);
            Assert.Equal(6.5m, outcomes[2].Budget);
        }

        static BudgetReportFormulas.Slot Slot(string code, string kind, decimal month1, decimal month2)
        {
            decimal[] budget = new decimal[13];
            budget[1] = month1;
            budget[2] = month2;
            return new BudgetReportFormulas.Slot
            {
                LineCode = code,
                Code = code,
                Kind = kind,
                Budget = budget,
                Actual = new decimal[13]
            };
        }
    }
}
