using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using AwesomeAssertions;
using OcharoMarketing.Application.Core;
using OcharoMarketing.Domain.Core.Enums;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Deliveries.Enums;
using OcharoMarketing.Domain.Generations.Enums;
using OcharoMarketing.Domain.Inquiries.Enums;
using OcharoMarketing.Domain.Posts.Enums;
using OcharoMarketing.Domain.Products.Enums;
using OcharoMarketing.Domain.Scanning.Enums;
using WoD.Sdk.Beta.Be.Web.Json;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Core;

/// <summary>Covers that a closed vocabulary keeps one text per member in columns, documents and the wire.</summary>
public sealed class VocabularyTests
{
    private static readonly JsonSerializerOptions Wire = WireOptions();

    [Fact]
    public void ToText_ShouldKeepTheTextStoredBeforeTheEnums()
    {
        Texts<ChannelType>().Should().Equal(
            "instagram", "telegram", "x", "whatsapp", "blog", "atlas", "wear", "catalogue");
        Texts<LocaleType>().Should().Equal("uz", "ru", "en");
        Texts<DraftStatus>().Should().Equal("draft", "approved");
        Texts<ScheduleStatus>().Should().Equal(
            "planned", "queued", "running", "published", "failed", "unknown", "cancelled");
        Texts<PublicationStatus>().Should().Equal(
            "queued", "running", "held", "published", "failed", "unknown", "cancelled");
        Texts<ConnectionVerificationStatus>().Should().Equal(
            "not-verified", "verified", "verification-failed", "stale");
        Texts<MetricReadType>().Should().Equal("metrics", "reconciliation");
        Texts<GenerationJobType>().Should().Equal("card", "image");
        Texts<GenerationJobStatus>().Should().Equal("queued", "running", "completed", "failed", "unknown");
        Texts<SourceAnalysisStatus>().Should().Equal(
            "pending", "unavailable", "failed", "unknown", "ready", "reviewed");
        Texts<InquiryStatus>().Should().Equal("new", "contacted", "qualified", "closed");
        Texts<InquiryContactMethod>().Should().Equal("email", "telegram", "phone");
        Texts<ProductSourceType>().Should().Equal("seed", "catalogue", "platform");
    }

    [Fact]
    public void EveryMember_ShouldReadTheSameInTheColumnTheDocumentAndTheWire()
    {
        Agrees<ChannelType>();
        Agrees<LocaleType>();
        Agrees<DraftStatus>();
        Agrees<ScheduleStatus>();
        Agrees<PublicationStatus>();
        Agrees<ConnectionVerificationStatus>();
        Agrees<MetricReadType>();
        Agrees<GenerationJobType>();
        Agrees<GenerationJobStatus>();
        Agrees<SourceAnalysisStatus>();
        Agrees<InquiryStatus>();
        Agrees<InquiryContactMethod>();
        Agrees<ProductSourceType>();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("\"1\"")]
    [InlineData("\"smoke-signal\"")]
    [InlineData("\"\"")]
    public void Json_ShouldRefuseAnIntegerOrAnUnknownText(string json)
    {
        FluentActions.Invoking(() => MarketingJson.Read<ChannelType>(json)).Should().Throw<JsonException>();
        FluentActions.Invoking(() => JsonSerializer.Deserialize<ChannelType>(json, Wire))
            .Should().Throw<JsonException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("smoke-signal")]
    public void TryParse_ShouldRefuse_WhenTheTextNamesNoMember(string? text) =>
        VocabularyExtensions.TryParse<ChannelType>(text, out _).Should().BeFalse();

    private static void Agrees<TEnum>() where TEnum : struct, Enum
    {
        foreach (var value in Enum.GetValues<TEnum>())
        {
            var json = $"\"{value.ToText()}\"";
            MarketingJson.Write(value).Should().Be(json);
            JsonSerializer.Serialize(value, Wire).Should().Be(json);
            MarketingJson.Read<TEnum>(json).Should().Be(value);
            JsonSerializer.Deserialize<TEnum>(json, Wire).Should().Be(value);
            VocabularyExtensions.TryParse<TEnum>(value.ToText(), out var parsed).Should().BeTrue();
            parsed.Should().Be(value);
        }
    }

    private static string[] Texts<TEnum>() where TEnum : struct, Enum =>
        Enum.GetValues<TEnum>().Select(value => value.ToText()).ToArray();

    /// <summary>The serializer the host's controllers answer with.</summary>
    private static JsonSerializerOptions WireOptions()
    {
        var services = new ServiceCollection().AddLogging();
        services.AddControllersWithSdkJson();
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<JsonOptions>>().Value.JsonSerializerOptions;
    }
}
