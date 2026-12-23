using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using OcharoMarketing.Infrastructure.Posts.Services;
using Xunit;

namespace OcharoMarketing.Tests.Unit.Posts;

/// <summary>Marketing's canonical JSON against the hashes Studio's own <c>canonicalJson</c> gives.</summary>
public sealed class StudioJsonTests
{
    [Theory]
    [InlineData("Lola \U0001F337 look", "6f8c3d7109e55d3f860c3a1e7a53339f431ec196a8ed68740e25dd66bf4e85fc")]
    [InlineData("Oq\u00a0libos", "f98398fdab554a4d2fc50f2f477ae65cc35be17100d8b13841a88d09986a4691")]
    [InlineData(
        "A\u2028B\u2029C\u200dD\ufeffE\u007f",
        "1fda4368d1199f2ff48edb07b0945702e38e66156972bd9c8dcaaf4eb2e7b64b")]
    [InlineData(
        "Say \"hi\" \\ <b>&'+`\b\f\n\r\t\u0001\u001f/",
        "c23483e6e02514a32f863ce54389382260cdabb9e6788a3fe1f5d05d94fb4fe4")]
    [InlineData("Ko\u02bbylak «Бахор»", "8d456c49d4bf18c42b5eec0ab8fb1387a156f5aeff9b68a52df83fe5adbe4ed7")]
    public void Write_ShouldHashAsStudioDoes_WhateverTheNameHolds(string name, string studioHash)
    {
        // Keys arrive unsorted, and the name escaped the way .NET does: neither may change the hash.
        var json = """{"schemaVersion":2,"name":NAME,"parts":{"9":[1,0.1,1e+21,0,null,true],"""
            + """ "10":{"scale":1.5,"materialId":"atlas-blue"},"é🌷":{}}}""";
        using var document = JsonDocument.Parse(json.Replace("NAME", JsonSerializer.Serialize(name)));

        var canonical = StudioJson.Write(document.RootElement);

        StudioManifest.Hash(Encoding.UTF8.GetBytes(canonical)).Should().Be(studioHash);
    }
}
