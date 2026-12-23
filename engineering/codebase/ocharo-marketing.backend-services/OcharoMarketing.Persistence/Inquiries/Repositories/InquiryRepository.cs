using Microsoft.EntityFrameworkCore;
using Npgsql;
using OcharoMarketing.Application.Core.Constants;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Inquiries.Enums;
using OcharoMarketing.Application.Inquiries.Models;
using OcharoMarketing.Application.Inquiries.Repositories;
using OcharoMarketing.Domain.Inquiries.Entities;
using OcharoMarketing.Domain.Inquiries.Enums;
using OcharoMarketing.Persistence.Core.Extensions;
using WoD.Sdk.Beta.Be.Foundation.Errors;

namespace OcharoMarketing.Persistence.Inquiries.Repositories;

/// <summary>Accesses enquiries and the follow-ups recorded on them.</summary>
public sealed class InquiryRepository(OcharoMarketingDbContext db) : IInquiryRepository
{
    public async Task<InquiryPage> ListAsync(InquiryCriteriaModel criteria, CancellationToken ct)
    {
        var query = Filter(db.Inquiries.AsNoTracking(), criteria);
        var total = await query.CountAsync(ct);

        var ordered = criteria.FollowUpStatus is InquiryFollowUpStatus.Due or InquiryFollowUpStatus.Scheduled
            ? query.OrderBy(x => x.FollowUpAt)
            : query.OrderByDescending(x => x.CreatedAt);
        var rows = await ordered.ThenBy(x => x.Id).Skip(criteria.Offset).Take(criteria.Limit).ToListAsync(ct);

        return new(total, criteria.Offset, criteria.Limit, criteria.ObservedAt, rows.Select(ToRecord).ToList());
    }

    public async Task<InquiryRecord?> FindAsync(string id, CancellationToken ct) =>
        await db.Inquiries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } row ? ToRecord(row) : null;

    public async Task InsertAsync(InquiryRecord record, CancellationToken ct)
    {
        var row = new InquiryEntity
        {
            Id = record.Id,
            Fingerprint = record.Fingerprint,
            Name = record.Name,
            ContactMethod = record.ContactMethod,
            Contact = record.Contact,
            Message = record.Message,
            SourcePath = record.SourcePath,
            ProductId = record.ProductId,
            IsProductUnverified = record.IsProductUnverified,
            HasConsent = record.Consent,
            Status = record.Status,
            Revision = record.Revision,
            Note = record.Note,
            AssignedTo = record.AssignedTo,
            FollowUpAt = record.FollowUpAt,
            NextStep = record.NextStep,
            CreatedAt = record.CreatedAt,
            UpdatedAt = record.UpdatedAt,
        };
        db.Inquiries.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new AppException(MarketingErrors.Conflict(
                ConflictReasonConstants.OperationReused,
                "Submission reference already exists."));
        }
        finally
        {
            db.Entry(row).State = EntityState.Detached;
        }
    }

    public async Task UpdateAsync(
        InquiryRecord record,
        int expectedRevision,
        InquiryActivity activity,
        CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var updated = await db.Inquiries
            .Where(x => x.Id == record.Id && x.Revision == expectedRevision)
            .ExecuteUpdateAsync(
                update => update.SetProperty(x => x.Status, record.Status)
                    .SetProperty(x => x.Revision, record.Revision)
                    .SetProperty(x => x.Note, record.Note)
                    .SetProperty(x => x.AssignedTo, record.AssignedTo)
                    .SetProperty(x => x.FollowUpAt, record.FollowUpAt)
                    .SetProperty(x => x.NextStep, record.NextStep)
                    .SetProperty(x => x.UpdatedAt, record.UpdatedAt),
                ct);
        if (updated != 1)
            throw new AppException(
                await db.Inquiries.AnyAsync(x => x.Id == record.Id, ct)
                    ? MarketingErrors.Conflict(
                        ConflictReasonConstants.StaleRevision,
                        "Enquiry changed. Reload it first.")
                    : MarketingErrors.NotFound("Enquiry not found."));
        var row = new InquiryActivityEntity
        {
            InquiryId = record.Id,
            Revision = activity.Revision,
            RecordedAt = activity.RecordedAt,
            Actor = activity.Actor,
            Status = activity.Status,
            Note = activity.Note,
            AssignedTo = activity.AssignedTo,
            FollowUpAt = activity.FollowUpAt,
            NextStep = activity.NextStep,
        };
        db.InquiryActivities.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        finally
        {
            db.Entry(row).State = EntityState.Detached;
        }
    }

    public async Task<InquiryActivityPage> ActivityAsync(
        string id,
        int offset,
        int limit,
        CancellationToken ct,
        int? beforeRevision = null)
    {
        var query = db.InquiryActivities.AsNoTracking().Where(x => x.InquiryId == id);
        var total = await query.CountAsync(ct);
        if (beforeRevision is { } cursor) query = query.Where(x => x.Revision < cursor);
        var rows = await query.OrderByDescending(x => x.Revision).Skip(offset).Take(limit + 1).ToListAsync(ct);
        var items = rows.Take(limit).Select(ToActivity).ToList();
        return new(total, offset, limit, items, rows.Count > limit ? items[^1].Revision : null);
    }

    /// <summary>Keeps the enquiries a page's criteria name.</summary>
    private static IQueryable<InquiryEntity> Filter(IQueryable<InquiryEntity> query, InquiryCriteriaModel criteria)
    {
        if (criteria.Status is { } status) query = query.Where(x => x.Status == status);

        if (criteria.FollowUpStatus is { } followUp)
        {
            query = query.Where(x => x.Status != InquiryStatus.Closed);
            query = followUp switch
            {
                InquiryFollowUpStatus.Due => query.Where(x => x.FollowUpAt <= criteria.ObservedAt),
                InquiryFollowUpStatus.Scheduled => query.Where(x => x.FollowUpAt != null),
                InquiryFollowUpStatus.Unassigned => query.Where(x => string.IsNullOrWhiteSpace(x.AssignedTo)),
                _ => throw new ArgumentOutOfRangeException(nameof(criteria), followUp, "Unknown follow-up status."),
            };
        }

        if (criteria.SearchText.ToSearchPattern() is { } pattern)
        {
            query = query.Where(x => EF.Functions.ILike(x.Name, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Contact, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Message, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Id, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.ProductId!, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.Note!, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.AssignedTo!, pattern, ListQueryExtensions.Escape)
                || EF.Functions.ILike(x.NextStep!, pattern, ListQueryExtensions.Escape));
        }

        return query;
    }

    private static InquiryRecord ToRecord(InquiryEntity row) => new(
        row.Id,
        row.Fingerprint,
        row.Name,
        row.ContactMethod,
        row.Contact,
        row.Message,
        row.SourcePath,
        row.ProductId,
        row.HasConsent,
        row.CreatedAt,
        row.Status,
        row.Revision,
        row.Note,
        row.UpdatedAt,
        row.AssignedTo,
        row.FollowUpAt,
        row.NextStep,
        row.IsProductUnverified);

    private static InquiryActivity ToActivity(InquiryActivityEntity row) => new(
        row.Revision,
        row.RecordedAt,
        row.Actor,
        row.Status,
        row.Note,
        row.AssignedTo,
        row.FollowUpAt,
        row.NextStep);
}
