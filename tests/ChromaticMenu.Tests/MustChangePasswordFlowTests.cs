using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ChromaticMenu.Models;
using ChromaticMenu.Services;
using ChromaticMenu.ViewModels;
using Newtonsoft.Json;
using Xunit;

namespace ChromaticMenu.Tests
{
    public class MustChangePasswordFlowTests : IDisposable
    {
        private readonly string _tempDir;

        public MustChangePasswordFlowTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ChromaticMenu_FlowTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, true);
                }
            }
            catch { }
        }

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
        public void FreshStartup_RequiresPasswordChange_AndBlocksAllSkipAttempts()
        {
            var configService = new ConfigService(_tempDir);
            var passwordService = new PasswordService();
            var vm = new MainViewModel(configService, passwordService, runBackgroundServices: false);

            Assert.True(vm.MustChangePassword);
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);
            Assert.False(vm.IsSessionUnlocked);
            Assert.False(vm.IsEditMode);

            // Attempt to close the modal directly
            vm.CloseModal();
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);
            Assert.True(vm.MustChangePassword);
            Assert.False(string.IsNullOrEmpty(vm.NewPasswordError));

            // Attempt to open Settings or Edit Mode or unlock directly
            bool callbackInvoked = false;
            vm.RequestUnlock(() => callbackInvoked = true);
            Assert.False(callbackInvoked);
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);

            vm.OpenSettings(0);
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);

            vm.IsEditMode = true;
            Assert.False(vm.IsEditMode);
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);

            vm.IsSessionUnlocked = true;
            Assert.False(vm.IsSessionUnlocked);

            // Attempt to set disallowed weak password "admin"
            vm.ProcessNewPassword("admin", "admin");
            Assert.True(vm.MustChangePassword);
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);
            Assert.False(string.IsNullOrEmpty(vm.NewPasswordError));

            // Set a valid administrator password
            vm.ProcessNewPassword("StrongCafe#2026", "StrongCafe#2026");
            Assert.False(vm.MustChangePassword);
            Assert.Equal(DialogType.None, vm.CurrentDialog);
            Assert.True(vm.IsSessionUnlocked);
            Assert.StartsWith("pbkdf2-sha256$", configService.Current.PasswordHash);

            // Reloading confirms persistence and normal password prompt behavior
            var reloadedVm = new MainViewModel(new ConfigService(_tempDir), passwordService, runBackgroundServices: false);
            Assert.False(reloadedVm.MustChangePassword);
            Assert.Equal(DialogType.None, reloadedVm.CurrentDialog);
        }

        [Fact]
        public void ProcessPassword_WhenConfigHasWeakPasswordHashAndMustChangeFalse_ForcesChangeAndBlocksSkip()
        {
            var configService = new ConfigService(_tempDir);
            var passwordService = new PasswordService();

            // Simulate a tampered config with PBKDF2("admin") and mustChangePassword = false
            AppConfig config = configService.Load();
            config.PasswordHash = passwordService.ComputeHash("admin");
            config.MustChangePassword = false;
            Assert.True(configService.Save(config));

            var vm = new MainViewModel(new ConfigService(_tempDir), passwordService, runBackgroundServices: false);
            bool unlocked = false;
            vm.RequestUnlock(() => unlocked = true);
            Assert.Equal(DialogType.Password, vm.CurrentDialog);

            vm.ProcessPassword("admin");
            Assert.False(unlocked);
            Assert.False(vm.IsSessionUnlocked);
            Assert.True(vm.MustChangePassword);
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);

            // Esc / CloseModal must not skip the forced change
            vm.CloseModal();
            Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);
            Assert.False(vm.IsSessionUnlocked);
        }

        [Fact]
        public void ProcessPassword_WithLegacyCustomSha256_UnlocksAndUpgradesHashToPbkdf2()
        {
            var configService = new ConfigService(_tempDir);
            var passwordService = new PasswordService();

            AppConfig config = configService.Load();
            config.PasswordHash = Sha256Hex("MyLegacyShop!77");
            config.MustChangePassword = false;
            Assert.True(configService.Save(config));

            var freshConfigService = new ConfigService(_tempDir);
            var vm = new MainViewModel(freshConfigService, passwordService, runBackgroundServices: false);

            bool unlocked = false;
            vm.RequestUnlock(() => unlocked = true);
            vm.ProcessPassword("MyLegacyShop!77");

            Assert.True(unlocked);
            Assert.True(vm.IsSessionUnlocked);
            Assert.Equal(DialogType.None, vm.CurrentDialog);
            Assert.StartsWith("pbkdf2-sha256$", freshConfigService.Current.PasswordHash);
            Assert.True(passwordService.VerifyPassword("MyLegacyShop!77", freshConfigService.Current.PasswordHash));
        }

        [Fact]
        public void ProcessNewPassword_WhenConfigSaveFails_KeepsMustChangePasswordTrue()
        {
            var configService = new ConfigService(_tempDir);
            var passwordService = new PasswordService();
            var vm = new MainViewModel(configService, passwordService, runBackgroundServices: false);

            string tempConfigPath = Path.Combine(configService.DataDirectory, "config.json.tmp");
            using (var lockTemp = new FileStream(tempConfigPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                vm.ProcessNewPassword("ValidShop!2026", "ValidShop!2026");

                Assert.True(vm.MustChangePassword);
                Assert.True(configService.Current.MustChangePassword);
                Assert.False(vm.IsSessionUnlocked);
                Assert.Equal(DialogType.ChangePassword, vm.CurrentDialog);
                Assert.False(string.IsNullOrEmpty(vm.NewPasswordError));
            }
        }
    }
}
