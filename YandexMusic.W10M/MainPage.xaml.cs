using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Windows.Security.Credentials;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace YandexMusic.W10M
{
    public sealed partial class MainPage : Page
    {
        private const string VaultResource = "YandexMusicW10M";
        private YandexMusicApi _api;
        private string _uid;
        private readonly ObservableCollection<TrackItem> _searchItems = new ObservableCollection<TrackItem>();
        private readonly ObservableCollection<string> _libraryItems = new ObservableCollection<string>();

        public MainPage()
        {
            InitializeComponent();
            SearchResults.ItemsSource = _searchItems;
            LibraryList.ItemsSource = _libraryItems;
            TryRestoreToken();
        }

        private void TryRestoreToken()
        {
            try
            {
                var vault = new PasswordVault();
                var credentials = vault.FindAllByResource(VaultResource);
                if (credentials.Count > 0)
                {
                    var credential = credentials[0];
                    credential.RetrievePassword();
                    TokenBox.Password = credential.Password;
                    _api = new YandexMusicApi(credential.Password);
                    StatusText.Text = "Сохранённый токен найден. Нажми «Подключить» для проверки.";
                }
            }
            catch
            {
                StatusText.Text = "Токен ещё не сохранён.";
            }
        }

        private async void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            var token = TokenBox.Password.Trim();
            if (string.IsNullOrWhiteSpace(token))
            {
                StatusText.Text = "Введи OAuth-токен.";
                MainPivot.SelectedIndex = 0;
                return;
            }

            ConnectButton.IsEnabled = false;
            StatusText.Text = "Подключаемся к Яндекс Музыке…";
            try
            {
                var api = new YandexMusicApi(token);
                var account = await api.GetAccountStatusAsync();
                _uid = account.UserId;
                _api = api;

                var vault = new PasswordVault();
                try
                {
                    foreach (var oldCredential in vault.FindAllByResource(VaultResource))
                        vault.Remove(oldCredential);
                }
                catch { }
                vault.Add(new PasswordCredential(VaultResource, "current", token));

                AccountText.Text = string.IsNullOrEmpty(account.DisplayName)
                    ? "Аккаунт подключён. Можно искать музыку и открывать библиотеку."
                    : "Вы вошли как " + account.DisplayName;
                StatusText.Text = "Подключено. UID: " + _uid;
                ConnectButton.Content = "Подключено";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Не удалось подключиться: " + ex.Message;
            }
            finally
            {
                ConnectButton.IsEnabled = true;
            }
        }

        private async void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            if (_api == null)
            {
                StatusText.Text = "Сначала подключи аккаунт на вкладке «Главная».";
                MainPivot.SelectedIndex = 0;
                return;
            }
            var query = SearchBox.Text.Trim();
            if (query.Length == 0) return;

            SearchResults.IsEnabled = false;
            _searchItems.Clear();
            try
            {
                var tracks = await _api.SearchTracksAsync(query);
                foreach (var track in tracks) _searchItems.Add(track);
                if (tracks.Count == 0) StatusText.Text = "По этому запросу треки не найдены.";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Ошибка поиска: " + ex.Message;
            }
            finally
            {
                SearchResults.IsEnabled = true;
            }
        }

        private async void LoadLikesButton_Click(object sender, RoutedEventArgs e)
        {
            if (_api == null) { MainPivot.SelectedIndex = 0; StatusText.Text = "Сначала подключи аккаунт."; return; }
            await LoadLibrary(async () => await _api.GetLikedTracksAsync(_uid));
        }

        private async void LoadPlaylistsButton_Click(object sender, RoutedEventArgs e)
        {
            if (_api == null) { MainPivot.SelectedIndex = 0; StatusText.Text = "Сначала подключи аккаунт."; return; }
            await LoadLibrary(async () => await _api.GetPlaylistsAsync(_uid));
        }

        private async Task LoadLibrary(Func<Task<ObservableCollection<string>>> loader)
        {
            _libraryItems.Clear();
            try
            {
                var items = await loader();
                foreach (var item in items) _libraryItems.Add(item);
                if (_libraryItems.Count == 0) _libraryItems.Add("Список пуст или API не вернул элементы.");
            }
            catch (Exception ex)
            {
                _libraryItems.Add("Не удалось загрузить: " + ex.Message);
            }
        }

        private void SearchResults_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = SearchResults.SelectedItem as TrackItem;
            if (selected == null) return;
            StatusText.Text = "Запускаем воспроизведение: " + selected.Title + "…";
            SearchResults.SelectedItem = null;
            PlayTrackAsync(selected);
        }

        private async void PlayTrackAsync(TrackItem track)
        {
            if (_api == null)
            {
                StatusText.Text = "Сначала подключи аккаунт.";
                return;
            }

            try
            {
                var url = await _api.GetDownloadUrlAsync(track.Id);
                Player.Source = new Uri(url);
                NowPlayingText.Text = track.Title + (track.Artist.Length > 0 ? " — " + track.Artist : "");
                Player.Play();
                PlayButton.Content = "Ⅱ";
                StatusText.Text = "Воспроизводится: " + track.Title;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Не удалось воспроизвести трек: " + ex.Message;
            }
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (Player.CurrentState == Windows.UI.Xaml.Media.MediaElementState.Playing)
            {
                Player.Pause();
                PlayButton.Content = "▶";
            }
            else
            {
                Player.Play();
                PlayButton.Content = "Ⅱ";
            }
        }
    }
}
