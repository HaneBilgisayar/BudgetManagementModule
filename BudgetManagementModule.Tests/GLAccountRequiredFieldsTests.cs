using System.Data;
using BudgetManagementModule.Common;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class GLAccountRequiredFieldsTests
    {
        [Fact]
        public void ApprovalZero_SkipsRequiredCheck()
        {
            DataRow row = AccountRow(0);
            Assert.False(GLAccountRequiredFields.RequiresCheck(row));
        }

        [Fact]
        public void ApprovalOne_RunsRequiredCheck()
        {
            DataRow row = AccountRow(1);
            Assert.True(GLAccountRequiredFields.RequiresCheck(row));
        }

        [Fact]
        public void ApprovalTrue_RunsRequiredCheck()
        {
            Assert.True(GLAccountRequiredFields.IsApproved(true));
            Assert.False(GLAccountRequiredFields.IsApproved(false));
            Assert.False(GLAccountRequiredFields.IsApproved(null));
        }

        [Fact]
        public void AccountLevel_CountsSpaceSeparatedParts()
        {
            Assert.Equal(5, GLAccountRequiredFields.AccountLevel("740 01 01 01 01"));
            Assert.Equal(3, GLAccountRequiredFields.AccountLevel("740 01 01"));
            Assert.Equal(0, GLAccountRequiredFields.AccountLevel(""));
        }

        static DataRow AccountRow(int approved)
        {
            DataTable table = new DataTable("Erp_GLAccount");
            table.Columns.Add("IsApproved", typeof(int));
            DataRow row = table.NewRow();
            row["IsApproved"] = approved;
            table.Rows.Add(row);
            return row;
        }
    }
}
