using System.Windows;
using BudgetManagementModule.Services;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    public class ArchiveSalesPM : ArchiveListPM
    {
        public ArchiveSalesPM(IContainerExtension container) : base(container, PriorActualService.Sales) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = PriorActualService.Sales;
            base._view_Loaded(sender, e);
            PmTitle = Text("Satış Fiili Tanımları");
        }
    }

    public class ArchiveExpensePM : ArchiveListPM
    {
        public ArchiveExpensePM(IContainerExtension container) : base(container, PriorActualService.Expense) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = PriorActualService.Expense;
            base._view_Loaded(sender, e);
            PmTitle = Text("Muhasebe Gider Fiili");
        }
    }

    public class ArchiveIncomePM : ArchiveListPM
    {
        public ArchiveIncomePM(IContainerExtension container) : base(container, PriorActualService.Income) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = PriorActualService.Income;
            base._view_Loaded(sender, e);
            PmTitle = Text("Muhasebe Gelir Fiili");
        }
    }

    public class ArchiveForexPM : ArchiveListPM
    {
        public ArchiveForexPM(IContainerExtension container) : base(container, PriorActualService.Forex) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = PriorActualService.Forex;
            base._view_Loaded(sender, e);
            PmTitle = Text("Ortalama Döviz Kuru Fiili");
        }
    }

    public class YearCompareCariPM : YearComparePM
    {
        public YearCompareCariPM(IContainerExtension container) : base(container, YearCompareService.CustomerTonnage) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.CustomerTonnage;
            base._view_Loaded(sender, e);
            PmTitle = Text("Cari Hesap Tonaj Karşılaştırma");
        }
    }

    public class YearCompareResultPM : YearComparePM
    {
        public YearCompareResultPM(IContainerExtension container) : base(container, YearCompareService.CompareResult) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.CompareResult;
            base._view_Loaded(sender, e);
            PmTitle = Text("Karşılaştırma Sonuçları");
        }
    }

    public class YearCompareBookPM : YearComparePM
    {
        public YearCompareBookPM(IContainerExtension container) : base(container, YearCompareService.Workbook) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.Workbook;
            base._view_Loaded(sender, e);
            PmTitle = Text("Rapor Kitabı");
        }
    }

    public class YearCompareCostPM : YearComparePM
    {
        public YearCompareCostPM(IContainerExtension container) : base(container, YearCompareService.CostCenter) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.CostCenter;
            base._view_Loaded(sender, e);
            PmTitle = Text("Masraf Yeri Yıl Kıyası");
        }
    }

    public class YearCompareProjectPM : YearComparePM
    {
        public YearCompareProjectPM(IContainerExtension container) : base(container, YearCompareService.Project) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.Project;
            base._view_Loaded(sender, e);
            PmTitle = Text("Proje Yıl Kıyası");
        }
    }

    public class YearCompareAccountPM : YearComparePM
    {
        public YearCompareAccountPM(IContainerExtension container) : base(container, YearCompareService.ExpenseAccount) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.ExpenseAccount;
            base._view_Loaded(sender, e);
            PmTitle = Text("Gider Hesap Yıl Kıyası");
        }
    }

    public class YearCompareIncomePM : YearComparePM
    {
        public YearCompareIncomePM(IContainerExtension container) : base(container, YearCompareService.Income) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.Income;
            base._view_Loaded(sender, e);
            PmTitle = Text("Satış Gelir");
        }
    }

    public class YearCompareSalesPM : YearComparePM
    {
        public YearCompareSalesPM(IContainerExtension container) : base(container, YearCompareService.SalesTonnage) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.SalesTonnage;
            base._view_Loaded(sender, e);
            PmTitle = Text("Satış Tonaj Yıl Kıyası");
        }
    }

    public class YearCompareGroupPM : YearComparePM
    {
        public YearCompareGroupPM(IContainerExtension container) : base(container, YearCompareService.MainGroup) { }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            Kind = YearCompareService.MainGroup;
            base._view_Loaded(sender, e);
            PmTitle = Text("Ana Grup Gider Yıl Kıyası");
        }
    }
}
