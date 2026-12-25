using System;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using EvokesExpress.Core.Services;

namespace EvokesExpress.Tests
{
    [TestClass]
    public class PasswordTests
    {
        /// <summary>How passwords were hashed before the change to the Windows crypto library.</summary>
        private static string OldHash(string password)
        {
            var salt = new byte[16];
            using (var random = RandomNumberGenerator.Create()) { random.GetBytes(salt); }
            using (var pbkdf2 = new Rfc2898DeriveBytes(password, salt, 210000, HashAlgorithmName.SHA512))
            {
                return "210000." + Convert.ToBase64String(salt) + "." + Convert.ToBase64String(pbkdf2.GetBytes(32));
            }
        }

        [TestMethod]
        public void Passwords_saved_the_old_way_still_work()
        {
            const string password = "Pässword-සිංහල-123";
            var stored = OldHash(password);
            Assert.IsTrue(PasswordHasher.Verify(password, stored));
            Assert.IsFalse(PasswordHasher.Verify(password + "4", stored));
        }

        [TestMethod]
        public void New_hashes_keep_the_same_strength()
        {
            var parts = PasswordHasher.Hash("Password-123").Split('.');
            Assert.AreEqual("210000", parts[0]);
            Assert.AreEqual(16, Convert.FromBase64String(parts[1]).Length);
            Assert.AreEqual(32, Convert.FromBase64String(parts[2]).Length);
            Assert.IsTrue(PasswordHasher.Verify("Password-123", string.Join(".", parts)));
            Assert.IsFalse(PasswordHasher.Verify("password-123", string.Join(".", parts)));
        }
    }
}
