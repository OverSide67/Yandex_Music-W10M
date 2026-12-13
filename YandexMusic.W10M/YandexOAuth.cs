using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Windows.Security.Authentication.Web;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Data.Json;

namespace YandexMusic.W10M
{
    internal static class YandexOAuth
    {
        private const string ClientId = "626701c1e4cf4a908215d2981eef2ca5";
        internal const string RedirectUri = "https://oauth.yandex.ru/verification_code";
        private const string AuthorizeUri = "https://oauth.yandex.ru/authorize";
        private const string TokenUri = "https://oauth.yandex.ru/token";
        private static readonly HttpClient Http = new HttpClient();

        internal static async Task<string> AuthorizeAsync()
        {
            var verifier = CreateRandomBase64Url(32);
            var challenge = CreateCodeChallenge(verifier);
            var state = CreateRandomBase64Url(16);

            var startUrl = AuthorizeUri +
                "?response_type=code" +
                "&client_id=" + Uri.EscapeDataString(ClientId) +
                "&redirect_uri=" + Uri.EscapeDataString(RedirectUri) +
                "&state=" + Uri.EscapeDataString(state) +
                "&code_challenge=" + Uri.EscapeDataString(challenge) +
                "&code_challenge_method=S256";

            var result = await WebAuthenticationBroker.AuthenticateAsync(
                WebAuthenticationOptions.None,
                new Uri(startUrl),
                new Uri(RedirectUri));

            if (result.ResponseStatus == WebAuthenticationStatus.UserCancel)
                throw new OperationCanceledException("Вход отменён пользователем.");

            if (result.ResponseStatus != WebAuthenticationStatus.Success)
                throw new InvalidOperationException(
                    "Не удалось завершить авторизацию Яндекса (статус " +
                    result.ResponseStatus + ").");

            var responseUri = new Uri(result.ResponseData);
            var returnedState = GetQueryValue(responseUri.Query, "state");
            if (!String.Equals(state, returnedState, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    "Ответ авторизации не прошёл проверку state.");

            var error = GetQueryValue(responseUri.Query, "error");
            if (!String.IsNullOrEmpty(error))
            {
                var description = GetQueryValue(
                    responseUri.Query, "error_description");
                throw new InvalidOperationException(
                    String.IsNullOrEmpty(description) ? error : description);
            }

            var code = GetQueryValue(responseUri.Query, "code");
            if (String.IsNullOrEmpty(code))
                throw new InvalidOperationException(
                    "Яндекс не вернул код авторизации.");

            return await ExchangeCodeAsync(code, verifier);
        }

        private static async Task<string> ExchangeCodeAsync(
            string code, string verifier)
        {
            var values = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("grant_type", "authorization_code"),
                new KeyValuePair<string, string>("code", code),
                new KeyValuePair<string, string>("client_id", ClientId),
                new KeyValuePair<string, string>("redirect_uri", RedirectUri),
                new KeyValuePair<string, string>("code_verifier", verifier)
            };

            using (var content = new FormUrlEncodedContent(values))
            using (var response = await Http.PostAsync(TokenUri, content))
            {
                var body = await response.Content.ReadAsStringAsync();
                JsonObject json;
                try
                {
                    json = JsonObject.Parse(body);
                }
                catch
                {
                    throw new InvalidOperationException(
                        "Яндекс вернул некорректный ответ при обмене кода на токен.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    var description = GetJsonString(json, "error_description");
                    if (String.IsNullOrEmpty(description))
                        description = GetJsonString(json, "error");
                    throw new InvalidOperationException(
                        String.IsNullOrEmpty(description)
                            ? "Не удалось получить OAuth-токен."
                            : description);
                }

                var token = GetJsonString(json, "access_token");
                if (String.IsNullOrEmpty(token))
                    throw new InvalidOperationException(
                        "В ответе Яндекса отсутствует access_token.");

                return token;
            }
        }

        private static string GetJsonString(JsonObject json, string key)
        {
            IJsonValue value;
            if (json != null && json.TryGetValue(key, out value) &&
                value.ValueType == JsonValueType.String)
                return value.GetString();
            return String.Empty;
        }

        private static string CreateRandomBase64Url(uint byteCount)
        {
            return ToBase64Url(CryptographicBuffer.GenerateRandom(byteCount));
        }

        private static string CreateCodeChallenge(string verifier)
        {
            var provider = HashAlgorithmProvider.OpenAlgorithm(
                HashAlgorithmNames.Sha256);
            var bytes = CryptographicBuffer.ConvertStringToBinary(
                verifier, BinaryStringEncoding.Utf8);
            return ToBase64Url(provider.HashData(bytes));
        }

        private static string ToBase64Url(Windows.Storage.Streams.IBuffer buffer)
        {
            return CryptographicBuffer.EncodeToBase64String(buffer)
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static string GetQueryValue(string query, string name)
        {
            if (String.IsNullOrEmpty(query)) return String.Empty;
            var parts = query.TrimStart('?').Split('&');
            foreach (var part in parts)
            {
                var separator = part.IndexOf('=');
                var key = separator < 0 ? part : part.Substring(0, separator);
                key = Uri.UnescapeDataString(key.Replace("+", " "));
                if (!String.Equals(key, name, StringComparison.Ordinal))
                    continue;

                var value = separator < 0 ? String.Empty :
                    part.Substring(separator + 1);
                return Uri.UnescapeDataString(value.Replace("+", " "));
            }
            return String.Empty;
        }
    }
}