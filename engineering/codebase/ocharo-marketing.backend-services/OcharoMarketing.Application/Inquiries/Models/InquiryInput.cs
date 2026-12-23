namespace OcharoMarketing.Application.Inquiries.Models;

public sealed record InquiryInput(
    string SubmissionId,
    string Name,
    string ContactMethod,
    string Contact,
    string Message,
    string SourcePath,
    string? ProductId,
    bool Consent,
    string? Website = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(InquiryInput);
}
