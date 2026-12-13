using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Windows.Security.Credentials;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace YandexMusic.W10M
{
    public sealed partial class MainPage : Page
    {
        private const string VaultResource = "YandexMusicW10M";
        private YandexMusicApi _api;
        private PlayerService _player;
        private string _uid;
        private CancellationTokenSource _searchCancellation;
        private readonly ObservableCollection<TrackItem> _searchItems =
            new ObservableCollection<TrackItem>();
        private readonly ObservableCollection<string> _libraryItems =
            new ObservableCollection<string>();

        public MainPage()
        {
            InitializeComponent();
            SearchResults.ItemsSource = _searchItems;
            LibraryList.ItemsSource = _libraryItems;

            _player = new PlayerService();
            _player.StatusChanged += Player_StatusChanged;
            _player.PlaybackError += Player_PlaybackError;
            TryRestoreToken();
        }

        private async void Player_StatusChanged(string message)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                if (message == "Воспроизведение") PlayButton.Content = "Ⅱ";
                else if (message == "Пауза" || message == "Трек завершён")
                    PlayButton.Content = "▶";
                StatusText.Text = message;
            });
        }

        private async void Player_PlaybackError(string message)
        {
            await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                PlayButton.Content = "▶";
                StatusText.Text = "Ошибка воспроизведения: " + message;
            });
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
            if (String.IsNullOrWhiteSpace(token))
            {
                StatusText.Text = "Введи OAuth-токен.";
                MainPivot.SelectedIndex = 0;
                return;
            }

            ConnectButton.IsEnabled = false;
            StatusText.Text = "Проверяем подключение…";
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

                AccountText.Text = String.IsNullOrEmpty(account.DisplayName)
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

            if (_searchCancellation != null)
                _searchCancellation.Cancel();
            _searchCancellation = new CancellationTokenSource();
            var cancellation = _searchCancellation;

            SearchButton.IsEnabled = false;
            _searchItems.Clear();
            try
            {
                var tracks = await _api.SearchTracksAsync(query, cancellation.Token);
                foreach (var track in tracks) _searchItems.Add(track);
                if (tracks.Count == 0) StatusText.Text = "По этому запросу треки не найдены.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                StatusText.Text = "Ошибка поиска: " + ex.Message;
            }
            finally
            {
                if (Object.ReferenceEquals(_searchCancellation, cancellation))
                    _searchCancellation = null;
                cancellation.Dispose();
                SearchButton.IsEnabled = true;
            }
        }

        private async void LoadLikesButton_Click(object sender, RoutedEventArgs e)
        {
            if (_api == null)
            {
                MainPivot.SelectedIndex = 0;
                StatusText.Text = "Сначала подключи аккаунт.";
                return;
            }
            await LoadLibrary(async () => await _api.GetLikedTracksAsync(_uid));
        }

        private async void LoadPlaylistsButton_Click(object sender, RoutedEventArgs e)
        {
            if (_api == null)
            {
                MainPivot.SelectedIndex = 0;
                StatusText.Text = "Сначала подключи аккаунт.";
                return;
            }
            await LoadLibrary(async () => await _api.GetPlaylistsAsync(_uid));
        }

        private async Task LoadLibrary(Func<Task<ObservableCollection<string>>> loader)
        {
            _libraryItems.Clear();
            try
            {
                var items = await loader();
                foreach (var item in items) _libraryItems.Add(item);
                if (_libraryItems.Count == 0)
                    _libraryItems.Add("Список пуст или API не вернул элементы.");
            }
            catch (Exception ex)
            {
                _libraryItems.Add("Не удалось загрузить: " + ex.Message);
            }
        }

        private void SearchResults_SelectionChanged(
            object sender, SelectionChangedEventArgs e)
        {
            var selected = SearchResults.SelectedItem as TrackItem;
            if (selected == null) return;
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
                StatusText.Text = "Получаем аудиопоток: " + track.Title + "…";
                var url = await _api.GetDownloadUrlAsync(track.Id);
                _player.Play(url, track.Title, track.Artist);
                NowPlayingText.Text = track.Title +
                    (track.Artist.Length > 0 ? " — " + track.Artist : "");
                PlayButton.Content = "Ⅱ";
            }
            catch (Exception ex)
            {
                StatusText.Text = "Не удалось воспроизвести трек: " + ex.Message;
            }
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            _player.Toggle();
        }
    }
}
