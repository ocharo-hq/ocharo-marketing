using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Repositories;
using OcharoMarketing.Application.Inquiries.Services;
using OcharoMarketing.Domain.Core.Extensions;
using OcharoMarketing.Domain.Inquiries.Enums;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Infrastructure.Inquiries.Services;

/// <summary>Provides consented, bounded enquiries and their follow-ups; it never sends a message.</summary>
public sealed partial class InquiryService(
    IInquiryRepository repository,
    IPublishedProductVerifier products,
    TimeProvider time) : IInquiryService
{
    private static readonly string[] Sources = ["/catalogue/", "/atlas/", "/wear/", "/journal/"];

    /// <inheritdoc />
    public async Task<InquirySubmissionModel> SubmitAsync(InquiryInput input, CancellationToken ct)
    {
        if (!Guid.TryParse(input.SubmissionId, out var key))
            throw new AppException(MarketingErrors.Invalid("A valid submission reference is required."));
        if (!input.Consent)
            throw new AppException(MarketingErrors.Invalid("Please consent to being contacted about this enquiry."));
        if (!string.IsNullOrEmpty(input.Website))
            throw new AppException(MarketingErrors.Invalid("Invalid submission."));

        var name = Text(input.Name, 100, "name");
        var contact = Text(input.Contact, 180, "contact");
        var message = Text(input.Message, 3000, "message");
        var method = ParseContact(input.ContactMethod, contact);
        var source = Text(input.SourcePath, 500, "source");
        if (!Sources.Any(source.StartsWith)
            || source.Contains("..", StringComparison.Ordinal)
            || source.Contains('\n')
            || source.Contains('?'))
            throw new AppException(MarketingErrors.Invalid("Invalid enquiry source."));

        var product = input.ProductId?.Trim();
        if (product is { Length: > 120 } || product?.Contains('\0') == true)
            throw new AppException(MarketingErrors.Invalid("Invalid product reference."));

        var fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { name, contact, message, source, product, input.ContactMethod }))));
        var id = key.ToString("N");
        if (await repository.FindAsync(id, ct) is { } existing)
        {
            if (existing.Fingerprint != fingerprint)
                throw new AppException(MarketingErrors.Conflict(
                    ConflictReasonConstants.OperationReused,
                    "This submission reference was already used."));
            return new InquirySubmissionModel(id, Reused: true);
        }

        var publication = string.IsNullOrWhiteSpace(product)
            ? ProductPublicationStatus.Published
            : await products.VerifyAsync(product, ct);
        if (publication == ProductPublicationStatus.NotPublished)
            throw new AppException(
                MarketingErrors.Conflict(
                    ConflictReasonConstants.ProductUnpublished,
                    "This piece is not currently published. Contact Ocharo through its verified channels."));

        var record = new InquiryRecord(
            id,
            fingerprint,
            name,
            method,
            contact,
            message,
            source,
            product,
            true,
            time.GetUtcNow(),
            InquiryStatus.New,
            1,
            // A catalogue outage must not cost a lead: it is saved for the operator to check.
            IsProductUnverified: publication == ProductPublicationStatus.Unknown);
        try
        {
            await repository.InsertAsync(record, ct);
        }
        catch (AppException exception) when (exception.Error.Type == AppErrorType.Conflict)
        {
            var replay = await repository.FindAsync(id, ct);
            if (replay?.Fingerprint != fingerprint) throw;
            return new InquirySubmissionModel(id, Reused: true);
        }

        return new InquirySubmissionModel(id, Reused: false);
    }

    /// <inheritdoc />
    public async Task<InquiryPage> ListAsync(
        string? status,
        string? search,
        string? followUp,
        int offset,
        int limit,
        CancellationToken ct)
    {
        var criteria = new InquiryCriteriaModel
        {
            Status = string.IsNullOrEmpty(status) ? null : ParseStatus(status),
            FollowUpStatus = string.IsNullOrEmpty(followUp) ? null : ParseFollowUp(followUp),
            SearchText = Optional(search, 200, "search"),
            ObservedAt = time.GetUtcNow(),
            Offset = Math.Max(0, offset),
            Limit = Math.Clamp(limit, 1, 100),
        };

        return await repository.ListAsync(criteria, ct);
    }

    /// <inheritdoc />
    public async Task<InquiryRecord> UpdateAsync(
        string id,
        InquiryUpdate input,
        CancellationToken ct,
        string? actor = null)
    {
        var status = ParseStatus(input.Status);
        var existing = await repository.FindAsync(id, ct)
            ?? throw new AppException(MarketingErrors.NotFound("Enquiry not found."));
        if (existing.Revision != input.ExpectedRevision)
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.StaleRevision,
                "The enquiry changed. Reload it first."));

        // An update without a follow-up keeps the one the enquiry has.
        var plan = input.FollowUp ?? new InquiryFollowUp(existing.AssignedTo, existing.FollowUpAt, existing.NextStep);
        var note = Optional(input.Note, 3000, "internal note");
        var owner = Optional(plan.AssignedTo, 100, "follow-up owner");
        var nextStep = Optional(plan.NextStep, 500, "next step");
        var due = plan.FollowUpAt?.ToUniversalTime();
        if (due is not null && (owner is null || nextStep is null))
            throw new AppException(MarketingErrors.Invalid("A scheduled follow-up needs an owner and next step."));
        if (status == InquiryStatus.Closed && due is not null)
            throw new AppException(MarketingErrors.Invalid("Clear the follow-up date before closing the enquiry."));
        if (due is { Year: < 2000 or > 2100 })
            throw new AppException(MarketingErrors.Invalid("Choose a follow-up date between 2000 and 2100."));
        if (existing.Status == status
            && existing.Note == note
            && existing.AssignedTo == owner
            && existing.FollowUpAt == due
            && existing.NextStep == nextStep)
            return existing;

        var now = time.GetUtcNow();
        var updated = existing with
        {
            Status = status,
            Note = note,
            AssignedTo = owner,
            FollowUpAt = due,
            NextStep = nextStep,
            Revision = existing.Revision + 1,
            UpdatedAt = now,
        };
        var activity = new InquiryActivity(
            updated.Revision,
            now,
            string.IsNullOrWhiteSpace(actor) ? "local-operator" : actor,
            status,
            note,
            owner,
            due,
            nextStep);
        await repository.UpdateAsync(updated, input.ExpectedRevision, activity, ct);

        return updated;
    }

    /// <inheritdoc />
    public async Task<InquiryActivityPage> ActivityAsync(
        string id,
        int offset,
        int limit,
        CancellationToken ct,
        int? beforeRevision = null)
    {
        if (await repository.FindAsync(id, ct) is null)
            throw new AppException(MarketingErrors.NotFound("Enquiry not found."));
        if (beforeRevision is < 1 || beforeRevision is not null && offset != 0)
            throw new AppException(MarketingErrors.Invalid("Use a valid activity revision cursor without an offset."));

        return await repository.ActivityAsync(id, Math.Max(0, offset), Math.Clamp(limit, 1, 100), ct, beforeRevision);
    }

    /// <summary>Reads the contact method, and refuses a contact that does not look like one of its kind.</summary>
    private static InquiryContactMethod ParseContact(string text, string contact)
    {
        if (!VocabularyExtensions.TryParse<InquiryContactMethod>(text, out var method))
            throw new AppException(MarketingErrors.Invalid("Choose email, Telegram or phone."));
        if (method == InquiryContactMethod.Email
            && (!MailAddress.TryCreate(contact, out var mail) || mail.Address != contact))
            throw new AppException(MarketingErrors.Invalid("Enter a valid email address."));
        if (method == InquiryContactMethod.Telegram && !Telegram().IsMatch(contact))
            throw new AppException(MarketingErrors.Invalid("Enter a Telegram username, not a URL."));
        if (method == InquiryContactMethod.Phone && !Phone().IsMatch(contact))
            throw new AppException(MarketingErrors.Invalid("Enter a phone number with its country code."));

        return method;
    }

    private static InquiryStatus ParseStatus(string status) =>
        VocabularyExtensions.TryParse<InquiryStatus>(status, out var parsed)
            ? parsed
            : throw new AppException(MarketingErrors.Invalid("Invalid enquiry status."));

    private static InquiryFollowUpStatus ParseFollowUp(string followUp) =>
        VocabularyExtensions.TryParse<InquiryFollowUpStatus>(followUp, out var parsed)
            ? parsed
            : throw new AppException(MarketingErrors.Invalid("Choose a valid follow-up filter."));

    private static string? Optional(string? value, int maximum, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > maximum || text.Contains('\0'))
            throw new AppException(MarketingErrors.Invalid($"Keep {field} under {maximum} characters."));
        return text;
    }

    private static string Text(string? value, int maximum, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximum || text.Contains('\0'))
            throw new AppException(MarketingErrors.Invalid($"Provide a {field} under {maximum} characters."));
        return text;
    }

    [GeneratedRegex("^@?[A-Za-z][A-Za-z0-9_]{4,31}$")]
    private static partial Regex Telegram();

    [GeneratedRegex("^\\+?[0-9 ()-]{7,24}$")]
    private static partial Regex Phone();
}
