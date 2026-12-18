using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace iNKORE.UI.WPF.Modern.Common
{
    internal class PopupRepositionHelper : IDisposable
    {
        public PopupRepositionHelper(Popup popup, UIElement target)
        {
            m_popup = popup ?? throw new ArgumentNullException(nameof(popup));
            m_target = target ?? throw new ArgumentNullException(nameof(target));
            m_repositionPopupAction = RepositionPopup;

            m_popup.Opened += OnPopupOpened;
            m_popup.Closed += OnPopupClosed;
            if (m_target is FrameworkElement frameworkElement)
            {
                frameworkElement.Loaded += OnTargetLoaded;
                frameworkElement.Unloaded += OnTargetUnloaded;
            }
        }

        public void Dispose()
        {
            if (m_isDisposed)
            {
                return;
            }

            m_isDisposed = true;
            m_popup.Opened -= OnPopupOpened;
            m_popup.Closed -= OnPopupClosed;
            if (m_target is FrameworkElement frameworkElement)
            {
                frameworkElement.Loaded -= OnTargetLoaded;
                frameworkElement.Unloaded -= OnTargetUnloaded;
            }
            DetachTargetTracking();
            CancelPendingReposition();
            m_isPopupOpen = false;
            m_popupPosition = default;
        }

        private void OnPopupOpened(object sender, EventArgs e)
        {
            if (m_isDisposed || m_isPopupOpen)
            {
                return;
            }

            m_isPopupOpen = true;
            AttachTargetTracking();
        }

        private void OnPopupClosed(object sender, EventArgs e)
        {
            m_isPopupOpen = false;
            DetachTargetTracking();
            CancelPendingReposition();
            m_popupPosition = default;
        }

        private void OnTargetLoaded(object sender, RoutedEventArgs e)
        {
            AttachTargetTracking();
        }

        private void OnTargetUnloaded(object sender, RoutedEventArgs e)
        {
            DetachTargetTracking();
            CancelPendingReposition();
            m_popupPosition = default;
        }

        private bool IsTargetLoaded =>
            m_target is not FrameworkElement frameworkElement || frameworkElement.IsLoaded;

        private void AttachTargetTracking()
        {
            if (m_isDisposed || !m_isPopupOpen || !IsTargetLoaded)
            {
                return;
            }

            m_target.LayoutUpdated -= OnTargetLayoutUpdated;
            m_target.LayoutUpdated += OnTargetLayoutUpdated;

            var hostWindow = Window.GetWindow(m_target);
            if (!ReferenceEquals(m_hostWindow, hostWindow))
            {
                if (m_hostWindow != null)
                {
                    m_hostWindow.LocationChanged -= OnHostWindowLocationChanged;
                }

                m_hostWindow = hostWindow;
                if (m_hostWindow != null)
                {
                    m_hostWindow.LocationChanged += OnHostWindowLocationChanged;
                }
            }
        }

        private void DetachTargetTracking()
        {
            m_target.LayoutUpdated -= OnTargetLayoutUpdated;
            if (m_hostWindow != null)
            {
                m_hostWindow.LocationChanged -= OnHostWindowLocationChanged;
                m_hostWindow = null;
            }
        }

        private void OnTargetLayoutUpdated(object sender, EventArgs e)
        {
            ScheduleReposition();
        }

        private void OnHostWindowLocationChanged(object sender, EventArgs e)
        {
            ScheduleReposition();
        }

        private void ScheduleReposition()
        {
            if (m_isDisposed || !m_isPopupOpen || !IsTargetLoaded ||
                m_pendingReposition?.Status == DispatcherOperationStatus.Pending)
            {
                return;
            }

            // LayoutUpdated can fire many times during one layout pass. Coalesce those
            // notifications so the coordinate transform and Popup.Reposition run once
            // at render priority for the latest settled layout.
            m_pendingReposition = m_target.Dispatcher.BeginInvoke(
                DispatcherPriority.Render,
                m_repositionPopupAction);
        }

        private void CancelPendingReposition()
        {
            var operation = m_pendingReposition;
            m_pendingReposition = null;
            if (operation?.Status == DispatcherOperationStatus.Pending)
            {
                operation.Abort();
            }
        }

        private void RepositionPopup()
        {
            m_pendingReposition = null;
            if (m_isDisposed || !m_isPopupOpen || !IsTargetLoaded)
            {
                return;
            }

            var child = m_popup.Child;
            if (child == null || !child.IsVisible || !m_target.IsVisible)
            {
                return;
            }

            var position = child.TranslatePoint(new Point(), m_target);
            if (m_popupPosition != position)
            {
                m_popupPosition = position;
                m_popup.Reposition();
            }
        }

        private readonly Popup m_popup;
        private readonly UIElement m_target;
        private bool m_isPopupOpen;
        private bool m_isDisposed;
        private Point m_popupPosition;
        private Window m_hostWindow;
        private DispatcherOperation m_pendingReposition;
        private readonly Action m_repositionPopupAction;
    }
}
