using Microsoft.CodeAnalysis;

namespace nmdbx.Orm.Generator;

internal static class Diagnostics
{
    private const string Category = "nmdbx.Orm";

    public static readonly DiagnosticDescriptor NotPartial = new(
        "NMDBX001",
        "Entity type must be partial",
        "The entity type '{0}' and its containing types must be declared partial, so the mapping can be generated",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NoPrimaryKey = new(
        "NMDBX002",
        "Entity has no primary key",
        "The entity type '{0}' has no property or field marked with [NmdbxPrimaryKey]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MultiplePrimaryKeys = new(
        "NMDBX003",
        "Entity has more than one primary key",
        "The entity type '{0}' has more than one member marked with [NmdbxPrimaryKey]: {1}",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnsupportedKeyType = new(
        "NMDBX004",
        "Primary key type is not supported",
        "The primary key '{0}' has the type '{1}', which is not supported; use int, uint, long, ulong, Guid, string, byte[] "
            + "or a type which implements INmdbxKey<TSelf>",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor IgnoredPrimaryKey = new(
        "NMDBX005",
        "Primary key with StoreInValue = true must be serialized",
        "The primary key '{0}' has StoreInValue = true, so it must not be marked with [IgnoreMember]; "
            + "to store it only as the map key, remove StoreInValue = true",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnreadablePrimaryKey = new(
        "NMDBX006",
        "Primary key is not readable",
        "The primary key '{0}' must be an instance field or a property with a getter, accessible from '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor GenericEntity = new(
        "NMDBX007",
        "Entity type must not be generic",
        "The entity type '{0}' and its containing types must not be generic, as each entity type has its own map",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnwritablePrimaryKey = new(
        "NMDBX009",
        "Primary key is not writable",
        "The primary key '{0}' is set from the map key when the entity is read, so it must be a field which is not "
            + "readonly or a property with a set accessor, accessible from '{1}'; "
            + "to store it in the value instead, use [NmdbxPrimaryKey(StoreInValue = true)]",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor SerializedPrimaryKey = new(
        "NMDBX010",
        "Primary key is serialized though it's stored as the map key",
        "The primary key '{0}' is stored as the map key, but MessagePack serializes it in the value too; "
            + "mark it with [IgnoreMember], or use [NmdbxPrimaryKey(StoreInValue = true)] to keep it in the value",
        Category, DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnreadableIndex = new(
        "NMDBX011",
        "Indexed member is not readable",
        "The indexed member '{0}' must be an instance field or a property with a getter, accessible from '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnsupportedIndexType = new(
        "NMDBX012",
        "Indexed member type is not supported",
        "The indexed member '{0}' has the type '{1}', which is not supported; use int, uint, long, ulong, Guid, "
            + "string, byte[] or a type which implements INmdbxKey<TSelf>, a nullable one of these value types, or a "
            + "collection of one of them",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor IndexOnPrimaryKey = new(
        "NMDBX013",
        "Primary key can't be indexed",
        "The primary key '{0}' is the key of the entity map already, so it can't have an index",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor InvalidIndexMapName = new(
        "NMDBX014",
        "Index map name is empty or not unique",
        "The index of '{0}' has the map name \"{1}\", which is empty, or the name of the entity map or of another index",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor DuplicateIndexName = new(
        "NMDBX015",
        "Indexed members have the same name",
        "More than one indexed member gets the generated name '{0}' as a member of the table of '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor AutoIncrementKeyType = new(
        "NMDBX016",
        "Auto-incremented key must be an integer",
        "The primary key '{0}' has AutoIncrement, so it must be an int, uint, long or ulong, not '{1}'",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor UnwritableAutoIncrementKey = new(
        "NMDBX017",
        "Auto-incremented key is not writable",
        "The primary key '{0}' has AutoIncrement, so it must be a field which is not readonly or a property with a set "
            + "accessor, accessible from '{1}', to get the assigned number",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor AutoIncrementStruct = new(
        "NMDBX018",
        "Auto-incremented entity must be a class",
        "The entity type '{0}' has an auto-incremented key, so it must be a class: a copy of a struct passed to Insert "
            + "wouldn't get the assigned key",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MultiAutoIncrement = new(
        "NMDBX019",
        "Multi-map entity can't have an auto-incremented key",
        "The entity type '{0}' has a primary key which isn't unique, so it can't be auto-incremented",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MultiIndexes = new(
        "NMDBX020",
        "Multi-map entity can't have indexes",
        "The entity type '{0}' has a primary key which isn't unique, so it can't have indexes: an index points to a key, "
            + "which doesn't identify one entity",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor MultiCompressed = new(
        "NMDBX021",
        "Multi-map entity can't be compressed",
        "The entity type '{0}' has a primary key which isn't unique, so it can't be Compressed: the values of a key are "
            + "ordered and told apart by their bytes",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor EmptyMapName = new(
        "NMDBX008",
        "Map name must not be empty",
        "The map name of the entity type '{0}' must not be empty",
        Category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}
