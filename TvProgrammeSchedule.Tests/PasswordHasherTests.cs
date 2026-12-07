using System;                                   
using System.Security.Cryptography;            
using Microsoft.VisualStudio.TestTools.UnitTesting;  
using TvProgrammeSchedulingSystem.Security;   

namespace TvProgrammeSchedulingSystem.Tests.Security
{
    
    [TestClass]
    public class PasswordHasherTests
    {
         [TestMethod]
         public void WrongPasswordFails()
    {
        string hash = PasswordHasher.HashPassword("secret123");
        bool result = PasswordHasher.VerifyPassword("wrong-password", hash);

        Assert.IsFalse(result);
    }

    [TestMethod]
        public void HashPassword_SamePassword_ShouldGenerateDifferentHashes()
        {
            // Arrange
            string password = "secret123";

            // Act
            string hash1 = PasswordHasher.HashPassword(password);
            string hash2 = PasswordHasher.HashPassword(password);

            // Assert
            Assert.AreNotEqual(hash1, hash2);
        }
         [TestMethod]
        public void Verify_it_is_Hash()
        {
        string hash = PasswordHasher.HashPassword("secret123");

        Assert.IsTrue(PasswordHasher.VerifyPassword("secret123", hash));
        }
        [TestMethod]
       public void EmptyPassword_ShouldNotBeAccepted()
      {
    // Arrange
       string password = "";
        bool exceptionThrown = false;

    // Act
       try
       {
         PasswordHasher.HashPassword(password);
     } 
        catch (ArgumentException)
     {
        exceptionThrown = true;
      }

    // Assert
    Assert.IsTrue(exceptionThrown,
        "An empty password should throw an ArgumentException.");
}
        [TestMethod]
        public void DifferentPassword_ShouldGenerateDifferentHash()
        {
            // Arrange
            string password1 = "secret123";
            string password2 = "different123";

            // Act
            string hash1 = PasswordHasher.HashPassword(password1);
            string hash2 = PasswordHasher.HashPassword(password2);

            // Assert
            Assert.AreNotEqual(hash1, hash2);
        }
        [TestMethod]
        public void StoredValueIsNotThePlainPassword()
{
        string hash = PasswordHasher.HashPassword("abc12345");

         Assert.IsFalse(hash.Contains("abc12345"));
         Assert.IsTrue(hash.StartsWith("PBKDF2-SHA256-v1$"));
}
        [TestMethod]
        public void passwordHashRejectsMalformedHash()
        {
            Assert.IsFalse(PasswordHasher.VerifyPassword("secret123", "not-a-real-hash"));
            Assert.IsFalse(PasswordHasher.VerifyPassword("secret123", "PBKDF2-SHA256-v1$600000$broken$value"));
            Assert.IsFalse(PasswordHasher.VerifyPassword("secret123", ""));
        }

        // The old 100000.salt.hash format can no longer log in, but it is still recognised
        // as a hash so it is never re-hashed as if it were a plain-text password.
        [TestMethod]
        public void OldHashFormatIsRejectedForLogin()
        {
            byte[] salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
            byte[] hash = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(
                "secret123", salt, 100000, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
            string oldFormat = "100000." + Convert.ToBase64String(salt) + "." + Convert.ToBase64String(hash);

            Assert.IsFalse(PasswordHasher.VerifyPassword("secret123", oldFormat));
            Assert.IsTrue(PasswordHasher.IsHash(oldFormat));
        }

    }
}