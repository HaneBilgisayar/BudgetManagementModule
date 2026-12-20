using System;
using System.Collections.Generic;
using System.Linq;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using BudgetManagementModule.Services.Workbook;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class AntAcceptanceTests
    {
        [Fact]
        public void CanteenProject_IsAbsentFromAntLists()
        {
            Assert.DoesNotContain(BudgetManagementConsts.CanteenProjectCode, AntBudgetDefs.GrupProjects);
            Assert.DoesNotContain(BudgetManagementConsts.CanteenProjectCode, AntBudgetDefs.YonetimProjects);
            Assert.DoesNotContain(BudgetManagementConsts.CanteenProjectCode, AntBudgetDefs.HizmetProjects);
            Assert.DoesNotContain(BudgetManagementConsts.CanteenProjectCode, AntBudgetDefs.SatisProjects);
            foreach (LaundryGroupEngine.Part part in LaundryGroupEngine.Parts)
                Assert.DoesNotContain(BudgetManagementConsts.CanteenProjectCode, part.Projects);
        }

        [Fact]
        public void GrupProjects_AreUnionOfThreeAntParts()
        {
            HashSet<string> union = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string code in AntBudgetDefs.YonetimProjects)
                union.Add(code);
            foreach (string code in AntBudgetDefs.HizmetProjects)
                union.Add(code);
            foreach (string code in AntBudgetDefs.SatisProjects)
                union.Add(code);
            Assert.Equal(union.OrderBy(c => c), AntBudgetDefs.GrupProjects.OrderBy(c => c));
            Assert.Equal(AntBudgetDefs.YonetimProjects, LaundryGroupEngine.Parts[0].Projects);
            Assert.Equal(AntBudgetDefs.HizmetProjects, LaundryGroupEngine.Parts[1].Projects);
            Assert.Equal(AntBudgetDefs.SatisProjects, LaundryGroupEngine.Parts[2].Projects);
            Assert.Equal("770", LaundryGroupEngine.Parts[0].AccountFrom);
            Assert.Equal("740", LaundryGroupEngine.Parts[1].AccountFrom);
            Assert.Equal("760", LaundryGroupEngine.Parts[2].AccountFrom);
        }

        [Fact]
        public void Workbook_StartsWithCoverThenAntPages()
        {
            string[] keys = WorkbookPages.All.Select(page => page.Key).Take(6).ToArray();
            Assert.Equal(new[]
            {
                WorkbookPages.CoverIcmalKey,
                WorkbookPages.CoverKey,
                "ant-grup",
                "ant-yonetim",
                "ant-hizmet-740",
                "ant-satis"
            }, keys);
        }
    }
}
