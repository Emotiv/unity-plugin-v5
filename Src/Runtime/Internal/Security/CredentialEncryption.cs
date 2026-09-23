using System;
using System.Security.Cryptography;
using System.Text;

namespace Emotiv.Cortex.Internal
{
    /// <summary>
    /// Obfuscates credentials at rest using AES-256-CBC + HMAC-SHA256 (encrypt-then-MAC).
    /// AesGcm is avoided because Unity's Mono runtime lacks reliable platform support for it.
    /// The key is embedded in the client, so this protects against casual inspection of the
    /// settings asset, not a determined attacker.
    /// </summary>
    public static class CredentialEncryption
    {
        private const string FormatTag = "v2";

        private static readonly byte[] EncKey = DeriveKey("emotiv-cortex-sdk-credential-enc-key-v1", "emotiv-cortex-sdk-enc-salt");
        private static readonly byte[] MacKey = DeriveKey("emotiv-cortex-sdk-credential-mac-key-v1", "emotiv-cortex-sdk-mac-salt");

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
                {
                    ciphertext = encryptor.TransformFinalBlock(plaintextBytes, 0, plaintextBytes.Length);
                }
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
                throw new FormatException("Unrecognized credential format.");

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

        /// <summary>True if the value looks like ciphertext produced by Encrypt(), not legacy plaintext.</summary>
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

        // Manual constant-time comparison (CryptographicOperations.FixedTimeEquals is not available on all Unity scripting runtimes).
        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
                return false;

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
                diff |= a[i] ^ b[i];

            return diff == 0;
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
