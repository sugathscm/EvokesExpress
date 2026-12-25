using System;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;

namespace EvokesExpress.Core.Services
{
    /// <summary>PBKDF2 with SHA-512. Stored as iterations.salt.hash.</summary>
    public static class PasswordHasher
    {
        private const int Iterations = 210000;
        private const int HashBytes = 32;

        public static string Hash(string password)
        {
            var salt = new byte[16];
            using (var random = RandomNumberGenerator.Create()) { random.GetBytes(salt); }
            return Iterations + "." + Convert.ToBase64String(salt) + "." + Convert.ToBase64String(Derive(password, salt, Iterations));
        }

        public static bool Verify(string password, string stored)
        {
            var parts = stored.Split('.');
            if (parts.Length != 3) { return false; }
            var expected = Convert.FromBase64String(parts[2]);
            var actual = Derive(password ?? "", Convert.FromBase64String(parts[1]), int.Parse(parts[0]));
            var difference = expected.Length ^ actual.Length;
            for (var i = 0; i < expected.Length && i < actual.Length; i++) { difference |= expected[i] ^ actual[i]; }
            return difference == 0;
        }

        private static byte[] Derive(string password, byte[] salt, int iterations)
        {
            // Same result as Rfc2898DeriveBytes, but uses the Windows crypto library. The .NET Framework class takes seconds.
            return KeyDerivation.Pbkdf2(password, salt, KeyDerivationPrf.HMACSHA512, iterations, HashBytes);
        }
    }
}
