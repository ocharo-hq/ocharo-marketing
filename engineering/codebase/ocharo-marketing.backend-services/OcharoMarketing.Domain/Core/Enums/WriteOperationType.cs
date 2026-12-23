namespace OcharoMarketing.Domain.Core.Enums;

/// <summary>Refers to a write a client may send again under the id it gave it.</summary>
public enum WriteOperationType
{
    /// <summary>Refers to a new post.</summary>
    DraftCreate,

    /// <summary>Refers to a copy of a post.</summary>
    DraftDuplicate,

    /// <summary>Refers to one post for each of several products.</summary>
    ProductDraftsCreate,

    /// <summary>Refers to a post that announces a Blog story.</summary>
    StoryDraftCreate,

    /// <summary>Refers to plans for the free posting slots.</summary>
    SlotFill,

    /// <summary>Refers to an uploaded image.</summary>
    AssetUpload,

    /// <summary>Refers to a queued card render.</summary>
    CardRender,

    /// <summary>Refers to a queued image generation, which a provider is paid for.</summary>
    ImageGeneration,

    /// <summary>Refers to a text suggestion, which a provider is paid for while the client waits.</summary>
    TextAssist,
}
