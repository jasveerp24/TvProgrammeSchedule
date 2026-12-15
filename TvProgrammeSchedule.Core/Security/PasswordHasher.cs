using System;
using System.Security.Cryptography;

namespace TvProgrammeSchedulingSystem.Security
{
    // Passwords are stored as:   PBKDF2-SHA256-v1$600000$salt$hash
    // The older 100000.salt.hash format is no longer accepted for login.
    public static class PasswordHasher
    {
        // The number of PBKDF2 rounds. A higher number makes each guess slower for an attacker.
        private const int Iterations = 600_000;

        // The size of the random salt in bytes. Each password gets its own salt.
        private const int SaltSize = 16;

        // The size of the resulting hash in bytes (256 bits).
        private const int HashSize = 32;
        
        // The label at the start of every stored hash, so the format can be recognised and changed later.
        private const string Format = "PBKDF2-SHA256-v1";

        // Guards against a corrupted or malicious stored value forcing a very slow check
        private const int MaxLegacyIterations = 10_000_000;

        // Turns a plain password into the text stored in the database: a label, the rounds, a random salt and the
        // hash, joined by "$".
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

        // Checks a typed password against a stored hash. Returns false when either value is empty, too long or not a
        // valid hash.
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

            if (TryParseCurrent(storedHash, out int iterations, out byte[] salt, out byte[] expectedHash))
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
        // The old format still counts as a hash so UserService.UpgradeLegacyPasswordsAsync never
        // re-hashes an old hash string as if it were a plain-text password.
        public static bool IsHash(string? storedHash)
        {
            if (string.IsNullOrWhiteSpace(storedHash))
            {
                return false;
            }

            return TryParseCurrent(storedHash, out _, out _, out _) ||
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

        // Decodes the base64 salt and hash text. Returns false when the text is not base64 or the sizes are wrong.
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
