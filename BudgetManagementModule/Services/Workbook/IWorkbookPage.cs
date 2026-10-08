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

        public static readonly IReadOnlyList<IWorkbookPage> All = new List<IWorkbookPage>
        {
            new CoverPage(),
            new ExpensePage(ExpenseView.Group),
            new ExpensePage(ExpenseView.CostCenter),
            new ExpensePage(ExpenseView.Project),
            new ExpensePage(ExpenseView.Account),
            new IncomePage(),
            new PlacePage(),
            new TonajPage(false),
            new TonajPage(true),
            new MainGroupPage(),
            new ComparePage()
        };
    }
}
