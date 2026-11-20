using System.Text.Json;
using System.Text.Json.Serialization;
using FacilityInspection.Application.Abstractions;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace FacilityInspection.Infrastructure.Observability;

public sealed class AuditWriter(
    InspectionDbContext db,
    IClock clock,
    ICurrentUser currentUser,
    IServiceScopeFactory scopeFactory) : IAuditWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public void Add(
        AuditActionType action,
        AuditEntityType entityType,
        Guid? entityId,
        object? before = null,
        object? after = null,
        string? reason = null,
        bool succeeded = true,
        Guid? operatorId = null)
    {
        db.AuditLogs.Add(Create(action, entityType, entityId, before, after, reason, succeeded, operatorId));
    }

    public async Task WriteIndependentAsync(
        AuditActionType action,
        AuditEntityType entityType,
        Guid? entityId,
        bool succeeded,
        string? reason = null,
        Guid? operatorId = null,
        CancellationToken cancellationToken = default)
    {
        // 業務 DbContext の変更追跡に混ぜないよう、別スコープの DbContext で即時保存する
        await using var scope = scopeFactory.CreateAsyncScope();
        var independentDb = scope.ServiceProvider.GetRequiredService<InspectionDbContext>();
        independentDb.AuditLogs.Add(Create(action, entityType, entityId, null, null, reason, succeeded, operatorId));
        await independentDb.SaveChangesAsync(cancellationToken);
    }

    private AuditLog Create(
        AuditActionType action,
        AuditEntityType entityType,
        Guid? entityId,
        object? before,
        object? after,
        string? reason,
        bool succeeded,
        Guid? operatorId) => new(
            Guid.CreateVersion7(),
            clock.UtcNow,
            operatorId ?? currentUser.OperatorId,
            action,
            entityType,
            entityId,
            Serialize(before),
            Serialize(after),
            reason,
            succeeded,
            currentUser.CorrelationId);

    private static string? Serialize(object? value) => value is null ? null : JsonSerializer.Serialize(value, JsonOptions);
}
