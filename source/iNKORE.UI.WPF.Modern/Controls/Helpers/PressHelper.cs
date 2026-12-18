using System.Windows;
using System.Windows.Input;

namespace iNKORE.UI.WPF.Modern.Controls.Helpers
{
    public static class PressHelper
    {
        private static readonly MouseButtonEventHandler s_mouseLeftButtonDownHandler = OnMouseLeftButtonDown;
        private static readonly MouseButtonEventHandler s_mouseLeftButtonUpHandler = OnMouseLeftButtonUp;
        private static readonly MouseEventHandler s_mouseEnterHandler = OnMouseEnter;
        private static readonly MouseEventHandler s_mouseLeaveHandler = OnMouseLeave;

        #region IsEnabled

        public static bool GetIsEnabled(UIElement element)
        {
            return (bool)element.GetValue(IsEnabledProperty);
        }

        public static void SetIsEnabled(UIElement element, bool value)
        {
            element.SetValue(IsEnabledProperty, value);
        }

        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(PressHelper),
            new PropertyMetadata(OnIsEnabledChanged));

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var element = (UIElement)d;
            if ((bool)e.NewValue)
            {
                element.PreviewMouseLeftButtonDown += s_mouseLeftButtonDownHandler;
                element.PreviewMouseLeftButtonUp += s_mouseLeftButtonUpHandler;
                element.MouseEnter += s_mouseEnterHandler;
                element.MouseLeave += s_mouseLeaveHandler;
                UpdateIsPressed(element);
            }
            else
            {
                element.PreviewMouseLeftButtonDown -= s_mouseLeftButtonDownHandler;
                element.PreviewMouseLeftButtonUp -= s_mouseLeftButtonUpHandler;
                element.MouseEnter -= s_mouseEnterHandler;
                element.MouseLeave -= s_mouseLeaveHandler;
                element.ClearValue(IsPressedPropertyKey);
            }
        }

        #endregion

        #region IsPressed

        public static bool GetIsPressed(UIElement element)
        {
            return (bool)element.GetValue(IsPressedProperty);
        }

        private static void SetIsPressed(UIElement element, bool value)
        {
            element.SetValue(IsPressedPropertyKey, value);
        }

        private static readonly DependencyPropertyKey IsPressedPropertyKey =
            DependencyProperty.RegisterAttachedReadOnly(
                "IsPressed",
                typeof(bool),
                typeof(PressHelper),
                null);

        public static readonly DependencyProperty IsPressedProperty =
            IsPressedPropertyKey.DependencyProperty;

        #endregion

        private static void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            UpdateIsPressed((UIElement)sender);
        }

        private static void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            UpdateIsPressed((UIElement)sender);
        }

        private static void OnMouseEnter(object sender, MouseEventArgs e)
        {
            UpdateIsPressed((UIElement)sender);
        }

        private static void OnMouseLeave(object sender, MouseEventArgs e)
        {
            UpdateIsPressed((UIElement)sender);
        }

        private static void UpdateIsPressed(UIElement element)
        {
            Rect itemBounds = new Rect(new Point(), element.RenderSize);

            if (Mouse.LeftButton == MouseButtonState.Pressed &&
                element.IsMouseOver &&
                itemBounds.Contains(Mouse.GetPosition(element)))
            {
                SetIsPressed(element, true);
            }
            else
            {
                element.ClearValue(IsPressedPropertyKey);
            }
        }
    }
}
