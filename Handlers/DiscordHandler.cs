using System;
using System.Diagnostics;

namespace KyroBytesLuaTools.Handlers
{
    public class DiscordHandler
    {
        private const string DISCORD_INVITE_URL = "https://discord.gg/KyroBytes";

        public void OpenDiscordServer()
        {
            try
            {
                // Try to open the Discord invite URL in the default browser
                Process.Start(new ProcessStartInfo
                {
                    FileName = DISCORD_INVITE_URL,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                throw new Exception($"Failed to open Discord server: {ex.Message}", ex);
            }
        }

        public string GetDiscordInviteUrl()
        {
            return DISCORD_INVITE_URL;
        }
    }
}
