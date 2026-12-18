using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using iNKORE.UI.WPF.Modern.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Windows.Foundation.Metadata;
using Windows.System;
using iNKORE.UI.WPF.Modern.Gallery.DataModel;
using Windows.Gaming.Input;
using Windows.System.Profile;
using System.Windows.Automation;
using System.Diagnostics;
using Windows.Devices.Input;
using iNKORE.UI.WPF.Modern.Gallery.Helpers;
using System.Windows.Controls;
using Page = iNKORE.UI.WPF.Modern.Controls.Page;
using Frame = iNKORE.UI.WPF.Modern.Controls.Frame;
using iNKORE.UI.WPF.Modern.Gallery.Common;
using iNKORE.UI.WPF.Modern.Helpers;
using iNKORE.UI.WPF.Helpers;
using iNKORE.UI.WPF.Modern.Gallery.Controls;
using iNKORE.UI.WPF.Modern.Gallery.Pages;

namespace iNKORE.UI.WPF.Modern.Gallery
{
    /// <summary>
    /// NavigationRootPage.xaml 的交互逻辑
    /// </summary>
    public partial class NavigationRootPage : Page
    {
        public static NavigationRootPage Current;
        public static Frame RootFrame = null;

        public VirtualKey ArrowKey;

        private RootFrameNavigationHelper _navHelper;
        private bool _isGamePadConnected;
        private bool _isKeyboardConnected;
        private NavigationViewItem _allControlsMenuItem;
        private NavigationViewItem _newControlsMenuItem;
        private NavigationViewItem _designMenuItem;
        private readonly Dictionary<string, (NavigationViewItem Group, NavigationViewItem Item)> _navigationItemsById =
            new Dictionary<string, (NavigationViewItem Group, NavigationViewItem Item)>(StringComparer.Ordinal);
        private ControlInfoDataItem _iconographyItem;
        private ControlInfoDataItem _typographyItem;

        public static NavigationRootPage GetForElement(object obj)
        {
            UIElement element = (UIElement)obj;
            Window window = WindowHelper.GetWindowForElement(element);
            if (window != null)
            {
                return (NavigationRootPage)window.Content;
            }
            return null;
        }

        public NavigationView NavigationView
        {
            get { return NavigationViewControl; }
        }

        public Action NavigationViewLoaded { get; set; }


        public PageHeader PageHeader
        {
            get
            {
                return VisualTree.FindDescendants<PageHeader>(NavigationViewControl).FirstOrDefault();
            }
        }

        public NavigationRootPage()
        {
            InitializeComponent();
            // Workaround for VisualState issue that should be fixed
            // by https://github.com/microsoft/microsoft-ui-xaml/pull/2271
            //NavigationViewControl.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;

            _navHelper = new RootFrameNavigationHelper(rootFrame, NavigationViewControl);

            AddNavigationMenuItems();
            Current = this;
            RootFrame = rootFrame;

            // remove the solid-colored backgrounds behind the caption controls and system back button if we are in left mode
            // This is done when the app is loaded since before that the actual theme that is used is not "determined" yet
            Loaded += delegate (object sender, RoutedEventArgs e)
            {
                //NavigationOrientationHelper.UpdateTitleBar(NavigationOrientationHelper.IsLeftMode);
            };

            NavigationViewControl.PaneTitle = NavigationViewControl.PaneTitle + $" (v{ThemeManager.AssemblyVersion})";
        }

        public static string GetAppTitleFromSystem
        {
            get
            {
                return "iNKORE.UI.WPF.Modern";
                //if (PackagedAppHelper.IsPackagedApp)
                //{
                //    try
                //    {
                //        return Windows.ApplicationModel.Package.Current.DisplayName;
                //    }
                //    catch { }
                //}

                //if (Application.Current.MainWindow != null)
                //{
                //    return Application.Current.MainWindow.Title;
                //}
                //else
                //{
                //    return System.Reflection.Assembly.GetExecutingAssembly().GetName().Name.ToString();
                //}
            }
        }

        public bool CheckNewControlSelected()
        {
            return _newControlsMenuItem.IsSelected;
        }

        public void EnsureNavigationSelection(string id)
        {
            if (id == null || !_navigationItemsById.TryGetValue(id, out var target))
            {
                return;
            }

            target.Group.IsExpanded = true;
            NavigationView.SelectedItem = target.Item;
            target.Item.IsSelected = true;
        }

        private static readonly ContextMenuEventHandler s_contextMenuOpeningHandler = OnNavigationItemContextMenuOpening;

