// Look of the BF1 Bots Extra menu (WPF, dark BF1 theme): colours, control styles, the window frame,
// message boxes and small helpers shared by every window. Built on the player's PC with the compiler of Windows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

internal static class Ui {
    public static readonly Brush Back = Hex("#131417"), CardBack = Hex("#1C1E22"), Line = Hex("#30333A"), FieldBack = Hex("#101114"),
        Text = Hex("#ECEAE4"), Muted = Hex("#8B8F97"), Accent = Hex("#F07A1E"), AccentText = Hex("#141414"),
        Warn = Hex("#E8664C"), Good = Hex("#5FBF7A"), Bad = Hex("#4A2320"), Disabled = Hex("#202226");
    public static readonly FontFamily Body = new FontFamily("Segoe UI"), Display = new FontFamily("Bahnschrift SemiBold, Segoe UI Semibold"),
        DisplayBold = new FontFamily("Bahnschrift Bold, Segoe UI Black");

    public static Brush Hex(string hex) {
        SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    // Creates the WPF application once and loads the styles below into it.
    public static void Init() {
        if (Application.Current == null) new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Styles));
    }

    // ---- small builders -------------------------------------------------------------------------------

    public static TextBlock Label(string text) {
        return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    }

    public static TextBlock Note(string text) {
        return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Muted, FontSize = 12 };
    }

    public static TextBlock Title(string text) {
        return new TextBlock { Text = text.ToUpperInvariant(), Foreground = Accent, FontFamily = Display, FontSize = 13, Margin = new Thickness(0, 0, 0, 10) };
    }

    // A rounded card with an orange title. Its title can be changed later through the returned TextBlock (Tag of the card).
    public static Border Card(string title, UIElement content) {
        StackPanel stack = new StackPanel();
        TextBlock head = Title(title);
        stack.Children.Add(head);
        stack.Children.Add(content);
        return new Border { Style = (Style)Application.Current.FindResource("CardBox"), Child = stack, Tag = head };
    }

    public static StackPanel Stack(params UIElement[] items) {
        StackPanel s = new StackPanel();
        foreach (UIElement e in items) s.Children.Add(e);
        return s;
    }

    public static StackPanel Row(params UIElement[] items) {
        StackPanel s = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (UIElement e in items) s.Children.Add(e);
        return s;
    }

    // An on/off switch (a CheckBox with the switch look).
    public static CheckBox Toggle(string text, bool on) {
        return new CheckBox { Content = text, IsChecked = on };
    }

    public static bool On(CheckBox box) { return box.IsChecked == true; }

    // A button; errors thrown by the action are shown in a message box instead of closing the program.
    public static Button Button(string text, Action click) {
        Button b = new Button { Content = text };
        if (click != null) b.Click += (s, e) => Safe(Window.GetWindow(b), click);
        return b;
    }

    public static Button Primary(string text, Action click) {
        Button b = Button(text, click);
        b.Style = (Style)Application.Current.FindResource("Play");
        return b;
    }

    public static void Safe(Window owner, Action action) {
        try { action(); }
        catch (Exception problem) { Dialog.Show(owner, problem.Message, "BF1 Bots Extra", DialogKind.Warning); }
    }

    public static ComboBox Combo(IEnumerable<string> items, int index) {
        ComboBox c = new ComboBox();
        Fill(c, items, index);
        return c;
    }

    // Replaces the items of a list box, keeping (or setting) the chosen index.
    public static void Fill(ComboBox c, IEnumerable<string> items, int index) {
        c.Items.Clear();
        foreach (string item in items) c.Items.Add(new ComboBoxItem { Content = item });
        c.SelectedIndex = Math.Max(0, Math.Min(index, c.Items.Count - 1));
    }

    public static TextBox Field(string text, bool readOnly) {
        return new TextBox { Text = text, IsReadOnly = readOnly };
    }

    public static Grid Columns(params double[] stars) {
        Grid g = new Grid();
        foreach (double s in stars) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(s, GridUnitType.Star) });
        return g;
    }

    public static T At<T>(T element, int column, int row = 0, int columnSpan = 1) where T : UIElement {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        if (columnSpan > 1) Grid.SetColumnSpan(element, columnSpan);
        return element;
    }

    public static T Margin<T>(T element, double left, double top, double right, double bottom) where T : FrameworkElement {
        element.Margin = new Thickness(left, top, right, bottom);
        return element;
    }

    // Lets the window repaint while the program waits (used while install.ps1 runs).
    public static void DoEvents() {
        DispatcherFrame frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    // Saves a picture of a window (used for screenshots in the READMEs and for checks).
    public static void Snapshot(Window window, string path) {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -30000;
        window.Top = -30000;
        window.ShowInTaskbar = false;
        window.Show();
        if (DarkWindow.TestSize.Width > 0) {
            window.SizeToContent = SizeToContent.Manual;
            window.Width = DarkWindow.TestSize.Width;
            window.Height = DarkWindow.TestSize.Height;
        }
        DoEvents();
        window.UpdateLayout();
        DoEvents();
        FrameworkElement root = (FrameworkElement)window.Content;
        RenderTargetBitmap bmp = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(root);
        PngBitmapEncoder png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using (FileStream f = File.Create(path)) png.Save(f);
        window.Close();
    }

    // ---- styles ---------------------------------------------------------------------------------------

    const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <SolidColorBrush x:Key='Accent' Color='#F07A1E'/>
  <SolidColorBrush x:Key='Text' Color='#ECEAE4'/>
  <SolidColorBrush x:Key='Muted' Color='#8B8F97'/>
  <SolidColorBrush x:Key='Card' Color='#1C1E22'/>
  <SolidColorBrush x:Key='Line' Color='#30333A'/>
  <SolidColorBrush x:Key='Field' Color='#101114'/>

  <Style x:Key='CardBox' TargetType='Border'>
    <Setter Property='Background' Value='{StaticResource Card}'/>
    <Setter Property='BorderBrush' Value='{StaticResource Line}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='CornerRadius' Value='8'/>
    <Setter Property='Padding' Value='16,14,16,14'/>
    <Setter Property='Margin' Value='6'/>
  </Style>

  <Style TargetType='ToolTip'>
    <Setter Property='Background' Value='#24272C'/>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='BorderBrush' Value='#F07A1E'/>
    <Setter Property='Padding' Value='10,6'/>
    <Setter Property='MaxWidth' Value='420'/>
    <Setter Property='ContentTemplate'>
      <Setter.Value>
        <DataTemplate><TextBlock Text='{Binding}' TextWrapping='Wrap'/></DataTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- On/off switch instead of a square tick -->
  <Style TargetType='CheckBox'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Margin' Value='0,4,0,4'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <DockPanel Background='Transparent'>
            <Border x:Name='track' DockPanel.Dock='Left' Width='38' Height='20' CornerRadius='10' Background='#2E3137' BorderBrush='#3E424A' BorderThickness='1' VerticalAlignment='Center'>
              <Ellipse x:Name='knob' Width='14' Height='14' Fill='#9A9EA6' HorizontalAlignment='Left' Margin='3,0,3,0'/>
            </Border>
            <ContentPresenter x:Name='text' Margin='10,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
          </DockPanel>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='track' Property='Background' Value='#F07A1E'/>
              <Setter TargetName='track' Property='BorderBrush' Value='#F07A1E'/>
              <Setter TargetName='knob' Property='Fill' Value='#141414'/>
              <Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>
            </Trigger>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='track' Property='BorderBrush' Value='#F59A50'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='track' Property='Opacity' Value='0.35'/>
              <Setter TargetName='text' Property='Opacity' Value='0.45'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- A small square tick for table cells -->
  <Style x:Key='Tick' TargetType='CheckBox'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='HorizontalAlignment' Value='Center'/>
    <Setter Property='VerticalAlignment' Value='Center'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='CheckBox'>
          <Border x:Name='box' Width='16' Height='16' CornerRadius='3' Background='#101114' BorderBrush='#4A4E57' BorderThickness='1'>
            <Path x:Name='mark' Data='M2.5,7 L6,10.5 L12.5,3.5' Stroke='#141414' StrokeThickness='2' Visibility='Collapsed'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='box' Property='Background' Value='#F07A1E'/>
              <Setter TargetName='box' Property='BorderBrush' Value='#F07A1E'/>
              <Setter TargetName='mark' Property='Visibility' Value='Visible'/>
            </Trigger>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='box' Property='BorderBrush' Value='#F59A50'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='box' Property='Opacity' Value='0.25'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Background' Value='#262930'/>
    <Setter Property='BorderBrush' Value='#3A3E46'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Height' Value='36'/>
    <Setter Property='Padding' Value='14,0'/>
    <Setter Property='Margin' Value='6'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='b' Property='Background' Value='#30343C'/>
              <Setter TargetName='b' Property='BorderBrush' Value='#F07A1E'/>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='b' Property='Background' Value='#3A3020'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='b' Property='Opacity' Value='0.4'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='Play' TargetType='Button' BasedOn='{StaticResource {x:Type Button}}'>
    <Setter Property='Foreground' Value='#141414'/>
    <Setter Property='BorderBrush' Value='#F07A1E'/>
    <Setter Property='FontFamily' Value='Bahnschrift SemiBold, Segoe UI Semibold'/>
    <Setter Property='FontSize' Value='22'/>
    <Setter Property='Height' Value='58'/>
    <Setter Property='Background'>
      <Setter.Value>
        <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
          <GradientStop Color='#F79A3E' Offset='0'/>
          <GradientStop Color='#E86A12' Offset='1'/>
        </LinearGradientBrush>
      </Setter.Value>
    </Setter>
    <Setter Property='Effect'>
      <Setter.Value>
        <DropShadowEffect Color='#F07A1E' BlurRadius='18' ShadowDepth='0' Opacity='0.45'/>
      </Setter.Value>
    </Setter>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='False'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='b' Property='BorderBrush' Value='#FFD0A0'/>
            </Trigger>
            <Trigger Property='IsPressed' Value='True'>
              <Setter TargetName='b' Property='Opacity' Value='0.85'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Minimise and close in the window's own frame -->
  <Style x:Key='Chrome' TargetType='Button'>
    <Setter Property='Foreground' Value='{StaticResource Muted}'/>
    <Setter Property='Width' Value='38'/>
    <Setter Property='Height' Value='28'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='Transparent' CornerRadius='4'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter TargetName='b' Property='Background' Value='#2E3137'/>
              <Setter Property='Foreground' Value='{StaticResource Text}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Background' Value='{StaticResource Field}'/>
    <Setter Property='BorderBrush' Value='{StaticResource Line}'/>
    <Setter Property='CaretBrush' Value='#F07A1E'/>
    <Setter Property='SelectionBrush' Value='#F07A1E'/>
    <Setter Property='MinHeight' Value='30'/>
    <Setter Property='Padding' Value='8,0,8,0'/>
    <Setter Property='VerticalContentAlignment' Value='Center'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='5'>
            <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'>
              <Setter TargetName='b' Property='BorderBrush' Value='#F07A1E'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='b' Property='Opacity' Value='0.4'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ComboBoxItem'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Padding' Value='10,6,10,6'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBoxItem'>
          <Border x:Name='b' Background='Transparent' Padding='{TemplateBinding Padding}'>
            <ContentPresenter/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsHighlighted' Value='True'>
              <Setter TargetName='b' Property='Background' Value='#F07A1E'/>
              <Setter Property='Foreground' Value='#141414'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <Style TargetType='ComboBox'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Height' Value='32'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ComboBox'>
          <Grid>
            <ToggleButton Focusable='False' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
              <ToggleButton.Template>
                <ControlTemplate TargetType='ToggleButton'>
                  <Border x:Name='b' Background='#101114' BorderBrush='#30333A' BorderThickness='1' CornerRadius='5'>
                    <Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0' Data='M0,0 L5,5 L10,0' Stroke='#F07A1E' StrokeThickness='1.8'/>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                      <Setter TargetName='b' Property='BorderBrush' Value='#F07A1E'/>
                    </Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </ToggleButton.Template>
            </ToggleButton>
            <ContentPresenter IsHitTestVisible='False' Margin='10,0,30,0' VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}'/>
            <Popup IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
              <Border Background='#1C1E22' BorderBrush='#30333A' BorderThickness='1' CornerRadius='5' Margin='0,2,0,0'
                      MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='320'>
                <ScrollViewer><ItemsPresenter/></ScrollViewer>
              </Border>
            </Popup>
          </Grid>
          <ControlTemplate.Triggers>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter Property='Opacity' Value='0.4'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Thin dark scroll bars -->
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10'/>
    <Setter Property='MinWidth' Value='10'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Border Background='#15171A' CornerRadius='5'>
            <Track x:Name='PART_Track' IsDirectionReversed='True'>
              <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType='Thumb'><Border x:Name='t' Background='#3A3E46' CornerRadius='4' Margin='2'/>
                      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='#F07A1E'/></Trigger></ControlTemplate.Triggers>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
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
              <Border Background='#15171A' CornerRadius='5'>
                <Track x:Name='PART_Track'>
                  <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
                  <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
                  <Track.Thumb>
                    <Thumb>
                      <Thumb.Template>
                        <ControlTemplate TargetType='Thumb'><Border x:Name='t' Background='#3A3E46' CornerRadius='4' Margin='2'/>
                          <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='#F07A1E'/></Trigger></ControlTemplate.Triggers>
                        </ControlTemplate>
                      </Thumb.Template>
                    </Thumb>
                  </Track.Thumb>
                </Track>
              </Border>
            </ControlTemplate>
          </Setter.Value>
        </Setter>
      </Trigger>
    </Style.Triggers>
  </Style>

  <!-- Tabs: text with an orange line under the chosen one -->
  <Style TargetType='TabControl'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabControl'>
          <DockPanel>
            <Border DockPanel.Dock='Top' BorderBrush='#30333A' BorderThickness='0,0,0,1' Margin='0,0,0,10'>
              <StackPanel IsItemsHost='True' Orientation='Horizontal'/>
            </Border>
            <ContentPresenter ContentSource='SelectedContent'/>
          </DockPanel>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='TabItem'>
    <Setter Property='Foreground' Value='{StaticResource Muted}'/>
    <Setter Property='FontFamily' Value='Bahnschrift SemiBold, Segoe UI Semibold'/>
    <Setter Property='FontSize' Value='14'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TabItem'>
          <Border x:Name='b' Padding='18,8,18,8' BorderBrush='Transparent' BorderThickness='0,0,0,3' Background='Transparent'>
            <ContentPresenter ContentSource='Header' RecognizesAccessKey='False'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='b' Property='BorderBrush' Value='#F07A1E'/>
              <Setter Property='Foreground' Value='{StaticResource Text}'/>
            </Trigger>
            <Trigger Property='IsMouseOver' Value='True'>
              <Setter Property='Foreground' Value='{StaticResource Text}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>

  <!-- Tree of maps and modes -->
  <Style TargetType='TreeView'>
    <Setter Property='Background' Value='{StaticResource Field}'/>
    <Setter Property='BorderBrush' Value='{StaticResource Line}'/>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Padding' Value='4'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TreeView'>
          <Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6' Padding='{TemplateBinding Padding}'>
            <ScrollViewer Focusable='False' HorizontalScrollBarVisibility='Disabled'><ItemsPresenter/></ScrollViewer>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='TreeViewItem'>
    <Setter Property='Foreground' Value='{StaticResource Text}'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TreeViewItem'>
          <StackPanel>
            <Border x:Name='Bd' Padding='4,4,8,4' CornerRadius='4' Background='Transparent'>
              <DockPanel>
                <ToggleButton x:Name='Exp' Width='18' Focusable='False' IsChecked='{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
                  <ToggleButton.Template>
                    <ControlTemplate TargetType='ToggleButton'>
                      <Border Background='Transparent'>
                        <Path x:Name='p' Data='M0,0 L4,4 L0,8' Stroke='#8B8F97' StrokeThickness='1.6' VerticalAlignment='Center' HorizontalAlignment='Center'/>
                      </Border>
                      <ControlTemplate.Triggers>
                        <Trigger Property='IsChecked' Value='True'>
                          <Setter TargetName='p' Property='Data' Value='M0,0 L4,4 L8,0'/>
                          <Setter TargetName='p' Property='Stroke' Value='#F07A1E'/>
                        </Trigger>
                      </ControlTemplate.Triggers>
                    </ControlTemplate>
                  </ToggleButton.Template>
                </ToggleButton>
                <ContentPresenter ContentSource='Header' Margin='4,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
              </DockPanel>
            </Border>
            <ItemsPresenter x:Name='Items' Margin='18,0,0,0' Visibility='Collapsed'/>
          </StackPanel>
          <ControlTemplate.Triggers>
            <Trigger Property='IsExpanded' Value='True'>
              <Setter TargetName='Items' Property='Visibility' Value='Visible'/>
            </Trigger>
            <Trigger Property='HasItems' Value='False'>
              <Setter TargetName='Exp' Property='Visibility' Value='Hidden'/>
            </Trigger>
            <Trigger SourceName='Bd' Property='IsMouseOver' Value='True'>
              <Setter TargetName='Bd' Property='Background' Value='#24272C'/>
            </Trigger>
            <Trigger Property='IsSelected' Value='True'>
              <Setter TargetName='Bd' Property='Background' Value='#F07A1E'/>
              <Setter Property='Foreground' Value='#141414'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
}

