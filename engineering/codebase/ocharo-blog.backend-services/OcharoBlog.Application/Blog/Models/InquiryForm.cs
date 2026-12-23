namespace OcharoBlog.Application.Blog.Models;

/// <summary>Represents an enquiry as a visitor filled it in, before Marketing checks it.</summary>
public sealed record InquiryForm
{
    /// <summary>Gets the id a repeated send is recognised by.</summary>
    public string? SubmissionId { get; init; }

    /// <summary>Gets the piece the visitor asks about.</summary>
    public string? ProductId { get; init; }

    /// <summary>Gets the page the form was on.</summary>
    public string? SourcePath { get; init; }

    /// <summary>Gets the visitor's name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets how the visitor wants an answer: <c>telegram</c>, <c>email</c> or <c>phone</c>.</summary>
    public string? ContactMethod { get; init; }

    /// <summary>Gets the visitor's address for that answer.</summary>
    public string? Contact { get; init; }

    /// <summary>Gets the visitor's question.</summary>
    public string? Message { get; init; }
}
