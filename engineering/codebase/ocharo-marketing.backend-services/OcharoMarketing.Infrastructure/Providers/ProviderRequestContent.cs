using System.Net;

namespace OcharoMarketing.Infrastructure.Providers;

/// <summary>Carries a request body and records whether any of it went to the connection.</summary>
internal sealed class ProviderRequestContent : HttpContent
{
    private readonly HttpContent _body;

    /// <summary>Initializes the content around a body, with the body's own headers.</summary>
    /// <param name="body">The body.</param>
    internal ProviderRequestContent(HttpContent body)
    {
        _body = body;
        foreach (var header in body.Headers)
            Headers.TryAddWithoutValidation(header.Key, header.Value);
    }

    /// <summary>Gets whether writing the body has begun; until then the provider has nothing to act on.</summary>
    internal bool IsStarted { get; private set; }

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return SerializeToStreamAsync(stream, context, CancellationToken.None);
    }

    /// <inheritdoc />
    protected override Task SerializeToStreamAsync(
        Stream stream,
        TransportContext? context,
        CancellationToken cancellationToken)
    {
        IsStarted = true;
        return _body.CopyToAsync(stream, context, cancellationToken);
    }

    /// <inheritdoc />
    protected override bool TryComputeLength(out long length)
    {
        length = _body.Headers.ContentLength ?? 0;
        return _body.Headers.ContentLength is not null;
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing) _body.Dispose();
        base.Dispose(disposing);
    }
}
