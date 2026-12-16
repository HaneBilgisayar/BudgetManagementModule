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
        private string _expenseAccountPrefixes = "710,720,730,740,750,760,770,780,790";
        private string _incomeAccountPrefix = "6";
        private short _invoiceTonajReceiptType = 138;
        private int _invoiceTonajTradingGroupId = 1;
        private string _salesServiceSpecialCode = "Bütçe";
        private string _invoiceLineKgColumn = "UD_KG";
        private string _actualTonnageServiceCode = "";
        private int _actualTonnageUnitItemId;
        private string _incomeBudgetSeries = "GL00#####";
        private string _expenseBudgetSeries = "GD00####";
        private int _workingYear;
        private int _personnelBudgetEntryMode = 1;
        private string _budgetCoverRowXml = "";
        private string _actualCoverRowXml = "";
        private string _coverFieldMapXml = "";

        [ParameterId(1), DefaultValue(false)]
        public bool IsBudgetControlActive { get { return _isBudgetControlActive; } set { _isBudgetControlActive = value; OnPropertyChanged("IsBudgetControlActive"); } }

        /// <summary>Virgülle ayrılmış üç haneli 7xx önekleri.</summary>
        [ParameterId(4), DefaultValue("710,720,730,740,750,760,770,780,790")]
        public string ExpenseAccountPrefixes { get { return _expenseAccountPrefixes; } set { _expenseAccountPrefixes = value; OnPropertyChanged("ExpenseAccountPrefixes"); } }

        [ParameterId(5), DefaultValue("6")]
        public string IncomeAccountPrefix { get { return _incomeAccountPrefix; } set { _incomeAccountPrefix = value; OnPropertyChanged("IncomeAccountPrefix"); } }

        [ParameterId(6), DefaultValue((short)138)]
        public short InvoiceTonnageReceiptType { get { return _invoiceTonajReceiptType; } set { _invoiceTonajReceiptType = value; OnPropertyChanged("InvoiceTonnageReceiptType"); } }

        [ParameterId(7), DefaultValue(1)]
        public int InvoiceTonnageTradingGroupId { get { return _invoiceTonajTradingGroupId; } set { _invoiceTonajTradingGroupId = value; OnPropertyChanged("InvoiceTonnageTradingGroupId"); } }

        /// <summary>Satış tonajında listelenecek hizmet kartlarının özel kodu. Boşsa "Bütçe".</summary>
        [ParameterId(8), DefaultValue("Bütçe")]
        public string SalesServiceSpecialCode { get { return _salesServiceSpecialCode; } set { _salesServiceSpecialCode = value; OnPropertyChanged("SalesServiceSpecialCode"); } }

        /// <summary>Fiili kg'nin okunduğu fatura satırı kolon adı. Boşsa UD_KG.</summary>
        [ParameterId(9), DefaultValue("UD_KG")]
        public string InvoiceLineKgColumn { get { return _invoiceLineKgColumn; } set { _invoiceLineKgColumn = value; OnPropertyChanged("InvoiceLineKgColumn"); } }

        /// <summary>Fiili kilogram satırının yazılacağı hizmet kodu. Liste, özel kodu Bütçe veya Budget olan kartlardır.</summary>
        [ParameterId(12), DefaultValue("")]
        public string ActualTonnageServiceCode { get { return _actualTonnageServiceCode; } set { _actualTonnageServiceCode = value; OnPropertyChanged("ActualTonnageServiceCode"); } }

        /// <summary>Seçilen hizmet kartının birim setindeki öndeğer birim. Değer, Erp_ServiceUnitItemSize satırındaki birim kalemidir.</summary>
        [ParameterId(13), DefaultValue(0)]
        public int ActualTonnageUnitItemId { get { return _actualTonnageUnitItemId; } set { _actualTonnageUnitItemId = value; OnPropertyChanged("ActualTonnageUnitItemId"); } }

        /// <summary>Gelir bütçe fiş no başlangıcı. # yıl ve aydır. Örnek GL00#####.</summary>
        [ParameterId(10), DefaultValue("GL00#####")]
        public string IncomeBudgetSeries { get { return _incomeBudgetSeries; } set { _incomeBudgetSeries = value; OnPropertyChanged("IncomeBudgetSeries"); } }

        /// <summary>Gider bütçe fiş no başlangıcı. # yıl ve aydır. Örnek GD00####.</summary>
        [ParameterId(11), DefaultValue("GD00####")]
        public string ExpenseBudgetSeries { get { return _expenseBudgetSeries; } set { _expenseBudgetSeries = value; OnPropertyChanged("ExpenseBudgetSeries"); } }

        /// <summary>Bütçe modülünün açılış yılı. 0 ise bugünün yılı.</summary>
        [ParameterId(26), DefaultValue(0)]
        public int WorkingYear { get { return _workingYear; } set { _workingYear = value; OnPropertyChanged("WorkingYear"); } }

        /// <summary>Puantaj bütçe girişi. 1 proje bazında, 2 departman bazında.</summary>
        [ParameterId(27), DefaultValue(1)]
        public int PersonnelBudgetEntryMode { get { return _personnelBudgetEntryMode; } set { _personnelBudgetEntryMode = value; OnPropertyChanged("PersonnelBudgetEntryMode"); } }

        /// <summary>Bütçe kapak satırları. Değer, CoverRows XML metnidir.</summary>
        [ParameterId(28), DefaultValue("")]
        public string BudgetCoverRowXml { get { return _budgetCoverRowXml; } set { _budgetCoverRowXml = value ?? ""; OnPropertyChanged("BudgetCoverRowXml"); } }

        /// <summary>Fiili kapak satırları. Değer, CoverRows XML metnidir.</summary>
        [ParameterId(29), DefaultValue("")]
        public string ActualCoverRowXml { get { return _actualCoverRowXml; } set { _actualCoverRowXml = value ?? ""; OnPropertyChanged("ActualCoverRowXml"); } }

        /// <summary>Kapak rapor satırının bütçe ve fiili kapak alanı. Değer, CoverFields XML metnidir.</summary>
        [ParameterId(30), DefaultValue("")]
        public string CoverFieldMapXml { get { return _coverFieldMapXml; } set { _coverFieldMapXml = value ?? ""; OnPropertyChanged("CoverFieldMapXml"); } }

        public BudgetManagementParameters() : base()
        {
            ModuleId = (int)Modules.ExternalModule37;
        }

        public override IParameter GetNewInstance()
        {
            return new BudgetManagementParameters();
        }

        /// <summary>Ekran etiketi. Anahtar ParameterId, metin parametre ekranındaki label ile aynıdır.</summary>
        public static string FieldLabel(int parameterId)
        {
            switch (parameterId)
            {
                case 1: return "Bütçe Controlü Yapılsın";
                case 4: return "Gider Bütçe Hesap Önekleri";
                case 5: return "Gelir Bütçe Hesap Öneki";
                case 6: return "Fatura Tonaj Fiş Tipi";
                case 7: return "Fatura Tonaj Cari Ticari Grup No";
                case 8: return "Satış Tonaj Hizmet Özel Kodu";
                case 9: return "Fatura Satırı Kg Kolonu";
                case 10: return "Gelir Bütçe fiş no başlangıç serisi";
                case 11: return "Gider Bütçe fiş no başlangıç serisi";
                case 12: return "Fiili Tonaj Hizmet Kodu";
                case 13: return "Öndeğer Birim";
                case 26: return "Çalışma Yılı";
                case 27: return "Puantaj Bütçe Girişi";
                case 28: return "Bütçe Kapak Satır Tanımı";
                case 29: return "Fiili Kapak Satır Tanımı";
                case 30: return "Kapak Rapor Alan Tanımı";
                default: return null;
            }
        }
    }
}
