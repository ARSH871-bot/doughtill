using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PizzaExpress.Cloud.Guard.Tests.Adapters;
using PizzaExpress.Cloud.PeLab;

namespace PizzaExpress.Cloud.Guard.Tests.PeLab;

[TestClass]
public class ArmClockTests
{
    [TestMethod]
    public async Task ReadsTheDateHeader_EvenFromAnUnauthorisedAnswer_AndSendsNoCredentials()
    {
        var handler = new FakeHttpHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Unauthorized);
            response.Headers.Date = new DateTimeOffset(2026, 12, 22, 3, 0, 5, TimeSpan.Zero);
            return response;
        });
        using var http = new HttpClient(handler);

        var now = await new ArmClock(http).GetAzureTimeAsync();

        Assert.AreEqual(new DateTimeOffset(2026, 12, 22, 3, 0, 5, TimeSpan.Zero), now);
        Assert.AreEqual("management.azure.com", handler.Requests.Single().Host);
    }

    [TestMethod]
    public async Task NoDateHeader_OrANetworkFailure_IsNull_NeverAGuess()
    {
        using var noDate = new HttpClient(new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        using var offline = new HttpClient(new FakeHttpHandler(_ => throw new HttpRequestException("offline")));

        Assert.IsNull(await new ArmClock(noDate).GetAzureTimeAsync());
        Assert.IsNull(await new ArmClock(offline).GetAzureTimeAsync());
    }
}
