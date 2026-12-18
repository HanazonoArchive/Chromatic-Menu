using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ChromaticMenu.Shared;
using Xunit;

namespace ChromaticMenu.Tests
{
    public class SupabaseKeyAndHeaderTests
    {
        private const string SamplePublishableKey = "sb_publishable_CB74ttvzWDvQaeqWtgJ0mA_example";
        private const string SampleSecretKey = "sb_secret_example_do_not_use_in_client_code";
        private const string SampleLegacyJwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJyb2xlIjoiYW5vbiJ9.signature";

        private sealed class RecordingHandler : HttpMessageHandler
        {
            public int CallCount { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                CallCount++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
            }
        }

        [Fact]
        public void IsConfigured_AllowsPublishableAndLegacyKeys_AndRejectsSecretKeys()
        {
            Assert.True(TelemetryDefaults.IsConfigured(new TelemetrySettings
            {
                SupabaseUrl = "https://example.supabase.co",
                SupabaseAnonKey = SamplePublishableKey
            }));

            Assert.True(TelemetryDefaults.IsConfigured(new TelemetrySettings
            {
                SupabaseUrl = "https://example.supabase.co",
                SupabaseAnonKey = SampleLegacyJwt
            }));

            Assert.False(TelemetryDefaults.IsConfigured(new TelemetrySettings
            {
                SupabaseUrl = "https://example.supabase.co",
                SupabaseAnonKey = SampleSecretKey
            }));
        }

        [Fact]
        public void BuildInsertRequest_WithPublishableKey_SendsApiKeyWithoutBearerToken()
        {
            using (var request = SupabaseRestClient.BuildInsertRequest(
                "https://example.supabase.co",
                SamplePublishableKey,
                "heartbeats",
                "[]"))
            {
                Assert.True(request.Headers.TryGetValues("apikey", out var apiKeys));
                Assert.Equal(SamplePublishableKey, apiKeys.Single());
                Assert.Null(request.Headers.Authorization);
                Assert.False(request.Headers.Contains("Authorization"));
            }
        }

        [Fact]
        public void BuildInsertRequest_WithLegacyJwt_SendsBothApiKeyAndBearerToken()
        {
            using (var request = SupabaseRestClient.BuildInsertRequest(
                "https://example.supabase.co",
                SampleLegacyJwt,
                "heartbeats",
                "[]"))
            {
                Assert.True(request.Headers.TryGetValues("apikey", out var apiKeys));
                Assert.Equal(SampleLegacyJwt, apiKeys.Single());
                Assert.NotNull(request.Headers.Authorization);
                Assert.Equal("Bearer", request.Headers.Authorization.Scheme);
                Assert.Equal(SampleLegacyJwt, request.Headers.Authorization.Parameter);
            }
        }

        [Fact]
        public async Task InsertAndCheckConnection_WithSecretKey_RefuseBeforeSendingHttpRequest()
        {
            using (var handler = new RecordingHandler())
            using (var client = new SupabaseRestClient(handler, disposeHandler: false))
            {
                var insertResult = await client.InsertAsync("https://example.supabase.co", SampleSecretKey, "heartbeats", "[]");
                var checkResult = await client.CheckConnectionAsync("https://example.supabase.co", SampleSecretKey);

                Assert.False(insertResult.Success);
                Assert.Contains("sb_secret_", insertResult.Error);
                Assert.False(checkResult.Success);
                Assert.Contains("sb_secret_", checkResult.Error);
                Assert.Equal(0, handler.CallCount);
            }
        }
    }
}
