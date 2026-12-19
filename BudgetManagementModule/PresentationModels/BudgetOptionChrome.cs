using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using LiveCore.Desktop.UI.Controls;
using Sentez.Common.Commands;
using Sentez.Common.InformationMessages;
using Sentez.Common.Report;
using Sentez.Localization;

namespace BudgetManagementModule.PresentationModels
{
    /// <summary>
    /// Liste Seçenekleri, Mizan Rapor Seçenekleri ile aynı genişliktedir. Panel 240, başlık 75, kutu 120.
    /// Kayıtlı dock yerleşimi bu genişliği ezmesin diye yükleme bittikten sonra yeniden uygulanır.
    /// </summary>
    public static class BudgetOptionChrome
    {
        const double CaptionWidth = 75d;
        /// <summary>Views/BudgetSideChrome.xaml içindeki BudgetSideWidth ile aynıdır.</summary>
        public const double PanelWidth = 240d;

        static OptionsTemplateSelector _selector;
        static bool _installed;
        static bool _installWarned;
        static bool _applyWarned;

        public static void Install()
        {
            if (_installed || Application.Current == null)
                return;
            try
            {
                Application.Current.Resources["OptionsTemplateSelector"] = Selector();
                _installed = true;
            }
            catch (Exception ex)
            {
                _selector = null;
                if (_installWarned)
                    return;
                _installWarned = true;
                string message = SLanguage.GetString("Liste seçenekleri yerleşimi kurulamadı.") + " " + ex.GetType().Name + ": " + ex.Message;
                SysMng.Instance?.ActWndMng?.ShowMsg(message, ConstantStr.Warning);
            }
        }

        public static void Apply(DependencyObject root)
        {
            if (root == null)
                return;
            foreach (TreeView tree in Find<TreeView>(root))
            {
                if (tree.ItemTemplateSelector is OptionsTemplateSelector)
                    tree.ItemTemplateSelector = Selector();
            }
            MonthOptionMark.Watch(root);
            foreach (LiveLayoutPanel panel in Find<LiveLayoutPanel>(root))
            {
                if (panel.Name == "WorkListOptionsPanel")
                {
                    panel.ItemWidth = new GridLength(PanelWidth);
                    continue;
                }
                panel.ShowCaption = false;
            }
        }

