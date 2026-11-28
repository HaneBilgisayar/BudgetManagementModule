namespace BudgetManagementModule.Common
{
    public static class BudgetReportCodes
    {
        public const string Genel = "GENEL";
        public const string Icmal = "ICMAL";
        public const string Kapak = "KAPAK";
    }

    public static class BudgetReportLevels
    {
        public const byte Genel = 1;
        public const byte Icmal = 2;
        public const byte Kapak = 3;
    }

    public static class BudgetReportSourceKinds
    {
        public const string Fact = "Fact";
        public const string ReportLine = "ReportLine";
        public const string Formula = "Formula";
    }

    public static class BudgetReportExpandModes
    {
        public const string None = "None";
        public const string ByService = "ByService";
        public const string ByReportCard = "ByReportCard";
        public const string ByAccount = "ByAccount";
        public const string ByMainGroup = "ByMainGroup";
        public const string ByCostCenter = "ByCostCenter";
        public const string ByAccountAndCost = "ByAccountAndCost";
    }

    public static class BudgetReportValueKinds
    {
        public const string Amount = "Amount";
        public const string Quantity = "Quantity";
        public const string ForexRate = "ForexRate";
        public const string Fx = "Fx";
        public const string PerKg = "PerKg";
        public const string Rate = "Rate";
        public const string Share = "Share";
    }

    public static class BudgetReportYearRules
    {
        public const string Sum = "Sum";
        public const string AverageNonZero = "AverageNonZero";
        public const string Recompute = "Recompute";
    }

    public static class BudgetReportLineKinds
    {
        public const string Header = "Header";
        public const string Detail = "Detail";
        public const string Total = "Total";
        public const string Formula = "Formula";
        public const string Internal = "Internal";
    }

    public static class BudgetReportMemberKinds
    {
        public const string MainGroup = "MainGroup";
        public const string CostCenter = "CostCenter";
        public const string Service = "Service";
        public const string Account = "Account";
        public const string Project = "Project";
        public const string ReportCard = "ReportCard";
        public const string Forex = "Forex";
    }

    public static class BudgetReportMeasures
    {
        public const string Amount = "Amount";
        public const string Quantity = "Quantity";
        public const string ForexRate = "ForexRate";
    }

    public static class BudgetReportAccountSides
    {
        public const byte Credit = 0;
        public const byte Debit = 1;
    }

    public static class BudgetReportMarkers
    {
        public const string Hizmet = "Hizmet";
        public const string Gelir = "Gelir";
        public const string MasrafYeri = "MasrafYeri";
        public const string Doviz = "Doviz";
    }

    public static class BudgetReportSections
    {
        public const string Tonaj = "Tonaj";
        public const string Kur = "Kur";
        public const string Gelir = "Gelir";
        public const string Gider = "Gider";
        public const string Sonuc = "Sonuc";
    }
}