        private static void EnableLazyContextMenu(FrameworkElement element)
        {
            element.ContextMenuOpening += s_contextMenuOpeningHandler;
        }

        private static void OnNavigationItemContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            if (sender is not FrameworkElement element || element.ContextMenu != null)
            {
                return;
            }

            var data = element.DataContext;
            var header = data switch
            {
                ControlInfoDataItem item => $"Copy Link to {item.Title} Sample",
                ControlInfoDataGroup group => $"Copy Link to {group.Title} Samples",
                _ => null
            };

            if (header == null)
            {
                return;
            }

            var menuItem = new MenuItem
            {
                Header = header,
                Icon = new FontIcon { Glyph = "\uE8C8", FontSize = 16 },
                Tag = data
            };
            menuItem.Click += OnMenuFlyoutItemClick;
            element.ContextMenu = new ContextMenu { Items = { menuItem } };
            element.ContextMenuOpening -= s_contextMenuOpeningHandler;
        }

        private void AddNavigationMenuItems()
        {
            // Get the Design item from XAML
            _designMenuItem = DesignItem;

            foreach (var realm in ControlInfoDataSource.Instance.Realms)
            {
                // Hidden realms may still contain application-level navigation groups
                // (Home / All Controls) and design metadata used by the XAML Design item.
                // Keep those entries available without exposing the hidden realm's
                // ordinary groups in the navigation tree.
                if (realm.IsVisible)
                {
                    NavigationViewControl.MenuItems.Add(new NavigationViewItemHeader() { Content = realm.Title.ToUpper() });
                }

                foreach (var group in realm.Groups.OrderBy(i => i.Title))
                {
                    if (!realm.IsVisible)
                    {
                        if (group.UniqueId == "Design")
                        {
                            // Design is represented by the XAML menu item, but its child
                            // metadata is still required for Iconography and Typography pages.
                            foreach (var item in group.Items)
                            {
                                if (item.UniqueId == "Iconography")
                                {
                                    _iconographyItem = item;
                                }
                                else if (item.UniqueId == "Typography")
                                {
                                    _typographyItem = item;
                                }
                            }

                            continue;
                        }

                        if (group.UniqueId != "NewControls" && group.UniqueId != "AllControls")
                        {
                            continue;
                        }
                    }
                    var itemGroup = new NavigationViewItem() { Content = group.Title, Tag = group.UniqueId, DataContext = group, Icon = GetIcon(group.ImageIconPath) };

                    EnableLazyContextMenu(itemGroup);

                    AutomationProperties.SetName(itemGroup, group.Title);

                    foreach (var item in group.Items)
                    {
                        var itemInGroup = new NavigationViewItem() { IsEnabled = item.IncludedInBuild, Content = item.Title, Tag = item.UniqueId, DataContext = item, Icon = GetIcon(item.ImageIconPath) };

                        EnableLazyContextMenu(itemInGroup);

                        itemGroup.MenuItems.Add(itemInGroup);
                        AutomationProperties.SetName(itemInGroup, item.Title);

                        // Build the lookup once with the navigation tree instead of scanning
                        // every group and item when an external selection is requested.
                        if (item.UniqueId != null)
                        {
                            _navigationItemsById.TryAdd(item.UniqueId, (itemGroup, itemInGroup));
                        }

                        if (item.UniqueId == "Iconography")
                        {
                            _iconographyItem = item;
                        }
                        else if (item.UniqueId == "Typography")
                        {
                            _typographyItem = item;
                        }
                    }

                    NavigationViewControl.MenuItems.Add(itemGroup);

                    if (group.UniqueId == "AllControls")
                    {
                        this._allControlsMenuItem = itemGroup;
                    }
                    else if (group.UniqueId == "NewControls")
                    {
                        this._newControlsMenuItem = itemGroup;
                    }
                }
            }

            // Fail with a useful diagnostic if the gallery data no longer supplies
            // one of the required global navigation entries.
            if (_designMenuItem == null)
            {
                throw new InvalidOperationException("The gallery XAML is missing the required Design navigation item.");
            }

            if (_newControlsMenuItem == null || _allControlsMenuItem == null)
            {
                throw new InvalidOperationException(
                    "The gallery navigation data must contain the NewControls and AllControls groups, including groups in hidden realms.");
            }

            // Move "What's New", "Design", and "All Controls" to the top of the NavigationView
            NavigationViewControl.MenuItems.Remove(_allControlsMenuItem);
            NavigationViewControl.MenuItems.Remove(_newControlsMenuItem);
            NavigationViewControl.MenuItems.Remove(_designMenuItem);
            
            // Insert in order: Home, Design, All Controls
            NavigationViewControl.MenuItems.Insert(0, _allControlsMenuItem);
            NavigationViewControl.MenuItems.Insert(0, _designMenuItem);
            NavigationViewControl.MenuItems.Insert(0, _newControlsMenuItem);

            // Separate the top-level items from the rest of the categories.
            NavigationViewControl.MenuItems.Insert(3, new NavigationViewItemSeparator());

            _newControlsMenuItem.Loaded += OnNewControlsMenuItemLoaded;
            NavigationViewControl.SelectedItem = _newControlsMenuItem;
        }