        public static void ApplyLater(object root)
        {
            try
            {
                DependencyObject visual = root as DependencyObject;
                Apply(visual);
                DispatcherObject source = root as DispatcherObject;
                if (source == null)
                    return;
                source.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        Apply(visual);
                    }
                    catch (Exception ex)
                    {
                        WarnApply(ex);
                    }
                }), DispatcherPriority.ApplicationIdle);
            }
            catch (Exception ex)
            {
                WarnApply(ex);
            }
        }

        static void WarnApply(Exception ex)
        {
            if (_applyWarned || ex == null)
                return;
            _applyWarned = true;
            string message = SLanguage.GetString("Liste seçenekleri yerleşimi uygulanamadı.") + " " + ex.GetType().Name + ": " + ex.Message;
            SysMng.Instance?.ActWndMng?.ShowMsg(message, ConstantStr.Warning);
        }

        static OptionsTemplateSelector Selector()
        {
            if (_selector != null)
                return _selector;
            ResourceDictionary dictionary = (ResourceDictionary)XamlReader.Parse(TemplateXaml());
            _selector = (OptionsTemplateSelector)dictionary["BudgetOptionsTemplateSelector"];
            return _selector;
        }

        static string TemplateXaml()
        {
            string caption = CaptionWidth.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string assembly = typeof(ChartSeriesColors).Assembly.GetName().Name;
            return @"
<ResourceDictionary
    xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml""
    xmlns:dxe=""http://schemas.devexpress.com/winfx/2008/xaml/editors""
    xmlns:report=""clr-namespace:Sentez.Common.Report;assembly=LiveCore""
    xmlns:live=""clr-namespace:LiveCore.Desktop.UI.Controls;assembly=LiveCore.Desktop""
    xmlns:series=""clr-namespace:BudgetManagementModule.PresentationModels;assembly=" + assembly + @""">
    <Style x:Key=""BudgetOpsCaption"" TargetType=""TextBlock"">
        <Setter Property=""FontWeight"" Value=""Bold""/>
        <Setter Property=""Width"" Value=""" + caption + @"""/>
        <Setter Property=""TextWrapping"" Value=""Wrap""/>
        <Setter Property=""VerticalAlignment"" Value=""Center""/>
    </Style>
    <HierarchicalDataTemplate ItemsSource=""{Binding Children}"" x:Key=""BudgetOpsCheckBoxTemplate"">
        <StackPanel Orientation=""Horizontal"" Visibility=""{Binding Path=Visibility}"">
            <Button Width=""14"" Height=""14"" MinWidth=""14"" MinHeight=""14"" Margin=""0,0,6,0"" Padding=""0""
                    VerticalAlignment=""Center"" HorizontalAlignment=""Left"" Cursor=""Hand"" Focusable=""False""
                    ToolTip=""Renk seç""
                    series:SeriesSwatch.Key=""{Binding Name}"">
                <Button.Style>
                    <Style TargetType=""Button"">
                        <Setter Property=""Visibility"" Value=""Collapsed""/>
                        <Setter Property=""Template"">
                            <Setter.Value>
                                <ControlTemplate TargetType=""Button"">
                                    <Border Background=""{TemplateBinding Background}"" BorderBrush=""#64748B"" BorderThickness=""1"" CornerRadius=""2""/>
                                </ControlTemplate>
                            </Setter.Value>
                        </Setter>
                        <Style.Triggers>
                            <DataTrigger Binding=""{Binding Name}"" Value=""YB"">
                                <Setter Property=""Visibility"" Value=""Visible""/>
                                <Setter Property=""Background"" Value=""{Binding Source={x:Static series:ChartSeriesColors.Current}, Path=Budget}""/>
                            </DataTrigger>
                            <DataTrigger Binding=""{Binding Name}"" Value=""YR"">
                                <Setter Property=""Visibility"" Value=""Visible""/>
                                <Setter Property=""Background"" Value=""{Binding Source={x:Static series:ChartSeriesColors.Current}, Path=Reel}""/>
                            </DataTrigger>
                            <DataTrigger Binding=""{Binding Name}"" Value=""CB"">
                                <Setter Property=""Visibility"" Value=""Visible""/>
                                <Setter Property=""Background"" Value=""{Binding Source={x:Static series:ChartSeriesColors.Current}, Path=CompareBudget}""/>
                            </DataTrigger>
                            <DataTrigger Binding=""{Binding Name}"" Value=""CR"">
                                <Setter Property=""Visibility"" Value=""Visible""/>
                                <Setter Property=""Background"" Value=""{Binding Source={x:Static series:ChartSeriesColors.Current}, Path=CompareReel}""/>
                            </DataTrigger>
                        </Style.Triggers>
                    </Style>
                </Button.Style>
            </Button>
            <CheckBox Height=""Auto"" Width=""Auto"" BorderThickness=""0"" Content=""{Binding Caption}""
                      IsChecked=""{Binding Path=IsChecked, Mode=TwoWay}""/>
        </StackPanel>
    </HierarchicalDataTemplate>
    <HierarchicalDataTemplate ItemsSource=""{Binding Children}"" x:Key=""BudgetOpsRadioButtonTemplate"">
        <RadioButton Height=""Auto"" Width=""Auto"" BorderThickness=""0"" Content=""{Binding Caption}""
                     Visibility=""{Binding Path=Visibility}"" IsChecked=""{Binding Path=IsChecked, Mode=TwoWay}""/>
    </HierarchicalDataTemplate>
    <DataTemplate x:Key=""BudgetOpsComboBoxTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <ComboBox Width=""120"" ItemsSource=""{Binding Items}"" SelectedIndex=""{Binding Path=selindex}""
                      SelectedItem=""{Binding Path=selectedItem}"" DisplayMemberPath=""Display""
                      Visibility=""{Binding Path=Visibility}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsCheckedComboBoxTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <live:LiveCheckedComboBoxEdit Width=""120"" ItemsSource=""{Binding Items}"" SelectedIndex=""{Binding Path=selindex}""
                              EditValue=""{Binding Path=selectedItem}"" DisplayMember=""Display""
                              Visibility=""{Binding Path=Visibility}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsMaskEditorTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <TextBox Width=""120"" Name=""opmask"" Text=""{Binding Path=selectedItem}"" Visibility=""{Binding Path=Visibility}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsTextEditorTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <TextBox Width=""120"" Text=""{Binding Path=selectedItem}"" Visibility=""{Binding Path=Visibility}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsDateEditorTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <dxe:DateEdit MaskType=""DateTimeAdvancingCaret"" Width=""120"" MaskUseAsDisplayFormat=""True""
                          Visibility=""{Binding Path=Visibility}"" AllowNullInput=""True""
                          EditValue=""{Binding Path=selectedItem}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsTimeEditorTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <dxe:DateEdit MaskType=""DateTimeAdvancingCaret"" Mask=""t"" Width=""120"" MaskUseAsDisplayFormat=""True""
                          Visibility=""{Binding Path=Visibility}"" AllowNullInput=""True""
                          EditValue=""{Binding Path=selectedItem}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsDateTimeEditorTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <dxe:DateEdit MaskType=""DateTimeAdvancingCaret"" Mask=""dd.MM.yyyy HH:mm:ss"" Width=""130"" MaskUseAsDisplayFormat=""True""
                          Visibility=""{Binding Path=Visibility}"" AllowNullInput=""True""
                          EditValue=""{Binding Path=selectedItem}"" VerticalAlignment=""Center""/>
        </StackPanel>
    </DataTemplate>
    <DataTemplate x:Key=""BudgetOpsLiveLookUpEditTemplate"">
        <StackPanel Orientation=""Horizontal"">
            <TextBlock Style=""{StaticResource BudgetOpsCaption}"" Text=""{Binding Caption}""/>
            <live:LiveLookUpEdit Width=""120"" Text=""{Binding selectedItem}"" EditMode=""TextMode""
                                 WorkListName=""{Binding WorkListName}"" Visibility=""{Binding Path=Visibility}""/>
        </StackPanel>
    </DataTemplate>
    <HierarchicalDataTemplate ItemsSource=""{Binding Children}"" x:Key=""BudgetOpsGroupHeaderTemplate"">
        <TextBlock FontWeight=""Bold"" Text=""{Binding Caption}"" TextWrapping=""Wrap"" Focusable=""False""/>
    </HierarchicalDataTemplate>
    <report:OptionsTemplateSelector x:Key=""BudgetOptionsTemplateSelector""
        OpsCheckBoxTemplate=""{StaticResource BudgetOpsCheckBoxTemplate}""
        OpsRadioButtonTemplate=""{StaticResource BudgetOpsRadioButtonTemplate}""
        OpsComboBoxTemplate=""{StaticResource BudgetOpsComboBoxTemplate}""
        OpsCheckedComboBoxTemplate=""{StaticResource BudgetOpsCheckedComboBoxTemplate}""
        OpsMaskEditorTemplate=""{StaticResource BudgetOpsMaskEditorTemplate}""
        OpsTextEditorTemplate=""{StaticResource BudgetOpsTextEditorTemplate}""
        OpsGroupHeaderTemplate=""{StaticResource BudgetOpsGroupHeaderTemplate}""
        OpsDateEditorTemplate=""{StaticResource BudgetOpsDateEditorTemplate}""
        OpsTimeEditorTemplate=""{StaticResource BudgetOpsTimeEditorTemplate}""
        OpsDateTimeEditorTemplate=""{StaticResource BudgetOpsDateTimeEditorTemplate}""
        OpsLiveLookUpEditTemplate=""{StaticResource BudgetOpsLiveLookUpEditTemplate}""/>
</ResourceDictionary>";
        }

        static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null)
                yield break;
            int count;
            try
            {
                count = VisualTreeHelper.GetChildrenCount(root);
            }
            catch (InvalidOperationException)
            {
                yield break;
            }
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T match)
                    yield return match;
                foreach (T nested in Find<T>(child))
                    yield return nested;
            }
        }
    }
}
