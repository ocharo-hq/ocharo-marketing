using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Infrastructure.Core;
using OcharoMarketing.Infrastructure.Inquiries.Services;
using OcharoMarketing.Tests.Support.Automation;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Inquiries;

/// <summary>A piece of a withdrawn release is not published; an empty feed alone says nothing about it.</summary>
public sealed class WithdrawnReleaseVerifierTests
{
    [Theory]
    [InlineData("""{"release":{"isWithdrawn":true},"products":[]}""", ProductPublicationStatus.NotPublished)]
    [InlineData("""{"data":{"release":{"isWithdrawn":true},"products":[]}}""", ProductPublicationStatus.NotPublished)]
    [InlineData("""{"release":{"isWithdrawn":false},"products":[]}""", ProductPublicationStatus.Unknown)]
    [InlineData("""{"data":{"products":[]}}""", ProductPublicationStatus.Unknown)]
    public async Task Verify_ShouldAnswerByTheRelease_WhenTheFeedIsEmpty(string body, ProductPublicationStatus expected)
    {
        using var catalogue = new CatalogueStub
        {
            Override = _ => Task.FromResult<HttpResponseMessage?>(
                new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }),
        };
        using var http = new HttpClient(catalogue);
        var verifier = new PublishedProductVerifier(
            http,
            new MarketingOptions { CatalogueBaseUrl = CatalogueStub.Origin },
            TimeProvider.System,
            NullLogger<PublishedProductVerifier>.Instance);

        (await verifier.VerifyAsync("nimcha-v01", default)).Should().Be(expected);
    }
}
