using Erp.SharedKernel.Media;

namespace Erp.Modules.Core.Media;

// Every object lives under its partition's prefix, so per-tenant lifecycle rules, quotas and audits work on prefixes.
// Uploads land under quarantine/ and only the media worker writes under files/.
public static class StorageKeys
{
    public static string PartitionPrefix(StoragePartitionKind kind, Guid id) => kind switch
    {
        StoragePartitionKind.Tenant => $"tenants/{id:N}",
        StoragePartitionKind.Consultant => $"consultants/{id:N}",
        StoragePartitionKind.Patient => $"patients/{id:N}",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string Quarantine(StoragePartitionKind kind, Guid partitionId, Guid fileId)
        => $"quarantine/{PartitionPrefix(kind, partitionId)}/{fileId:N}";

    public static string Original(StoragePartitionKind kind, Guid partitionId, Guid fileId, string extension)
        => $"files/{PartitionPrefix(kind, partitionId)}/{fileId:N}/original{extension}";

    public static string Thumbnail(StoragePartitionKind kind, Guid partitionId, Guid fileId)
        => $"files/{PartitionPrefix(kind, partitionId)}/{fileId:N}/thumbnail.jpg";

    public static string Preview(StoragePartitionKind kind, Guid partitionId, Guid fileId)
        => $"files/{PartitionPrefix(kind, partitionId)}/{fileId:N}/preview.jpg";
}
