using System;
using System.Collections.Generic;
using System.Globalization;
using Noesis;

namespace ModCreator.Ui
{
    /// <summary>The few widgets and tokens of the Reißbrett design.</summary>
    public static class Kit
    {
        public const string Input = "#242629", PanelBg = "#2B2D31", ButtonBg = "#393D40", Hover = "#464A4E",
            Outline = "#535960", Muted = "#949AA1", Fg = "#D6D9DB", Accent = "#C04A3C", Bar = "#1D1E20";

        static ResourceDictionary _styles;

        static string Template(string key, string bg, string hover, string border, string extra = "") => $@"
<Style x:Key='{key}' TargetType='Button'>
  <Setter Property='Foreground' Value='{Fg}'/>
  <Setter Property='Background' Value='{bg}'/>
  <Setter Property='BorderBrush' Value='{border}'/>
  <Setter Property='BorderThickness' Value='1'/>
  <Setter Property='FontSize' Value='15'/>
  <Setter Property='MinHeight' Value='44'/>
  <Setter Property='Padding' Value='16,0'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='HorizontalContentAlignment' Value='Center'/>
  {extra}
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border x:Name='B' Background='{{TemplateBinding Background}}' BorderBrush='{{TemplateBinding BorderBrush}}' BorderThickness='{{TemplateBinding BorderThickness}}'>
          <ContentPresenter Margin='{{TemplateBinding Padding}}' VerticalAlignment='Center' HorizontalAlignment='{{TemplateBinding HorizontalContentAlignment}}'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='B' Property='Background' Value='{hover}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='B' Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>";

        static ResourceDictionary Styles => _styles ?? (_styles = (ResourceDictionary)GUI.ParseXaml(
            "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>"
            + Template("Plain", ButtonBg, Hover, ButtonBg)
            + Template("Primary", Accent, "#D25546", Accent)
            + Template("Ghost", "Transparent", Hover, Outline)
            + Template("Row", Input, Hover, Input, "<Setter Property='HorizontalContentAlignment' Value='Stretch'/>")
            + Template("RowOn", Accent, Accent, Accent, "<Setter Property='HorizontalContentAlignment' Value='Stretch'/>")
            + Template("Card", PanelBg, Hover, Outline, "<Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Padding' Value='12,8'/>")
            + Template("CardOn", PanelBg, Hover, Accent, "<Setter Property='HorizontalContentAlignment' Value='Stretch'/><Setter Property='Padding' Value='12,8'/>")
            + $@"
<Style x:Key='Box' TargetType='TextBox'>
  <Setter Property='Foreground' Value='{Fg}'/>
  <Setter Property='Background' Value='{Input}'/>
  <Setter Property='BorderBrush' Value='{Outline}'/>
  <Setter Property='CaretBrush' Value='{Fg}'/>
  <Setter Property='SelectionBrush' Value='{Accent}'/>
  <Setter Property='FontSize' Value='15'/>
  <Setter Property='MinHeight' Value='44'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='TextBox'>
        <Border Background='{{TemplateBinding Background}}' BorderBrush='{{TemplateBinding BorderBrush}}' BorderThickness='1'>
          <ScrollViewer x:Name='PART_ContentHost' Margin='10,0' VerticalAlignment='Center'/>
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
</ResourceDictionary>"));

        static Style Style(string key) => (Style)Styles[key];

        public static SolidColorBrush Brush(string hex)
        {
            var h = hex.TrimStart('#');
            byte Part(int i) => byte.Parse(h.Substring(i, 2), NumberStyles.HexNumber);
            return new SolidColorBrush(Color.FromRgb(Part(0), Part(2), Part(4)));
        }

        public static T At<T>(this T element, float left = 0, float top = 0, float right = 0, float bottom = 0) where T : FrameworkElement
        {
            element.Margin = new Thickness(left, top, right, bottom);
            return element;
        }

        public static T Col<T>(this T element, int column) where T : FrameworkElement { Grid.SetColumn(element, column); return element; }
        public static T Line<T>(this T element, int row) where T : FrameworkElement { Grid.SetRow(element, row); return element; }

        public static TextBlock Text(string text, float size = 15, string color = Fg, bool wrap = false) => new TextBlock
        {
            Text = text ?? "",
            FontSize = size,
            Foreground = Brush(color),
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        };

        public static TextBlock Note(string text) => Text(text, 13, Muted, true);
        public static TextBlock Caption(string text) => Text(text, 13, Muted).At(0, 8, 0, 0);
        public static TextBlock Title(string text) => Text(text, 24);

        public static Button Button(object content, Action click, string style = "Plain", bool enabled = true)
        {
            var button = new Button { Style = Style(style), Content = content is string s ? Text(s) : content, IsEnabled = enabled };
            if (click != null) button.Click += (o, e) => click();
            return button;
        }

        public static TextBox Box(string value, Action<string> changed = null, float width = float.NaN)
        {
            var box = new TextBox { Style = Style("Box"), Text = value ?? "", Width = width };
            if (changed != null) box.TextChanged += (o, e) => changed(box.Text);
            // Otherwise the game's hotkeys fire while typing.
            box.GotFocus += (o, e) => Typing(true);
            box.LostFocus += (o, e) => Typing(false);
            box.Unloaded += (o, e) => Typing(false);
            return box;
        }

        static void Typing(bool active)
        {
            if (SeaPower.Singleton<SeaPower.InputHandler>.InstanceExists())
                SeaPower.Singleton<SeaPower.InputHandler>.Instance.typingActive = active;
        }

        public static StackPanel Stack(params UIElement[] children) => Fill(new StackPanel(), children);

        public static StackPanel Across(float gap, params FrameworkElement[] children)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < children.Length; i++)
            {
                if (children[i] == null) continue;
                if (i > 0) children[i].Margin = new Thickness(gap, children[i].Margin.Top, 0, children[i].Margin.Bottom);
                panel.Children.Add(children[i]);
            }
            return panel;
        }

