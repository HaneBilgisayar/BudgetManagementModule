using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using BudgetManagementModule.Common;
using BudgetManagementModule.Services;
using ClosedXML.Excel;
using DevExpress.Data;
using DevExpress.Data.Filtering;
using DevExpress.Data.Filtering.Helpers;
using DevExpress.Xpf.Core.ConditionalFormatting;
using DevExpress.Xpf.Grid;
using LiveCore.Desktop.UI.Controls;
using Prism.Ioc;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Gelir ve gider hesap kartları: bütçe grup kodu ve etiket kodu satırda açılır listeden değişir.
    /// Kolon süzgeci kimlik yerine kod ve ad kolonlarını listeler. İki ekran da bu sınıfı kullanır.
    /// </summary>

    /// <summary>Bütçe grup ve etiket süzgeci: kod ve ad yan yana.</summary>
    public sealed class AccountLookupFilterPopup : UserControl
    {
        public static readonly DependencyProperty HostProperty = DependencyProperty.Register(
            nameof(Host), typeof(BudgetAccountListPM), typeof(AccountLookupFilterPopup), new PropertyMetadata(null));

        public static readonly DependencyProperty FieldNameProperty = DependencyProperty.Register(
            nameof(FieldName), typeof(string), typeof(AccountLookupFilterPopup), new PropertyMetadata(null));

        List<AccountFilterChoice> _choices = new List<AccountFilterChoice>();
        CheckBox _master;
        TextBox _search;
        bool _mute;
        bool _built;

        public AccountLookupFilterPopup()
        {
            Loaded += OnLoaded;
        }

        public BudgetAccountListPM Host
        {
            get { return (BudgetAccountListPM)GetValue(HostProperty); }
            set { SetValue(HostProperty, value); }
        }

        public string FieldName
        {
            get { return (string)GetValue(FieldNameProperty); }
            set { SetValue(FieldNameProperty, value); }
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (!ReferenceEquals(e.OriginalSource, this))
                return;
            Ensure(Host, FieldName);
        }

        public void Ensure(BudgetAccountListPM host, string field)
        {
            if (_built || host == null || string.IsNullOrEmpty(field))
                return;
            _built = true;
            Build(host, field);
        }

        void Build(BudgetAccountListPM host, string field)
        {
            _choices = host.LookupChoices(field);
            HashSet<int> selected = host.SelectedLookupIds(field);
            foreach (AccountFilterChoice choice in _choices)
                choice.IsChecked = selected == null || selected.Contains(choice.Id);

            _search = new TextBox { Height = 26, VerticalContentAlignment = VerticalAlignment.Center };
            _search.ToolTip = BudgetAccountListPM.Caption("Kod veya ad");
            _master = new CheckBox
            {
                Width = 28,
                VerticalAlignment = VerticalAlignment.Center,
                IsThreeState = true,
                ToolTip = BudgetAccountListPM.Caption("Hepsi")
            };

            DockPanel searchRow = new DockPanel { Margin = new Thickness(8, 8, 8, 4), LastChildFill = true };
            TextBlock searchLabel = new TextBlock
            {
                Text = BudgetAccountListPM.Caption("Ara"),
                Width = 36,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            DockPanel.SetDock(searchLabel, Dock.Left);
            searchRow.Children.Add(searchLabel);
            searchRow.Children.Add(_search);

            DockPanel header = new DockPanel { LastChildFill = true, Margin = new Thickness(8, 0, 16, 0), Height = 28, Background = new SolidColorBrush(Color.FromRgb(245, 245, 245)) };
            DockPanel.SetDock(_master, Dock.Left);
            TextBlock codeHeader = Header(BudgetAccountListPM.Caption("Kod"), 120);
            TextBlock nameHeader = Header(BudgetAccountListPM.Caption("Ad"), double.NaN);
            header.Children.Add(_master);
            header.Children.Add(codeHeader);
            header.Children.Add(nameHeader);

            ListBox list = new ListBox { BorderThickness = new Thickness(0), MaxHeight = 320, Padding = new Thickness(0) };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.ItemContainerStyle = ItemStyle();
            list.ItemTemplate = ItemTemplate();
            ICollectionView view = CollectionViewSource.GetDefaultView(_choices);
            view.Filter = MatchSearch;
            list.ItemsSource = view;

            DockPanel panel = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(searchRow, Dock.Top);
            DockPanel.SetDock(header, Dock.Top);
            panel.Children.Add(searchRow);
            panel.Children.Add(header);
            panel.Children.Add(list);

            Content = new Border
            {
                MinWidth = 480,
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(214, 214, 214)),
                BorderThickness = new Thickness(1),
                Child = panel
            };

            foreach (AccountFilterChoice choice in _choices)
                choice.PropertyChanged += OnChoiceChanged;
            _search.TextChanged += (s, e) => view.Refresh();
            _master.Click += OnMasterClick;
            _mute = true;
            SyncMaster();
            _mute = false;
            _search.Focus();
        }

        static TextBlock Header(string text, double width)
        {
            TextBlock block = new TextBlock
            {
                Text = text,
                Width = width,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(block, Dock.Left);
            return block;
        }

        Style ItemStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 2, 8, 2)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnItemClick)));
            return style;
        }

        static DataTemplate ItemTemplate()
        {
            FrameworkElementFactory dock = new FrameworkElementFactory(typeof(DockPanel));
            dock.SetValue(DockPanel.LastChildFillProperty, true);

            FrameworkElementFactory box = new FrameworkElementFactory(typeof(CheckBox));
            box.SetValue(DockPanel.DockProperty, Dock.Left);
            box.SetValue(FrameworkElement.WidthProperty, 28d);
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.SetBinding(CheckBox.IsCheckedProperty, new Binding(nameof(AccountFilterChoice.IsChecked))
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });

            FrameworkElementFactory code = new FrameworkElementFactory(typeof(TextBlock));
            code.SetValue(DockPanel.DockProperty, Dock.Left);
            code.SetValue(FrameworkElement.WidthProperty, 120d);
            code.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            code.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            code.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            code.SetBinding(TextBlock.TextProperty, new Binding(nameof(AccountFilterChoice.Code)));
            code.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(AccountFilterChoice.Code)));

            FrameworkElementFactory name = new FrameworkElementFactory(typeof(TextBlock));
            name.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            name.SetBinding(TextBlock.TextProperty, new Binding(nameof(AccountFilterChoice.Name)));
            name.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(AccountFilterChoice.Name)));

            dock.AppendChild(box);
            dock.AppendChild(code);
            dock.AppendChild(name);
            return new DataTemplate { VisualTree = dock };
        }

        bool MatchSearch(object item)
        {
            AccountFilterChoice choice = item as AccountFilterChoice;
            if (choice == null)
                return false;
            string text = _search?.Text?.Trim() ?? "";
            if (text.Length == 0)
                return true;
            return choice.Code.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                || choice.Name.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        void OnChoiceChanged(object sender, PropertyChangedEventArgs e)
        {
            if (_mute || e.PropertyName != nameof(AccountFilterChoice.IsChecked))
                return;
            SyncMaster();
            Apply();
        }

        void OnMasterClick(object sender, RoutedEventArgs e)
        {
            if (_mute)
                return;
            bool check = false;
            foreach (AccountFilterChoice choice in _choices)
            {
                if (!choice.IsChecked)
                {
                    check = true;
                    break;
                }
            }
            SetAll(check);
        }

        void OnItemClick(object sender, MouseButtonEventArgs e)
        {
            if (InsideCheckBox(e.OriginalSource as DependencyObject))
                return;
            ListBoxItem item = sender as ListBoxItem;
            AccountFilterChoice choice = item?.DataContext as AccountFilterChoice;
            if (choice == null)
                return;
            choice.IsChecked = !choice.IsChecked;
            e.Handled = true;
        }

        static bool InsideCheckBox(DependencyObject source)
        {
            while (source != null)
            {
                if (source is CheckBox)
                    return true;
                source = VisualTreeHelper.GetParent(source);
            }
            return false;
        }

        void SetAll(bool check)
        {
            _mute = true;
            foreach (AccountFilterChoice choice in _choices)
                choice.IsChecked = check;
            SyncMaster();
            _mute = false;
            Apply();
        }

        void SyncMaster()
        {
            bool all = _choices.Count > 0;
            bool none = true;
            foreach (AccountFilterChoice choice in _choices)
            {
                if (choice.IsChecked)
                    none = false;
                else
                    all = false;
            }
            _mute = true;
            _master.IsChecked = all ? true : none ? false : (bool?)null;
            _mute = false;
        }

        void Apply()
        {
            BudgetAccountListPM host = Host;
            if (host == null || string.IsNullOrEmpty(FieldName))
                return;
            List<int> ids = new List<int>();
            foreach (AccountFilterChoice choice in _choices)
            {
                if (choice.IsChecked)
                    ids.Add(choice.Id);
            }
            host.ApplyLookupFilter(FieldName, ids, _choices.Count);
        }
    }
}
