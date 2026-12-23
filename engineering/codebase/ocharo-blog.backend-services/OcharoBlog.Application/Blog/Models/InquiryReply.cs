namespace OcharoBlog.Application.Blog.Models;

/// <summary>Marketing's answer to an enquiry, as received.</summary>
public sealed record InquiryReply
{
    /// <summary>Gets the HTTP status.</summary>
    public required int StatusCode { get; init; }

    /// <summary>Gets the body's media type, when named.</summary>
    public string? MediaType { get; init; }

    /// <summary>Gets the body; none for one longer than the relay reads.</summary>
    public string? Body { get; init; }

    /// <summary>Gets the <c>Retry-After</c> header, when sent.</summary>
    public string? RetryAfter { get; init; }

    /// <summary>Gets the <c>WWW-Authenticate</c> headers.</summary>
    public IReadOnlyList<string> Challenges { get; init; } = [];

    /// <summary>Gets the <c>Allow</c> header's values.</summary>
    public IReadOnlyList<string> AllowedMethods { get; init; } = [];

    /// <summary>Gets the saved enquiry's reference; none in an answer that is not Marketing's own.</summary>
    public string? Reference { get; init; }

    /// <summary>Gets whether the status is a success.</summary>
    public bool IsSuccess => StatusCode is >= 200 and <= 299;

    /// <summary>Gets whether Marketing saved the enquiry: a success that names its reference.</summary>
    public bool IsAccepted => IsSuccess && Reference is not null;
}