        static T Fill<T>(T panel, IEnumerable<UIElement> children) where T : Panel
        {
            foreach (var child in children)
                if (child != null) panel.Children.Add(child);
            return panel;
        }

        static GridLength Length(float value) =>
            value < 0 ? new GridLength(-value, GridUnitType.Star)
            : value == 0 ? GridLength.Auto
            : new GridLength(value, GridUnitType.Pixel);

        /// <summary>Columns: positive = pixels, 0 = auto, negative = star weight.</summary>
        public static Grid Columns(params (float width, FrameworkElement child)[] columns)
        {
            var grid = new Grid();
            for (var i = 0; i < columns.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(columns[i].width) });
                if (columns[i].child != null) grid.Children.Add(columns[i].child.Col(i));
            }
            return grid;
        }

        public static Grid Rows(params (float height, FrameworkElement child)[] rows)
        {
            var grid = new Grid();
            for (var i = 0; i < rows.Length; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = Length(rows[i].height) });
                if (rows[i].child != null) grid.Children.Add(rows[i].child.Line(i));
            }
            return grid;
        }

        /// <summary>Label left, value right; used for tree rows.</summary>
        public static Grid Split(string left, string right, float indent = 0) =>
            Columns((-1, Text(left).At(indent)), (0, Text(right, 13)));

        public static Border Surface(FrameworkElement child, string bg = PanelBg, float padding = 16, string border = Outline) => new Border
        {
            Background = Brush(bg),
            BorderBrush = border == null ? null : Brush(border),
            BorderThickness = new Thickness(border == null ? 0 : 1),
            Padding = new Thickness(padding),
            Child = child,
        };

        public static Border Rule() => new Border { Height = 1, Background = Brush(Outline) }.At(0, 8, 0, 8);

        public static ScrollViewer Scroll(FrameworkElement child, bool horizontal = false) => new ScrollViewer
        {
            Content = child,
            VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        };

        /// <summary>Tab strip; the active tab carries the red top line.</summary>
        public static StackPanel Tabs(IReadOnlyList<string> labels, int active, Action<int> select)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < labels.Count; i++)
            {
                var index = i;
                var line = new Border { Height = 2, Background = Brush(i == active ? Accent : PanelBg) };
                panel.Children.Add(Stack(line, Button(labels[i], () => select(index), i == active ? "Plain" : "Ghost")).At(0, 0, 8, 0));
            }
            return panel;
        }

        /// <summary>Centered dialog over a dimmed screen.</summary>
        public static Grid Dialog(float width, string title, string subtitle, FrameworkElement body, params FrameworkElement[] actions)
        {
            var buttons = Across(12, actions);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            var panel = Surface(Stack(Title(title), Note(subtitle).At(0, 4, 0, 16), body, buttons.At(0, 24)), PanelBg, 24);
            panel.Width = width;
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            panel.VerticalAlignment = VerticalAlignment.Center;
            var overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)) };
            overlay.Children.Add(panel);
            return overlay;
        }

        public static string Number(float value, int decimals) =>
            value.ToString("F" + decimals, CultureInfo.GetCultureInfo("de-DE"));

        public static bool TryNumber(string text, out float value) =>
            float.TryParse((text ?? "").Replace("°", "").Replace(',', '.').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
