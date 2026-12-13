using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Windows.Data.Json;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;

namespace YandexMusic.W10M
{
    public sealed class YandexMusicApi
    {
        private const string BaseUrl = "https://api.music.yandex.net";
        private static readonly HttpClient Http = CreateHttpClient();
        private readonly string _token;
        private readonly Dictionary<string, SearchCacheEntry> _searchCache =
            new Dictionary<string, SearchCacheEntry>();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(20);
            client.DefaultRequestHeaders.Add("X-Yandex-Music-Client", "YandexMusicW10M/1.1");
            return client;
        }

        public YandexMusicApi(string token)
        {
            if (String.IsNullOrWhiteSpace(token))
                throw new ArgumentException("OAuth-токен не задан.", "token");
            _token = token.Trim();
        }

        private async Task<JsonObject> GetObjectAsync(
            string path, CancellationToken cancellationToken)
        {
            var uri = new Uri(BaseUrl + path);
            const int maxAttempts = 2;

            for (int attempt = 0; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                {
                    request.Headers.Authorization =
                        new AuthenticationHeaderValue("OAuth", _token);

                    try
                    {
                        using (var response = await Http.SendAsync(
                            request, HttpCompletionOption.ResponseContentRead,
                            cancellationToken))
                        {
                            var body = await response.Content.ReadAsStringAsync();

                            if (!response.IsSuccessStatusCode)
                            {
                                if (attempt + 1 < maxAttempts && IsTransient(response.StatusCode))
                                {
                                    await Task.Delay(500, cancellationToken);
                                    continue;
                                }

                                throw new ApiException(
                                    (int)response.StatusCode,
                                    GetSafeHttpMessage(response.StatusCode));
                            }

                            try
                            {
                                var root = JsonObject.Parse(body);
                                IJsonValue error;
                                if (root.TryGetValue("error", out error))
                                    throw new ApiException(0, "Музыкальный API вернул ошибку.");
                                return root;
                            }
                            catch (ApiException) { throw; }
                            catch (Exception)
                            {
                                throw new ApiException(0, "Сервер вернул некорректный JSON.");
                            }
                        }
                    }
                    catch (TaskCanceledException)
                    {
                        if (cancellationToken.IsCancellationRequested)
                            throw;
                        throw new TimeoutException("Истекло время ожидания ответа сервера.");
                    }
                    catch (HttpRequestException)
                    {
                        if (attempt + 1 < maxAttempts)
                        {
                            await Task.Delay(500, cancellationToken);
                            continue;
                        }
                        throw new ApiException(0, "Не удалось подключиться. Проверь интернет-соединение.");
                    }
                }
            }
        }

        private static bool IsTransient(HttpStatusCode code)
        {
            return code == HttpStatusCode.RequestTimeout ||
                   (int)code == 429 || (int)code >= 500;
        }

        private static string GetSafeHttpMessage(HttpStatusCode code)
        {
            if (code == HttpStatusCode.Unauthorized)
                return "Токен недействителен или истёк. Подключи аккаунт заново.";
            if (code == HttpStatusCode.Forbidden)
                return "У аккаунта нет доступа к этому ресурсу.";
            if ((int)code == 429)
                return "Слишком много запросов. Подожди немного и повтори.";
            if ((int)code >= 500)
                return "Сервис временно недоступен. Попробуй позже.";
            return "Ошибка API (HTTP " + (int)code + ").";
        }

        private static JsonObject ObjectAt(JsonObject source, string key)
        {
            IJsonValue value;
            return source != null && source.TryGetValue(key, out value) &&
                value.ValueType == JsonValueType.Object ? value.GetObject() : null;
        }

        private static JsonArray ArrayAt(JsonObject source, string key)
        {
            IJsonValue value;
            return source != null && source.TryGetValue(key, out value) &&
                value.ValueType == JsonValueType.Array ? value.GetArray() : null;
        }

        private static string StringAt(JsonObject source, string key)
        {
            IJsonValue value;
            if (source == null || !source.TryGetValue(key, out value)) return "";
            if (value.ValueType == JsonValueType.String) return value.GetString();
            if (value.ValueType == JsonValueType.Number)
                return value.GetNumber().ToString(CultureInfo.InvariantCulture);
            return "";
        }

        public async Task<AccountInfo> GetAccountStatusAsync(
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var root = await GetObjectAsync("/account/status", cancellationToken);
            var account = ObjectAt(ObjectAt(root, "result"), "account");
            var uid = StringAt(account, "uid");
            if (String.IsNullOrEmpty(uid))
                throw new ApiException(0, "В ответе API нет UID аккаунта.");
            return new AccountInfo {
                UserId = uid, DisplayName = StringAt(account, "displayName")
            };
        }

