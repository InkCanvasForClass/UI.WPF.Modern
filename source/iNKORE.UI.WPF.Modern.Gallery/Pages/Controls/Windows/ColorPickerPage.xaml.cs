using System.Windows;
using System.Windows.Media;
using iNKORE.UI.WPF.Modern.Controls;

namespace iNKORE.UI.WPF.Modern.Gallery.Pages.Controls.Windows
{
    public partial class ColorPickerPage : Page
    {
        public ColorPickerPage()
        {
            InitializeComponent();
            Loaded += (_, __) =>
            {
                UpdatePreview(BasicColorPicker.SelectedColor);
                UpdateExampleCode();
            };
        }

        private void OnSelectedColorChanged(object sender, RoutedPropertyChangedEventArgs<Color> e)
        {
            UpdatePreview(e.NewValue);
        }

        private void UpdatePreview(Color color)
        {
            PreviewBorder.Background = new SolidColorBrush(color);
            PreviewText.Text = $"Preview {color}";
            HexValueText.Text = color.ToString();
            PreviewText.Foreground = color.GetBrightness() > 0.62 ? Brushes.Black : Brushes.White;
        }

        private void UpdateExampleCode()
        {
            BasicExample.Xaml = @"<ui:ColorPicker
    SelectedColor=""{Binding AccentColor, Mode=TwoWay}""
    SelectedColorChanged=""OnSelectedColorChanged"" />";
            AlphaExample.Xaml = @"<ui:ColorPicker
    SelectedColor=""#FF2D7D9A""
    IsAlphaEnabled=""False"" />";
        }
    }

    internal static class ColorPickerColorExtensions
    {
        public static double GetBrightness(this Color color)
        {
            return (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255d;
        }
    }
}
