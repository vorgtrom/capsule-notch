using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;

namespace Capsule
{
    // Capsule's scroll bar, in place of Windows' wide white one: a thin rounded thumb, no arrows and no track. Its one grey
    // stands out on every look, dark and light, so it needs no redrawing when the theme changes.
    public static class ScrollBars
    {
        public const double Size = 10;

        // The 48 is the arrow button's height, which WPF halves for the shortest thumb: 24.
        const string Xaml = @"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       xmlns:s='clr-namespace:System;assembly=mscorlib' TargetType='ScrollBar'>
  <Style.Resources>
    <Style x:Key='Page' TargetType='RepeatButton'>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='IsTabStop' Value='False'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter>
    </Style>
    <ControlTemplate x:Key='Thumb' TargetType='Thumb'>
      <Border Background='Transparent'><Border x:Name='Bar' Background='#808084' CornerRadius='2' Width='4' Margin='0,2'/></Border>
      <ControlTemplate.Triggers>
        <DataTrigger Binding='{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollBar}}' Value='True'>
          <Setter TargetName='Bar' Property='Width' Value='6'/><Setter TargetName='Bar' Property='CornerRadius' Value='3'/>
        </DataTrigger>
        <Trigger Property='IsDragging' Value='True'>
          <Setter TargetName='Bar' Property='Width' Value='6'/><Setter TargetName='Bar' Property='CornerRadius' Value='3'/>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate>
    <ControlTemplate x:Key='SideThumb' TargetType='Thumb'>
      <Border Background='Transparent'><Border Background='#808084' CornerRadius='2' Height='4' Margin='2,0'/></Border>
    </ControlTemplate>
  </Style.Resources>
  <Setter Property='Width' Value='10'/>
  <Setter Property='MinWidth' Value='10'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ScrollBar'>
        <Border Background='Transparent'>
          <Track x:Name='PART_Track' IsDirectionReversed='True'>
            <Track.Resources><s:Double x:Key='{x:Static SystemParameters.VerticalScrollBarButtonHeightKey}'>48</s:Double></Track.Resources>
            <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Page}'/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Page}'/></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb Template='{StaticResource Thumb}'/></Track.Thumb>
          </Track>
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
  <Style.Triggers>
    <Trigger Property='Orientation' Value='Horizontal'>
      <Setter Property='Width' Value='Auto'/>
      <Setter Property='MinWidth' Value='0'/>
      <Setter Property='Height' Value='10'/>
      <Setter Property='MinHeight' Value='10'/>
      <Setter Property='Template'>
        <Setter.Value>
          <ControlTemplate TargetType='ScrollBar'>
            <Border Background='Transparent'>
              <Track x:Name='PART_Track'>
                <Track.Resources><s:Double x:Key='{x:Static SystemParameters.HorizontalScrollBarButtonWidthKey}'>48</s:Double></Track.Resources>
                <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Style='{StaticResource Page}'/></Track.DecreaseRepeatButton>
                <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Style='{StaticResource Page}'/></Track.IncreaseRepeatButton>
                <Track.Thumb><Thumb Template='{StaticResource SideThumb}'/></Track.Thumb>
              </Track>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Trigger>
  </Style.Triggers>
</Style>";

        // Every scroll bar inside these resources: the whole app's, or one page's. over: the bar lies on the content's right
        // margin and takes no room of its own, so nothing moves aside when it shows.
        public static void Use(ResourceDictionary resources, bool over = false)
        {
            var style = (Style)XamlReader.Parse(Xaml);
            if (over) style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(-Size, 0, 0, 0)));
            resources[typeof(ScrollBar)] = style;
        }
    }
}
