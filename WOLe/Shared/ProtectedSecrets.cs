using System;
using System.Security.Cryptography;
using System.Text;

namespace WOLe.Security
{
    public static class ProtectedSecrets
    {
        private const string Prefix = "dpapi:v1:";

        public static string Protect(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("WOL-e protected settings require Windows DPAPI.");
            byte[] plaintext = Encoding.UTF8.GetBytes(value);
            try
            {
                return Prefix + Convert.ToBase64String(
                    ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser));
            }
            finally { CryptographicOperations.ZeroMemory(plaintext); }
        }

        public static string Read(string value)
        {
            if (!value.StartsWith(Prefix, StringComparison.Ordinal)) return value;
            byte[] encrypted;
            try
            {
                encrypted = Convert.FromBase64String(value.Substring(Prefix.Length));
                if (!OperatingSystem.IsWindows())
                    throw new PlatformNotSupportedException("WOL-e protected settings require Windows DPAPI.");
                byte[] plaintext = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                try { return Encoding.UTF8.GetString(plaintext); }
                finally { CryptographicOperations.ZeroMemory(plaintext); }
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException)
            {
                throw new InvalidOperationException(
                    "Could not decrypt WOL-e settings. Use the Windows account that saved them; do not overwrite the settings file.", ex);
            }
        }
    }
}
