using System.Windows.Media;

namespace BudgetManagementModule.PresentationModels
{
    public partial class YearComparePM : BudgetPMBase
    {
        public sealed class YearCompareKind
        {
            public YearCompareKind(int kind, string title, Geometry icon)
            {
                Kind = kind;
                Title = title;
                Icon = icon;
            }

            public int Kind { get; }
            public string Title { get; }
            public Geometry Icon { get; }
        }

        static Geometry Mark(string data)
        {
            Geometry geometry = Geometry.Parse(data);
            geometry.Freeze();
            return geometry;
        }

        static readonly Geometry IconCover = Mark("M3.5,2 H9.2 L13,5.8 V14 H3.5 Z M9.2,2 V5.8 H13 M5.5,8.2 H11 M5.5,11 H11");
        static readonly Geometry IconCompare = Mark("M3,4 H7 V13 H3 Z M9,7 H13 V13 H9 Z");
        static readonly Geometry IconExpense = Mark("M2.5,2.5 H13.5 V13.5 H2.5 Z M2.5,6 H13.5 M6,6 V13.5");
        static readonly Geometry IconIncome = Mark("M2.4,11.6 L6.2,7.4 L8.8,9.6 L13.6,4.2 M10.2,4.2 H13.6 V7.6");
        static readonly Geometry IconPlace = Mark("M8,1.6 C5.1,1.6 2.8,3.8 2.8,6.5 C2.8,9.8 8,14.6 8,14.6 C8,14.6 13.2,9.8 13.2,6.5 C13.2,3.8 10.9,1.6 8,1.6 Z M8,6.5 m-1.6,0 a1.6,1.6 0 1 0 3.2,0 a1.6,1.6 0 1 0 -3.2,0");
        static readonly Geometry IconGroup = Mark("M2,5 L8,2 L14,5 L8,8 Z M2.5,9.2 L8,12.2 L13.5,9.2 M2.5,12 L8,15 L13.5,12");
        static readonly Geometry IconCost = Mark("M3.2,3.2 H8.4 L13.2,8 L8,13.2 L3.2,8.4 Z M6.1,6.1 m-0.9,0 a0.9,0.9 0 1 0 1.8,0 a0.9,0.9 0 1 0 -1.8,0");
        static readonly Geometry IconProject = Mark("M2.2,14.2 V7.2 L8,2.6 L13.8,7.2 V14.2 H2.2 M6,14.2 V9.6 H10 V14.2");
        static readonly Geometry IconSales = Mark("M8,2.2 V13.8 M5.2,4.6 H9.6 A2.2,2.2 0 0 1 9.6,9 H6.2 A2.2,2.2 0 0 0 6.2,13.4 H11");
        static readonly Geometry IconTonnage = Mark("M2.4,5.2 L8,2.2 L13.6,5.2 L8,8.2 Z M2.4,5.2 V10.8 L8,13.8 L13.6,10.8 V5.2 M8,8.2 V13.8");
        static readonly Geometry IconForex = Mark("M2,4.8 H12.2 M9.2,2.2 L12.4,4.8 L9.2,7.4 M14,11.2 H3.8 M6.8,8.6 L3.6,11.2 L6.8,13.8");
    }
}
