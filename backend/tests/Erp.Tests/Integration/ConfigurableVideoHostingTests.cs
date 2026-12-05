using System.Net;
using System.Net.Http.Json;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Core.Endpoints;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class ConfigurableVideoHostingTests
{
    private readonly ErpTestWebApplicationFactory _factory;

    public ConfigurableVideoHostingTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SelfHostedJitsiConfiguration_ReturnsCustomServerUrlAndJoinUrl()
    {
        const string customVpsUrl = "https://telehealth-vps.healthcare.local";

        using var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Video:ServerUrl"] = customVpsUrl
                });
            });
        });

        var rootClient = customFactory.CreateClient();
        var patientLogin = await TestAuthHelper.LoginAsync(rootClient, "patient@erp.local", "Password123!");
        var consultantLogin = await TestAuthHelper.LoginAsync(rootClient, "pharmacist@erp.local", "Password123!");

        var customPatientClient = customFactory.CreateClient();
        customPatientClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", patientLogin.Token);

        var customConsultantClient = customFactory.CreateClient();
        customConsultantClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", consultantLogin.Token);

        var createRes = await customPatientClient.PostAsJsonAsync(
            "/api/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(
                ConsultationsDbSeeder.DefaultConsultantProfileId,
                "Requesting teleconsultation with custom video server testing",
                true),
            TestAuthHelper.JsonOptions);
        createRes.EnsureSuccessStatusCode();

        var created = await createRes.Content.ReadFromJsonAsync<ConsultationEndpoints.ConsultationResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(created);

        var acceptRes = await customConsultantClient.PostAsJsonAsync(
            $"/api/consultations/{created.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(Fee: 150.00m),
            TestAuthHelper.JsonOptions);
        acceptRes.EnsureSuccessStatusCode();

        var payRes = await customPatientClient.PostAsJsonAsync(
            "/api/core/payments/checkout",
            new PaymentEndpoints.PaymentCheckoutRequest(created.Id, 150.00m),
            TestAuthHelper.JsonOptions);
        payRes.EnsureSuccessStatusCode();

        var startVideoRes = await customConsultantClient.PostAsync(
            $"/api/consultations/{created.Id}/start-video", null);
        Assert.Equal(HttpStatusCode.OK, startVideoRes.StatusCode);

        var video = await startVideoRes.Content.ReadFromJsonAsync<ConsultationEndpoints.StartVideoResponse>(TestAuthHelper.JsonOptions);
        Assert.NotNull(video);

        Assert.Equal(customVpsUrl, video.ServerUrl);
        Assert.StartsWith(customVpsUrl, video.JoinUrl);
        Assert.Equal($"{customVpsUrl}/{video.RoomName}", video.JoinUrl);

        var detail = await customPatientClient.GetFromJsonAsync<ConsultationEndpoints.ConsultationDetailResponse>(
            $"/api/consultations/{created.Id}", TestAuthHelper.JsonOptions);
        Assert.NotNull(detail);
        Assert.NotNull(detail.VideoSession);
        Assert.Equal(customVpsUrl, detail.VideoSession.ServerUrl);
        Assert.Equal($"{customVpsUrl}/{video.RoomName}", detail.VideoSession.JoinUrl);
    }
}
