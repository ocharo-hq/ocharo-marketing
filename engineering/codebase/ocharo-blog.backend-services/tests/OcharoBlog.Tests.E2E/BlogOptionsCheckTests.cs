using System.Text.Json;
using Microsoft.Extensions.Configuration;
using OcharoBlog.Api.Configurations;
using OcharoBlog.Infrastructure.Blog;
using WoD.Sdk.Beta.Be.Meta;

namespace OcharoBlog.Tests.E2E;

/// <summary>A wrong address, brand slug or image limit is refused by <c>config check</c> and at boot.</summary>
public sealed class BlogOptionsCheckTests
{
    [Theory]
    [InlineData("Blog:MaximumImageBytes", "31457280", "range")]
    [InlineData("Blog:MaximumImageBytes", "0", "range")]
    [InlineData("Blog:BrandSlug", "", "slug")]
    [InlineData("Blog:BrandSlug", "Ocharo Brand", "slug")]
    [InlineData("Blog:PlatformBaseUrl", "platform.example", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "/catalogue", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "//platform.example/catalogue", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "javascript:alert(1)", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "data:text/html,admin", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "https://name:password@platform.example/catalogue", "url")]
    [InlineData("Blog:CatalogueBaseUrl", "/catalogue", "url")]
    [InlineData("Blog:BrandBaseUrl", "ftp://brand.example", "url")]
    [InlineData("Blog:DeskBaseUrl", "desk.test", "url")]
    [InlineData("Blog:DeskBaseUrl", "https://user@desk.test/", "url")]
    [InlineData("Blog:DeskBaseUrl", "http://localhost:8264", "url")]
    [InlineData("Blog:DeskBaseUrl", "https://desk.test/app", "url")]
    [InlineData("Blog:DeskBaseUrl", "https://desk.test/?a=1", "url")]
    [InlineData("Blog:DeskBaseUrl", "https://desk.test/#a", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "http://platform.example/catalogue", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "https://platform.example/catalogue?token=secret", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "https://platform.example/catalogue#session", "url")]
    [InlineData("Blog:CatalogueAdminUrl", "https://platform.example/catalogue\n", "url")]
    [InlineData("Blog:MarketingBaseUrl", "http://localhost:8354", "url")]
    [InlineData("Blog:MarketingBaseUrl", "https://user:password@marketing.example", "url")]
    [InlineData("Files:BaseUrl", "files.example", "url")]
    public async Task ConfigCheck_ShouldRefuseTheSetting_WhenItsValueIsWrong(string key, string value, string code)
    {
        var (exit, codes) = await CheckAsync(key, value);

        exit.Should().Be(1);
        codes.Should().Equal(code);
    }

    [Theory]
    [InlineData("Blog:MaximumImageBytes", "20971520")]
    [InlineData("Blog:BrandSlug", "ocharo-weave")]
    [InlineData("Blog:MarketingBaseUrl", "")]
    [InlineData("Blog:DeskBaseUrl", "https://localhost:8264")]
    [InlineData("Blog:MarketingBaseUrl", "https://localhost:8354")]
    [InlineData("Blog:CatalogueAdminUrl", "https://platform.example/catalogue")]
    [InlineData("Blog:BrandBaseUrl", "http://localhost:8287")]
    [InlineData("Files:BaseUrl", "https://files.example.test/")]
    public async Task ConfigCheck_ShouldAcceptTheSetting_WhenItsValueIsUsable(string key, string value)
    {
        var (_, codes) = await CheckAsync(key, value);

        codes.Should().BeEmpty();
    }

    [Fact]
    public void MaximumImageBytes_ShouldBeTwentyMebibytes_WhenUnset()
    {
        new BlogOptions().MaximumImageBytes.Should().Be(20 * 1024 * 1024);
    }

    [Theory]
    [InlineData("Blog:MarketingBaseUrl", "marketing.example", "[url] MarketingBaseUrl")]
    [InlineData("Files:BaseUrl", "files.example", "[url] BaseUrl")]
    public async Task Host_ShouldRefuseToBoot_WhenAnAddressIsWrong(string key, string value, string failure)
    {
        await using var host = EditorialHost.Create(new Dictionary<string, string?> { [key] = value });

        var refusal = Record.Exception(() => host.Factory.CreateClient());

        refusal.Should().NotBeNull();
        refusal.ToString().Should().Contain(failure);
    }

    /// <summary>Runs <c>config check</c> with one setting set, and reads that setting's rule codes.</summary>
    private static async Task<(int Exit, string[] Codes)> CheckAsync(string key, string value)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await ServiceHost.RunAsync(
            ["config", "check"],
            builder =>
            {
                // The token check reads the Identity addresses while the host composes; the rest resolves later.
                builder.Configuration.AddInMemoryCollection(EditorialSignIn.Settings);
                builder.Configure();
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value });
            },
            _ => Task.CompletedTask,
            addVerbs: null,
            output,
            error,
            CancellationToken.None);

        const string prefix = "config-result ";
        var line = output.ToString()
            .Split('\n')
            .Last(text => text.StartsWith(prefix, StringComparison.Ordinal));
        using var result = JsonDocument.Parse(line[prefix.Length..]);
        var codes = result.RootElement.GetProperty("invalid")
            .EnumerateArray()
            .Where(finding => finding.GetProperty("setting").GetString() == key)
            .Select(finding => finding.GetProperty("code").GetString()!)
            .ToArray();
        return (exit, codes);
    }
}
