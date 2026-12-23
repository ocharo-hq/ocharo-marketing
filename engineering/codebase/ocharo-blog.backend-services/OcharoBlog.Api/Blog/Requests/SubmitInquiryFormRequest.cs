using System.Text.Encodings.Web;
using System.Text.Json;
using OcharoBlog.Application.Blog.Models;

namespace OcharoBlog.Api.Blog.Requests;

/// <summary>Represents an enquiry a browser sent as a plain form, without script.</summary>
public sealed record SubmitInquiryFormRequest
{
    /// <summary>Keeps Cyrillic letters as they are, at two bytes each, as the page's script sends them.</summary>
    private static readonly JsonSerializerOptions EnquiryJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Gets the id a repeated send is recognised by.</summary>
    public string? SubmissionId { get; init; }

    /// <summary>Gets the piece the visitor asks about.</summary>
    public string? ProductId { get; init; }

    /// <summary>Gets the page the form was on.</summary>
    public string? SourcePath { get; init; }

    /// <summary>Gets the visitor's name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets how the visitor wants an answer.</summary>
    public string? ContactMethod { get; init; }

    /// <summary>Gets the visitor's address for that answer.</summary>
    public string? Contact { get; init; }

    /// <summary>Gets the visitor's question.</summary>
    public string? Message { get; init; }

    /// <summary>Gets <c>true</c> when the visitor ticked the consent box; none otherwise.</summary>
    public string? Consent { get; init; }

    /// <summary>Gets the field only a bot fills in.</summary>
    public string? Website { get; init; }

    /// <summary>Creates the body Marketing's enquiry API reads.</summary>
    public JsonElement ToEnquiry()
    {
        return JsonSerializer.SerializeToElement(new
        {
            submissionId = SubmissionId,
            name = Name,
            contactMethod = ContactMethod,
            contact = Contact,
            // A browser sends a form's line breaks as CRLF; the page's script sends LF.
            message = Message?.ReplaceLineEndings("\n"),
            sourcePath = SourcePath,
            productId = ProductId,
            consent = Consent == "true",
            website = Website,
        }, EnquiryJson);
    }

    /// <summary>Creates the form to show again after a refusal.</summary>
    /// <param name="keepsId">Whether a repeat must be recognised as this enquiry.</param>
    public InquiryForm ToForm(bool keepsId)
    {
        return new InquiryForm
        {
            SubmissionId = keepsId && Guid.TryParse(SubmissionId, out _) ? SubmissionId : Guid.NewGuid().ToString(),
            ProductId = ProductId,
            SourcePath = SourcePath,
            Name = Name,
            ContactMethod = ContactMethod,
            Contact = Contact,
            Message = Message,
        };
    }
}
