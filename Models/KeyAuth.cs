using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace KyroBytes.Auth
{
    public sealed class KeyAuthApp
    {
        private const string ApiUrl = "https://keyauth.win/api/1.2/";
        private static readonly HttpClient SharedClient = new()
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        public string Name { get; }
        public string OwnerId { get; }
        public string Secret { get; }
        public string Version { get; }

        public bool IsInitialized { get; private set; }
        public string? SessionId { get; private set; }
        public KeyAuthResponse Response { get; private set; } = new();
        public KeyAuthUserInfo? UserInfo { get; private set; }

        private readonly string _encKey;

        public KeyAuthApp(string name, string ownerId, string secret, string version)
        {
            Name = name;
            OwnerId = ownerId;
            Secret = secret;
            Version = version;
            _encKey = GenerateEncryptionKey();
        }

        public async Task<KeyAuthResponse> InitAsync(CancellationToken cancellationToken = default)
        {
            var payload = new Dictionary<string, string>
            {
                ["type"] = "init",
                ["ver"] = Version,
                ["name"] = Name,
                ["ownerid"] = OwnerId,
                ["enckey"] = _encKey
            };

            var res = await PostAsync(payload, cancellationToken).ConfigureAwait(false);
            Response = res;

            if (res.Success && !string.IsNullOrWhiteSpace(res.SessionId))
            {
                SessionId = res.SessionId;
                IsInitialized = true;
            }
            else
            {
                IsInitialized = false;
                SessionId = null;
            }

            return res;
        }

        public async Task<KeyAuthResponse> LoginAsync(
            string username,
            string password,
            CancellationToken cancellationToken = default)
        {
            if (!IsInitialized)
            {
                var initResult = await InitAsync(cancellationToken).ConfigureAwait(false);
                if (!initResult.Success) return initResult;
            }

            var payload = new Dictionary<string, string>
            {
                ["type"] = "login",
                ["username"] = username,
                ["pass"] = password,
                ["code"] = string.Empty,
                ["hwid"] = GetHardwareId(),
                ["sessionid"] = SessionId ?? string.Empty,
                ["name"] = Name,
                ["ownerid"] = OwnerId
            };

            var res = await PostAsync(payload, cancellationToken).ConfigureAwait(false);
            Response = res;
            if (res.Success) UserInfo = res.Info ?? res.UserInfo;
            return res;
        }

        public async Task<KeyAuthResponse> RegisterAsync(
            string username,
            string password,
            string licenseKey,
            CancellationToken cancellationToken = default)
        {
            if (!IsInitialized)
            {
                var initResult = await InitAsync(cancellationToken).ConfigureAwait(false);
                if (!initResult.Success) return initResult;
            }

            var payload = new Dictionary<string, string>
            {
                ["type"] = "register",
                ["username"] = username,
                ["pass"] = password,
                ["key"] = licenseKey,
                ["hwid"] = GetHardwareId(),
                ["sessionid"] = SessionId ?? string.Empty,
                ["name"] = Name,
                ["ownerid"] = OwnerId
            };

            var res = await PostAsync(payload, cancellationToken).ConfigureAwait(false);
            Response = res;
            if (res.Success) UserInfo = res.Info ?? res.UserInfo;
            return res;
        }

        public async Task<KeyAuthResponse> CheckSessionAsync(CancellationToken cancellationToken = default)
        {
            if (!IsInitialized || string.IsNullOrWhiteSpace(SessionId))
            {
                return new KeyAuthResponse
                {
                    Success = false,
                    Message = "Authentication session is no longer active."
                };
            }

            var payload = new Dictionary<string, string>
            {
                ["type"] = "check",
                ["sessionid"] = SessionId,
                ["name"] = Name,
                ["ownerid"] = OwnerId
            };

            var res = await PostAsync(payload, cancellationToken).ConfigureAwait(false);
            Response = res;
            return res;
        }

        private async Task<KeyAuthResponse> PostAsync(
            Dictionary<string, string> payload,
            CancellationToken cancellationToken)
        {
            try
            {
                using var content = new FormUrlEncodedContent(payload);
                using var httpResponse = await SharedClient
                    .PostAsync(ApiUrl, content, cancellationToken)
                    .ConfigureAwait(false);

                string json = await httpResponse.Content
                    .ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false);

                if (string.IsNullOrWhiteSpace(json))
                {
                    return new KeyAuthResponse
                    {
                        Success = false,
                        Message = "Empty response from authentication server."
                    };
                }

                string trimmed = json.Trim();
                if (trimmed.Equals("KeyAuth_Invalid", StringComparison.OrdinalIgnoreCase))
                {
                    return new KeyAuthResponse
                    {
                        Success = false,
                        Message = "KeyAuth rejected the application credentials (KeyAuth_Invalid). Verify App Name, Owner ID, and Version in your KeyAuth dashboard."
                    };
                }

                if (!trimmed.StartsWith('{'))
                {
                    return new KeyAuthResponse
                    {
                        Success = false,
                        Message = $"Authentication server error: {(trimmed.Length > 160 ? trimmed[..160] + "…" : trimmed)}"
                    };
                }

                var parsed = JsonSerializer.Deserialize<KeyAuthResponse>(trimmed);
                return parsed ?? new KeyAuthResponse
                {
                    Success = false,
                    Message = "Could not parse authentication server response."
                };
            }
            catch (TaskCanceledException)
            {
                return new KeyAuthResponse
                {
                    Success = false,
                    IsNetworkError = true,
                    Message = "Connection timed out. Please check your internet connection."
                };
            }
            catch (HttpRequestException ex)
            {
                return new KeyAuthResponse
                {
                    Success = false,
                    IsNetworkError = true,
                    Message = $"Network error: {ex.Message}"
                };
            }
            catch (JsonException)
            {
                return new KeyAuthResponse
                {
                    Success = false,
                    Message = "Unexpected response format from authentication server."
                };
            }
        }

        public static string GetHardwareId()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                if (identity.User?.Value is { Length: > 0 } sid)
                {
                    return sid;
                }
            }
            catch
            {
                // Fallback below.
            }

            string raw = $"{Environment.MachineName}|{Environment.UserName}|{Environment.OSVersion}";
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(hash);
        }

        private static string GenerateEncryptionKey()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(16);
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }

    public sealed class KeyAuthResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; set; }

        [JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        [JsonPropertyName("sessionid")]
        public string? SessionId { get; set; }

        [JsonPropertyName("download")]
        public string? DownloadUrl { get; set; }

        [JsonPropertyName("info")]
        public KeyAuthUserInfo? Info { get; set; }

        [JsonPropertyName("userinfo")]
        public KeyAuthUserInfo? UserInfo { get; set; }

        [JsonIgnore]
        public bool IsNetworkError { get; set; }
    }

    public sealed class KeyAuthUserInfo
    {
        [JsonPropertyName("username")]
        public string? Username { get; set; }

        [JsonPropertyName("hwid")]
        public string? Hwid { get; set; }

        [JsonPropertyName("createdate")]
        public string? CreateDate { get; set; }

        [JsonPropertyName("lastlogin")]
        public string? LastLogin { get; set; }

        [JsonPropertyName("subscriptions")]
        public List<KeyAuthSubscription>? Subscriptions { get; set; }
    }

    public sealed class KeyAuthSubscription
    {
        [JsonPropertyName("subscription")]
        public string? Subscription { get; set; }

        [JsonPropertyName("key")]
        public string? Key { get; set; }

        [JsonPropertyName("expiry")]
        public string? Expiry { get; set; }

        [JsonPropertyName("timeleft")]
        public object? TimeLeft { get; set; }
    }
}
