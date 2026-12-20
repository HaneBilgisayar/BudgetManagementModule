using BudgetManagementModule.Services;
using Sentez.Common.PresentationModels;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace BudgetManagementModule.PresentationModels
{
    public partial class BudgetManagementParameterPM : PMDesktop
    {
        public sealed class ReceiptSeriesRow : INotifyPropertyChanged
        {
            public int ParameterId { get; set; }
            public short BudgetType { get; set; }

            string _title;
            public string Title
            {
                get { return _title; }
                set { _title = value; Changed(); }
            }

            string _series;
            public string Series
            {
                get { return _series; }
                set { _series = value; Changed(); }
            }

            public string TypeText
            {
                get { return BudgetType.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            }

            public event PropertyChangedEventHandler PropertyChanged;

            void Changed([CallerMemberName] string name = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public sealed class SectionColorRow : INotifyPropertyChanged
        {
            public int ParameterId { get; set; }

            public bool Bold { get; set; }

            public FontWeight SampleWeight
            {
                get { return Bold ? FontWeights.Bold : FontWeights.Normal; }
            }

            string _title;
            public string Title
            {
                get { return _title; }
                set
                {
                    _title = value;
                    Changed();
                }
            }

            string _back;
            public string Back
            {
                get { return _back; }
                set { SetColor(ref _back, value, nameof(Back), nameof(BackColor), nameof(BackBrush)); }
            }

            string _fore;
            public string Fore
            {
                get { return _fore; }
                set { SetColor(ref _fore, value, nameof(Fore), nameof(ForeColor), nameof(ForeBrush)); }
            }

            public Brush BackBrush { get { return BrushOf(_back); } }

            public Brush ForeBrush { get { return BrushOf(_fore); } }

            bool _sync;

            public Color BackColor
            {
                get { return Media(_back); }
                set { Apply(value, nameof(BackColor), hex => Back = hex); }
            }

            public Color ForeColor
            {
                get { return Media(_fore); }
                set { Apply(value, nameof(ForeColor), hex => Fore = hex); }
            }

            void Apply(Color value, string colorName, Action<string> store)
            {
                if (_sync)
                    return;
                if (value.A == 0)
                {
                    _sync = true;
                    Changed(colorName);
                    _sync = false;
                    return;
                }
                store(Hex(value));
            }

            void SetColor(ref string field, string value, string textName, string colorName, string brushName)
            {
                if (field == value)
                    return;
                field = value;
                Changed(textName);
                Changed(colorName);
                Changed(brushName);
            }

            static Brush BrushOf(string hex)
            {
                SolidColorBrush brush = new SolidColorBrush(Media(hex));
                brush.Freeze();
                return brush;
            }

            static Color Media(string hex)
            {
                string color = ReportSectionPaint.ColorOf(hex) ?? "#FFFFFF";
                return (Color)ColorConverter.ConvertFromString(color);
            }

            static string Hex(Color color)
            {
                return string.Format(System.Globalization.CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
            }

            public event PropertyChangedEventHandler PropertyChanged;

            void Changed([CallerMemberName] string name = null)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        public sealed class FormulaOperand : INotifyPropertyChanged
        {
            public string Code { get; set; }
            public string Display { get; set; }

            bool _used;
            public bool Used
            {
                get { return _used; }
                set
                {
                    if (_used == value)
                        return;
                    _used = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Used)));
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;
        }

        sealed class SectionColorPickCommand : ICommand
        {
            readonly Action<object> _execute;

            public SectionColorPickCommand(Action<object> execute)
            {
                _execute = execute;
            }

            public bool CanExecute(object parameter)
            {
                return true;
            }

            public void Execute(object parameter)
            {
                _execute(parameter);
            }

            public event EventHandler CanExecuteChanged { add { } remove { } }
        }

        sealed class FormOwner : System.Windows.Forms.IWin32Window
        {
            public IntPtr Handle { get; }

            public FormOwner(IntPtr handle)
            {
                Handle = handle;
            }
        }
    }
}
