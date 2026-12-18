using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace LibraryCsvExporter.GoogleDrive
{
    /// <summary>
    /// JSON via the framework's DataContractJsonSerializer. Playnite.SDK.Data.Serialization is not used because it
    /// delegates to a serializer Playnite injects at runtime, so it does not work in unit tests (see knowledge/google-drive.md).
    /// </summary>
    internal static class Json
    {
        public static T Deserialize<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
                }
            }
            catch (SerializationException)
            {
                return null;
            }
        }

        public static string Serialize<T>(T value)
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(stream, value);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }

    [DataContract]
    internal sealed class TokenResponse
    {
        [DataMember(Name = "access_token")] public string AccessToken { get; set; }
        [DataMember(Name = "expires_in")] public int ExpiresIn { get; set; }
        [DataMember(Name = "refresh_token")] public string RefreshToken { get; set; }
        [DataMember(Name = "scope")] public string Scope { get; set; }
        [DataMember(Name = "token_type")] public string TokenType { get; set; }
    }

    [DataContract]
    internal sealed class OAuthErrorResponse
    {
        [DataMember(Name = "error")] public string Error { get; set; }
        [DataMember(Name = "error_description")] public string ErrorDescription { get; set; }
    }

    [DataContract]
    internal sealed class DriveFile
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "trashed")] public bool Trashed { get; set; }
    }

    [DataContract]
    internal sealed class DriveFileList
    {
        [DataMember(Name = "files")] public DriveFile[] Files { get; set; }
    }

    [DataContract]
    internal sealed class DriveAbout
    {
        [DataMember(Name = "user")] public DriveUser User { get; set; }
    }

    [DataContract]
    internal sealed class DriveUser
    {
        [DataMember(Name = "emailAddress")] public string EmailAddress { get; set; }
    }

    [DataContract]
    internal sealed class DriveFileMetadata
    {
        [DataMember(Name = "name", EmitDefaultValue = false)] public string Name { get; set; }
        [DataMember(Name = "mimeType", EmitDefaultValue = false)] public string MimeType { get; set; }
        [DataMember(Name = "parents", EmitDefaultValue = false)] public string[] Parents { get; set; }
    }
}
