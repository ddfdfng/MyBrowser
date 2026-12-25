using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyBrowser
{
    public partial class MainWindow : Window
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const double SidebarWidth = 244;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly ObservableCollection<BrowserTab> _tabs = new();
        private BrowserTab? _activeTab;
        private bool _isSwitchingTab;
        private bool _isSidebarVisible = true;

        public MainWindow()
        {
            InitializeComponent();
            TabsList.ItemsSource = _tabs;
            SourceInitialized += OnSourceInitialized;
            InitializeWebView();
            UpdatePlaceholder();
            UpdateSidebarToggleVisual();
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }

        private async void InitializeWebView()
        {
            await WebView.EnsureCoreWebView2Async();

            WebView.CoreWebView2.FaviconChanged += async (s, e) =>
            {
                if (_isSwitchingTab || _activeTab == null) return;
                var uri = WebView.CoreWebView2.FaviconUri;
                if (string.IsNullOrWhiteSpace(uri)) return;

                await Dispatcher.InvokeAsync(() =>
                {
                    try
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.UriSource = new Uri(uri);
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.EndInit();
                        _activeTab.Favicon = bmp;
                    }
                    catch { /* ігноруємо биті іконки */ }
                });
            };

            var firstTab = new BrowserTab("Google", "https://www.google.com");
            _tabs.Add(firstTab);
            ActivateTab(firstTab);

            WebView.CoreWebView2.SourceChanged += (s, e) =>
            {
                if (_isSwitchingTab || _activeTab == null) return;
                Dispatcher.Invoke(() =>
                {
                    var url = WebView.Source?.ToString() ?? "";
                    _activeTab.RecordNavigation(url);
                    UrlBox.Text = url;
                    UpdatePlaceholder();
                });
            };

            WebView.CoreWebView2.DocumentTitleChanged += (s, e) =>
            {
                if (_isSwitchingTab || _activeTab == null) return;
                Dispatcher.Invoke(() =>
                {
                    var title = WebView.CoreWebView2.DocumentTitle;
                    _activeTab.Title = string.IsNullOrWhiteSpace(title) ? "Вкладка" : title;
                });
            };

            WebView.PreviewKeyDown += (s, e) =>
            {
                if (HandleShortcut(e.Key))
                    e.Handled = true;
            };
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && UrlBox.IsKeyboardFocused)
            {
                e.Handled = true;
                if (_activeTab != null) UrlBox.Text = _activeTab.Url;
                Keyboard.ClearFocus();
                return;
            }

            if (HandleShortcut(e.Key))
                e.Handled = true;
        }

        private bool HandleShortcut(Key key)
        {
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            bool alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);

            if (ctrl && key == Key.T)
            {
                CreateAndActivateNewTab();
                return true;
            }
            if (ctrl && key == Key.W)
            {
                CloseActiveTab();
                return true;
            }
            if (ctrl && key == Key.L)
            {
                SetSidebarVisible(true);
                FocusAddressBar();
                return true;
            }
            if (ctrl && key == Key.B)
            {
                ToggleSidebar();
                return true;
            }
            if ((ctrl && key == Key.R) || key == Key.F5)
            {
                WebView.Reload();
                return true;
            }
            if (ctrl && key == Key.Tab)
            {
                SwitchTabRelative(shift ? -1 : 1);
                return true;
            }
            if (alt && key == Key.Left)
            {
                GoBackTab();
                return true;
            }
            if (alt && key == Key.Right)
            {
                GoForwardTab();
                return true;
            }

            return false;
        }

        private void ToggleSidebarClick(object sender, RoutedEventArgs e) => ToggleSidebar();

        private void ToggleSidebar() => SetSidebarVisible(!_isSidebarVisible);

        private void SetSidebarVisible(bool visible)
        {
            _isSidebarVisible = visible;
            SidebarPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            SidebarCol.Width = visible ? new GridLength(SidebarWidth) : new GridLength(0);
            UpdateSidebarToggleVisual();
        }

        private void UpdateSidebarToggleVisual()
        {
            SidebarToggleBtn.Foreground = _isSidebarVisible
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#818CF8"))
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#A1A1AA"));
        }

        private void FocusAddressBar()
        {
            UrlBox.Focus();
            UrlBox.SelectAll();
        }

        private void CreateAndActivateNewTab()
        {
            var tab = new BrowserTab("Нова вкладка", "https://www.google.com");
            _tabs.Add(tab);
            ActivateTab(tab);
            Dispatcher.BeginInvoke(new Action(FocusAddressBar));
        }

        private void CloseActiveTab()
        {
            if (_activeTab == null) return;
            RemoveTab(_activeTab);
        }

        private void SwitchTabRelative(int delta)
        {
            if (_tabs.Count <= 1 || _activeTab == null) return;
            int current = _tabs.IndexOf(_activeTab);
            int next = (current + delta + _tabs.Count) % _tabs.Count;
            ActivateTab(_tabs[next]);
        }

        private void NewTabClick(object sender, RoutedEventArgs e) => CreateAndActivateNewTab();

        private void TabSelect_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is Border border && border.DataContext is BrowserTab tab)
            {
                if (e.ChangedButton == MouseButton.Middle)
                {
                    RemoveTab(tab);
                    return;
                }
                ActivateTab(tab);
            }
        }

        private void CloseTabClick(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            if (sender is not Button btn || btn.Tag is not BrowserTab tab) return;
            RemoveTab(tab);
        }

        private void RemoveTab(BrowserTab tab)
        {
            int index = _tabs.IndexOf(tab);
            if (index < 0) return;

            _tabs.RemoveAt(index);

            if (_tabs.Count == 0)
            {
                var fallback = new BrowserTab("Нова вкладка", "https://www.google.com");
                _tabs.Add(fallback);
                ActivateTab(fallback);
                return;
            }

            if (_activeTab == tab)
            {
                int nextIndex = Math.Clamp(index, 0, _tabs.Count - 1);
                ActivateTab(_tabs[nextIndex]);
            }
        }

        private void ActivateTab(BrowserTab tab)
        {
            foreach (var t in _tabs)
                t.IsActive = ReferenceEquals(t, tab);

            _activeTab = tab;
            _isSwitchingTab = true;
            UrlBox.Text = tab.Url;
            UpdatePlaceholder();

            if (WebView.CoreWebView2 != null && Uri.TryCreate(tab.Url, UriKind.Absolute, out var uri))
            {
                if (WebView.Source != uri)
                    WebView.Source = uri;
            }
            _isSwitchingTab = false;
        }

        private void GoBackTab()
        {
            if (_activeTab != null && _activeTab.CanGoBack)
            {
                var prevUrl = _activeTab.GoBack();
                if (prevUrl != null)
                {
                    _isSwitchingTab = true;
                    UrlBox.Text = prevUrl;
                    WebView.Source = new Uri(prevUrl);
                    _isSwitchingTab = false;
                }
            }
            else if (WebView.CanGoBack)
            {
                WebView.GoBack();
            }
        }

        private void GoForwardTab()
        {
            if (_activeTab != null && _activeTab.CanGoForward)
            {
                var nextUrl = _activeTab.GoForward();
                if (nextUrl != null)
                {
                    _isSwitchingTab = true;
                    UrlBox.Text = nextUrl;
                    WebView.Source = new Uri(nextUrl);
                    _isSwitchingTab = false;
                }
            }
            else if (WebView.CanGoForward)
            {
                WebView.GoForward();
            }
        }

        private void UrlBox_TextChanged(object sender, TextChangedEventArgs e) =>
            UpdatePlaceholder();

        private void UpdatePlaceholder() =>
            UrlPlaceholder.Visibility = string.IsNullOrEmpty(UrlBox.Text) ? Visibility.Visible : Visibility.Collapsed;

        private void UrlBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;

            string input = UrlBox.Text.Trim();
            if (string.IsNullOrEmpty(input)) return;

            if (!input.StartsWith("http://") && !input.StartsWith("https://"))
            {
                if (input.Contains(".") && !input.Contains(" "))
                    input = "https://" + input;
                else
                    input = "https://www.google.com/search?q=" + Uri.EscapeDataString(input);
            }

            _activeTab?.RecordNavigation(input);
            WebView.Source = new Uri(input);
        }

        private void DragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                return;
            }

            if (Mouse.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); }
                catch { }
            }
        }

        private void MinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void MaximizeClick(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void ToggleMaximize()
        {
            if (WindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Normal;
                MaxBtn.Content = "□";
            }
            else
            {
                WindowState = WindowState.Maximized;
                MaxBtn.Content = "❐";
            }
        }

        private void CloseClick(object sender, RoutedEventArgs e) => Close();

        private void BackClick(object sender, RoutedEventArgs e) => GoBackTab();
        private void ForwardClick(object sender, RoutedEventArgs e) => GoForwardTab();
        private void ReloadClick(object sender, RoutedEventArgs e) => WebView.Reload();
    }

    public class BrowserTab : INotifyPropertyChanged
    {
        private readonly List<string> _history = new();
        private int _historyIndex = -1;

        private string _title;
        private string _url;
        private bool _isActive;

        private ImageSource? _favicon;
        public ImageSource? Favicon
        {
            get => _favicon;
            set { _favicon = value; OnPropertyChanged(nameof(Favicon)); }
        }

        public BrowserTab(string title, string url)
        {
            _title = title;
            _url = url;
            RecordNavigation(url);
        }

        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        public string Url
        {
            get => _url;
            set { _url = value; OnPropertyChanged(nameof(Url)); }
        }

        public bool IsActive
        {
            get => _isActive;
            set { _isActive = value; OnPropertyChanged(nameof(IsActive)); }
        }

        public bool CanGoBack => _historyIndex > 0;
        public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

        public void RecordNavigation(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;
            if (_historyIndex >= 0 && _history[_historyIndex] == url)
            {
                Url = url;
                return;
            }

            if (_historyIndex < _history.Count - 1)
                _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);

            _history.Add(url);
            _historyIndex = _history.Count - 1;
            Url = url;
        }

        public string? GoBack()
        {
            if (!CanGoBack) return null;
            _historyIndex--;
            Url = _history[_historyIndex];
            return Url;
        }

        public string? GoForward()
        {
            if (!CanGoForward) return null;
            _historyIndex++;
            Url = _history[_historyIndex];
            return Url;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}