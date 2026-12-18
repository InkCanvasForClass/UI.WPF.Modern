using System.Windows;
using System.Windows.Media;
using Page = iNKORE.UI.WPF.Modern.Controls.Page;

namespace iNKORE.UI.WPF.Modern.Gallery.Pages.Controls.Windows
{
    public partial class ColorPickerPage : Page
    {
        public ColorPickerPage()
        {
            InitializeComponent();
            UpdatePrimaryPreview(PrimaryPicker.SelectedColor);
        }

        private void ColorPicker_SelectedColorChanged(object sender, RoutedPropertyChangedEventArgs<Color> e)
        {
            UpdatePrimaryPreview(e.NewValue);
        }

        private void UpdatePrimaryPreview(Color color)
        {
            if (PrimaryPreview == null || PrimaryColorValue == null)
            {
                return;
            }

            PrimaryPreview.Background = new SolidColorBrush(color);
            PrimaryColorValue.Text = color.ToString();
        }
    }
}
