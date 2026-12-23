using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using OcharoBlog.Api.Blog;
using OcharoBlog.Api.Configurations;
using WoD.Sdk.Beta.Be.Meta;

namespace OcharoBlog.Tests.E2E;

/// <summary>Runs the <c>import-sqlite</c> verb as the operator job runs it in the release image.</summary>
internal static class SqliteImportRun
{
    /// <summary>Runs the verb through the service host's dispatch, over the harness's database and store.</summary>
    /// <param name="harness">The serving host whose database and store the run shares.</param>
    /// <param name="arguments">The verb's arguments; none by default.</param>
    /// <param name="at">The run's clock, which names the retired files; the system clock by default.</param>
    public static async Task<(int Exit, JsonElement Result, string Error)> RunAsync(
        BlogHarness harness,
        string[]? arguments = null,
        DateTimeOffset? at = null)
    {
        var settings = new Dictionary<string, string?>(EditorialSignIn.Settings)
        {
            ["ConnectionStrings:OcharoBlog"] = $"Data Source={harness.StorePath}",
        };
        foreach (var (key, value) in BlogDatabase.Settings(harness.Database)) settings[key] = value;
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exit = await ServiceHost.RunAsync([SqliteImportCommand.Name, .. arguments ?? []], builder =>
        {
            builder.Configuration.AddInMemoryCollection(settings);
            builder.Configure();
            if (at is { } now)
                builder.Services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FakeTimeProvider(now)));
        }, _ => Task.CompletedTask, verbs => verbs.AddBlogVerbs(), output, error, CancellationToken.None);

        var last = output.ToString().TrimEnd().Split('\n')[^1];
        last.Should().StartWith("import-result ");
        var result = JsonDocument.Parse(last["import-result ".Length..]).RootElement;
        result.GetProperty("exit").GetInt32().Should().Be(exit);
        return (exit, result, error.ToString());
    }
}