        public async Task<ObservableCollection<TrackItem>> SearchTracksAsync(
            string query, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (String.IsNullOrWhiteSpace(query))
                return new ObservableCollection<TrackItem>();

            var cacheKey = query.Trim().ToLowerInvariant();
            SearchCacheEntry cached;
            if (_searchCache.TryGetValue(cacheKey, out cached) &&
                DateTimeOffset.UtcNow - cached.CreatedUtc < TimeSpan.FromMinutes(3))
                return new ObservableCollection<TrackItem>(cached.Items);

            var path = "/search?type=track&page=0&nocorrect=false&text=" +
                Uri.EscapeDataString(query.Trim());
            var root = await GetObjectAsync(path, cancellationToken);
            var tracksObject = ObjectAt(ObjectAt(root, "result"), "tracks");
            var items = ArrayAt(tracksObject, "results");
            var output = new ObservableCollection<TrackItem>();
            if (items == null) return output;

            // Keep only the first page and lightweight fields in memory.
            foreach (var value in items)
            {
                if (value.ValueType != JsonValueType.Object) continue;
                var track = value.GetObject();
                var artists = ArrayAt(track, "artists");
                var names = "";
                if (artists != null)
                {
                    foreach (var artistValue in artists)
                    {
                        if (artistValue.ValueType != JsonValueType.Object) continue;
                        var name = StringAt(artistValue.GetObject(), "name");
                        if (name.Length > 0)
                            names += (names.Length == 0 ? "" : ", ") + name;
                    }
                }
                output.Add(new TrackItem {
                    Id = StringAt(track, "id"),
                    Title = StringAt(track, "title"),
                    Artist = names
                });
            }
            var cachedItems = new List<TrackItem>();
            foreach (var item in output)
                cachedItems.Add(new TrackItem {
                    Id = item.Id, Title = item.Title, Artist = item.Artist
                });

            if (_searchCache.Count >= 5)
            {
                string oldestKey = null;
                DateTimeOffset oldest = DateTimeOffset.MaxValue;
                foreach (var pair in _searchCache)
                {
                    if (pair.Value.CreatedUtc < oldest)
                    {
                        oldest = pair.Value.CreatedUtc;
                        oldestKey = pair.Key;
                    }
                }
                if (oldestKey != null) _searchCache.Remove(oldestKey);
            }

            _searchCache[cacheKey] = new SearchCacheEntry {
                CreatedUtc = DateTimeOffset.UtcNow, Items = cachedItems
            };
            return output;
        }

        public async Task<ObservableCollection<string>> GetLikedTracksAsync(
            string userId, CancellationToken cancellationToken = default(CancellationToken))
        {
            var root = await GetObjectAsync(
                "/users/" + Uri.EscapeDataString(userId) + "/likes/tracks",
                cancellationToken);
            var library = ObjectAt(ObjectAt(root, "result"), "library");
            var tracks = ArrayAt(library, "tracks");
            var output = new ObservableCollection<string>();
            if (tracks == null) return output;

            foreach (var value in tracks)
            {
                if (value.ValueType != JsonValueType.Object) continue;
                var item = value.GetObject();
                var id = StringAt(item, "id");
                if (id.Length > 0) output.Add("Трек " + id);
            }
            return output;
        }

        public async Task<ObservableCollection<string>> GetPlaylistsAsync(
            string userId, CancellationToken cancellationToken = default(CancellationToken))
        {
            var root = await GetObjectAsync(
                "/users/" + Uri.EscapeDataString(userId) + "/playlists/list",
                cancellationToken);
            var result = ObjectAt(root, "result");
            var playlists = ArrayAt(result, "playlists");
            if (playlists == null) playlists = ArrayAt(result, "items");
            var output = new ObservableCollection<string>();
            if (playlists == null) return output;

            foreach (var value in playlists)
            {
                if (value.ValueType != JsonValueType.Object) continue;
                var title = StringAt(value.GetObject(), "title");
                if (title.Length > 0) output.Add(title);
            }
            return output;
        }

        public async Task<string> GetDownloadUrlAsync(
            string trackId, CancellationToken cancellationToken = default(CancellationToken))
        {
            var root = await GetObjectAsync(
                "/tracks/" + Uri.EscapeDataString(trackId) + "/download-info",
                cancellationToken);
            IJsonValue downloadValue;
            JsonObject download = null;

            if (root.TryGetValue("result", out downloadValue))
            {
                if (downloadValue.ValueType == JsonValueType.Array)
                {
                    var downloads = downloadValue.GetArray();
                    if (downloads.Count > 0 &&
                        downloads.GetAt(0).ValueType == JsonValueType.Object)
                        download = downloads.GetObjectAt(0);
                }
                else if (downloadValue.ValueType == JsonValueType.Object)
                    download = downloadValue.GetObject();
            }

            if (download == null)
                throw new ApiException(0, "API не вернул download-info.");

            var host = StringAt(download, "host");
            var path = StringAt(download, "path");
            var ts = StringAt(download, "ts");
            var signaturePart = StringAt(download, "s");
            if (host.Length == 0 || path.Length == 0 ||
                ts.Length == 0 || signaturePart.Length == 0)
                throw new ApiException(0, "Сервер вернул неполные данные аудиопотока.");

            var hashBuffer = CryptographicBuffer.ConvertStringToBinary(
                "XGRlBW9FXlekgbPrRHuSiA" + path.TrimStart('/') + signaturePart,
                BinaryStringEncoding.Utf8);
            var hash = HashAlgorithmProvider.OpenAlgorithm(
                HashAlgorithmNames.Md5).HashData(hashBuffer);
            var signature = CryptographicBuffer.EncodeToHexString(hash).ToLowerInvariant();

            return "https://" + host + "/get-mp3/" + signature + "/" + ts + path;
        }
    }

    internal sealed class SearchCacheEntry
    {
        public DateTimeOffset CreatedUtc { get; set; }
        public List<TrackItem> Items { get; set; }
    }

    public sealed class ApiException : Exception
    {
        public int StatusCode { get; private set; }

        public ApiException(int statusCode, string message) : base(message)
        {
            StatusCode = statusCode;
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
