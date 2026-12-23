using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using OcharoMarketing.Tests.E2E.Posts;
using Xunit;
using static OcharoMarketing.Tests.Support.MarketingTestIdentity;

namespace OcharoMarketing.Tests.E2E.Inquiries;

/// <summary>Proves that what a visitor sends and operators note stays out of every log and span.</summary>
[Collection(CapturedLogsCollection.Name)]
public sealed class InquiryPrivacyTests
{
    private const string PublicRoute = "/api/public/inquiries";
    private const string Route = "/api/marketing/inquiries";
    private const string Name = "zz-private-name";
    private const string Contact = "zz-private-contact@example.test";
    private const string Message = "zz-private-message";
    private const string Note = "zz-private-note";
    private const string Assignee = "zz-private-owner";
    private const string NextStep = "zz-private-step";

    [Fact]
    public async Task EveryEnquiryRoute_ShouldLeavePrivateTextInNoLogOrSpan()
    {
        using var telemetry = new CapturedTelemetry();
        await using var host = await MarketingHost.CreateAsync(
            new Dictionary<string, string?>(), configure: telemetry.Attach);
        using var visitor = host.Client();
        using var editor = await SignedIn(host.Factory, Editor);
        var submission = Guid.NewGuid();

        var saved = await PostHost.ReadAsync(
            await visitor.PostAsJsonAsync(PublicRoute, Inquiry(submission)), HttpStatusCode.Accepted);
        await PostHost.ReadAsync(
            await visitor.PostAsJsonAsync(PublicRoute, Inquiry(submission)), HttpStatusCode.Accepted);
        await PostHost.ReadAsync(
            await visitor.PostAsJsonAsync(PublicRoute, Inquiry(submission, Message + " again")),
            HttpStatusCode.Conflict);
        await PostHost.ReadAsync(
            await visitor.PostAsJsonAsync(PublicRoute, Inquiry(Guid.NewGuid(), contactMethod: "phone")),
            HttpStatusCode.BadRequest);
        await PostHost.ReadAsync(
            await visitor.PostAsJsonAsync(PublicRoute, new { name = new[] { Name }, contact = Contact }),
            HttpStatusCode.BadRequest);
        var id = saved.GetProperty("reference").GetString();
        await PostHost.ReadAsync(await editor.PutAsJsonAsync($"{Route}/{id}", FollowUp(1)));
        await PostHost.ReadAsync(
            await editor.PutAsJsonAsync($"{Route}/{id}", FollowUp(1)), HttpStatusCode.Conflict);
        await PostHost.ReadAsync(
            await editor.PutAsJsonAsync($"{Route}/{id}", FollowUp(2, status: "lost")), HttpStatusCode.BadRequest);
        foreach (var text in new[] { Name, Contact, Message, Note, Assignee, NextStep })
            await PostHost.ReadAsync(await editor.PostAsJsonAsync($"{Route}/search", new { search = text }));
        await PostHost.ReadAsync(await editor.GetAsync(Route));
        await PostHost.ReadAsync(await editor.GetAsync($"{Route}/{id}"));
        var activity = await PostHost.ReadAsync(await editor.GetAsync($"{Route}/{id}/activity"));

        activity.GetProperty("items")[0].GetProperty("note").GetString().Should().Be(Note, "the note was saved");
        telemetry.Lines.Should().Contain(line => line.Contains("with arguments (") && line.Contains(".Submit"),
            "MVC logs its arguments, so the capture reaches the trace level");
        foreach (var text in new[] { Name, Contact, Message, Note, Assignee, NextStep })
        {
            telemetry.Lines.Should().NotContain(line => line.Contains(text), text);
            telemetry.Spans.Should().NotContain(span => span.Contains(text), text);
        }
    }

    private static object Inquiry(Guid submission, string message = Message, string contactMethod = "email") => new
    {
        submissionId = submission,
        name = Name,
        contactMethod,
        contact = Contact,
        message,
        sourcePath = "/journal/",
        consent = true,
        website = "",
    };

    private static object FollowUp(int revision, string status = "contacted") => new
    {
        expectedRevision = revision,
        status,
        note = Note,
        followUp = new { assignedTo = Assignee, followUpAt = DateTimeOffset.UtcNow.AddDays(1), nextStep = NextStep },
    };
}
