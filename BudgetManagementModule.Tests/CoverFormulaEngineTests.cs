using System;
using System.Collections.Generic;
using BudgetManagementModule.Services;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class CoverFormulaEngineTests
    {
        [Fact]
        public void EvalMonth_AddsLineValues()
        {
            Dictionary<string, CoverLine> values = Lines(("A", 10m), ("B", 2.5m));
            decimal result = CoverFormulaEngine.EvalMonth("A+B", 1, values, ZeroRole, ZeroRole);
            Assert.Equal(12.5m, result);
        }

        [Fact]
        public void DivAndPct_ReturnZeroWhenDenominatorIsZero()
        {
            Dictionary<string, CoverLine> values = Lines(("A", 10m), ("B", 0m));
            Assert.Equal(0m, CoverFormulaEngine.EvalMonth("DIV(A,B)", 1, values, ZeroRole, ZeroRole));
            Assert.Equal(0m, CoverFormulaEngine.EvalMonth("PCT(A,B)", 1, values, ZeroRole, ZeroRole));
        }

        [Fact]
        public void Pct_MultipliesRatioByHundred()
        {
            Dictionary<string, CoverLine> values = Lines(("A", 25m), ("B", 50m));
            Assert.Equal(50m, CoverFormulaEngine.EvalMonth("PCT(A,B)", 1, values, ZeroRole, ZeroRole));
        }

        [Fact]
        public void YearSumAvgAndY_UseMonthWindow()
        {
            CoverLine line = new CoverLine { Code = "A", Months = new decimal[13], Total = 30m };
            line.Months[1] = 10m;
            line.Months[2] = 20m;
            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase) { ["A"] = line };
            Assert.Equal(30m, CoverFormulaEngine.EvalYear("SUM(A)", values, ZeroRole, ZeroRole, id => 30m));
            Assert.Equal(15m, CoverFormulaEngine.EvalYear("AVG(A)", values, ZeroRole, ZeroRole, id => 30m));
            Assert.Equal(30m, CoverFormulaEngine.EvalYear("Y(A)", values, ZeroRole, ZeroRole, id => 30m));
        }

        [Fact]
        public void Validate_RejectsUnknownSelfAndMonthSum()
        {
            Dictionary<string, CoverTemplateLine> lines = Template(("A", "B+1"), ("B", ""));
            Assert.Equal("Bilinmeyen satır kodu: Z", CoverFormulaEngine.Validate("Z+1", lines, "A", false));
            Assert.Equal("Formül kendi satırını çağıramaz: A", CoverFormulaEngine.Validate("A+1", lines, "A", false));
            Assert.Equal("SUM/AVG/Y yalnız yıl formülünde kullanılabilir.", CoverFormulaEngine.Validate("SUM(B)", lines, "A", false));
            Assert.Null(CoverFormulaEngine.Validate("B+1", lines, "A", false));
        }

        [Fact]
        public void Validate_DetectsCycle()
        {
            Dictionary<string, CoverTemplateLine> lines = Template(("A", "B"), ("B", "A"));
            Assert.Equal("Döngüsel formül: A", CoverFormulaEngine.Validate("B", lines, "A", false));
        }

        static Dictionary<string, CoverLine> Lines(params (string Code, decimal Month1)[] rows)
        {
            Dictionary<string, CoverLine> values = new Dictionary<string, CoverLine>(StringComparer.OrdinalIgnoreCase);
            foreach ((string code, decimal month1) in rows)
            {
                CoverLine line = new CoverLine { Code = code, Months = new decimal[13], Total = month1 };
                line.Months[1] = month1;
                values[code] = line;
            }
            return values;
        }

        static Dictionary<string, CoverTemplateLine> Template(params (string Code, string Formula)[] rows)
        {
            Dictionary<string, CoverTemplateLine> lines = new Dictionary<string, CoverTemplateLine>(StringComparer.OrdinalIgnoreCase);
            foreach ((string code, string formula) in rows)
            {
                lines[code] = new CoverTemplateLine
                {
                    LineCode = code,
                    Formula = formula,
                    SourceKind = string.IsNullOrEmpty(formula) ? CoverSourceKinds.None : CoverSourceKinds.Formula,
                    InUse = true
                };
            }
            return lines;
        }

        static decimal ZeroRole(string role, int month)
        {
            return 0m;
        }
    }
}
