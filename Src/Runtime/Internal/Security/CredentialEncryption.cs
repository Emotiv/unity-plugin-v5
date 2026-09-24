using System;
using System.Security.Cryptography;
using System.Text;

namespace Emotiv.Cortex.Internal
{
    /// <summary>
    /// Obfuscates credentials at rest using AES-256-CBC and HMAC-SHA256.
    /// The key is embedded in the client, so this is not a security boundary.
    /// </summary>
    public static class CredentialEncryption
    {
        private const string FormatTag = "v4";

        private static readonly byte[] EncKey = DeriveKey(
            "emotiv-cortex-sdk-credential-enc-key-v1",
            "emotiv-cortex-sdk-enc-salt");
        private static readonly byte[] MacKey = DeriveKey(
            "emotiv-cortex-sdk-credential-mac-key-v1",
            "emotiv-cortex-sdk-mac-salt");

        public static string Encrypt(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext))
                return "";

            byte[] plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
            byte[] ciphertext;
            byte[] iv;

            using (var aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Key = EncKey;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                using (var random = RandomNumberGenerator.Create())
                    random.GetBytes(aes.IV);
                iv = aes.IV;

                using (var encryptor = aes.CreateEncryptor())
                    ciphertext = encryptor.TransformFinalBlock(plaintextBytes, 0, plaintextBytes.Length);
            }

            byte[] mac = ComputeMac(iv, ciphertext);
            return string.Join(".",
                FormatTag,
                Convert.ToBase64String(iv),
                Convert.ToBase64String(mac),
                Convert.ToBase64String(ciphertext));
        }

        public static string Decrypt(string encoded)
        {
            if (string.IsNullOrEmpty(encoded))
                return "";

            string[] parts = encoded.Split('.');
            if (parts.Length != 4 || parts[0] != FormatTag)
                return encoded;

            byte[] iv = Convert.FromBase64String(parts[1]);
            byte[] mac = Convert.FromBase64String(parts[2]);
            byte[] ciphertext = Convert.FromBase64String(parts[3]);
            byte[] expectedMac = ComputeMac(iv, ciphertext);
            if (!FixedTimeEquals(mac, expectedMac))
                throw new CryptographicException("Credential integrity check failed.");

            using (var aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.Key = EncKey;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.IV = iv;

                using (var decryptor = aes.CreateDecryptor())
                {
                    byte[] plaintextBytes = decryptor.TransformFinalBlock(ciphertext, 0, ciphertext.Length);
                    return Encoding.UTF8.GetString(plaintextBytes);
                }
            }
        }

        /// <summary>True if the value looks like an encoded value produced by Encrypt().</summary>
        public static bool IsEncrypted(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;
            string[] parts = value.Split('.');
            return parts.Length == 4 && parts[0] == FormatTag;
        }

        private static byte[] ComputeMac(byte[] iv, byte[] ciphertext)
        {
            using (var hmac = new HMACSHA256(MacKey))
            {
                byte[] combined = new byte[iv.Length + ciphertext.Length];
                Buffer.BlockCopy(iv, 0, combined, 0, iv.Length);
                Buffer.BlockCopy(ciphertext, 0, combined, iv.Length, ciphertext.Length);
                return hmac.ComputeHash(combined);
            }
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;

            int difference = 0;
            for (int i = 0; i < a.Length; i++)
                difference |= a[i] ^ b[i];

            return difference == 0;
        }

        private static byte[] DeriveKey(string passphrase, string salt)
        {
            using (var deriveBytes = new Rfc2898DeriveBytes(
                passphrase,
                Encoding.UTF8.GetBytes(salt),
                100_000,
                HashAlgorithmName.SHA256))
            {
                return deriveBytes.GetBytes(32);
            }
        }
    }
}
