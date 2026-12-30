using System;
using System.IO;
using System.Text;

namespace WOLe.Provisioner.Services
{
    internal static class ActionKeyFile
    {
        private const int MaxFileBytes = 256;

        internal static bool TryNormalize(string? value, out string key)
        {
            key = value?.Trim().ToLowerInvariant() ?? "";
            if (key.Length != 64) { key = ""; return false; }
            foreach (char c in key)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                {
                    key = "";
                    return false;
                }
            return true;
        }

        internal static string Read(Stream stream)
        {
            var buffer = new byte[MaxFileBytes + 1];
            int total = 0;
            while (total < buffer.Length)
            {
                int count = stream.Read(buffer, total, buffer.Length - total);
                if (count == 0) break;
                total += count;
            }
            if (total > MaxFileBytes)
                throw new InvalidDataException("The selected key file is too large.");

            string text;
            try { text = new UTF8Encoding(false, true).GetString(buffer, 0, total).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException ex)
            {
                throw new InvalidDataException("The key file is not valid UTF-8 text.", ex);
            }
            if (!TryNormalize(text, out string key))
                throw new InvalidDataException("The file must contain one 64-character hexadecimal WOL-e action key.");
            return key;
        }
    }
}