// A whole number field with − and + (replaces the old NumericUpDown).
internal sealed class Spinner : Border {
    readonly TextBox box;
    int value;
    public readonly int Minimum, Maximum, Step;
    public event Action Changed;

    public Spinner(int minimum, int maximum, int step, int start) {
        Minimum = minimum; Maximum = maximum; Step = step;
        box = new TextBox { Width = 56, HorizontalContentAlignment = HorizontalAlignment.Center };
        Button minus = Small("−", () => Value = value - Step), plus = Small("+", () => Value = value + Step);
        StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(minus);
        row.Children.Add(box);
        row.Children.Add(plus);
        Child = row;
        Value = start;
        box.LostKeyboardFocus += (s, e) => Commit();
        box.KeyDown += (s, e) => { if (e.Key == Key.Enter) Commit(); };
        box.PreviewMouseWheel += (s, e) => { Value = value + (e.Delta > 0 ? Step : -Step); e.Handled = true; };
    }

    static Button Small(string text, Action click) {
        Button b = new Button { Content = text, Width = 30, Height = 30, Padding = new Thickness(0), Margin = new Thickness(3, 0, 3, 0), FontSize = 15 };
        b.Click += (s, e) => click();
        return b;
    }

    void Commit() {
        int typed;
        Value = int.TryParse(box.Text.Trim(), out typed) ? typed : value;
    }

