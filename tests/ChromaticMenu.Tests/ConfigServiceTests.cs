using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using ChromaticMenu.Models;
using ChromaticMenu.Services;
using Newtonsoft.Json;
using Xunit;

namespace ChromaticMenu.Tests
{
    public class ConfigServiceTests : IDisposable
    {
        private readonly string _tempDir;

        public ConfigServiceTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "ChromaticMenu_Tests_" + Guid.NewGuid().ToString("N"));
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
        public void Load_WhenMissing_CreatesDefaultConfigWithForcedPasswordChange()
        {
            var service = new ConfigService(_tempDir);

            AppConfig loaded = service.Load();

            Assert.NotNull(loaded);
            Assert.True(File.Exists(service.ConfigPath));
            Assert.Equal(AppConfig.CurrentVersion, loaded.Version);
            Assert.True(loaded.MustChangePassword);
            Assert.Equal(string.Empty, loaded.PasswordHash);
            Assert.Equal("PisoNet", loaded.Branding.ShopName);
            Assert.Equal(5, loaded.Tabs.Count);
            Assert.NotNull(loaded.Telemetry);
            Assert.True(loaded.Telemetry.Enabled);
            Assert.Null(loaded.Telemetry.SupabaseUrl);
        }

        [Fact]
        public void Save_ThenLoad_RoundTripsAllSectionsAndWritesBackup()
        {
            var service = new ConfigService(_tempDir);
            AppConfig config = service.Load();

            config.PasswordHash = PasswordService.Instance.ComputeHash("ShopOwner#2026");
            config.MustChangePassword = false;
            config.Branding.ShopName = "CyberZone Café";
            config.Appearance.Theme = "light";
            config.Appearance.Accent = "#10B981";
            config.Telemetry.SupabaseUrl = "https://example.supabase.co";
            config.Telemetry.SupabaseAnonKey = "anon-key-value";
            config.Telemetry.HeartbeatIntervalSeconds = 120;
            config.Items.Add(new ProgramItem
            {
                Id = "item1",
                TabId = config.Tabs[0].Id,
                Order = 0,
                Name = "Counter-Strike",
                Kind = "exe",
                Target = @"C:\Games\cs.exe"
            });

            Assert.True(service.Save(config));
            Assert.True(File.Exists(Path.Combine(service.DataDirectory, "config.json.bak")));

            var reloadedService = new ConfigService(_tempDir);
            AppConfig reloaded = reloadedService.Load();

            Assert.False(reloaded.MustChangePassword);
            Assert.Equal("CyberZone Café", reloaded.Branding.ShopName);
            Assert.Equal("light", reloaded.Appearance.Theme);
            Assert.Equal("#10B981", reloaded.Appearance.Accent);
            Assert.Equal("https://example.supabase.co", reloaded.Telemetry.SupabaseUrl);
            Assert.Equal("anon-key-value", reloaded.Telemetry.SupabaseAnonKey);
            Assert.Equal(120, reloaded.Telemetry.HeartbeatIntervalSeconds);
            Assert.Single(reloaded.Items);
            Assert.Equal("Counter-Strike", reloaded.Items[0].Name);
        }

        [Fact]
        public void Load_WhenPrimaryConfigCorrupt_RestoresFromBackup()
        {
            var service = new ConfigService(_tempDir);
            AppConfig initial = service.Load();
            initial.Branding.ShopName = "Saved Shop";
            initial.PasswordHash = PasswordService.Instance.ComputeHash("StrongPass!1");
            initial.MustChangePassword = false;
            Assert.True(service.Save(initial));

            // Save again so config.json.bak holds the latest valid copy
            initial.Branding.ShopName = "Latest Backup Shop";
            Assert.True(service.Save(initial));

            // Corrupt primary config.json
            File.WriteAllText(service.ConfigPath, "{ invalid json !!!");

            AppConfig recovered = new ConfigService(_tempDir).Load();

            Assert.Equal("Saved Shop", recovered.Branding.ShopName);
            Assert.False(recovered.MustChangePassword);
        }

