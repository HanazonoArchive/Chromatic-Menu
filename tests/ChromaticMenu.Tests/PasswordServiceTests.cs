using System;
using System.Security.Cryptography;
using System.Text;
using ChromaticMenu.Services;
using Xunit;

namespace ChromaticMenu.Tests
{
    public class PasswordServiceTests
    {
        private readonly PasswordService _service = new PasswordService();

        private static string Sha256Hex(string input)
        {
            using (var sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(input));
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }

        [Fact]
        public void ComputeHash_UsesSaltedPbkdf2Format_AndUniqueSaltsPerCall()
        {
            string hash1 = _service.ComputeHash("CafeMaster!2026");
            string hash2 = _service.ComputeHash("CafeMaster!2026");

            Assert.StartsWith("pbkdf2-sha256$100000$", hash1);
            Assert.StartsWith("pbkdf2-sha256$100000$", hash2);
            Assert.NotEqual(hash1, hash2);

            Assert.True(_service.VerifyPassword("CafeMaster!2026", hash1));
            Assert.True(_service.VerifyPassword("CafeMaster!2026", hash2));
            Assert.False(_service.NeedsRehash(hash1));
        }

        [Fact]
        public void VerifyPassword_IsCaseSensitive_AndRejectsEmptyOrWrongInputs()
        {
            string hash = _service.ComputeHash("SecretPass1");

            Assert.False(_service.VerifyPassword(null, hash));
            Assert.False(_service.VerifyPassword(string.Empty, hash));
            Assert.False(_service.VerifyPassword("secretpass1", hash));
            Assert.False(_service.VerifyPassword("WrongPass", hash));
            Assert.False(_service.VerifyPassword("SecretPass1", null));
            Assert.False(_service.VerifyPassword("SecretPass1", string.Empty));
        }

        [Fact]
        public void VerifyStoredHash_SupportsLegacySha256Hex_AndMarksNeedsRehash()
        {
            string legacyHash = Sha256Hex("LegacyShopPass99");

            Assert.True(_service.VerifyPassword("LegacyShopPass99", legacyHash));
            Assert.True(_service.VerifyPassword("LegacyShopPass99", legacyHash.ToUpperInvariant()));
            Assert.False(_service.VerifyPassword("wrong", legacyHash));
            Assert.True(_service.NeedsRehash(legacyHash));
        }

        [Theory]
        [InlineData("pbkdf2-sha256$500$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")] // too few iterations
        [InlineData("pbkdf2-sha256$100000$not-valid-base64$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
        [InlineData("pbkdf2-sha256$100000$AAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")] // salt too short
        [InlineData("pbkdf2-sha256$100000$AAAAAAAAAAAAAAAAAAAAAA==$AAAA")] // hash too short
        [InlineData("sha256$100000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
        [InlineData("not-a-valid-hash")]
        public void VerifyStoredHash_RejectsMalformedHashes(string malformed)
        {
            Assert.False(_service.VerifyStoredHash("anything", malformed));
            Assert.True(_service.IsWeakOrDefaultStoredHash(malformed));
        }

        [Fact]
        public void RecoveryPassword_IsDisabledByDefault_AndDefaultWordDoesNotUnlock()
        {
            string stored = _service.ComputeHash("UniqueShopSecret!88");

            Assert.True(string.IsNullOrEmpty(PasswordService.RecoveryPasswordHash));
            Assert.False(_service.IsRecoveryPassword("default"));
            Assert.False(_service.VerifyPassword("default", stored));
            Assert.False(_service.VerifyPassword("admin", stored));
        }

        [Fact]
        public void IsWeakOrDefaultStoredHash_DetectsEmptyInvalidAndLegacyCommonDefaults()
        {
            Assert.True(_service.IsWeakOrDefaultStoredHash(null));
            Assert.True(_service.IsWeakOrDefaultStoredHash(string.Empty));
            Assert.True(_service.IsWeakOrDefaultStoredHash(Sha256Hex("admin")));
            Assert.True(_service.IsWeakOrDefaultStoredHash(Sha256Hex("default")));
            Assert.True(_service.IsWeakOrDefaultStoredHash(Sha256Hex("password")));

            Assert.False(_service.IsWeakOrDefaultStoredHash(Sha256Hex("CustomShop2026")));
            Assert.False(_service.IsWeakOrDefaultStoredHash(_service.ComputeHash("CustomShop2026")));
        }

        [Theory]
        [InlineData("", "", false)]
        [InlineData("   ", "   ", false)]
        [InlineData("abc", "abc", false)]
        [InlineData("admin", "admin", false)]
        [InlineData("ADMIN", "ADMIN", false)]
        [InlineData("default", "default", false)]
        [InlineData("password", "password", false)]
        [InlineData("ValidPass1", "DifferentPass1", false)]
        [InlineData("ValidPass1", "ValidPass1", true)]
        [InlineData("9876", "9876", true)]
        public void ValidateNewPassword_EnforcesPolicyAndConfirmation(string password, string confirm, bool expectedValid)
        {
            bool actual = _service.ValidateNewPassword(password, confirm, out string error);

            Assert.Equal(expectedValid, actual);
            if (expectedValid)
            {
                Assert.Null(error);
            }
            else
            {
                Assert.False(string.IsNullOrWhiteSpace(error));
            }
        }
    }
}
