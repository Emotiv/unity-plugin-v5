using System;
using System.Text;

namespace Emotiv.Cortex.Internal
{
    /// <summary>
    /// Encodes credential values to avoid casual plaintext exposure in serialized assets.
    /// This is not a security boundary and should not be treated as secret protection.
    /// </summary>
    public static class CredentialEncryption
    {
        private const string FormatTag = "v3";

        public static string Encrypt(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext))
                return "";

            return string.Join(".", FormatTag, Convert.ToBase64String(Encoding.UTF8.GetBytes(plaintext)));
        }

        public static string Decrypt(string encoded)
        {
            if (string.IsNullOrEmpty(encoded))
                return "";

            string[] parts = encoded.Split('.');
            if (parts.Length == 2 && parts[0] == FormatTag)
                return Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
            return encoded;
        }

        /// <summary>True if the value looks like an encoded value produced by Encrypt().</summary>
        public static bool IsEncrypted(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;
            string[] parts = value.Split('.');
            return parts.Length == 2 && parts[0] == FormatTag;
        }
    }
}