    public int Value {
        get { return value; }
        set {
            int v = Math.Max(Minimum, Math.Min(Maximum, value));
            bool changed = v != this.value;
            this.value = v;
            box.Text = v.ToString();
            if (changed && Changed != null) Changed();
        }
    }
}

// A column of elements. Extra height goes to the elements added with grow = true.
internal sealed class GrowStack : Panel {
    readonly Dictionary<UIElement, double> growing = new Dictionary<UIElement, double>();
    double[] heights = new double[0];

    // basis: the height a growing list starts from (NaN = as tall as its content).
    public GrowStack Add(UIElement element, bool grow = false, double basis = double.NaN) {
        if (grow) growing[element] = basis;
        Children.Add(element);
        return this;
    }

    protected override Size MeasureOverride(Size space) {
        double width = 0, sum = 0;
        heights = new double[Children.Count];
        for (int i = 0; i < heights.Length; i++) {
            double basis;
            bool list = growing.TryGetValue(Children[i], out basis) && !double.IsNaN(basis);
            Children[i].Measure(new Size(space.Width, list ? basis : double.PositiveInfinity));
            heights[i] = list ? basis : Children[i].DesiredSize.Height;
            width = Math.Max(width, Children[i].DesiredSize.Width);
            sum += heights[i];
        }
        double extra = double.IsInfinity(space.Height) || growing.Count == 0 ? 0 : (space.Height - sum) / growing.Count;
        if (extra > 0.01)
            for (int i = 0; i < heights.Length; i++)
                if (growing.ContainsKey(Children[i])) Children[i].Measure(new Size(space.Width, heights[i] += extra));
        return new Size(width, extra > 0.01 ? space.Height : sum);
    }

