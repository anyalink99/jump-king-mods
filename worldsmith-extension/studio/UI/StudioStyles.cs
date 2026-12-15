using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace WorldsmithExtension.Studio
{
    internal static class StudioStyles
    {
        internal static void Install(ResourceDictionary resources)
        {
            foreach (var key in new[] {SystemColors.MenuBrushKey, SystemColors.ControlBrushKey, SystemColors.WindowBrushKey})
                resources[key] = Ui.Brush(Ui.Body);
            foreach (var key in new[] {SystemColors.MenuTextBrushKey, SystemColors.ControlTextBrushKey, SystemColors.WindowTextBrushKey, SystemColors.HighlightTextBrushKey})
                resources[key] = Ui.Brush(Ui.Text);
            resources[SystemColors.HighlightBrushKey] = Ui.Brush(Ui.Active);
            resources[SystemColors.GrayTextBrushKey] = Ui.Brush(Ui.Muted);
            resources[SystemColors.MenuHighlightBrushKey] = Ui.Brush(Ui.Active);
            resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style TargetType='ComboBoxItem'>
  <Setter Property='Background' Value='#24272D'/>
  <Setter Property='Foreground' Value='#E3E6EB'/>
  <Setter Property='Template'>
   <Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
    <Border Background='{TemplateBinding Background}' Padding='8,5'>
     <ContentPresenter VerticalAlignment='Center'/>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property='IsSelected' Value='True'><Setter Property='Background' Value='#254C4D'/></Trigger>
     <Trigger Property='IsHighlighted' Value='True'><Setter Property='Background' Value='#385458'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value>
  </Setter>
 </Style>
 <Style TargetType='ComboBox'>
  <Setter Property='Foreground' Value='#E3E6EB'/>
  <Setter Property='Background' Value='#191B20'/>
  <Setter Property='MinHeight' Value='26'/>
  <Setter Property='BorderBrush' Value='#434956'/>
  <Setter Property='MaxDropDownHeight' Value='320'/>
  <Setter Property='Template'>
   <Setter.Value>
    <ControlTemplate TargetType='ComboBox'>
     <Grid>
      <Border Name='edge' BorderThickness='1' CornerRadius='3' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}'/>
      <ContentPresenter Name='value' Margin='7,1,25,1' VerticalAlignment='Center' IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
      <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}'>
       <ToggleButton.Template>
        <ControlTemplate TargetType='ToggleButton'>
         <Border Background='Transparent'>
          <TextBlock Text='▾' Foreground='#A4ADBC' Margin='0,0,9,0' HorizontalAlignment='Right' VerticalAlignment='Center'/>
         </Border>
        </ControlTemplate>
       </ToggleButton.Template>
      </ToggleButton>
      <TextBox Name='PART_EditableTextBox' Visibility='Collapsed' Margin='2,1,24,1' Padding='4,0' VerticalContentAlignment='Center' Foreground='{TemplateBinding Foreground}' CaretBrush='#80D8CE' BorderThickness='0' Background='{TemplateBinding Background}' IsReadOnly='{TemplateBinding IsReadOnly}'/>
      <Popup Name='PART_Popup' Placement='Bottom' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False'>
       <Border MinWidth='{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Background='#24272D' BorderBrush='#505864' BorderThickness='1' Padding='2'>
        <ScrollViewer VerticalScrollBarVisibility='Auto' CanContentScroll='True'><ItemsPresenter/></ScrollViewer>
       </Border>
      </Popup>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property='IsEditable' Value='True'>
       <Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/>
       <Setter TargetName='value' Property='Visibility' Value='Collapsed'/>
      </Trigger>
      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#80939D'/></Trigger>
      <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#80D8CE'/></Trigger>
      <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style TargetType='ListBoxItem'>
  <Setter Property='Foreground' Value='#E3E6EB'/>
  <Setter Property='Background' Value='Transparent'/>
  <Setter Property='Padding' Value='6,4'/>
  <Setter Property='Template'>
   <Setter.Value><ControlTemplate TargetType='ListBoxItem'>
    <Border Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}' CornerRadius='2'><ContentPresenter/></Border>
    <ControlTemplate.Triggers>
     <Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' Value='#343841'/></Trigger>
     <Trigger Property='IsSelected' Value='True'><Setter Property='Background' Value='#254C4D'/><Setter Property='Foreground' Value='#80D8CE'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value>
  </Setter>
 </Style>
 <Style TargetType='ContextMenu'>
  <Setter Property='Background' Value='#24272D'/>
  <Setter Property='Foreground' Value='#E3E6EB'/>
  <Setter Property='BorderBrush' Value='#434956'/>
  <Setter Property='Template'>
   <Setter.Value><ControlTemplate TargetType='ContextMenu'>
    <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Padding='4' CornerRadius='4'>
     <ScrollViewer VerticalScrollBarVisibility='Auto' CanContentScroll='True'><ItemsPresenter/></ScrollViewer>
    </Border>
   </ControlTemplate></Setter.Value>
  </Setter>
 </Style>
 <Style TargetType='MenuItem'>
  <Setter Property='Foreground' Value='#E3E6EB'/>
  <Setter Property='Background' Value='#24272D'/>
  <Setter Property='Template'>
   <Setter.Value><ControlTemplate TargetType='MenuItem'>
    <Border Name='row' Background='{TemplateBinding Background}' Padding='5,5' CornerRadius='2'>
     <Grid>
      <Grid.ColumnDefinitions><ColumnDefinition Width='17'/><ColumnDefinition Width='*'/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
      <TextBlock Name='tick' Visibility='Hidden' Text='✓' Foreground='#80D8CE'/>
      <ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True'/>
      <TextBlock Grid.Column='2' Foreground='#A4ADBC' Margin='18,0,3,0' Text='{TemplateBinding InputGestureText}'/>
      <TextBlock Grid.Column='2' HorizontalAlignment='Right' Name='arrow' Visibility='Hidden' Text='›'/>
      <Popup Name='PART_Popup' Placement='Right' HorizontalOffset='-3' IsOpen='{TemplateBinding IsSubmenuOpen}' AllowsTransparency='True' Focusable='False'>
       <Border Background='#24272D' BorderBrush='#434956' BorderThickness='1' Padding='4' CornerRadius='3'><ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer></Border>
      </Popup>
     </Grid>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property='HasItems' Value='True'><Setter TargetName='arrow' Property='Visibility' Value='Visible'/></Trigger>
     <Trigger Property='IsChecked' Value='True'><Setter TargetName='tick' Property='Visibility' Value='Visible'/></Trigger>
     <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#254C4D'/></Trigger>
     <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value>
  </Setter>
 </Style>
</ResourceDictionary>"));
        }
    }
}