        private static void OnMenuFlyoutItemClick(object sender, RoutedEventArgs e)
        {
            switch ((sender as MenuItem).Tag)
            {
                case ControlInfoDataItem item:
                    //ProtocolActivationClipboardHelper.Copy(item);
                    return;
                case ControlInfoDataGroup group:
                    //ProtocolActivationClipboardHelper.Copy(group);
                    return;
            }
        }

        private static IconElement GetIcon(string imagePath)
        {
            return imagePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ?
                        (IconElement)new BitmapIcon() { UriSource = new Uri(imagePath, UriKind.RelativeOrAbsolute), ShowAsMonochrome = false } :
                        (IconElement)new FontIcon()
                        {
                            // FontFamily = new FontFamily("Segoe MDL2 Assets"),
                            Glyph = imagePath,
                            FontSize = 16
                        };
        }

        private void OnNewControlsMenuItemLoaded(object sender, RoutedEventArgs e)
        {
            //if (IsFocusSupported && NavigationViewControl.DisplayMode == NavigationViewDisplayMode.Expanded)
            //{
            //    //controlsSearchBox.Focus(FocusState.Keyboard);
            //}
        }

        private void OnGamepadRemoved(object sender, Gamepad e)
        {
            _isGamePadConnected = Gamepad.Gamepads.Any();
        }

        private void OnGamepadAdded(object sender, Gamepad e)
        {
            _isGamePadConnected = Gamepad.Gamepads.Any();
        }

        private void OnNavigationViewControlLoaded(object sender, RoutedEventArgs e)
        {
            // Delay necessary to ensure NavigationView visual state can match navigation
            Task.Delay(500).ContinueWith(_ => this.NavigationViewLoaded?.Invoke(), TaskScheduler.FromCurrentSynchronizationContext());
        }

        object _lastItem = null;