    protected override Size ArrangeOverride(Size size) {
        double y = 0;
        for (int i = 0; i < heights.Length; i++) {
            Children[i].Arrange(new Rect(0, y, size.Width, heights[i]));
            y += heights[i];
        }
        return size;
    }
}

// Fits the content of a window into any window size. The content is zoomed as far as both sides allow;
// the side with room left gets a longer layout (wider cards, longer lists), so nothing is ever cut off.
internal sealed class FitBox : Decorator {
    readonly ScaleTransform zoom = new ScaleTransform(1, 1);
    double tallest;
    Size inner;                     // the size of the content before the zoom
    public double DesignWidth;      // the width the content is drawn for
    public Size Largest;            // the place on the screen, limits the size before the player changes it
    public Func<bool> Free;         // true while the window follows its content

    protected override Size MeasureOverride(Size space) {
        if (Child == null) return new Size();
        Child.RenderTransform = zoom;
        Child.Measure(new Size(DesignWidth, double.PositiveInfinity));
        double height = Child.DesiredSize.Height;
        bool free = Free();
        // After the player has set the size, a shorter text must not change the zoom.
        tallest = free ? height : Math.Max(tallest, height);
        if (free) {
            double s = Math.Min(1, Math.Min(Largest.Width / DesignWidth, Largest.Height / height));
            space = new Size(DesignWidth * s, height * s);
        }
        Fit(space);
        return space;
    }

