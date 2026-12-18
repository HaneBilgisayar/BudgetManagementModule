using System.Data;
using System.Windows;
using BudgetManagementModule.Common;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Bütçe tipleri: modülde kullanılan tiplerin salt okunur listesi.
    /// </summary>
    public class BudgetTypeListPM : BudgetPMBase
    {
        public DataTable Types { get; private set; }

        public DataView TypesView => Types?.DefaultView;

        public BudgetTypeListPM(IContainerExtension container)
            : base(container)
        {
        }

        public override void Init()
        {
            base.Init();
            Types = new DataTable("BudgetTypes");
            Types.Columns.Add("BudgetType", typeof(short));
            Types.Columns.Add("TypeName", typeof(string));
            Types.Columns.Add("Explanation", typeof(string));
            Types.Rows.Add(BudgetManagementConsts.SalesBudgetType, Text("Satış Bütçesi"), Text("Satış (tonaj) bütçe fişleri. Live Satış Bütçe Tanımları ekranından girilir."));
            Types.Rows.Add(BudgetManagementConsts.GLAccountBudgetType, Text("Muhasebe Bütçesi"), Text("Gider ve gelir bütçesi. Gelir GL, gider GD numaralı başlıklarda tutulur."));
            Types.Rows.Add(BudgetManagementConsts.PersonnelBudgetType, Text("Personel Bütçesi"), Text("Personel gideri. Ay numarası yyyyAA. Tutar ve kişi sayısı aynı satırdadır."));
            Types.Rows.Add(BudgetManagementConsts.ForexBudgetType, Text("Döviz Kuru Bütçesi"), Text("Bütçede kullanılan dövizlerin aylık ortalama kur tahmini."));
            Types.Rows.Add(BudgetManagementConsts.FixedAssetBudgetType, Text("Sabit Kıymet Bütçe Tanımları"), Text("Sabit kıymet amortisman bütçesi. Sabit Kıymet Bütçe ekranından SKB0yyyyMM numaralı fişlere yazılır."));
            Types.Rows.Add(BudgetManagementConsts.CoverBudgetType, Text("Bütçe Kapak"), Text("Bütçe ana grup kartında açılır. Masraf yeri kartındaki bütçe rapor kartı bu tipteki grupları listeler."));
            Types.Rows.Add(BudgetManagementConsts.OtherBudgetType, Text("Diğer"), Text("Diğer bütçe kayıtları."));
            OnPropertyChanged(nameof(TypesView));
        }

        public override void _view_Loaded(object sender, RoutedEventArgs e)
        {
            base._view_Loaded(sender, e);
            PmTitle = Text("Bütçe Tipleri");
            FCtrl<LiveGridControl>("gridBudgetTypes")?.Restore_Layout();
        }
    }
}
