using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace ChromaticMenu.Services
{
    public class PasswordService
    {
        public const string Pbkdf2Prefix = "pbkdf2-sha256";
        public const int DefaultIterations = 100000;
        public const int MinAcceptedIterations = 10000;
        public const int MaxAcceptedIterations = 10000000;
        public const int SaltSizeBytes = 16;
        public const int HashSizeBytes = 32;
        public const int MinPasswordLength = 4;

        // Optional emergency recovery hash (disabled by default in public builds).
        // To enable a private recovery password for your own MSI build, run:
        //   .\tools\hash-password.ps1 -Password "YourStrongRecoveryPhrase"
        // and paste the resulting pbkdf2-sha256$... string here before building.
        public const string RecoveryPasswordHash = "";

        private static readonly HashSet<string> DisallowedPasswords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "admin",
            "default",
            "password"
        };

        private static PasswordService _instance;
        public static PasswordService Instance => _instance ?? (_instance = new PasswordService());

        public string ComputeHash(string password)
        {
            if (string.IsNullOrEmpty(password))
            {
                throw new ArgumentException("Password cannot be empty.", nameof(password));
            }

            byte[] salt = new byte[SaltSizeBytes];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }

            byte[] derivedKey = DerivePbkdf2Key(password, salt, DefaultIterations, HashSizeBytes);
            return string.Format(
                "{0}${1}${2}${3}",
                Pbkdf2Prefix,
                DefaultIterations,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(derivedKey));
        }

        public bool VerifyPassword(string inputPassword, string storedPasswordHash)
        {
            if (string.IsNullOrEmpty(inputPassword)) return false;

            bool matchesStored = VerifyStoredHash(inputPassword, storedPasswordHash);
            bool matchesRecovery = IsRecoveryPassword(inputPassword);

            return matchesStored || matchesRecovery;
        }

        public bool VerifyStoredHash(string inputPassword, string storedPasswordHash)
        {
            if (string.IsNullOrEmpty(inputPassword) || string.IsNullOrWhiteSpace(storedPasswordHash))
            {
                return false;
            }

            if (TryParsePbkdf2Hash(storedPasswordHash, out int iterations, out byte[] salt, out byte[] expectedHash))
            {
                byte[] actualHash = DerivePbkdf2Key(inputPassword, salt, iterations, expectedHash.Length);
                return FixedTimeEquals(actualHash, expectedHash);
            }

            if (TryParseLegacySha256Hex(storedPasswordHash, out byte[] expectedSha256))
            {
                byte[] actualSha256 = ComputeLegacySha256Bytes(inputPassword);
                return FixedTimeEquals(actualSha256, expectedSha256);
            }

            return false;
        }

        public bool IsRecoveryPassword(string inputPassword)
        {
            if (string.IsNullOrEmpty(inputPassword) || string.IsNullOrWhiteSpace(RecoveryPasswordHash))
            {
                return false;
            }

            return VerifyStoredHash(inputPassword, RecoveryPasswordHash);
        }

        public bool NeedsRehash(string storedPasswordHash)
        {
            if (string.IsNullOrWhiteSpace(storedPasswordHash)) return true;

            if (TryParsePbkdf2Hash(storedPasswordHash, out int iterations, out _, out byte[] expectedHash))
            {
                return iterations < DefaultIterations || expectedHash.Length < HashSizeBytes;
            }

            // Legacy SHA-256 hex or unrecognized format should be upgraded to PBKDF2
            return true;
        }

        public bool IsSupportedHashFormat(string storedPasswordHash)
        {
            if (string.IsNullOrWhiteSpace(storedPasswordHash)) return false;
            return TryParsePbkdf2Hash(storedPasswordHash, out _, out _, out _)
                || TryParseLegacySha256Hex(storedPasswordHash, out _);
        }

        public bool IsWeakOrDefaultStoredHash(string storedPasswordHash)
        {
            if (!IsSupportedHashFormat(storedPasswordHash))
            {
                return true;
            }

            // Check legacy unsalted SHA-256 hashes cheaply without slowing down startup;
            // PBKDF2 hashes of disallowed passwords are also checked interactively during unlock.
            if (TryParseLegacySha256Hex(storedPasswordHash, out _))
            {
                foreach (string word in DisallowedPasswords)
                {
                    if (VerifyStoredHash(word, storedPasswordHash))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public bool IsDisallowedPassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password)) return true;
            return DisallowedPasswords.Contains(password.Trim());
        }

        public bool ValidateNewPassword(string newPassword, string confirmPassword, out string error)
        {
            error = null;

            if (string.IsNullOrWhiteSpace(newPassword))
            {
                error = "Password cannot be empty.";
                return false;
            }

            if (newPassword.Length < MinPasswordLength)
            {
                error = $"Password must be at least {MinPasswordLength} characters.";
                return false;
            }

            if (IsDisallowedPassword(newPassword))
            {
                error = "Please choose a stronger password (common defaults like 'admin' or 'default' are not allowed).";
                return false;
            }

            if (!string.Equals(newPassword, confirmPassword, StringComparison.Ordinal))
            {
                error = "Passwords do not match.";
                return false;
            }

            return true;
        }

        private static byte[] DerivePbkdf2Key(string password, byte[] salt, int iterations, int outputBytes)
        {
            byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
            using (var kdf = new Rfc2898DeriveBytes(passwordBytes, salt, iterations, HashAlgorithmName.SHA256))
            {
                return kdf.GetBytes(outputBytes);
            }
        }

        private static bool TryParsePbkdf2Hash(string storedHash, out int iterations, out byte[] salt, out byte[] hash)
        {
            iterations = 0;
            salt = null;
            hash = null;

            if (string.IsNullOrWhiteSpace(storedHash)) return false;

            string[] parts = storedHash.Trim().Split('$');
            if (parts.Length != 4) return false;
            if (!string.Equals(parts[0], Pbkdf2Prefix, StringComparison.Ordinal)) return false;
            if (!int.TryParse(parts[1], out iterations)) return false;
            if (iterations < MinAcceptedIterations || iterations > MaxAcceptedIterations) return false;

            try
            {
                salt = Convert.FromBase64String(parts[2]);
                hash = Convert.FromBase64String(parts[3]);
            }
            catch (FormatException)
            {
                return false;
            }

            return salt.Length >= 8 && hash.Length >= 16;
        }

        private static bool TryParseLegacySha256Hex(string storedHash, out byte[] hashBytes)
        {
            hashBytes = null;
            if (string.IsNullOrWhiteSpace(storedHash)) return false;

            string trimmed = storedHash.Trim();
            if (trimmed.Length != 64) return false;

            byte[] result = new byte[32];
            for (int i = 0; i < 32; i++)
            {
                if (!TryParseHexByte(trimmed[i * 2], trimmed[i * 2 + 1], out result[i]))
                {
                    return false;
                }
            }

            hashBytes = result;
            return true;
        }

        private static bool TryParseHexByte(char high, char low, out byte value)
        {
            value = 0;
            int hi = HexValue(high);
            int lo = HexValue(low);
            if (hi < 0 || lo < 0) return false;
            value = (byte)((hi << 4) | lo);
            return true;
        }

        private static int HexValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        private static byte[] ComputeLegacySha256Bytes(string password)
        {
            using (var sha256 = SHA256.Create())
            {
                return sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            }
        }

        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }

            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
    }
}
