using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace YandexMusic.W10M
{
    public sealed partial class MainPage : Page
    {
        public MainPage()
        {
            InitializeComponent();
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            Uri audioUri;
            if (!Uri.TryCreate(UrlBox.Text.Trim(), UriKind.Absolute, out audioUri) ||
                (!string.Equals(audioUri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(audioUri.Scheme, "https", StringComparison.OrdinalIgnoreCase)))
            {
                StatusText.Text = "Введи корректную HTTP/HTTPS-ссылку на аудиофайл.";
                return;
            }

            Player.Source = audioUri;
            Player.Play();
            StatusText.Text = "Попытка воспроизведения: " + audioUri.Host;
        }

        private void StopButton_Click(object sender, RoutedEventArgs e)
        {
            Player.Stop();
            StatusText.Text = "Воспроизведение остановлено.";
        }
    }
}
