using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KyroBytes.Auth
{
    public sealed class KeyAuthConfig
    {
        public const string LocalFileName = "keyauth.local.json";

        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; }

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("ownerId")]
        public string OwnerId { get; set; } = string.Empty;

        [JsonPropertyName("version")]
        public string Version { get; set; } = "1.0";

        public bool IsConfigured =>
            Enabled &&
            !string.IsNullOrWhiteSpace(Name) &&
            !string.IsNullOrWhiteSpace(OwnerId);

        public static KeyAuthConfig Load()
        {
            string path = Path.Combine(AppContext.BaseDirectory, LocalFileName);
            if (!File.Exists(path))
            {
                return new KeyAuthConfig();
            }

            try
            {
                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize<KeyAuthConfig>(json) ?? new KeyAuthConfig();
            }
            catch
            {
                return new KeyAuthConfig();
            }
        }
    }
}