    void Fit(Size size) {
        double s = Math.Max(0.1, Math.Min(size.Width / DesignWidth, size.Height / tallest));
        zoom.ScaleX = zoom.ScaleY = s;
        inner = new Size(size.Width / s, size.Height / s);
        Child.Measure(inner);
    }

    protected override Size ArrangeOverride(Size size) {
        if (Child == null) return size;
        if (Math.Abs(inner.Width * zoom.ScaleX - size.Width) > 0.5 || Math.Abs(inner.Height * zoom.ScaleY - size.Height) > 0.5) Fit(size);
        Child.Arrange(new Rect(inner));
        return size;
    }
}

// Every window of the menu: no Windows frame, an own dark title strip that can be dragged, and a body.
internal class DarkWindow : Window {
    readonly TextBlock kicker, heading, subtitle;
    readonly ContentControl body = new ContentControl();
    public readonly StackPanel HeaderRight = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
    // Screen size for checks (--area=WxH in Menu.cs). Empty = the real screen.
    public static Size TestArea;
    // Window size for checks (--size=WxH), as if the player had set it.
    public static Size TestSize;
    readonly Rect area;
    readonly FitBox fit;

    // The place for a window on the screen under the cursor, in WPF units.
    static Rect ScreenArea() {
        if (TestArea.Width > 0) return new Rect(TestArea);
        var screen = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        double scale = SystemParameters.PrimaryScreenWidth / System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
        return new Rect(screen.X * scale, screen.Y * scale, screen.Width * scale, screen.Height * scale);
    }

