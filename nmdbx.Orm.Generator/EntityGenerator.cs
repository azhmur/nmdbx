using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace nmdbx.Orm.Generator;

/// <summary>
/// Implements <c>INmdbxEntity&lt;TEntity&gt;</c> for each type marked with <c>[NmdbxEntity]</c>: the map name, the kind
/// of keys and the encoding of the <c>[NmdbxPrimaryKey]</c> member, which <c>EntityTable&lt;TEntity&gt;</c> uses.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class EntityGenerator : IIncrementalGenerator
{
    private const string EntityAttribute = "nmdbx.Orm.NmdbxEntityAttribute";
    private const string PrimaryKeyAttribute = "nmdbx.Orm.NmdbxPrimaryKeyAttribute";
    private const string IndexAttribute = "nmdbx.Orm.NmdbxIndexAttribute";
    private const string IgnoreMemberAttribute = "MessagePack.IgnoreMemberAttribute";
    private const string KeyAttribute = "MessagePack.KeyAttribute";
    private const string DataMemberAttribute = "System.Runtime.Serialization.DataMemberAttribute";
    private const string EntityInterface = "global::nmdbx.Orm.INmdbxEntity";

    // The class of the index definitions in the entity, which only the generated code uses.
    private const string IndexesClass = "__NmdbxIndexes";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var entities = context.SyntaxProvider.ForAttributeWithMetadataName(
            EntityAttribute,
            static (node, _) => node is TypeDeclarationSyntax,
            static (context, cancellationToken) => Parse(context, cancellationToken));

        // C# 14 has extension properties, e.g. table.ByEmail; earlier versions get extension methods, table.ByEmail().
        var extensionProperties = context.ParseOptionsProvider.Select(static (options, _)
            => (int)((CSharpParseOptions)options).LanguageVersion >= 1400);

        context.RegisterSourceOutput(entities.Combine(extensionProperties), static (context, input) =>
        {
            var (result, properties) = input;
            foreach (var diagnostic in result.Diagnostics)
            {
                context.ReportDiagnostic(diagnostic.ToDiagnostic());
            }

            if (result.Entity is { } entity)
            {
                context.AddSource(HintName(entity), Emit(entity, properties));
            }
        });
    }

    private static EntityResult Parse(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var typeLocation = ((TypeDeclarationSyntax)context.TargetNode).Identifier.GetLocation();
        var typeName = type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
        var diagnostics = new List<DiagnosticInfo>();

        var attribute = context.Attributes[0];
        var mapName = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
        if (string.IsNullOrEmpty(mapName))
        {
            var attributeLocation = attribute.ApplicationSyntaxReference?.GetSyntax(cancellationToken).GetLocation();
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.EmptyMapName, attributeLocation ?? typeLocation, typeName));
        }

        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.TypeParameters.Length != 0)
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.GenericEntity, typeLocation, typeName));
                break;
            }
        }

        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (!IsPartial(current, cancellationToken))
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.NotPartial, typeLocation, typeName));
                break;
            }
        }

        var key = FindPrimaryKey(type, context.SemanticModel.Compilation, typeLocation, typeName, diagnostics);
        var indexes = key is null ? [] : FindIndexes(type, key.Value.Member, mapName ?? "",
            context.SemanticModel.Compilation, typeName, typeLocation, diagnostics);
        // An entity of a multi-map is identified by its key and its bytes, which an index can't point to.
        if (key is { Multi: true } && indexes.Count != 0)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.MultiIndexes, typeLocation, typeName));
        }

        var compressed = attribute.NamedArguments.Any(argument => argument is { Key: "Compressed", Value.Value: true });
        if (key is { Multi: true } && compressed)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.MultiCompressed, typeLocation, typeName));
        }

        if (key is null || HasErrors(diagnostics))
        {
            return new EntityResult(null, new EquatableArray<DiagnosticInfo>(diagnostics.ToArray()));
        }

        var containingTypes = new List<TypeDeclaration>();
        for (var current = type.ContainingType; current is not null; current = current.ContainingType)
        {
            containingTypes.Insert(0, Declaration(current));
        }

        var entity = new EntityModel(
            type.ContainingNamespace.IsGlobalNamespace ? null : type.ContainingNamespace.ToDisplayString(),
            new EquatableArray<TypeDeclaration>(containingTypes.ToArray()),
            Declaration(type),
            type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            mapName!,
            Escape(key.Value.Member.Name),
            key.Value.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            key.Value.Type.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32
                or SpecialType.System_Int64 or SpecialType.System_UInt64,
            key.Value.StoreInValue ? null : KeyDecoder(key.Value.Type),
            new EquatableArray<IndexModel>(indexes.ToArray()),
            HidesIndexes(type, context.SemanticModel.Compilation),
            TableAccessibility(type),
            ExtensionsClass(type),
            key.Value.AutoIncrement,
            key.Value.Multi,
            IsCustomKeyType(key.Value.Type),
            compressed);

        // Warnings only.
        return new EntityResult(entity, new EquatableArray<DiagnosticInfo>(diagnostics.ToArray()));
    }

    /// <summary>Finds the single primary key, declared in the type or its base types, and checks it.</summary>
    private static (ISymbol Member, ITypeSymbol Type, bool StoreInValue, bool AutoIncrement, bool Multi)? FindPrimaryKey(INamedTypeSymbol type,
        Compilation compilation, Location typeLocation, string typeName, List<DiagnosticInfo> diagnostics)
    {
        var keys = MarkedMembers(type, PrimaryKeyAttribute);

        if (keys.Count == 0)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.NoPrimaryKey, typeLocation, typeName));
            return null;
        }

        if (keys.Count > 1)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.MultiplePrimaryKeys, typeLocation, typeName,
                string.Join(", ", keys.Select(key => key.Member.Name))));
            return null;
        }

        var (keyMember, keyAttribute) = keys[0];
        // False by default: the key is stored only as the map key.
        var storeInValue = keyAttribute.NamedArguments.Any(argument =>
            argument is { Key: "StoreInValue", Value.Value: true });
        var autoIncrement = keyAttribute.NamedArguments.Any(argument =>
            argument is { Key: "AutoIncrement", Value.Value: true });
        var multi = keyAttribute.NamedArguments.Any(argument => argument is { Key: "Unique", Value.Value: false });
        var keyName = $"{keyMember.ContainingType.Name}.{keyMember.Name}";
        var location = keyMember.Locations.FirstOrDefault(location => location.IsInSource) ?? typeLocation;
        var hadErrors = HasErrors(diagnostics);
        if (multi && autoIncrement)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.MultiAutoIncrement, location, typeName));
        }

        var (keyType, readable, writable) = keyMember switch
        {
            IPropertySymbol property => (property.Type,
                !property.IsStatic && !property.IsIndexer && property.GetMethod is { } getter
                    && compilation.IsSymbolAccessibleWithin(getter, type),
                !property.IsStatic && !property.IsIndexer && property.SetMethod is { IsInitOnly: false } setter
                    && compilation.IsSymbolAccessibleWithin(setter, type)),
            IFieldSymbol field => (field.Type,
                !field.IsStatic && compilation.IsSymbolAccessibleWithin(field, type),
                !field.IsStatic && !field.IsReadOnly && !field.IsConst && compilation.IsSymbolAccessibleWithin(field, type)),
            _ => (null!, false, false),
        };

        if (!readable)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.UnreadablePrimaryKey, location, keyName, typeName));
        }

        var ignored = HasAttribute(keyMember, IgnoreMemberAttribute);
        if (storeInValue && ignored)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.IgnoredPrimaryKey, location, keyName));
        }

        // MessagePack serializes public members and the ones with a key; [IgnoreMember] leaves them out.
        var serialized = !ignored && (keyMember.DeclaredAccessibility == Accessibility.Public
            || HasAttribute(keyMember, KeyAttribute) || HasAttribute(keyMember, DataMemberAttribute));
        // Only for a writable key: [IgnoreMember] can't help one which NMDBX009 reports.
        if (!storeInValue && serialized && writable)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.SerializedPrimaryKey, location, keyName));
        }

        // Set from the map key when the entity is read.
        if (!storeInValue && !writable)
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.UnwritablePrimaryKey, location, keyName, typeName));
        }

        if (!IsSupportedKeyType(keyType))
        {
            diagnostics.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedKeyType, location, keyName,
                keyType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)));
        }

        if (autoIncrement)
        {
            if (keyType.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_UInt32
                or SpecialType.System_Int64 or SpecialType.System_UInt64))
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.AutoIncrementKeyType, location, keyName,
                    keyType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)));
            }

            // A key which isn't writable is reported for StoreInValue = false already.
            if (storeInValue && !writable)
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.UnwritableAutoIncrementKey, location, keyName, typeName));
            }

            // The caller's copy of a struct wouldn't get the assigned key.
            if (type.TypeKind == TypeKind.Struct)
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.AutoIncrementStruct, location, typeName));
            }
        }

        return !hadErrors && !HasErrors(diagnostics) ? (keyMember, keyType, storeInValue, autoIncrement, multi) : null;
    }

    /// <summary>
    /// The properties and the fields with the attribute, declared in the type or its base types. An override has the
    /// attribute of the property it overrides, unless it has its own.
    /// </summary>
    private static List<(ISymbol Member, AttributeData Attribute)> MarkedMembers(INamedTypeSymbol type, string attributeName)
    {
        var marked = new List<(ISymbol Member, AttributeData Attribute)>();
        var overridden = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                // The backing field of an auto-property, or a property overridden by one already seen.
                if (member is IFieldSymbol { AssociatedSymbol: not null } || overridden.Contains(member))
                {
                    continue;
                }

                if (member is IPropertySymbol property)
                {
                    AttributeData? attribute = null;
                    for (var declared = property; declared is not null; declared = declared.OverriddenProperty)
                    {
                        attribute ??= GetAttribute(declared, attributeName);
                        if (declared.OverriddenProperty is { } baseProperty)
                        {
                            overridden.Add(baseProperty);
                        }
                    }

                    if (attribute is not null)
                    {
                        marked.Add((property, attribute));
                    }
                }
                else if (member is IFieldSymbol field && GetAttribute(field, attributeName) is { } attribute)
                {
                    marked.Add((field, attribute));
                }
            }
        }

        return marked;
    }

    /// <summary>The indexes of the entity, checked.</summary>
    private static List<IndexModel> FindIndexes(INamedTypeSymbol type, ISymbol primaryKey, string mapName,
        Compilation compilation, string typeName, Location typeLocation, List<DiagnosticInfo> diagnostics)
    {
        var indexes = new List<IndexModel>();
        var mapNames = new HashSet<string> { mapName };
        var names = new HashSet<string>();
        var tableMembers = new HashSet<string>();

        foreach (var (member, attribute) in MarkedMembers(type, IndexAttribute))
        {
            var memberName = $"{member.ContainingType.Name}.{member.Name}";
            var location = member.Locations.FirstOrDefault(location => location.IsInSource) ?? typeLocation;
            var (valueType, readable) = member switch
            {
                IPropertySymbol property => (property.Type,
                    !property.IsStatic && !property.IsIndexer && property.GetMethod is { } getter
                        && compilation.IsSymbolAccessibleWithin(getter, type)),
                IFieldSymbol field => (field.Type, !field.IsStatic && compilation.IsSymbolAccessibleWithin(field, type)),
                _ => (null!, false),
            };

            var valid = true;
            if (SymbolEqualityComparer.Default.Equals(member, primaryKey))
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.IndexOnPrimaryKey, location, memberName));
                valid = false;
            }

            if (!readable)
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.UnreadableIndex, location, memberName, typeName));
                valid = false;
            }

            // A nullable value isn't indexed when null, and a collection is indexed by each of its elements.
            var indexedType = valueType;
            var collection = false;
            if (!IsSupportedKeyType(Underlying(valueType)) && ElementType(valueType) is { } element
                && IsSupportedKeyType(Underlying(element)))
            {
                (indexedType, collection) = (element, true);
            }

            var underlying = Underlying(indexedType);
            if (!IsSupportedKeyType(underlying))
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.UnsupportedIndexType, location, memberName,
                    valueType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)));
                valid = false;
            }

            var explicitName = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
            var indexMapName = explicitName ?? $"{mapName}.{member.Name}";
            if (indexMapName.Length == 0 || !mapNames.Add(indexMapName))
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.InvalidIndexMapName, location, memberName, indexMapName));
                valid = false;
            }

            var tableMember = TableMember(member.Name);
            if (!names.Add(member.Name) | !tableMembers.Add(tableMember))
            {
                diagnostics.Add(DiagnosticInfo.Create(Diagnostics.DuplicateIndexName, location, tableMember, typeName));
                valid = false;
            }

            if (valid)
            {
                indexes.Add(new IndexModel(
                    member.Name,
                    Escape(member.Name),
                    indexMapName,
                    attribute.NamedArguments.Any(argument => argument is { Key: "Unique", Value.Value: true }),
                    underlying.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32
                        or SpecialType.System_Int64 or SpecialType.System_UInt64,
                    indexedType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(
                        SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier)),
                    member.DeclaredAccessibility == Accessibility.Public ? "public" : "internal",
                    tableMember,
                    collection,
                    valueType.IsReferenceType
                        || valueType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T));
            }
        }

        return indexes;
    }

    /// <summary>
    /// Whether the generated class of the definitions hides the one of a base entity with indexes: accessible in
    /// metadata, or in source, where the compilation the generator sees doesn't have it yet.
    /// </summary>
    private static bool HidesIndexes(INamedTypeSymbol type, Compilation compilation)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.GetMembers(IndexesClass).Any(member => compilation.IsSymbolAccessibleWithin(member, type))
                || (current.Locations.Any(location => location.IsInSource)
                    && HasAttribute(current, EntityAttribute) && MarkedMembers(current, IndexAttribute).Count != 0))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The type without <see cref="System.Nullable{T}"/>.</summary>
    private static ITypeSymbol Underlying(ITypeSymbol type)
        => type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;

    /// <summary>
    /// The type of the elements of a collection: an array, or a type which is or implements one
    /// <see cref="System.Collections.Generic.IEnumerable{T}"/>. Null for other types, and for a string.
    /// </summary>
    private static ITypeSymbol? ElementType(ITypeSymbol type)
    {
        type = Underlying(type);
        if (type.SpecialType == SpecialType.System_String)
        {
            return null;
        }

        if (type is IArrayTypeSymbol { Rank: 1 } array)
        {
            return array.ElementType;
        }

        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Collections_Generic_IEnumerable_T } enumerable)
        {
            return enumerable.TypeArguments[0];
        }

        var elements = type.AllInterfaces
            .Where(item => item.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T)
            .Select(item => item.TypeArguments[0])
            .ToList();
        return elements.Count == 1 ? elements[0] : null;
    }

    /// <summary>The name of the member of the table for the index of the member, e.g. ByEmail.</summary>
    private static string TableMember(string member) => "By" + char.ToUpperInvariant(member[0]) + member.Substring(1);

    /// <summary>
    /// The accessibility of the members which the table gets for the indexes: public for a public entity, internal for
    /// one which is accessible in its assembly, and null for one which is not, e.g. a private nested type.
    /// </summary>
    private static string? TableAccessibility(INamedTypeSymbol type)
    {
        var accessibility = "public";
        for (var current = type; current is not null; current = current.ContainingType)
        {
            switch (current.DeclaredAccessibility)
            {
                case Accessibility.Public:
                    break;
                case Accessibility.Internal or Accessibility.ProtectedOrInternal:
                    accessibility = "internal";
                    break;
                default:
                    return null;
            }
        }

        return accessibility;
    }

    /// <summary>The name of the class of the extension members, from the names of the type and its containing types.</summary>
    private static string ExtensionsClass(INamedTypeSymbol type)
    {
        var name = type.Name;
        for (var current = type.ContainingType; current is not null; current = current.ContainingType)
        {
            name = current.Name + "_" + name;
        }

        return name + "NmdbxIndexExtensions";
    }

    private static bool HasErrors(List<DiagnosticInfo> diagnostics)
        => diagnostics.Any(diagnostic => diagnostic.Descriptor.DefaultSeverity == DiagnosticSeverity.Error);

    /// <summary>The method of <c>EntityKeys</c> which decodes a key of a supported type.</summary>
    private static string KeyDecoder(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_Int32 => "DecodeInt32",
        SpecialType.System_UInt32 => "DecodeUInt32",
        SpecialType.System_Int64 => "DecodeInt64",
        SpecialType.System_UInt64 => "DecodeUInt64",
        SpecialType.System_String => "DecodeString",
        _ => type is IArrayTypeSymbol ? "DecodeBytes"
            : IsCustomKeyType(type) ? $"DecodeKey<{type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}>"
            : "DecodeGuid",
    };

    private static bool IsSupportedKeyType(ITypeSymbol type)
        => type.SpecialType is SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64
                or SpecialType.System_UInt64 or SpecialType.System_String
            || type is INamedTypeSymbol { Name: "Guid", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } }
            || type is IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte }
            || IsCustomKeyType(type);

    /// <summary>Whether the type encodes itself into keys: implements <c>nmdbx.Orm.INmdbxKey&lt;TSelf&gt;</c>.</summary>
    private static bool IsCustomKeyType(ITypeSymbol type)
        => type.AllInterfaces.Any(contract => contract is
            {
                Name: "INmdbxKey",
                TypeArguments.Length: 1,
                ContainingNamespace: { Name: "Orm", ContainingNamespace: { Name: "nmdbx", ContainingNamespace.IsGlobalNamespace: true } },
            }
            && SymbolEqualityComparer.Default.Equals(contract.TypeArguments[0], type));

    private static bool HasAttribute(ISymbol symbol, string fullName) => GetAttribute(symbol, fullName) is not null;

    private static AttributeData? GetAttribute(ISymbol symbol, string fullName)
        => symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == fullName);

    private static bool IsPartial(INamedTypeSymbol type, CancellationToken cancellationToken)
        => type.DeclaringSyntaxReferences.Any(reference =>
            reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static TypeDeclaration Declaration(INamedTypeSymbol type)
    {
        var keyword = type.TypeKind switch
        {
            TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
            TypeKind.Interface => "interface",
            _ => type.IsRecord ? "record" : "class",
        };

        return new TypeDeclaration(keyword, Escape(type.Name));
    }

    private static string Escape(string identifier)
        => SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None ? "@" + identifier : identifier;

    private static string HintName(EntityModel entity)
    {
        var name = new StringBuilder();
        foreach (var c in entity.FullName.Replace("global::", ""))
        {
            name.Append(char.IsLetterOrDigit(c) || c is '.' or '_' ? c : '_');
        }

        return name.Append(".NmdbxEntity.g.cs").ToString();
    }

    private static string Emit(EntityModel entity, bool extensionProperties)
    {
        using var text = new StringWriter();
        using var source = new IndentedTextWriter(text, "    ");

        // A blank line without the indentation, which IndentedTextWriter would write.
        void Line(string line)
        {
            if (line.Length == 0)
            {
                source.WriteLineNoTabs(string.Empty);
            }
            else
            {
                source.WriteLine(line);
            }
        }

        void Open(string line)
        {
            source.WriteLine(line);
            source.WriteLine("{");
            source.Indent++;
        }

        void Close()
        {
            source.Indent--;
            source.WriteLine("}");
        }

        source.WriteLine("// <auto-generated/>");
        source.WriteLine("// The nmdbx.Orm mapping of the entity, generated from its [NmdbxEntity] and [NmdbxPrimaryKey].");
        source.WriteLine("#nullable enable");
        Line("");

        if (entity.Namespace is not null)
        {
            Open($"namespace {entity.Namespace}");
        }

        foreach (var containing in entity.ContainingTypes)
        {
            Open($"partial {containing.Keyword} {containing.Name}");
        }

        var contract = $"{EntityInterface}<{entity.FullName}>";

        // The members both kinds of entities share, and the interface of the kind.
        var mapping = $"global::nmdbx.Orm.INmdbxEntityMapping<{entity.FullName}>";
        var kind = entity.Multi ? $"global::nmdbx.Orm.INmdbxMultiEntity<{entity.FullName}>" : contract;
        var keyMode = entity.OrdinalKeys ? "Ordinal" : "Usual";

        Open($"partial {entity.Type.Keyword} {entity.Type.Name} : {kind}");
        Line($"static string {mapping}.MapName => {SymbolDisplay.FormatLiteral(entity.MapName, quote: true)};");
        Line("");
        Line($"static global::nmdbx.KeyMode {mapping}.KeyMode => global::nmdbx.KeyMode.{keyMode};");
        Line("");
        Line($"static global::System.Type {mapping}.KeyType => typeof({entity.KeyType});");
        Line("");
        Line($"static global::System.ReadOnlySpan<byte> {mapping}.EncodeKey({entity.FullName} entity, global::System.Span<byte> buffer)");
        Line($"    => global::nmdbx.Orm.EntityKeys.Encode(entity.{entity.KeyMember}, buffer);");

        if (entity.CustomKey)
        {
            // A key the caller passed, of the type the caller checked: encoded by its type, without boxing.
            Line("");
            Open($"static global::System.ReadOnlySpan<byte> {mapping}.EncodeKeyValue<TKey>(TKey key, global::System.Span<byte> buffer, out byte[]? rented)");
            Line("rented = null;");
            Line($"return global::nmdbx.Orm.EntityKeys.Encode(global::System.Runtime.CompilerServices.Unsafe.As<TKey, {entity.KeyType}>(ref key), buffer);");
            Close();
        }

        if (entity.KeyDecoder is not null)
        {
            // The key is not stored in the value, so the entity is read with it set from the map key.
            Line("");
            Line($"static void {mapping}.SetKey(ref {entity.FullName} entity, global::System.ReadOnlySpan<byte> key)");
            Line($"    => entity.{entity.KeyMember} = global::nmdbx.Orm.EntityKeys.{entity.KeyDecoder}(key);");

            // An entity read by its string key gets the caller's string, which saves decoding it. Only for strings:
            // the cast boxes a value type, whose decoding costs nothing, and a byte[] is decoded, as a copy, so the
            // entity doesn't share the caller's array.
            if (entity.KeyDecoder == "DecodeString")
            {
                Line("");
                Line($"static void {mapping}.SetKeyValue<TKey>(ref {entity.FullName} entity, TKey key, global::System.ReadOnlySpan<byte> encodedKey)");
                Line($"    => entity.{entity.KeyMember} = ({entity.KeyType})(object)key!;");
            }
        }

        if (entity.AutoIncrement)
        {
            // The key 0 is a new entity's, which gets the next number of the sequence.
            var key = $"entity.{entity.KeyMember}";
            Line("");
            Line($"static bool {contract}.AutoIncrement => true;");
            Line("");
            Line($"static bool {contract}.IsKeyUnassigned({entity.FullName} entity) => {key} == 0;");
            Line("");
            Line($"static ulong {contract}.GetSequenceKey({entity.FullName} entity) => {key} > 0 ? (ulong){key} : 0UL;");
            Line("");
            Line($"static void {contract}.SetSequenceKey(ref {entity.FullName} entity, ulong key) => {key} = checked(({entity.KeyType})key);");
        }

        if (entity.Compressed)
        {
            Line("");
            Line($"static bool {contract}.Compressed => true;");
        }

        if (entity.Indexes.Length != 0)
        {
            var info = $"global::nmdbx.Orm.EntityIndexInfo<{entity.FullName}>";
            Line("");
            Line("/// <summary>The definitions of the indexes, for the members of the table, e.g. ByEmail.</summary>");
            Line("[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]");
            Open($"internal static {(entity.HidesIndexes ? "new " : "")}class {IndexesClass}");
            var firstIndex = true;
            foreach (var index in entity.Indexes)
            {
                if (!firstIndex)
                {
                    Line("");
                }

                firstIndex = false;
                var indexKeyMode = index.OrdinalKeys ? "Ordinal" : "Usual";
                Line($"/// <summary>The index of <see cref=\"{entity.FullName}.{index.MemberAccess}\"/>.</summary>");
                var definition = $"global::nmdbx.Orm.EntityIndexInfo<{entity.FullName}, {index.ValueType}>";
                Line($"internal static {definition} {index.MemberAccess} {{ get; }} = "
                    + (index.Collection ? $"{definition}.ForCollection(" : "new("));
                Line($"    {SymbolDisplay.FormatLiteral(index.Member, quote: true)}, {SymbolDisplay.FormatLiteral(index.MapName, quote: true)}, "
                    + $"{(index.Unique ? "true" : "false")}, global::nmdbx.KeyMode.{indexKeyMode},");
                Line($"    static entity => entity.{index.MemberAccess},");
                Line($"    static ({index.ValueType} value, global::System.Span<byte> buffer, out global::System.ReadOnlySpan<byte> key)");
                if (!index.Collection)
                {
                    Line("        => global::nmdbx.Orm.EntityKeys.TryEncode(value, buffer, out key));");
                    continue;
                }

                // Enumerates the collection by its own type, e.g. with the struct enumerator of a List<T>.
                Line("        => global::nmdbx.Orm.EntityKeys.TryEncode(value, buffer, out key),");
                Line($"    static ({entity.FullName} entity, ref global::nmdbx.Orm.EntityIndexWriter<{index.ValueType}> writer) =>");
                Line("    {");
                var elements = $"entity.{index.MemberAccess}";
                var loopIndent = "        ";
                if (index.CanBeNull)
                {
                    Line($"        if ({elements} is {{ }} elements)");
                    Line("        {");
                    (elements, loopIndent) = ("elements", "            ");
                }

                Line($"{loopIndent}foreach (var element in {elements})");
                Line($"{loopIndent}{{");
                Line($"{loopIndent}    writer.Add(element);");
                Line($"{loopIndent}}}");
                if (index.CanBeNull)
                {
                    Line("        }");
                }

                Line("    });");
            }

            Close();
            Line("");
            Line($"private static readonly {info}[] __NmdbxIndexList =");
            Line("{");
            foreach (var index in entity.Indexes)
            {
                Line($"    {IndexesClass}.{index.MemberAccess},");
            }

            Line("};");
            Line("");
            Line($"static global::System.Collections.Generic.IReadOnlyList<{info}> {contract}.Indexes => __NmdbxIndexList;");
        }

        Close();

        foreach (var _ in entity.ContainingTypes)
        {
            Close();
        }

        if (entity.Indexes.Length != 0 && entity.TableAccessibility is { } tableAccessibility)
        {
            // The indexes as members of the table, e.g. txn.Table<Person>().ByEmail.
            var table = $"global::nmdbx.Orm.EntityTable<{entity.FullName}>";
            Line("");
            Line($"/// <summary>The indexes of <see cref=\"{entity.FullName}\"/> as members of its table.</summary>");
            Open($"{tableAccessibility} static class {entity.ExtensionsClass}");
            if (extensionProperties)
            {
                Open($"extension({table} table)");
            }

            var firstIndex = true;
            foreach (var index in entity.Indexes)
            {
                if (!firstIndex)
                {
                    Line("");
                }

                firstIndex = false;
                var accessibility = tableAccessibility == "public" && index.Accessibility == "public" ? "public" : "internal";
                var type = $"global::nmdbx.Orm.EntityIndex<{entity.FullName}, {index.ValueType}>";
                var definition = $"{entity.FullName}.{IndexesClass}.{index.MemberAccess}";
                Line($"/// <summary>The index of <see cref=\"{entity.FullName}.{index.MemberAccess}\"/>.</summary>");
                Line(extensionProperties
                    ? $"{accessibility} {type} {index.TableMember} => table.Index({definition});"
                    : $"{accessibility} static {type} {index.TableMember}(this {table} table) => table.Index({definition});");
            }

            if (extensionProperties)
            {
                Close();
            }

            Close();
        }

        if (entity.Namespace is not null)
        {
            Close();
        }

        source.Flush();
        return text.ToString();
    }
}
