namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents what became of an enquiry, as its visitor is told.</summary>
/// <param name="Reference">The saved enquiry's reference; none when it was not saved.</param>
/// <param name="Problem">Why the enquiry was not sent, as a sentence; none when it was saved.</param>
/// <param name="Form">What to fill the form with again; none to show no form.</param>
public sealed record InquiryOutcome(string? Reference, string? Problem = null, InquiryForm? Form = null);
