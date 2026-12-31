namespace MacWin
{
    /// <summary>Dark, macOS-like control styles shared by every MacWin window.</summary>
    public static class StylesXaml
    {
        public const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>

  <SolidColorBrush x:Key='MenuBg' Color='#F2262628'/>
  <SolidColorBrush x:Key='MenuBorder' Color='#4D4D50'/>
  <SolidColorBrush x:Key='MenuHover' Color='#0A64D6'/>
  <SolidColorBrush x:Key='FgBrush' Color='#EDEDED'/>
  <SolidColorBrush x:Key='DimBrush' Color='#9A9AA0'/>

  <!-- ===== Context menus (macOS look) ===== -->
  <Style TargetType='ContextMenu'>
    <Setter Property='SnapsToDevicePixels' Value='True'/>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='HasDropShadow' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='FontFamily' Value='Segoe UI Variable Text, Segoe UI'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ContextMenu'>
          <Border Background='{StaticResource MenuBg}' BorderBrush='{StaticResource MenuBorder}' BorderThickness='1'
                  CornerRadius='9' Padding='5' Margin='0,0,8,8'>
            <Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Opacity='0.5'/></Border.Effect>
            <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='Separator' x:Key='{x:Static MenuItem.SeparatorStyleKey}'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Separator'>
          <Border Height='1' Margin='9,5' Background='#4A4A4D'/>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='MenuItem'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='MenuItem'>
          <Grid>
            <Border x:Name='Bd' CornerRadius='5' Padding='9,4,10,5' Background='Transparent' MinWidth='190'>
              <Grid>
                <Grid.ColumnDefinitions>
                  <ColumnDefinition Width='18'/>
                  <ColumnDefinition Width='*'/>
                  <ColumnDefinition Width='Auto'/>
                </Grid.ColumnDefinitions>
                <TextBlock x:Name='Check' Text='&#x2713;' Visibility='Collapsed' VerticalAlignment='Center' FontSize='12'/>
                <ContentPresenter x:Name='Ico' ContentSource='Icon' Width='14' Height='14' VerticalAlignment='Center' HorizontalAlignment='Left'/>
                <ContentPresenter Grid.Column='1' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
                <TextBlock x:Name='Gesture' Grid.Column='2' Text='{TemplateBinding InputGestureText}' Foreground='{StaticResource DimBrush}' Margin='24,0,0,0' VerticalAlignment='Center'/>
                <TextBlock x:Name='Arrow' Grid.Column='2' Text='&#x203A;' FontSize='16' Margin='20,-3,0,0' Visibility='Collapsed' VerticalAlignment='Center'/>
              </Grid>
            </Border>
            <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='2' VerticalOffset='-6' AllowsTransparency='True'
                   IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}' Focusable='False' PopupAnimation='Fade'>
              <Border Background='{StaticResource MenuBg}' BorderBrush='{StaticResource MenuBorder}' BorderThickness='1' CornerRadius='9' Padding='5' Margin='0,0,8,8'>
                <Border.Effect><DropShadowEffect BlurRadius='14' ShadowDepth='3' Opacity='0.5'/></Border.Effect>
                <StackPanel IsItemsHost='True'/>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'>
              <Setter TargetName='Bd' Property='Background' Value='{StaticResource MenuHover}'/>
              <Setter Property='Foreground' Value='White'/>
              <Setter TargetName='Gesture' Property='Foreground' Value='White'/>
            </Trigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='Check' Property='Visibility' Value='Visible'/>
            </Trigger>
            <Trigger Property='Role' Value='SubmenuHeader'>
              <Setter TargetName='Arrow' Property='Visibility' Value='Visible'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter Property='Foreground' Value='#68686C'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ===== Tooltips ===== -->
  <Style TargetType='ToolTip'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToolTip'>
          <Border Background='#F0303033' BorderBrush='#55555A' BorderThickness='1' CornerRadius='6' Padding='8,4'>
            <ContentPresenter/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ===== Thin overlay scrollbars ===== -->
  <Style x:Key='ThumbStyle' TargetType='Thumb'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Thumb'>
          <Border x:Name='T' Background='#66FFFFFF' CornerRadius='3'/>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='T' Property='Background' Value='#99FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style x:Key='PageRepeat' TargetType='RepeatButton'>
    <Setter Property='Focusable' Value='False'/>
    <Setter Property='Template'>
      <Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Grid Background='Transparent' Width='10'>
            <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='2,3'>
              <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource PageRepeat}' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource PageRepeat}' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
              <Track.Thumb><Thumb Style='{StaticResource ThumbStyle}'/></Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
    <Style.Triggers>
      <Trigger Property='Orientation' Value='Horizontal'>
        <Setter Property='Template'>
          <Setter.Value>
            <ControlTemplate TargetType='ScrollBar'>
              <Grid Background='Transparent' Height='10'>
                <Track x:Name='PART_Track' IsDirectionReversed='False' Margin='3,2'>
                  <Track.DecreaseRepeatButton><RepeatButton Style='{StaticResource PageRepeat}' Command='ScrollBar.PageLeftCommand'/></Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton><RepeatButton Style='{StaticResource PageRepeat}' Command='ScrollBar.PageRightCommand'/></Track.IncreaseRepeatButton>
                  <Track.Thumb><Thumb Style='{StaticResource ThumbStyle}'/></Track.Thumb>
                </Track>
              </Grid>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <!-- ===== Text boxes ===== -->
  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='CaretBrush' Value='{StaticResource FgBrush}'/>
    <Setter Property='SelectionBrush' Value='#0A84FF'/>
    <Setter Property='Background' Value='#2C2C2E'/>
    <Setter Property='BorderBrush' Value='#48484A'/>
    <Setter Property='Padding' Value='6,3'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <Border x:Name='B' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6'>
            <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='B' Property='BorderBrush' Value='#0A84FF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ===== Flat list items ===== -->
  <Style x:Key='FlatItem' TargetType='ListBoxItem'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Padding' Value='0'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListBoxItem'>
          <Border x:Name='Bd' Background='Transparent' CornerRadius='5' Padding='{TemplateBinding Padding}'>
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property='IsSelected' Value='True'/>
                <Condition Property='Selector.IsSelectionActive' Value='True'/>
              </MultiTrigger.Conditions>
              <Setter TargetName='Bd' Property='Background' Value='#0A5AC2'/>
            </MultiTrigger>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property='IsSelected' Value='True'/>
                <Condition Property='Selector.IsSelectionActive' Value='False'/>
              </MultiTrigger.Conditions>
              <Setter TargetName='Bd' Property='Background' Value='#464649'/>
            </MultiTrigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ===== List view (details) ===== -->
  <Style TargetType='GridViewColumnHeader'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource DimBrush}'/>
    <Setter Property='HorizontalContentAlignment' Value='Left'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='GridViewColumnHeader'>
          <Grid>
            <Border x:Name='Bd' Background='Transparent' BorderBrush='#3A3A3A' BorderThickness='0,0,1,1' Padding='8,4'>
              <ContentPresenter HorizontalAlignment='Left' VerticalAlignment='Center'/>
            </Border>
            <Thumb x:Name='PART_HeaderGripper' HorizontalAlignment='Right' Width='6' Margin='0,0,-3,0' Cursor='SizeWE'>
              <Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='Transparent'/></ControlTemplate></Thumb.Template>
            </Thumb>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#14FFFFFF'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='RowItem' TargetType='ListViewItem'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ListViewItem'>
          <Border x:Name='Bd' Background='Transparent' CornerRadius='5' Margin='6,0' Padding='0,3'>
            <GridViewRowPresenter Columns='{Binding View.Columns, RelativeSource={RelativeSource AncestorType=ListView}}' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='ItemsControl.AlternationIndex' Value='1'><Setter TargetName='Bd' Property='Background' Value='#0CFFFFFF'/></Trigger>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property='IsSelected' Value='True'/>
                <Condition Property='Selector.IsSelectionActive' Value='True'/>
              </MultiTrigger.Conditions>
              <Setter TargetName='Bd' Property='Background' Value='#0A5AC2'/>
            </MultiTrigger>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property='IsSelected' Value='True'/>
                <Condition Property='Selector.IsSelectionActive' Value='False'/>
              </MultiTrigger.Conditions>
              <Setter TargetName='Bd' Property='Background' Value='#464649'/>
            </MultiTrigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ===== Buttons ===== -->
  <Style x:Key='Plain' TargetType='Button'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Background' Value='Transparent'/>
    <Setter Property='Cursor' Value='Arrow'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Bd' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#1FFFFFFF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#33FFFFFF'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.35'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='Primary' TargetType='Button'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='White'/>
    <Setter Property='Padding' Value='18,6'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Bd' Background='#0A84FF' CornerRadius='7' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#2B95FF'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#0062CC'/></Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='Secondary' TargetType='Button'>
    <Setter Property='OverridesDefaultStyle' Value='True'/>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Padding' Value='18,6'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='Bd' Background='#3A3A3C' CornerRadius='7' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bd' Property='Background' Value='#48484A'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bd' Property='Background' Value='#2C2C2E'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- ===== Check boxes (mac style) ===== -->
  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='{StaticResource FgBrush}'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <Grid Background='Transparent'>
            <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
            <Border x:Name='Box' Width='16' Height='16' CornerRadius='4' Background='#3A3A3C' BorderBrush='#58585C' BorderThickness='1' VerticalAlignment='Top' Margin='0,2,0,0'>
              <TextBlock x:Name='Mark' Text='&#x2713;' Foreground='White' FontSize='11' FontWeight='Bold' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Collapsed'/>
            </Border>
            <ContentPresenter Grid.Column='1' Margin='9,0,0,0' VerticalAlignment='Center'/>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='Box' Property='Background' Value='#0A84FF'/>
              <Setter TargetName='Box' Property='BorderBrush' Value='#0A84FF'/>
              <Setter TargetName='Mark' Property='Visibility' Value='Visible'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
    }
}
