using System;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>Grafik Görseli seçenekleri. Liste yazısı ile çizim aynı adı kullanır.</summary>
    public static class ChartShape
    {
        public const string Line = "Çizgi";
        public const string Bar = "Bar";
        public const string Dot = "Nokta";
        public const string Pie = "Pasta";
        public const string Pie3D = "3D Pasta";
        public const string Bar3D = "3D Bar";
        public const string Column3D = "3D Kolon";
        public const string Pyramid3D = "3D Piramit";
        public const string IsoBar = "İzometrik Bar";

        public static readonly string[] All =
        {
            Line, Bar, Dot, Pie, Pie3D, Bar3D, Column3D, Pyramid3D, IsoBar
        };

        public static string Normalize(string shape, string fallback)
        {
            if (string.IsNullOrWhiteSpace(shape))
                return fallback;
            string text = shape.Trim();
            foreach (string item in All)
            {
                if (string.Equals(item, text, StringComparison.OrdinalIgnoreCase))
                    return item;
            }
            return fallback;
        }

        public static bool IsSolid3D(string shape)
        {
            return shape == Bar3D || shape == Column3D || shape == Pyramid3D || shape == IsoBar;
        }

        public static bool IsOverlay(string shape)
        {
            return shape == Line || shape == Bar || shape == Dot;
        }

        public static bool IsPie(string shape)
        {
            return shape == Pie || shape == Pie3D;
        }

        public static string Fallback(bool groupPage)
        {
            return groupPage ? Line : Column3D;
        }
    }
}