        [Fact]
        public void Load_WhenPrimaryAndBackupCorrupt_FallsBackToDefaults()
        {
            var service = new ConfigService(_tempDir);
            Directory.CreateDirectory(service.DataDirectory);
            File.WriteAllText(service.ConfigPath, "{ broken primary");
            File.WriteAllText(Path.Combine(service.DataDirectory, "config.json.bak"), "{ broken backup");

            AppConfig fallback = service.Load();

            Assert.NotNull(fallback);
            Assert.True(fallback.MustChangePassword);
            Assert.Equal("PisoNet", fallback.Branding.ShopName);
            Assert.Equal(5, fallback.Tabs.Count);
        }

        [Fact]
        public void Load_MigratesV1Config_PreservingExistingFieldsAndPassword()
        {
            var service = new ConfigService(_tempDir);
            Directory.CreateDirectory(service.DataDirectory);

            string customLegacyHash = Sha256Hex("ExistingCafePass#42");
            var v1Payload = new
            {
                version = 1,
                passwordHash = customLegacyHash,
                mustChangePassword = false,
                branding = new { shopName = "Legacy Cafe", logo = (string)null, wallpaper = (string)null },
                appearance = new { theme = "dark", accent = "#6366F1", fontFamily = "Consolas", fontScale = 1.1, iconSize = 112 },
                startWithWindows = true,
                tabs = new[] { new { id = "games", name = "Games", icon = "gamepad-2" } },
                items = new[] { new { id = "g1", tabId = "games", order = 0, name = "Dota 2", kind = "exe", target = @"C:\Games\dota2.exe" } }
            };
            File.WriteAllText(service.ConfigPath, JsonConvert.SerializeObject(v1Payload, Formatting.Indented));

            AppConfig migrated = service.Load();

            Assert.Equal(AppConfig.CurrentVersion, migrated.Version);
            Assert.Equal(customLegacyHash, migrated.PasswordHash);
            Assert.False(migrated.MustChangePassword);
            Assert.Equal("Legacy Cafe", migrated.Branding.ShopName);
            Assert.Single(migrated.Tabs);
            Assert.Equal("Games", migrated.Tabs[0].Name);
            Assert.Single(migrated.Items);
            Assert.Equal("Dota 2", migrated.Items[0].Name);
            Assert.NotNull(migrated.Telemetry);
            Assert.True(migrated.Telemetry.Enabled);
            Assert.Equal(60, migrated.Telemetry.HeartbeatIntervalSeconds);
        }

        [Fact]
        public void Load_WhenConfigHasLegacyDefaultAdminHashAndMustChangeFalse_ForcesMustChangePassword()
        {
            var service = new ConfigService(_tempDir);
            Directory.CreateDirectory(service.DataDirectory);

            var legacyDefaultPayload = new
            {
                version = 2,
                passwordHash = Sha256Hex("admin"),
                mustChangePassword = false
            };
            File.WriteAllText(service.ConfigPath, JsonConvert.SerializeObject(legacyDefaultPayload));

            AppConfig loaded = service.Load();

            Assert.True(loaded.MustChangePassword);
        }

        [Fact]
        public void Load_NormalizesExplicitNullSections()
        {
            var service = new ConfigService(_tempDir);
            Directory.CreateDirectory(service.DataDirectory);

            File.WriteAllText(
                service.ConfigPath,
                "{\"version\":2,\"passwordHash\":\"\",\"mustChangePassword\":false,\"branding\":null,\"appearance\":null,\"tabs\":null,\"items\":null,\"telemetry\":null}");

            AppConfig loaded = service.Load();

            Assert.NotNull(loaded.Branding);
            Assert.NotNull(loaded.Appearance);
            Assert.NotNull(loaded.Tabs);
            Assert.NotEmpty(loaded.Tabs);
            Assert.NotNull(loaded.Items);
            Assert.NotNull(loaded.Telemetry);
            Assert.True(loaded.MustChangePassword);
        }
    }
}
