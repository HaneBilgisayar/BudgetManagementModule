using System;
using System.Data;
using BudgetManagementModule.Common;
using BudgetManagementModule.Models;
using Prism.Ioc;
using Reeb.SqlOM;
using Sentez.Common.Report;
using Sentez.Common.SqlBuilder;
using Sentez.Localization;

namespace BudgetManagementModule.WorkList
{
    /// <summary>
    /// Masraf yeri kartındaki bütçe grubu ve bütçe rapor kartı seçimi.
    /// Listede yalnız kod ve ad kolonları vardır. Seçim kodu döndürür.
    /// </summary>
    public abstract class BudgetMainGroupPickList : ReportBase
    {
        const string Alias = "erp_budgetmaingroup";

        readonly bool _coverOnly;
        string _codeCaption;
        string _nameCaption;

        protected BudgetMainGroupPickList(IContainerExtension container, string name, string title, bool coverOnly)
            : base(container)
        {
            _coverOnly = coverOnly;
            Name = name;
            Title = SLanguage.GetString(title);
            WorkMode = ReportWorkMode.WorkList;
        }

        public override bool CacheResults => false;

        public override void Init()
        {
            InitBegin();

            _codeCaption = SLanguage.GetString("Bütçe Ana Grup Kod");
            _nameCaption = SLanguage.GetString("Adı");

            Statement statement = new Statement(BudgetMainGroupBO.TableName);
            statement.AddTable(BudgetMainGroupBO.TableName, Alias);
            statement.SetBaseTable(Alias);
            statement.LoadAllFields();
            statement.AddCol("RecId", Alias, "RecId", false);
            statement.AddColMandatory("BudgetGroupCode", Alias, _codeCaption);
            statement.AddColMandatory("BudgetGroupName", Alias, _nameCaption);
            statement.AddMandatoryFilters(activeSession);
            if (_coverOnly)
            {
                FilterItem filter = new FilterItem((WhereTermType)0, (SqlDataType)1, (CompareOperator)0, Alias, "BudgetType", null);
                filter.valueList[0] = (int)BudgetManagementConsts.CoverBudgetType;
                statement.AddWhere(filter);
            }
            statement.OrderBy(Alias, "BudgetGroupCode", OrderByDirection.Ascending);

            AddStatement(statement);
            InitEnd();
        }

        public override object GetResultFieldValue(int row)
        {
            if (Data == null || Data.Tables.Count == 0 || row < 0)
                return null;
            DataView view = Data.Tables[0].DefaultView;
            if (row >= view.Count)
                return null;

            string requested = GetResultFieldName();
            if (Has(view, requested))
                return view[row][requested];
            if (IsCodeRequest(requested) && Has(view, _codeCaption))
                return view[row][_codeCaption];
            if (Has(view, "BudgetGroupCode"))
                return view[row]["BudgetGroupCode"];
            if (Has(view, _codeCaption))
                return view[row][_codeCaption];
            return null;
        }

        static bool Has(DataView view, string column)
        {
            return !string.IsNullOrEmpty(column) && view.Table.Columns.Contains(column);
        }

        static bool IsCodeRequest(string requested)
        {
            if (string.IsNullOrEmpty(requested))
                return false;
            return requested.IndexOf("Code", StringComparison.OrdinalIgnoreCase) >= 0
                || requested.IndexOf("Kod", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public class BudgetGroupPickList : BudgetMainGroupPickList
    {
        public const string ListName = "BudgetCostCenterGroupPickList";

        public BudgetGroupPickList(IContainerExtension container)
            : base(container, ListName, "Bütçe Ana Grup", false)
        {
        }
    }

    public class BudgetReportCardPickList : BudgetMainGroupPickList
    {
        public const string ListName = "BudgetCostCenterReportPickList";

        public BudgetReportCardPickList(IContainerExtension container)
            : base(container, ListName, "Bütçe Rapor Kartı", true)
        {
        }
    }
}
