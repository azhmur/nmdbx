using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace nmdbx.Orm.Generator;

// The values the pipeline passes between its steps hold no symbols or syntax and compare by value,
// so an edit that doesn't change them doesn't regenerate the source.

/// <summary>What the generator found for one entity type: the mapping to generate if it's valid, and the errors.</summary>
internal sealed record EntityResult(EntityModel? Entity, EquatableArray<DiagnosticInfo> Diagnostics);

/// <param name="Namespace">The namespace of the entity type, null for the global one.</param>
/// <param name="ContainingTypes">The types the entity type is nested in, the outermost first.</param>
/// <param name="FullName">The fully qualified name, with <c>global::</c>.</param>
/// <param name="KeyMember">The name of the primary key member, escaped if it's a keyword.</param>
/// <param name="KeyType">The fully qualified type of the primary key.</param>
/// <param name="KeyDecoder">
/// The <c>EntityKeys</c> method which decodes the key, when the key is set from the map key; null when it's stored
/// in the value.
/// </param>
/// <param name="CustomKey">Whether the key type encodes itself, implementing <c>INmdbxKey&lt;TSelf&gt;</c>.</param>
/// <param name="Compressed">Whether the values are compressed, by <c>NmdbxEntityAttribute.Compressed</c>.</param>
internal sealed record EntityModel(
    string? Namespace,
    EquatableArray<TypeDeclaration> ContainingTypes,
    TypeDeclaration Type,
    string FullName,
    string MapName,
    string KeyMember,
    string KeyType,
    bool OrdinalKeys,
    string? KeyDecoder,
    EquatableArray<IndexModel> Indexes,
    bool HidesIndexes,
    string? TableAccessibility,
    string ExtensionsClass,
    bool AutoIncrement,
    bool Multi,
    bool CustomKey,
    bool Compressed);

/// <param name="Member">The name of the indexed member.</param>
/// <param name="MemberAccess">The name of the member, escaped if it's a keyword.</param>
/// <param name="ValueType">
/// The fully qualified type of the indexed values, with its nullable annotation: of the member, or of its elements.
/// </param>
/// <param name="Accessibility">The accessibility of the generated definition: public for a public member.</param>
/// <param name="TableMember">The name of the generated member of the table, e.g. ByEmail.</param>
/// <param name="Collection">Whether the member is a collection, indexed by each of its elements.</param>
/// <param name="CanBeNull">Whether the member can be null: a reference type or a nullable value type.</param>
internal sealed record IndexModel(
    string Member, string MemberAccess, string MapName, bool Unique, bool OrdinalKeys, string ValueType, string Accessibility,
    string TableMember,
    bool Collection,
    bool CanBeNull);

/// <param name="Keyword">class, struct, record, record struct or interface.</param>
internal sealed record TypeDeclaration(string Keyword, string Name);

internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, LocationInfo? Location, EquatableArray<string> Arguments)
{
    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] arguments)
        => new(descriptor, LocationInfo.From(location), new EquatableArray<string>(arguments));

    public Diagnostic ToDiagnostic()
        => Diagnostic.Create(this.Descriptor, this.Location?.ToLocation(), this.Arguments.ToArray());
}

/// <summary>A source location without the syntax tree, which a <see cref="Location"/> would keep alive.</summary>
internal sealed record LocationInfo(string FilePath, TextSpan Span, LinePositionSpan LineSpan)
{
    public static LocationInfo? From(Location? location)
        => location?.SourceTree is null
            ? null
            : new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);

    public Location ToLocation() => Location.Create(this.FilePath, this.Span, this.LineSpan);
}

/// <summary>An immutable array which compares by its items.</summary>
internal readonly struct EquatableArray<T>(T[] items) : IEquatable<EquatableArray<T>>, IEnumerable<T>
    where T : IEquatable<T>
{
    private readonly T[]? items = items;

    public int Length => this.items?.Length ?? 0;

    public T[] ToArray() => this.items?.ToArray() ?? [];

    public bool Equals(EquatableArray<T> other)
        => (this.items ?? []).SequenceEqual(other.items ?? []);

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && this.Equals(other);

    public override int GetHashCode()
    {
        var hash = 17;
        foreach (var item in this.items ?? [])
        {
            hash = unchecked((hash * 31) + (item?.GetHashCode() ?? 0));
        }

        return hash;
    }

    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)(this.items ?? [])).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => this.GetEnumerator();
}
