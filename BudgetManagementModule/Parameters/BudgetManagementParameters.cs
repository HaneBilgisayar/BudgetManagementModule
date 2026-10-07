using System;
using Sentez.Common.ModuleBase;
using Sentez.Parameters;

namespace BudgetManagementModule.Parameters
{
    [Serializable]
    [ParameterExplanation("Bütçe Modülü Parametreleri")]
    public class BudgetManagementParameters : ParameterBase, IParameter
    {
        private bool _isBudgetControlActive;
        private byte _budgetControlType;
        private string _personnelAccountPrefix = "740030101";
        private string _expenseAccountPrefixes = "710,720,730,740,750,760,770,780,790";
        private string _incomeAccountPrefix = "6";
        private short _invoiceTonajReceiptType = 138;
        private int _invoiceTonajTradingGroupId = 1;

        [ParameterId(1), DefaultValue(false)]
        public bool IsBudgetControlActive { get { return _isBudgetControlActive; } set { _isBudgetControlActive = value; OnPropertyChanged("IsBudgetControlActive"); } }

        /// <summary>
        /// 0 = Uyar, 1 = Engelle
        /// </summary>
        [ParameterId(2), DefaultValue((byte)0)]
        public byte BudgetControlType { get { return _budgetControlType; } set { _budgetControlType = value; OnPropertyChanged("BudgetControlType"); } }

        [ParameterId(3), DefaultValue("740030101")]
        public string PersonnelAccountPrefix { get { return _personnelAccountPrefix; } set { _personnelAccountPrefix = value; OnPropertyChanged("PersonnelAccountPrefix"); } }

        /// <summary>
        /// Virgülle ayrılmış üç haneli 7xx önekleri.
        /// </summary>
        [ParameterId(4), DefaultValue("710,720,730,740,750,760,770,780,790")]
        public string ExpenseAccountPrefixes { get { return _expenseAccountPrefixes; } set { _expenseAccountPrefixes = value; OnPropertyChanged("ExpenseAccountPrefixes"); } }

        [ParameterId(5), DefaultValue("6")]
        public string IncomeAccountPrefix { get { return _incomeAccountPrefix; } set { _incomeAccountPrefix = value; OnPropertyChanged("IncomeAccountPrefix"); } }

        [ParameterId(6), DefaultValue((short)138)]
        public short InvoiceTonajReceiptType { get { return _invoiceTonajReceiptType; } set { _invoiceTonajReceiptType = value; OnPropertyChanged("InvoiceTonajReceiptType"); } }

        [ParameterId(7), DefaultValue(1)]
        public int InvoiceTonajTradingGroupId { get { return _invoiceTonajTradingGroupId; } set { _invoiceTonajTradingGroupId = value; OnPropertyChanged("InvoiceTonajTradingGroupId"); } }

        public BudgetManagementParameters() : base()
        {
            ModuleId = (int)Modules.ExternalModule37;
        }

        public override IParameter GetNewInstance()
        {
            return new BudgetManagementParameters();
        }
    }
}
