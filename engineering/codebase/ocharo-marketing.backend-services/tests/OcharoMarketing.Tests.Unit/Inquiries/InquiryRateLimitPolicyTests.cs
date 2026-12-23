using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using OcharoMarketing.Api.Access;
using OcharoMarketing.Api.Inquiries.RateLimits;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Inquiries;

/// <summary>Whose budget an enquiry spends.</summary>
public sealed class InquiryRateLimitPolicyTests
{
    private readonly InquiryRateLimitPolicy policy = new();

    [Theory]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff:ffff:ffff:ffff", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    // A dual-stack listener hands the same IPv4 visitor over in either form.
    [InlineData("203.0.113.7", "::ffff:203.0.113.7", true)]
    [InlineData("::ffff:203.0.113.7", "::ffff:203.0.113.8", false)]
    public void Visitors_ShouldShareABudget_OnlyWithinOneConnectionsAddresses(string one, string other, bool isShared)
    {
        (Partition(one) == Partition(other)).Should().Be(isShared);
    }

    [Fact]
    public void Relay_ShouldSpendItsOwnBudget_FromAnyAddress()
    {
        var relay = new DefaultHttpContext();
        relay.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        InquiryRelay.Admit(relay);

        policy.GetPartition(relay).PartitionKey.Should().Be("relay:editorial").And.NotBe(Partition("203.0.113.7"));
        policy.GetPartition(new DefaultHttpContext()).PartitionKey.Should().Be("address:none");
    }

    private string Partition(string address)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return policy.GetPartition(http).PartitionKey;
    }
}
