namespace FacilityInspection.Domain.Common;

public abstract class EntityBase
{
    protected EntityBase()
    {
    }

    protected EntityBase(Guid id, DateTimeOffset createdAtUtc)
    {
        Id = Guard.NotEmpty(id, nameof(Id));
        CreatedAtUtc = Guard.Utc(createdAtUtc);
    }

    public Guid Id { get; protected set; }

    public DateTimeOffset CreatedAtUtc { get; protected set; }

    public DateTimeOffset? UpdatedAtUtc { get; protected set; }

    protected void Touch(DateTimeOffset nowUtc) => UpdatedAtUtc = Guard.Utc(nowUtc);
}
