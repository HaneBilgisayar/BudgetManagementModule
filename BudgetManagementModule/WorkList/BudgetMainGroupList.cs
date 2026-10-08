using BudgetManagementModule.Models;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Localization;

namespace BudgetManagementModule.WorkList
{
    public class BudgetMainGroupList : ReportBase
    {
        public override bool CacheResults => true;

        public BudgetMainGroupList(IContainerExtension container)
            : base(container)
        {
            Name = BudgetMainGroupBO.ListName;
            Title = SLanguage.GetString("Bütçe Ana Grupları");
            WorkMode = ReportWorkMode.WorkList;
        }

        public override void Init()
        {
            InitBegin();

            Statement statement = new Statement(BudgetMainGroupBO.TableName);
            statement.AddTable(BudgetMainGroupBO.TableName, "erp_budgetmaingroup");
            statement.SetBaseTable("erp_budgetmaingroup");
            statement.LoadAllFields();
            statement.AddCol("RecId", "erp_budgetmaingroup", "RecId", false);
            statement.AddColMandatory("BudgetGroupCode", "erp_budgetmaingroup", SLanguage.GetString("Grup Kodu"));
            statement.AddColMandatory("BudgetGroupName", "erp_budgetmaingroup", SLanguage.GetString("Grup Adı"));
            statement.AddCol("BudgetType", "erp_budgetmaingroup", SLanguage.GetString("Bütçe Tipi"));
            statement.AddCol("CDType", "erp_budgetmaingroup", SLanguage.GetString("Gelir / Gider"));
            statement.AddCol("IncomeOrderNo", "erp_budgetmaingroup", SLanguage.GetString("Gelir Sıra No"));
            statement.AddCol("ExpenseOrderNo", "erp_budgetmaingroup", SLanguage.GetString("Gider Sıra No"));
            statement.AddCol("Explanation", "erp_budgetmaingroup", SLanguage.GetString("Açıklama"));
            statement.AddColMandatory("InUse", "erp_budgetmaingroup", SLanguage.GetString("Kullanımda"));
            statement.AddMandatoryFilters(activeSession);
            statement.OrderBy("erp_budgetmaingroup", "BudgetGroupCode", OrderByDirection.Ascending);

            AddStatement(statement);
            InitEnd();
        }

        public override object GetResultFieldValue(int row)
        {
            if (!Data.Tables[0].Columns.Contains(GetResultFieldName())) return null;
            return Data.Tables[0].DefaultView[row][GetResultFieldName()];
        }
    }
}
