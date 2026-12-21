using System.Collections.Generic;
using BudgetManagementModule.Common;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class BudgetDbArgsTests
    {
        [Fact]
        public void Args_OneToFourPairs_KeepNamesAndValues()
        {
            Dictionary<string, object> one = BudgetDb.Args("C", 7);
            Assert.Equal(7, one["C"]);

            Dictionary<string, object> two = BudgetDb.Args("C", 7, "Y", 2026);
            Assert.Equal(7, two["C"]);
            Assert.Equal(2026, two["Y"]);

            Dictionary<string, object> three = BudgetDb.Args("C", 7, "Y", 2026, "T", 1);
            Assert.Equal(1, three["T"]);

            Dictionary<string, object> four = BudgetDb.Args("C", 7, "Y", 2026, "T", 1, "M", 9);
            Assert.Equal(9, four["M"]);
        }

        [Fact]
        public void Args_FivePairs_UsesParamsOverload()
        {
            Dictionary<string, object> values = BudgetDb.Args(
                "A", 1,
                "B", 2,
                "C", 3,
                "D", 4,
                "E", 5);
            Assert.Equal(5, values.Count);
            Assert.Equal(5, values["E"]);
        }
    }
}