    // big: the tall banner of the main window. dialog: Esc closes it.
    // resizable: the player can drag the edges, maximise the window and restore it.
    public DarkWindow(bool big, bool dialog, bool resizable = true) {
        area = ScreenArea();
        WindowStyle = WindowStyle.None;
        ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Ui.Back;
        Foreground = Ui.Text;
        FontFamily = Ui.Body;
        FontSize = 13;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (!dialog) WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Grid banner = new Grid { Height = big ? 128 : 70 };
        banner.Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#24262B"), (Color)ColorConverter.ConvertFromString("#0C0D0F"), new Point(0, 0), new Point(1, 1));
        LinearGradientBrush stripes = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(14, 14), MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat };
        stripes.GradientStops.Add(new GradientStop(Colors.White, 0));
        stripes.GradientStops.Add(new GradientStop(Colors.White, 0.12));
        stripes.GradientStops.Add(new GradientStop(Colors.Transparent, 0.12));
        stripes.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
        banner.Children.Add(new System.Windows.Shapes.Rectangle { Fill = stripes, Opacity = 0.05 });
        banner.Children.Add(new System.Windows.Shapes.Rectangle { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Fill = Ui.Accent });

        StackPanel titles = new StackPanel { Margin = new Thickness(24, big ? 16 : 12, 0, 0) };
        kicker = new TextBlock { Text = "BF1 BOTS EXTRA", FontFamily = Ui.Display, FontSize = big ? 12 : 11, Foreground = Ui.Accent };
        heading = new TextBlock { FontFamily = Ui.DisplayBold, FontSize = big ? 28 : 20 };
        subtitle = new TextBlock { FontSize = 12, Foreground = Ui.Warn, Margin = new Thickness(1, 0, 0, 0), Visibility = Visibility.Collapsed };
        titles.Children.Add(kicker);
        titles.Children.Add(heading);
        titles.Children.Add(subtitle);
        banner.Children.Add(titles);

