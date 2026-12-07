using System.Collections.Generic;
using System.Data;

namespace BudgetManagementModule.Services.Workbook
{
    /// <summary>Rapor kitabının bir sekmesi: kendi varsayılan dönemi, görünür seçenekleri ve tablo kurucusu.</summary>
    public interface IWorkbookPage
    {
        string Key { get; }
        string Title { get; }
        WorkbookSpan DefaultSpan { get; }
        WorkbookFeatures Features { get; }
        WorkbookTheme Theme { get; }
        WorkbookResult Build(WorkbookContext context);
    }

    /// <summary>Hücre düzenleme destekleyen sayfa (Ana Grup Bazında Gider Çeşidi).</summary>
    public interface IWorkbookEditor
    {
        bool CanEdit(WorkbookContext context, DataRow row, string field);

        /// <summary>Başarıda null, hata halinde mesaj döner.</summary>
        string Save(WorkbookContext context, DataRow row, string field, decimal value);
    }

    /// <summary>Grup satırını daraltıp açabilen sayfa.</summary>
    public interface IWorkbookToggle
    {
        bool Toggle(WorkbookContext context, DataRow row);
    }

    public static class WorkbookPages
    {
        public const string CoverKey = "cover";
        public const string CoverIcmalKey = "cover.icmal";

        public static readonly IReadOnlyList<IWorkbookPage> All = new List<IWorkbookPage>
        {
            new CoverIcmalPage(),
            new CoverPage(),
            new AntBudgetPage(AntBudgetKind.Grup),
            new AntBudgetPage(AntBudgetKind.Yonetim),
            new AntBudgetPage(AntBudgetKind.Hizmet740),
            new AntBudgetPage(AntBudgetKind.Satis),
            new ExpensePage(ExpenseView.Group),
            new ExpensePage(ExpenseView.CostCenter),
            new ExpensePage(ExpenseView.Project),
            new ExpensePage(ExpenseView.Account),
            new IncomePage(),
            new PlacePage(),
            new TonnagePage(false),
            new TonnagePage(true),
            new MainGroupPage(),
            new ComparePage()
        };
    }
}
