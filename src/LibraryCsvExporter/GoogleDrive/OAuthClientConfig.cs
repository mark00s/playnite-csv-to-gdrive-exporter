using System;

namespace LibraryCsvExporter.GoogleDrive
{
    /// <summary>Google OAuth "Desktop app" client used for sign-in and token refresh.</summary>
    internal sealed class OAuthClientCredentials
    {
        public OAuthClientCredentials(string clientId, string clientSecret, bool isCustom)
        {
            ClientId = clientId;
            ClientSecret = clientSecret;
            IsCustom = isCustom;
        }

        public string ClientId { get; }
        public string ClientSecret { get; }
        public bool IsCustom { get; }
    }

    /// <summary>Chooses between the built-in client (injected at build time) and the user's own client.</summary>
    internal static class OAuthClientConfig
    {
        public const string ClientIdSuffix = ".apps.googleusercontent.com";

        public static bool HasBuiltInClient
        {
            get { return IsComplete(BuiltInOAuthClient.ClientId, BuiltInOAuthClient.ClientSecret); }
        }

        /// <summary>Credentials for the current settings, or null when none are available.</summary>
        public static OAuthClientCredentials Resolve(bool useCustom, string customClientId, string customClientSecret)
        {
            return Resolve(useCustom, customClientId, customClientSecret,
                BuiltInOAuthClient.ClientId, BuiltInOAuthClient.ClientSecret);
        }

        internal static OAuthClientCredentials Resolve(
            bool useCustom, string customClientId, string customClientSecret,
            string builtInClientId, string builtInClientSecret)
        {
            if (useCustom)
            {
                return IsComplete(customClientId, customClientSecret) && IsValidClientId(customClientId)
                    ? new OAuthClientCredentials(customClientId.Trim(), customClientSecret.Trim(), isCustom: true)
                    : null;
            }

            return IsComplete(builtInClientId, builtInClientSecret)
                ? new OAuthClientCredentials(builtInClientId.Trim(), builtInClientSecret.Trim(), isCustom: false)
                : null;
        }

        public static bool IsValidClientId(string clientId)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                return false;
            }

            var trimmed = clientId.Trim();
            return trimmed.Length > ClientIdSuffix.Length
                && trimmed.EndsWith(ClientIdSuffix, StringComparison.OrdinalIgnoreCase)
                && trimmed.IndexOf(' ') < 0;
        }

        private static bool IsComplete(string clientId, string clientSecret)
        {
            return !string.IsNullOrWhiteSpace(clientId) && !string.IsNullOrWhiteSpace(clientSecret);
        }
    }
}