        StackPanel chrome = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0) };
        if (big) {
            Button minimise = new Button { Content = "—", Style = (Style)Application.Current.FindResource("Chrome") };
            minimise.Click += (s, e) => WindowState = WindowState.Minimized;
            chrome.Children.Add(minimise);
        }
        if (resizable) {
            Button maximise = new Button { Content = "☐", Style = (Style)Application.Current.FindResource("Chrome") };
            maximise.Click += (s, e) => ToggleMaximised();
            StateChanged += (s, e) => maximise.Content = WindowState == WindowState.Maximized ? "❐" : "☐";
            chrome.Children.Add(maximise);
        }
        Button close = new Button { Content = "✕", Style = (Style)Application.Current.FindResource("Chrome") };
        close.Click += (s, e) => Close();
        chrome.Children.Add(close);
        banner.Children.Add(chrome);
        HeaderRight.Margin = new Thickness(0, 0, 18, big ? 14 : 12);
        banner.Children.Add(HeaderRight);
        banner.MouseLeftButtonDown += (s, e) => { if (resizable && e.ClickCount == 2) ToggleMaximised(); else if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch (InvalidOperationException) { } };

        DockPanel root = new DockPanel();
        DockPanel.SetDock(banner, Dock.Top);
        root.Children.Add(banner);
        root.Children.Add(body);
        fit = new FitBox {
            Largest = new Size(area.Width - 16, area.Height - 16), Free = () => SizeToContent != SizeToContent.Manual,
            Child = new Border { BorderBrush = Ui.Hex("#2A2C31"), BorderThickness = new Thickness(1), Background = Ui.Back, Child = root }
        };
        Content = fit;
        if (resizable) {
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            SourceInitialized += (s, e) => {
                HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(KeepTaskbar);
                InvalidateMeasure();    // the first size still counts the removed Windows frame
            };
        }


        // The window may grow after it is opened: keep its bottom on the screen.
        SizeChanged += (s, e) => {
            if (IsLoaded && SizeToContent != SizeToContent.Manual && WindowStartupLocation != WindowStartupLocation.Manual && area.Contains(new Point(Left + ActualWidth / 2, Top + 20)) && Top + ActualHeight > area.Bottom)
                Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        };

        if (dialog) PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
    }

    public string Heading { set { heading.Text = value.ToUpperInvariant(); Title = value; } }
    public string Kicker { set { kicker.Text = value; } }

    public void Subtitle(string text, Brush colour) {
        subtitle.Text = text;
        subtitle.Foreground = colour ?? Ui.Warn;
        subtitle.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    // The Width of the body is the width it is drawn for; the window may become narrower or wider.
    public FrameworkElement Body {
        set {
            fit.DesignWidth = value.Width + value.Margin.Left + value.Margin.Right + 2;
            MinWidth = Math.Min(fit.DesignWidth * 0.5, area.Width - 16);
            MinHeight = 120;
            value.Width = double.NaN;
            body.Content = value;
        }
    }

    void ToggleMaximised() { WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }

    // ---- a maximised window without a frame would cover the taskbar: give it the free part of the screen ----

    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Monitor { public int Size; public Box Whole, Work; public int Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref Monitor info);

    static IntPtr KeepTaskbar(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled) {
        if (message != 0x24) return IntPtr.Zero;    // WM_GETMINMAXINFO
        Monitor m = new Monitor { Size = Marshal.SizeOf(typeof(Monitor)) };
        if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref m)) return IntPtr.Zero;
        // MINMAXINFO: reserved, max size, max position, ... (pairs of 32-bit numbers)
        Marshal.WriteInt32(l, 8, m.Work.Right - m.Work.Left);
        Marshal.WriteInt32(l, 12, m.Work.Bottom - m.Work.Top);
        Marshal.WriteInt32(l, 16, m.Work.Left - m.Whole.Left);
        Marshal.WriteInt32(l, 20, m.Work.Top - m.Whole.Top);
        return IntPtr.Zero;
    }
}

