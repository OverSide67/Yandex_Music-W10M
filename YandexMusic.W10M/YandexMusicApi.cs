using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Windows.Data.Json;

namespace YandexMusic.W10M
{
    public sealed class YandexMusicApi
    {
        private const string BaseUrl = "https://api.music.yandex.net";
        private readonly HttpClient _client;

        public YandexMusicApi(string token)
        {
            _client = new HttpClient();
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("OAuth", token);
            _client.DefaultRequestHeaders.Add("X-Yandex-Music-Client", "YandexMusicW10M/1.0");
        }

        private async Task<JsonObject> GetObjectAsync(string path)
        {
            var response = await _client.GetAsync(new Uri(BaseUrl + path));
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new Exception("HTTP " + (int)response.StatusCode + ": " + body);
            var root = JsonObject.Parse(body);
            JsonValue error;
            if (root.TryGetValue("error", out error))
                throw new Exception("API вернул ошибку: " + error.ToString());
            return root;
        }

        private static JsonObject ObjectAt(JsonObject source, string key)
        {
            JsonValue value;
            JsonObject result;
            return source != null && source.TryGetValue(key, out value) && value.ValueType == JsonValueType.Object
                && value.TryGetObject(out result) ? result : null;
        }

        private static JsonArray ArrayAt(JsonObject source, string key)
        {
            JsonValue value;
            JsonArray result;
            return source != null && source.TryGetValue(key, out value) && value.ValueType == JsonValueType.Array
                && value.TryGetArray(out result) ? result : null;
        }

        private static string StringAt(JsonObject source, string key)
        {
            JsonValue value;
            if (source == null || !source.TryGetValue(key, out value)) return "";
            if (value.ValueType == JsonValueType.String) return value.GetString();
            if (value.ValueType == JsonValueType.Number) return value.GetNumber().ToString(CultureInfo.InvariantCulture);
            return "";
        }

        public async Task<AccountInfo> GetAccountStatusAsync()
        {
            var root = await GetObjectAsync("/account/status");
            var result = ObjectAt(root, "result");
            var account = ObjectAt(result, "account");
            var uid = StringAt(account, "uid");
            if (string.IsNullOrEmpty(uid)) throw new Exception("В ответе нет UID аккаунта.");
            return new AccountInfo { UserId = uid, DisplayName = StringAt(account, "displayName") };
        }

        public async Task<ObservableCollection<TrackItem>> SearchTracksAsync(string query)
        {
            var path = "/search?type=track&page=0&nocorrect=false&text=" + Uri.EscapeDataString(query);
            var root = await GetObjectAsync(path);
            var result = ObjectAt(root, "result");
            var tracksObject = ObjectAt(result, "tracks");
            var items = ArrayAt(tracksObject, "results");
            var output = new ObservableCollection<TrackItem>();
            if (items == null) return output;

            foreach (var value in items)
            {
                if (value.ValueType != JsonValueType.Object) continue;
                var track = value.GetObject();
                var artists = ArrayAt(track, "artists");
                var artistNames = "";
                if (artists != null)
                {
                    foreach (var artistValue in artists)
                    {
                        if (artistValue.ValueType != JsonValueType.Object) continue;
                        var name = StringAt(artistValue.GetObject(), "name");
                        if (name.Length > 0) artistNames += (artistNames.Length == 0 ? "" : ", ") + name;
                    }
                }
                output.Add(new TrackItem
                {
                    Id = StringAt(track, "id"),
                    Title = StringAt(track, "title"),
                    Artist = artistNames
                });
            }
            return output;
        }

        public async Task<ObservableCollection<string>> GetLikedTracksAsync(string userId)
        {
            var root = await GetObjectAsync("/users/" + Uri.EscapeDataString(userId) + "/likes/tracks");
            var result = ObjectAt(root, "result");
            var library = ObjectAt(result, "library");
            var tracks = ArrayAt(library, "tracks");
            var output = new ObservableCollection<string>();
            if (tracks == null) return output;
            foreach (var value in tracks)
            {
                if (value.ValueType != JsonValueType.Object) continue;
                var item = value.GetObject();
                var trackId = StringAt(item, "id");
                var albumId = StringAt(item, "albumId");
                output.Add("Трек " + trackId + (albumId.Length > 0 ? " • альбом " + albumId : ""));
            }
            return output;
        }

        public async Task<ObservableCollection<string>> GetPlaylistsAsync(string userId)
        {
            var root = await GetObjectAsync("/users/" + Uri.EscapeDataString(userId) + "/playlists/list");
            var result = ObjectAt(root, "result");
            var output = new ObservableCollection<string>();
            var playlists = result == null ? null : ArrayAt(result, "playlists");
            if (playlists == null && result != null) playlists = ArrayAt(result, "items");
            if (playlists == null) return output;
            foreach (var value in playlists)
            {
                if (value.ValueType != JsonValueType.Object) continue;
                var item = value.GetObject();
                var title = StringAt(item, "title");
                if (title.Length > 0) output.Add(title);
            }
            return output;
        }
    }

    public sealed class AccountInfo
    {
        public string UserId { get; set; }
        public string DisplayName { get; set; }
    }

    public sealed class TrackItem
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
    }
}
