namespace ServNova.SharedKernel;

/// <summary>
/// Base of every persisted object (dictionary): primary key <see cref="Id"/> (UUID v7, time ordered)
/// and the UTC dates <see cref="CreatedAt"/> and <see cref="ModifiedAt"/>. The time always comes from
/// an injected <see cref="TimeProvider"/>, never from the machine clock.
/// </summary>
public abstract class Entity : IEquatable<Entity>
{
    /// <summary>For the persistence layer only.</summary>
    protected Entity()
    {
    }

    protected Entity(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var now = clock.GetUtcNow().ToUniversalTime();
        Id = Guid.CreateVersion7(now);
        CreatedAt = now;
        ModifiedAt = now;
    }

    /// <summary>
    /// For an entity whose key is another entity's key (a profile shares the key of its user).
    /// </summary>
    protected Entity(Guid id, TimeProvider clock)
        : this(clock)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("The key of an entity is never empty.", nameof(id));
        Id = id;
    }

    public Guid Id { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ModifiedAt { get; private set; }

    /// <summary>Records that the entity changed, now.</summary>
    protected void Touch(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ModifiedAt = clock.GetUtcNow().ToUniversalTime();
    }

    public bool Equals(Entity? other) =>
        other is not null && (ReferenceEquals(this, other) || (GetType() == other.GetType() && Id == other.Id));

    public override bool Equals(object? obj) => Equals(obj as Entity);

    public override int GetHashCode() => Id.GetHashCode();
}
