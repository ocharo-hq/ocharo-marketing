using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OcharoBlog.Application.Blog.Repositories;
using OcharoBlog.Persistence.Blog;

namespace OcharoBlog.Tests.E2E;

public sealed class PublicReadScopeTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/journal/the-nimcha-in-a-new-light/")]
    [InlineData("/journal/missing/")]
    [InlineData("/feed.xml")]
    [InlineData("/atlas/")]
    [InlineData("/wear/guides/missing/")]
    [InlineData("/catalogue/")]
    public async Task Page_ShouldReadPublishedStoriesOnly_WhenServed(string path)
    {
        var asked = new ConcurrentQueue<string>();
        await using var harness = Harness(asked);
        using var client = harness.Anonymous();
        asked.Clear();

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.NotFound);
        asked.Should().NotContain(nameof(IBlogRepository.GetArticlesAsync));
        asked.Should().NotContain(nameof(IBlogRepository.GetMediaAsync));
        // A miss in an app also reads the journal, whose not-found page answers it.
        asked.Count(name => name == nameof(IBlogRepository.GetPublishedArticlesAsync))
            .Should()
            .BeLessThanOrEqualTo(path == "/wear/guides/missing/" ? 2 : 1);
    }

    [Fact]
    public async Task Image_ShouldAskForNoStory_WhenAVisitorOpensOne()
    {
        var asked = new ConcurrentQueue<string>();
        await using var harness = Harness(asked);
        using var client = harness.Anonymous();
        var home = await client.GetStringAsync("/");
        var start = home.IndexOf("/media/", StringComparison.Ordinal);
        var path = home[start..home.IndexOf('"', start)];
        asked.Clear();

        using var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK, path);
        asked.Should().Contain(nameof(IBlogRepository.IsMediaPublicAsync));
        asked.Should().NotContain(name => name.Contains("Articles", StringComparison.Ordinal));
    }

    private static BlogHarness Harness(ConcurrentQueue<string> asked)
    {
        return new BlogHarness(services: services =>
        {
            services.AddScoped<BlogRepository>();
            services.Replace(ServiceDescriptor.Scoped(provider =>
                RecordingRepository.Over(provider.GetRequiredService<BlogRepository>(), asked)));
        });
    }

    /// <summary>Serves every call from <see cref="Inner"/> and notes its name.</summary>
    public class RecordingRepository : DispatchProxy
    {
        /// <summary>Gets or sets the repository every call reaches.</summary>
        public IBlogRepository Inner { get; set; } = null!;

        /// <summary>Gets or sets the names of the calls so far.</summary>
        public ConcurrentQueue<string> Asked { get; set; } = null!;

        /// <summary>Wraps a repository.</summary>
        public static IBlogRepository Over(IBlogRepository inner, ConcurrentQueue<string> asked)
        {
            var proxy = Create<IBlogRepository, RecordingRepository>();
            ((RecordingRepository)(object)proxy).Inner = inner;
            ((RecordingRepository)(object)proxy).Asked = asked;
            return proxy;
        }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);

            Asked.Enqueue(targetMethod.Name);
            return targetMethod.Invoke(Inner, args);
        }
    }
}
