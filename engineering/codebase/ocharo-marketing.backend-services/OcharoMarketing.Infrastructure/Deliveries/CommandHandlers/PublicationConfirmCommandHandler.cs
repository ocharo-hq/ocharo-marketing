using OcharoMarketing.Application.Core;
using OcharoMarketing.Application.Core.Errors;
using OcharoMarketing.Application.Deliveries.Commands;
using OcharoMarketing.Application.Deliveries.Models;
using OcharoMarketing.Application.Deliveries.Repositories;
using OcharoMarketing.Application.Providers;
using OcharoMarketing.Application.Providers.Enums;
using OcharoMarketing.Infrastructure.Providers.Parsers;
using WoD.Sdk.Beta.Be.Foundation.Errors;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoMarketing.Infrastructure.Deliveries.CommandHandlers;

/// <summary>Handles <see cref="PublicationConfirmCommand"/>.</summary>
internal sealed class PublicationConfirmCommandHandler(IDeliveryRepository delivery, TimeProvider time)
    : ICommandHandler<PublicationConfirmCommand, AppResult<PublicationOperationModel>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<PublicationOperationModel>> HandleAsync(
        PublicationConfirmCommand request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ConfirmedBy))
            return Fail(MarketingErrors.Unauthenticated("A current operator identity is required."));
        var operation = await delivery.FindOperationAsync(request.ScheduleId, ct);
        if (operation is null)
            return Fail(MarketingErrors.NotFound("Publication operation not found."));

        var now = time.GetUtcNow();
        var confirmation = new ReceiptConfirmation(request.Input.Outcome, request.ConfirmedBy, now);
        if (request.Input.Outcome == ConfirmedOutcomeType.NotSent)
        {
            var unsent = await delivery.ConfirmAsync(
                request.ScheduleId,
                request.Input.OperationId,
                NotSentReceipt(operation, confirmation),
                "An operator confirmed the post never went out. Queue it again when ready.",
                now,
                ct);
            return AppResult<PublicationOperationModel>.Ok(unsent);
        }

        var identity = operation.Snapshot.Identity;
        if (!PostReferenceParser.TryParse(
            operation.Provider,
            identity.DestinationId,
            await GetUsernamesAsync(identity, ct),
            request.Input.Post,
            out var post))
            return Fail(MarketingErrors.Invalid("Give the address or id of the post in the verified channel."));
        var sent = await delivery.ConfirmAsync(
            request.ScheduleId,
            request.Input.OperationId,
            SentReceipt(operation, post.Id, confirmation with { PostUrl = post.Url }),
            "An operator confirmed the post went out.",
            now,
            ct);

        return AppResult<PublicationOperationModel>.Ok(sent);
    }

    /// <summary>Reads the names the channel had when the post was queued and has now; it may be renamed.</summary>
    private async Task<IReadOnlyCollection<string>> GetUsernamesAsync(
        DeliveryIdentityModel identity,
        CancellationToken ct)
    {
        var connection = await delivery.FindConnectionAsync(identity.ConnectionId, ct);
        var current = connection is null ? null : MarketingJson.Read<DeliveryIdentityModel>(connection.Json);
        string?[] names =
        [
            identity.Username,
            current?.DestinationId == identity.DestinationId ? current.Username : null,
        ];

        return names.OfType<string>().ToArray();
    }

    private static AppResult<PublicationOperationModel> Fail(AppError error)
    {
        return AppResult<PublicationOperationModel>.Fail(error);
    }

    /// <summary>Builds the receipt a provider would have given, so later reads find the post.</summary>
    private static ProviderReceipt SentReceipt(
        PublicationOperationModel operation,
        string postId,
        ReceiptConfirmation confirmation)
    {
        var identity = operation.Snapshot.Identity;
        var related = new Dictionary<string, string> { ["account_id"] = identity.AccountId };
        if (operation.Provider == "telegram") related["chat_id"] = identity.DestinationId;
        else related["post_id"] = postId;
        return new(operation.Provider, "published", postId, related, confirmation);
    }

    private static ProviderReceipt NotSentReceipt(
        PublicationOperationModel operation,
        ReceiptConfirmation confirmation)
    {
        var last = operation.Receipt
            ?? new(operation.Provider, "not_sent", operation.Snapshot.Identity.DestinationId);
        return last with { Stage = "not_sent", Confirmation = confirmation };
    }
}
