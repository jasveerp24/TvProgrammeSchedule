using System;
using System.Security.Cryptography;

namespace TvProgrammeSchedulingSystem.Security
{
    // New passwords are stored as:   PBKDF2-SHA256-v1$600000$salt$hash
    // Older passwords (Helpers.passwordHasher) are stored as:   100000.salt.hash
    // Both are PBKDF2-SHA256 with a 16-byte salt and 32-byte hash, so both can be verified.
    public static class PasswordHasher
    {
        private const int Iterations = 600_000;
        private const int SaltSize = 16;
        private const int HashSize = 32;
        private const string Format = "PBKDF2-SHA256-v1";

        // Guards against a corrupted or malicious stored value forcing a very slow check
        private const int MaxLegacyIterations = 10_000_000;

        public static string HashPassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new ArgumentException(
                    "Password cannot be empty.",
                    nameof(password));
            }

            byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);

            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                Iterations,
                HashAlgorithmName.SHA256,
                HashSize);

            return $"{Format}${Iterations}$" +
                   $"{Convert.ToBase64String(salt)}$" +
                   $"{Convert.ToBase64String(hash)}";
        }

        public static bool VerifyPassword(
            string? password,
            string? storedHash)
        {
            if (string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(storedHash) ||
                storedHash.Length > 512)
            {
                return false;
            }

            if (TryParseCurrent(storedHash, out int iterations, out byte[] salt, out byte[] expectedHash) ||
                TryParseLegacy(storedHash, out iterations, out salt, out expectedHash))
            {
                byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
                    password,
                    salt,
                    iterations,
                    HashAlgorithmName.SHA256,
                    HashSize);

                return CryptographicOperations.FixedTimeEquals(
                    actualHash,
                    expectedHash);
            }

            return false;
        }

        // True for either stored format. False for plain text or anything unrecognised.
        public static bool IsHash(string? storedHash)
        {
            if (string.IsNullOrWhiteSpace(storedHash))
            {
                return false;
            }

            return TryParseCurrent(storedHash, out _, out _, out _) ||
                   TryParseLegacy(storedHash, out _, out _, out _);
        }

        // True when the stored value is the older 100000.salt.hash format
        public static bool IsLegacyHash(string? storedHash)
        {
            return !string.IsNullOrWhiteSpace(storedHash) &&
                   TryParseLegacy(storedHash, out _, out _, out _);
        }

        // PBKDF2-SHA256-v1$600000$salt$hash
        private static bool TryParseCurrent(
            string storedHash,
            out int iterations,
            out byte[] salt,
            out byte[] hash)
        {
            iterations = 0;
            salt = Array.Empty<byte>();
            hash = Array.Empty<byte>();

            string[] parts = storedHash.Split('$');

            if (parts.Length != 4 || parts[0] != Format)
            {
                return false;
            }

            if (!int.TryParse(parts[1], out iterations) || iterations != Iterations)
            {
                return false;
            }

            return TryDecode(parts[2], parts[3], out salt, out hash);
        }

        // 100000.salt.hash (written by the old Helpers.passwordHasher)
        private static bool TryParseLegacy(
            string storedHash,
            out int iterations,
            out byte[] salt,
            out byte[] hash)
        {
            iterations = 0;
            salt = Array.Empty<byte>();
            hash = Array.Empty<byte>();

            string[] parts = storedHash.Split('.');

            if (parts.Length != 3)
            {
                return false;
            }

            if (!int.TryParse(parts[0], out iterations) ||
                iterations <= 0 ||
                iterations > MaxLegacyIterations)
            {
                return false;
            }

            return TryDecode(parts[1], parts[2], out salt, out hash);
        }

        private static bool TryDecode(
            string saltText,
            string hashText,
            out byte[] salt,
            out byte[] hash)
        {
            salt = Array.Empty<byte>();
            hash = Array.Empty<byte>();

            try
            {
                salt = Convert.FromBase64String(saltText);
                hash = Convert.FromBase64String(hashText);
            }
            catch (FormatException)
            {
                return false;
            }

            return salt.Length == SaltSize && hash.Length == HashSize;
        }
    }
}