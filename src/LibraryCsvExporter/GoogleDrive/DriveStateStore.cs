using System;
using System.IO;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace LibraryCsvExporter.GoogleDrive
{
    /// <summary>Non-secret Google Drive state, kept in plugin data (never in Playnite's config.json).</summary>
    [DataContract]
    internal sealed class DriveState
    {
        /// <summary>OAuth client the stored refresh token belongs to. A different client means "not connected".</summary>
        [DataMember] public string ClientId { get; set; }
        [DataMember] public string AccountEmail { get; set; }
        [DataMember] public string FolderId { get; set; }
        [DataMember] public string FileId { get; set; }
        [DataMember] public string LastUploadedSha256 { get; set; }
        /// <summary>ISO 8601 UTC.</summary>
        [DataMember] public string LastUploadUtc { get; set; }
        [DataMember] public string LastError { get; set; }
        /// <summary>Google rejected the refresh token; the user must connect again.</summary>
        [DataMember] public bool NeedsReconnect { get; set; }
    }

    /// <summary>
    /// Files in the plugin data folder: <c>gdrive-state.json</c>, and DPAPI-encrypted (current Windows user)
    /// <c>gdrive-token.bin</c> (refresh token) and <c>gdrive-client-secret.bin</c> (custom OAuth client secret).
    /// </summary>
    internal sealed class DriveStateStore
    {
        public const string StateFileName = "gdrive-state.json";
        public const string TokenFileName = "gdrive-token.bin";
        public const string ClientSecretFileName = "gdrive-client-secret.bin";

        private static readonly byte[] TokenEntropy = Encoding.UTF8.GetBytes("LibraryCsvExporter.GoogleDrive.RefreshToken");
        private static readonly byte[] SecretEntropy = Encoding.UTF8.GetBytes("LibraryCsvExporter.GoogleDrive.ClientSecret");

        private readonly object sync = new object();
        private readonly string folder;

        public DriveStateStore(string folder)
        {
            this.folder = folder ?? throw new ArgumentNullException(nameof(folder));
        }

        public string Folder
        {
            get { return folder; }
        }

        public DriveState LoadState()
        {
            lock (sync)
            {
                var path = Path.Combine(folder, StateFileName);
                if (!File.Exists(path))
                {
                    return new DriveState();
                }

                return Json.Deserialize<DriveState>(File.ReadAllText(path, Encoding.UTF8)) ?? new DriveState();
            }
        }

        public void SaveState(DriveState state)
        {
            lock (sync)
            {
                WriteFile(StateFileName, Encoding.UTF8.GetBytes(Json.Serialize(state)));
            }
        }

        public string LoadRefreshToken()
        {
            return ReadProtected(TokenFileName, TokenEntropy);
        }

        public void SaveRefreshToken(string refreshToken)
        {
            WriteProtected(TokenFileName, TokenEntropy, refreshToken);
        }

        public string LoadCustomClientSecret()
        {
            return ReadProtected(ClientSecretFileName, SecretEntropy);
        }

        /// <summary>Stores the custom client secret; null or empty deletes it.</summary>
        public void SaveCustomClientSecret(string secret)
        {
            WriteProtected(ClientSecretFileName, SecretEntropy, secret);
        }

        /// <summary>Forgets the account: refresh token and the whole state (folder/file ids, last upload).</summary>
        public void ClearConnection()
        {
            lock (sync)
            {
                DeleteFile(TokenFileName);
                DeleteFile(StateFileName);
            }
        }

        private string ReadProtected(string fileName, byte[] entropy)
        {
            lock (sync)
            {
                var path = Path.Combine(folder, fileName);
                if (!File.Exists(path))
                {
                    return null;
                }

                try
                {
                    var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), entropy, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(bytes);
                }
                catch (CryptographicException)
                {
                    // Copied from another Windows user or machine: treat as absent.
                    return null;
                }
            }
        }

        private void WriteProtected(string fileName, byte[] entropy, string value)
        {
            lock (sync)
            {
                if (string.IsNullOrEmpty(value))
                {
                    DeleteFile(fileName);
                    return;
                }

                var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), entropy, DataProtectionScope.CurrentUser);
                WriteFile(fileName, bytes);
            }
        }

        private void WriteFile(string fileName, byte[] bytes)
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, fileName);
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            finally
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
        }

        private void DeleteFile(string fileName)
        {
            var path = Path.Combine(folder, fileName);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }
}
