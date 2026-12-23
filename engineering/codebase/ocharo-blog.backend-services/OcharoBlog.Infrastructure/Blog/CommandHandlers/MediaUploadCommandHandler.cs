using OcharoBlog.Application.Blog.Commands;
using OcharoBlog.Application.Blog.Errors;
using OcharoBlog.Application.Blog.Services;
using OcharoBlog.Domain.Blog;
using OcharoBlog.Domain.Blog.Constants;
using OcharoBlog.Infrastructure.Blog.Extensions;
using WoD.Sdk.Beta.Be.Mediator.Cqrs;
using WoD.Sdk.Beta.Be.Mediator.Result;

namespace OcharoBlog.Infrastructure.Blog.CommandHandlers;

/// <summary>Handles <see cref="MediaUploadCommand"/>; an upload is bounded by <see cref="MediaBounds"/>.</summary>
internal sealed class MediaUploadCommandHandler(IMediaStore media)
    : ICommandHandler<MediaUploadCommand, AppResult<MediaBlobRecord>>
{
    /// <inheritdoc />
    public async ValueTask<AppResult<MediaBlobRecord>> HandleAsync(MediaUploadCommand request, CancellationToken ct)
    {
        if (request.Bytes.Length is <= 0 or > MediaBounds.MaxBytes)
            return AppResult<MediaBlobRecord>.Fail(
                BlogErrors.TooLarge($"Images must contain 1 byte to {MediaBounds.MaxMebibytes} MiB."));

        return (await media.StoreAsync(request.Bytes, request.FileName, ct)).ToAppResult();
    }
}
