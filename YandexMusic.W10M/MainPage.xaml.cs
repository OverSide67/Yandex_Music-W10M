using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace YandexMusic.W10M
{
    public sealed partial class MainPage : Page
    {
        private const string MusicUrl = "https://music.yandex.ru/";

        public MainPage()
        {
            InitializeComponent();
            Loaded += MainPage_Loaded;
        }

        private void MainPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (MusicWebView.Source == null)
                NavigateHome();
        }

        private void NavigateHome()
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
            MusicWebView.Navigate(new Uri(MusicUrl));
        }

        private void HomeButton_Click(object sender, RoutedEventArgs e)
        {
            NavigateHome();
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (MusicWebView.CanGoBack)
                MusicWebView.GoBack();
            else
                NavigateHome();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
            MusicWebView.Refresh();
        }

        private void MusicWebView_NavigationStarting(WebView sender, WebViewNavigationStartingEventArgs args)
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
        }

        private void MusicWebView_NavigationCompleted(WebView sender, WebViewNavigationCompletedEventArgs args)
        {
            if (!args.IsSuccess)
            {
                ErrorText.Text = "Страница не загрузилась. Код ошибки: " + args.WebErrorStatus.ToString();
                ErrorPanel.Visibility = Visibility.Visible;
            }
        }

        private void MusicWebView_NavigationFailed(object sender, WebViewNavigationFailedEventArgs e)
        {
            ErrorText.Text = "Ошибка загрузки: " + e.WebErrorStatus.ToString();
            ErrorPanel.Visibility = Visibility.Visible;
        }
    }
}
