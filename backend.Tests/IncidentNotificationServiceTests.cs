using MyBackendApi.Services.Notifications;

namespace MyBackendApi.Tests;

public class IncidentNotificationServiceTests
{
    [Theory]
    [InlineData("test-office-001", true)]
    [InlineData("test-office-100", true)]
    [InlineData("default-tenant", false)]
    [InlineData("cohen-gold-law", false)]
    [InlineData("test-office-law", false)]
    [InlineData("my-test-office-001", false)]
    public void IsTestOffice_MatchesOnlyTheSimulatedOffices(string tenantId, bool expected)
    {
        Assert.Equal(expected, IncidentNotificationService.IsTestOffice(tenantId));
    }
}
