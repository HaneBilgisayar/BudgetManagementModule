using BudgetManagementModule.PresentationModels;
using Xunit;

namespace BudgetManagementModule.Tests
{
    public class ChartShapeTests
    {
        [Fact]
        public void Normalize_KeepsKnownShapes()
        {
            Assert.Equal(ChartShape.Line, ChartShape.Normalize("Çizgi", ChartShape.Bar));
            Assert.Equal(ChartShape.Bar3D, ChartShape.Normalize("3D Bar", ChartShape.Line));
            Assert.Equal(ChartShape.Column3D, ChartShape.Normalize("3D Kolon", ChartShape.Line));
            Assert.Equal(ChartShape.Pie, ChartShape.Normalize("pasta", ChartShape.Line));
            Assert.Equal(ChartShape.Pie3D, ChartShape.Normalize("3D Pasta", ChartShape.Line));
            Assert.Equal(ChartShape.Pyramid3D, ChartShape.Normalize("3D Piramit", ChartShape.Line));
            Assert.Equal(ChartShape.IsoBar, ChartShape.Normalize("İzometrik Bar", ChartShape.Line));
        }

        [Fact]
        public void Normalize_UnknownFallsBack()
        {
            Assert.Equal(ChartShape.Column3D, ChartShape.Normalize("", ChartShape.Column3D));
            Assert.Equal(ChartShape.Line, ChartShape.Normalize("Halka", ChartShape.Line));
        }

        [Fact]
        public void Fallback_GroupUsesLine_OtherChartsUseColumn()
        {
            Assert.Equal(ChartShape.Line, ChartShape.Fallback(true));
            Assert.Equal(ChartShape.Column3D, ChartShape.Fallback(false));
            Assert.True(ChartShape.IsSolid3D(ChartShape.Bar3D));
            Assert.True(ChartShape.IsSolid3D(ChartShape.Pyramid3D));
            Assert.True(ChartShape.IsSolid3D(ChartShape.IsoBar));
            Assert.True(ChartShape.IsOverlay(ChartShape.Dot));
            Assert.False(ChartShape.IsOverlay(ChartShape.Pie));
            Assert.True(ChartShape.IsPie(ChartShape.Pie3D));
            Assert.False(ChartShape.IsPie(ChartShape.Bar3D));
        }
    }
}