        private void OnNavigationViewSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            if (args.IsSettingsSelected)
            {
                if (rootFrame.CurrentSourcePageType != typeof(SettingsPage))
                {
                    rootFrame.Navigate(typeof(SettingsPage));
                }
            }
            else
            {
                var selectedItem = args.SelectedItemContainer;

                if (selectedItem == _allControlsMenuItem || selectedItem == _newControlsMenuItem)
                {
                    Type item = null;
                    if (selectedItem == _allControlsMenuItem) item = typeof(AllControlsPage);
                    else if (selectedItem == _newControlsMenuItem) item = typeof(NewControlsPage);

                    if (_lastItem == (object)item) return;
                    _lastItem = item;
                    rootFrame.Navigate(item);
                }
                else if (selectedItem?.Tag?.ToString() == "Iconography")
                {
                    var iconographyId = "Iconography";
                    if (_lastItem?.ToString() == iconographyId) return;
                    _lastItem = iconographyId;

                    if (_iconographyItem != null)
                    {
                        rootFrame.Navigate(ItemPage.Create(_iconographyItem));
                    }
                }
                else if (selectedItem?.Tag?.ToString() == "Typography")
                {
                    // Handle Typography navigation
                    var typographyId = "Typography";
                    if (_lastItem?.ToString() == typographyId) return;
                    _lastItem = typographyId;

                    if (_typographyItem != null)
                    {
                        rootFrame.Navigate(ItemPage.Create(_typographyItem));
                    }
                }
                else
                {
                    if (selectedItem.DataContext is ControlInfoDataGroup)
                    {
                        var item = (ControlInfoDataGroup)selectedItem.DataContext;
                        if (item == _lastItem) return;

                        _lastItem = item;
                        rootFrame.Navigate(SectionPage.Create(item));
                    }
                    else if (selectedItem.DataContext is ControlInfoDataItem)
                    {
                        var item = (ControlInfoDataItem)selectedItem.DataContext;
                        if (item == _lastItem) return;

                        _lastItem = item;
                        rootFrame.Navigate(ItemPage.Create(item));
                    }
                    else
                    {
                    }
                }

            }
        }

        private void OnRootFrameNavigated(object sender, NavigationEventArgs e)
        {
            if (rootFrame.SourcePageType == typeof(AllControlsPage) ||
                rootFrame.SourcePageType == typeof(NewControlsPage) ||
                rootFrame.SourcePageType == typeof(SearchResultsPage))
            {
                NavigationViewControl.AlwaysShowHeader = false;
            }
            else
            {
                NavigationViewControl.AlwaysShowHeader = true;
            }

            // Update the selected NavigationViewItem based on the page type
            NavigationViewItem newItem = null;

            if (rootFrame.SourcePageType == typeof(SettingsPage))
            {
                _lastItem = typeof(SettingsPage);
            }
            else if (rootFrame.SourcePageType == typeof(AllControlsPage))
            {
                _lastItem = rootFrame.SourcePageType;
                newItem = _allControlsMenuItem;
            }
            else if (rootFrame.SourcePageType == typeof(NewControlsPage))
            {
                _lastItem = rootFrame.SourcePageType;
                newItem = _newControlsMenuItem;
            }
            else if (rootFrame.SourcePageType == typeof(SearchResultsPage))
            {
                _lastItem = typeof(SearchResultsPage);
            }
            else if (rootFrame.SourcePageType == typeof(SectionPage))
            {
                var page = (SectionPage)rootFrame.Content;
                _lastItem = page.Group;
                foreach (NavigationViewItemBase item in NavigationViewControl.MenuItems)
                {
                    if (item.DataContext == page.Group)
                    {
                        newItem = (NavigationViewItem)item;
                        break;
                    }
                }
            }
            else if (rootFrame.SourcePageType == typeof(ItemPage))
            {
                var page = (ItemPage)rootFrame.Content;
                _lastItem = page.Item;
                foreach (NavigationViewItemBase item in NavigationViewControl.MenuItems)
                {
                    if (item.DataContext == page.Item.Parent && item is NavigationViewItem itemx)
                    {
                        foreach (NavigationViewItemBase child in itemx.MenuItems)
                        {
                            if (child.DataContext == page.Item && child is NavigationViewItem childx)
                            {
                                newItem = childx;
                                break;
                            }
                        }
                    }
                }
            }
            
            if (newItem != null && NavigationViewControl.SelectedItem != newItem)
            {
                NavigationViewControl.SelectedItem = newItem;
            }
        }

        private void OnControlsSearchBoxTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                var suggestions = new List<ControlInfoDataItem>();

                var querySplit = sender.Text.Split(' ');
                foreach (var realm in ControlInfoDataSource.Instance.Realms)
                {
                    foreach (var group in realm.Groups)
                    {
                        var matchingItems = group.Items.Where
                            (item =>
                            {
                                // Idea: check for every word entered (separated by space) if it is in the name, 
                                // e.g. for query "split button" the only result should "SplitButton" since its the only query to contain "split" and "button"
                                // If any of the sub tokens is not in the string, we ignore the item. So the search gets more precise with more words
                                bool flag = item.IncludedInBuild;
                                foreach (string queryToken in querySplit)
                                {
                                    // Check if token is not in string
                                    if (item.Title.IndexOf(queryToken, StringComparison.CurrentCultureIgnoreCase) < 0)
                                    {
                                        // Token is not in string, so we ignore this item.
                                        flag = false;
                                    }
                                }
                                return flag;
                            });
                        foreach (var item in matchingItems)
                        {
                            suggestions.Add(item);
                        }
                    }
                }
                if (suggestions.Count > 0)
                {
                    controlsSearchBox.ItemsSource = suggestions.OrderByDescending(i => i.Title.StartsWith(sender.Text, StringComparison.CurrentCultureIgnoreCase)).ThenBy(i => i.Title);
                }
                else
                {
                    controlsSearchBox.ItemsSource = new string[] { "No results found" };
                }
            }
        }

        private void OnControlsSearchBoxQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            if (args.ChosenSuggestion != null && args.ChosenSuggestion is ControlInfoDataItem)
            {
                var infoDataItem = args.ChosenSuggestion as ControlInfoDataItem;
                var itemId = infoDataItem.UniqueId;
                EnsureItemIsVisibleInNavigation(infoDataItem.Title);
                rootFrame.Navigate(ItemPage.Create(infoDataItem));
            }
            else if (!string.IsNullOrEmpty(args.QueryText))
            {
                RootFrame.Navigate(SearchResultsPage.Create(args.QueryText));
            }
        }

        public void EnsureItemIsVisibleInNavigation(string name)
        {
            bool changedSelection = false;
            foreach (object rawItem in NavigationView.MenuItems)
            {
                // Check if we encountered the separator
                if (!(rawItem is NavigationViewItem))
                {
                    // Skipping this item
                    continue;
                }

                var item = rawItem as NavigationViewItem;

                // Check if we are this category
                if ((string)item.Content == name)
                {
                    NavigationView.SelectedItem = item;
                    changedSelection = true;
                }
                // We are not :/
                else
                {
                    // Maybe one of our items is? ಠಿ_ಠ
                    if (item.MenuItems.Count != 0)
                    {
                        foreach (NavigationViewItem child in item.MenuItems)
                        {
                            if ((string)child.Content == name)
                            {
                                // We are the item corresponding to the selected one, update selection!

                                // Deal with differences in displaymodes
                                if (NavigationView.PaneDisplayMode == NavigationViewPaneDisplayMode.Top)
                                {
                                    // In Topmode, the child is not visible, so set parent as selected
                                    // Everything else does not work unfortunately
                                    NavigationView.SelectedItem = item;
                                }
                                else
                                {
                                    // Expand so we animate
                                    item.IsExpanded = true;
                                    // Ensure parent is expanded so we actually show the selection indicator
                                    NavigationView.UpdateLayout();
                                    // Set selected item
                                    NavigationView.SelectedItem = child;
                                }
                                // Set to true to also skip out of outer for loop
                                changedSelection = true;
                                // Break out of child iteration for loop
                                break;
                            }
                        }
                    }
                }
                // We updated selection, break here!
                if (changedSelection)
                {
                    break;
                }
            }
        }

        private void NavigationViewControl_PaneClosing(NavigationView sender, NavigationViewPaneClosingEventArgs args)
        {
            UpdateAppTitleMargin(sender);
        }

        private void NavigationViewControl_PaneOpening(NavigationView sender, object args)
        {
            UpdateAppTitleMargin(sender);
        }

        private void NavigationViewControl_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
        {
            Thickness currMargin = AppTitleBar.Margin;
            if (sender.DisplayMode == NavigationViewDisplayMode.Minimal)
            {
                AppTitleBar.Margin = new Thickness((sender.CompactPaneLength * 2), currMargin.Top, currMargin.Right, currMargin.Bottom);

            }
            else
            {
                AppTitleBar.Margin = new Thickness(sender.CompactPaneLength, currMargin.Top, currMargin.Right, currMargin.Bottom);
            }
            AppTitleBar.Visibility = sender.PaneDisplayMode == NavigationViewPaneDisplayMode.Top ? Visibility.Collapsed : Visibility.Visible;
            UpdateAppTitleMargin(sender);
            UpdateHeaderMargin(sender);
        }

        private void UpdateAppTitleMargin(NavigationView sender)
        {
            const int smallLeftIndent = 2; //, largeLeftIndent = 24;


            Thickness currMargin = AppTitle.Margin;
            AppTitle.Margin = new Thickness(smallLeftIndent, currMargin.Top, currMargin.Right, currMargin.Bottom);

            //if ((sender.DisplayMode == NavigationViewDisplayMode.Expanded && sender.IsPaneOpen) ||
            //         sender.DisplayMode == NavigationViewDisplayMode.Minimal)
            //{
            //    AppTitle.Margin = new Thickness(smallLeftIndent, currMargin.Top, currMargin.Right, currMargin.Bottom);
            //}
            //else
            //{
            //    AppTitle.Margin = new Thickness(largeLeftIndent, currMargin.Top, currMargin.Right, currMargin.Bottom);
            //}
        }

        private void UpdateHeaderMargin(NavigationView sender)
        {
            if (PageHeader != null)
            {
                if (sender.DisplayMode == NavigationViewDisplayMode.Minimal)
                {
                    PageHeader.HeaderPadding = (Thickness)App.Current.Resources["PageHeaderMinimalPadding"];
                }
                else
                {
                    PageHeader.HeaderPadding = (Thickness)App.Current.Resources["PageHeaderDefaultPadding"];
                }
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {

        }

        private void rootFrame_Navigating(object sender, NavigatingCancelEventArgs e)
        {

        }

        private void OnRootFrameNavigating(object sender, NavigatingCancelEventArgs e)
        {
            if (e.Uri != null)
            {
               if(e.Uri.Scheme.ToLower().StartsWith("http"))
                {
                    e.Cancel = true;
                    App.BrowseWeb(e.Uri.OriginalString);
                }
            }
        }
    }
}