internal enum DialogKind { Info, Warning, YesNo, OkCancel }

// Message boxes in the same look. Show returns true for Yes / OK.
internal static class Dialog {
    public static string[] Words = { "OK", "Да", "Нет", "Отмена" };

    public static void SetLanguage(int language) {
        Words = language == 0 ? new[] { "OK", "Да", "Нет", "Отмена" }
              : language == 2 ? new[] { "Aceptar", "Sí", "No", "Cancelar" }
              : new[] { "OK", "Yes", "No", "Cancel" };
    }

    public static bool Show(Window owner, string text, string title, DialogKind kind) {
        DarkWindow w = new DarkWindow(false, true, false);
        w.Heading = title;
        if (owner != null && owner.IsVisible) w.Owner = owner; else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        bool answer = false;
        StackPanel body = new StackPanel { Margin = new Thickness(24, 18, 24, 16), Width = 440 };
        TextBlock message = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14, Margin = new Thickness(0, 0, 0, 16) };
        if (kind == DialogKind.Warning) message.Foreground = Ui.Hex("#F5B48A");
        body.Children.Add(message);
        StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        string yes = kind == DialogKind.YesNo ? Words[1] : Words[0];
        Button ok = new Button { Content = yes, MinWidth = 110, IsDefault = true };
        ok.Click += (s, e) => { answer = true; w.Close(); };
        buttons.Children.Add(ok);
        if (kind == DialogKind.YesNo || kind == DialogKind.OkCancel) {
            Button no = new Button { Content = kind == DialogKind.YesNo ? Words[2] : Words[3], MinWidth = 110, IsCancel = true };
            no.Click += (s, e) => w.Close();
            buttons.Children.Add(no);
            ok.Style = (Style)Application.Current.FindResource("Play");
            ok.Height = 36;
            ok.FontSize = 14;
        }
        body.Children.Add(buttons);
        w.Body = body;
        w.ShowDialog();
        return answer;
    }
}
