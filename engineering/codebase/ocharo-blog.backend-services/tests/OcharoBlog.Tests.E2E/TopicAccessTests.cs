using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OcharoBlog.Tests.E2E;

public sealed class TopicAccessTests
{
    [Fact]
    public async Task TopicWrite_ShouldNeedApproval_WhenThePersonMayOnlyEdit()
    {
        await using var harness = new BlogHarness();
        using var editor = EditorialSignIn.Client(harness.Factory, EditorialSignIn.Editor);
        using var owner = harness.Client();
        var topic = new { name = "Seasonal", @short = "Season", description = "", sortOrder = 9, expectedRevision = 0 };

        using var refusedSave = await editor.PutAsJsonAsync("/api/blog/topics/seasonal", topic);
        using var refusedDelete = await editor.DeleteAsync("/api/blog/topics/style");
        using var read = await editor.GetAsync("/api/blog/topics");
        using var saved = await owner.PutAsJsonAsync("/api/blog/topics/seasonal", topic);
        using var deleted = await owner.DeleteAsync("/api/blog/topics/seasonal");
        var problem = await refusedSave.Content.ReadFromJsonAsync<JsonElement>();

        refusedSave.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        problem.GetProperty("code").GetString().Should().Be("approval_permission_required");
        refusedDelete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        deleted.IsSuccessStatusCode.Should().BeTrue(await deleted.Content.ReadAsStringAsync());
    }
}
