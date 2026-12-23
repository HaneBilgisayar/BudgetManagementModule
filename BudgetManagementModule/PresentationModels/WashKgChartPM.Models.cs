using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace BudgetManagementModule.PresentationModels
{
    public sealed class WashGroup
    {
        public string Title { get; set; }
        public List<WashBar> Bars { get; set; } = new List<WashBar>();
    }

    public sealed class WashTableRow
    {
        public string Caption { get; set; }
        public Brush Brush { get; set; }
        public List<WashTableCell> Cells { get; set; } = new List<WashTableCell>();
    }

    public sealed class WashTableCell
    {
        public string Text { get; set; }
        public Brush Brush { get; set; }
    }

    public sealed class WashBar
    {
        public string Caption { get; set; }
        public string NameLine1 { get; set; }
        public string NameLine2 { get; set; }
        public string ValueText { get; set; }
        public string TableText { get; set; }
        public string CompactText { get; set; }
        public Thickness ValueMargin { get; set; }
        public string Tip { get; set; }
        public decimal Value { get; set; }
        public int SeriesIndex { get; set; }
        public double Height { get; set; }
        public double Share { get; set; }
        public Thickness LabelMargin { get; set; }
        public Brush Brush { get; set; }
        public Brush FrontBrush { get; set; }
        public Brush TopBrush { get; set; }
        public Brush SideBrush { get; set; }
        public Brush FloorBrush { get; set; }
        public Brush GlassBrush { get; set; }
        public Brush CalloutBrush { get; set; }
        public Brush LabelBrush { get; set; }
        public Geometry FrontFace { get; set; }
        public Geometry TopFace { get; set; }
        public Geometry SideFace { get; set; }
        public Geometry GlassFace { get; set; }
        public Geometry FloorFace { get; set; }
        public Geometry TrackFront { get; set; }
        public Geometry TrackTop { get; set; }
        public Geometry TrackSide { get; set; }
    }
}
