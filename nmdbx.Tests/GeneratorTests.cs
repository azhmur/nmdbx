using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using nmdbx.Orm.Generator;

namespace nmdbx.Tests;

/// <summary>Runs the source generator of nmdbx.Orm on sources, and checks its diagnostics and its output.</summary>
public class GeneratorTests
{
    private const string Usings = """
        using MessagePack;
        using nmdbx;
        using nmdbx.Orm;

        """;

    [Test]
    public async Task ValidEntities_CompileWithoutDiagnostics()
    {
        var result = Run("""
            namespace App
            {
                [NmdbxEntity("users")]
                [MessagePackObject]
                public partial class User
                {
                    [IgnoreMember, NmdbxPrimaryKey] public long Id { get; set; }
                }

                [NmdbxEntity("names")]
                [MessagePackObject]
                public partial record Named([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] string Name);

                public static partial class Outer
                {
                    [NmdbxEntity("points")]
                    [MessagePackObject]
                    internal partial record struct Point([property: Key(0), NmdbxPrimaryKey(StoreInValue = true)] System.Guid @class);
                }

                public static class Usage
                {
                    public static void Use(Txn txn)
                    {
                        txn.Table<User>().Get(1L);
                        txn.Table<Named>().Get("a");
                        txn.Table<Outer.Point>().Get(System.Guid.Empty);
                    }
                }
            }

            [NmdbxEntity("global \"quoted\"")]
            [MessagePackObject]
            public partial class InGlobalNamespace
            {
                [NmdbxPrimaryKey] private byte[] key = [];
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.GeneratedSources.Length).IsEqualTo(4);
        await Assert.That(string.Concat(result.GeneratedSources)).Contains("\"global \\\"quoted\\\"\"");
    }

    [Test]
    public async Task NotPartial_ReportsNmdbx001()
    {
        var result = Run("""
            public static class Outer
            {
                [NmdbxEntity("a")]
                [MessagePackObject]
                public partial class A { [IgnoreMember, NmdbxPrimaryKey] public int Id; }
            }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX001"]);
        await Assert.That(result.GeneratedSources).IsEmpty();
    }

    [Test]
    public async Task NoPrimaryKey_ReportsNmdbx002()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [Key(0)] public int Id; }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX002"]);
    }

    [Test]
    public async Task TwoPrimaryKeys_ReportsNmdbx003()
    {
        var result = Run("""
            [MessagePackObject]
            public class Base { [Key(0), NmdbxPrimaryKey] public int A { get; set; } }

            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A : Base { [Key(1), NmdbxPrimaryKey] public int B { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX003"]);
        await Assert.That(result.Messages[0]).Contains("B, A");
    }

    [Test]
    public async Task OverriddenPrimaryKey_IsOneKey()
    {
        var result = Run("""
            public abstract class Base { [NmdbxPrimaryKey(StoreInValue = true)] public abstract int Id { get; } }

            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A : Base { [Key(0)] public override int Id => 1; }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
    }

    [Test]
    [Arguments("double")]
    [Arguments("int?")]
    [Arguments("System.DateTime")]
    [Arguments("short")]
    public async Task UnsupportedKeyType_ReportsNmdbx004(string type)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey] public {{type}} Id { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX004"]);
    }

    [Test]
    public async Task IgnoredPrimaryKey_ReportsNmdbx005()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey(StoreInValue = true)] public int Id { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX005"]);
    }

    [Test]
    [Arguments("public static int Id { get; set; }")]
    [Arguments("public int Id { set { } }")]
    public async Task UnreadablePrimaryKey_ReportsNmdbx006(string member)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [Key(0), NmdbxPrimaryKey(StoreInValue = true)] {{member}} }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX006"]);
    }

    [Test]
    public async Task PrivatePrimaryKeyOfBaseClass_ReportsNmdbx006()
    {
        var result = Run("""
            [MessagePackObject]
            public class Base { [Key(0), NmdbxPrimaryKey(StoreInValue = true)] private int id; }

            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A : Base { }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX006"]);
    }

    [Test]
    public async Task IgnoredPrimaryKey_SuggestsDefault()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey(StoreInValue = true)] public int Id { get; set; } }
            """);

        await Assert.That(result.Messages[0]).Contains("remove StoreInValue = true");
    }

    [Test]
    public async Task KeyNotStoredInValue_GeneratesSetKey()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey(StoreInValue = false)] public long Id { get; private set; } }

            [NmdbxEntity("c")]
            [MessagePackObject]
            public partial class C { [IgnoreMember, NmdbxPrimaryKey] public string Id { get; set; } = ""; }

            [NmdbxEntity("b")]
            [MessagePackObject]
            public partial class B { [Key(0), NmdbxPrimaryKey(StoreInValue = true)] public long Id { get; set; } }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::A>")))
            .Contains("entity.Id = global::nmdbx.Orm.EntityKeys.DecodeInt64(key);");
        // An entity read by its string key gets the caller's string, without decoding it. Other keys are decoded,
        // which allocates nothing.
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::C>")))
            .Contains("SetKeyValue<TKey>(ref global::C entity, TKey key, global::System.ReadOnlySpan<byte> encodedKey)");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::C>")))
            .Contains("=> entity.Id = (string)(object)key!;");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::A>")))
            .DoesNotContain("SetKeyValue");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::B>")))
            .DoesNotContain("SetKey");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::C>")))
            .Contains("entity.Id = global::nmdbx.Orm.EntityKeys.DecodeString(key);");
    }

    [Test]
    [Arguments("public int Id { get; init; }")]
    [Arguments("public int Id { get; }")]
    [Arguments("public int Id => 1;")]
    [Arguments("public readonly int Id;")]
    public async Task UnwritableKey_ReportsNmdbx009(string member)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey] {{member}} }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX009"]);
        await Assert.That(result.Messages[0]).Contains("StoreInValue = true");
        await Assert.That(result.GeneratedSources).IsEmpty();
    }

    [Test]
    public async Task PositionalRecord_ReportsNmdbx009()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial record A([property: Key(0), NmdbxPrimaryKey] int Id);
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX009"]);
    }

    [Test]
    public async Task SerializedKey_WarnsNmdbx010AndStillGenerates()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [Key(0), NmdbxPrimaryKey] public int Id { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX010"]);
        await Assert.That(result.GeneratorDiagnostics[0].Severity).IsEqualTo(DiagnosticSeverity.Warning);
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.GeneratedSources.Single()).Contains("SetKey");
    }

    [Test]
    [Arguments("[NmdbxPrimaryKey] private int id;")]
    [Arguments("[NmdbxPrimaryKey] internal int Id { get; set; }")]
    [Arguments("[IgnoreMember, NmdbxPrimaryKey] public int Id;")]
    public async Task KeyNotSerialized_NoWarning(string member)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { {{member}} }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
    }

    [Test]
    public async Task ValidIndexes_CompileWithoutDiagnostics()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject(AllowPrivate = true)]
            public partial struct A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id;
                [Key(0), NmdbxIndex(Unique = true)] public string? Name;
                [Key(1), NmdbxIndex("a.by_owner")] public System.Guid? Owner { get; set; }
                [Key(2), NmdbxIndex] public long? Score { get; set; }
                [Key(3), NmdbxIndex] public byte[]? Hash;
                [Key(4), NmdbxIndex] private ulong @checked;
                [Key(5), NmdbxIndex] public uint Rank;
            }

            public static class Usage
            {
                public static void Use(Txn txn)
                {
                    var table = txn.Table<A>();
                    table.Index(a => a.Name).Get("x");
                    table.Index(a => a.Score).Range(1, null);
                    table.Index<ulong>("checked").Find(1);

                    // The generated members of the table, typed by the members.
                    string? name = table.ByName.Get(null).Name;
                    table.ByOwner.Find(System.Guid.Empty);
                    table.ByScore.Range(null, 5);
                    table.ByChecked.Find(1UL);
                    table.ByRank.Get(1U);
                }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        var source = result.GeneratedSources.Single();
        // The definitions are internal, for the generated members of the table.
        await Assert.That(source).Contains("internal static class __NmdbxIndexes");
        await Assert.That(source).Contains(
            "internal static global::nmdbx.Orm.EntityIndexInfo<global::A, global::System.Guid?> Owner { get; } = new(");
        await Assert.That(source).Contains("\"Owner\", \"a.by_owner\", false, global::nmdbx.KeyMode.Usual,");
        await Assert.That(source).Contains("internal static global::nmdbx.Orm.EntityIndexInfo<global::A, string?> Name");
        await Assert.That(source).Contains("\"Name\", \"a.Name\", true, global::nmdbx.KeyMode.Usual,");
        await Assert.That(source).Contains("internal static global::nmdbx.Orm.EntityIndexInfo<global::A, ulong> @checked");
        await Assert.That(source).Contains("\"checked\", \"a.checked\", false, global::nmdbx.KeyMode.Ordinal,");
        await Assert.That(source).Contains("static entity => entity.@checked,");
    }

    [Test]
    public async Task DerivedEntityOfAnEntityWithIndexes_HidesItsIndexesClass()
    {
        var result = Run("""
            [NmdbxEntity("base")]
            [MessagePackObject]
            public partial class Base
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0), NmdbxIndex] public string Name { get; set; } = "";
            }

            [NmdbxEntity("derived")]
            [MessagePackObject]
            public partial class Derived : Base
            {
                [Key(1), NmdbxIndex] public long Score { get; set; }
            }

            public static class Usage
            {
                public static void Use(Txn txn)
                {
                    txn.Table<Base>().ByName.Find("a");
                    txn.Table<Derived>().ByName.Find("a");
                    txn.Table<Derived>().ByScore.Find(1L);
                }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.CompilationWarnings).IsEmpty();
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::Derived>")))
            .Contains("internal static new class __NmdbxIndexes");
    }

    [Test]
    public async Task MemberNamedIndexes_IsFine()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0), NmdbxIndex] public int Code { get; set; }
                [Key(1)] public int Indexes { get; set; }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
    }

    [Test]
    public async Task TableMembers_AreExtensionProperties()
    {
        var result = Run("""
            namespace App
            {
                [NmdbxEntity("a")]
                [MessagePackObject(AllowPrivate = true)]
                public partial class A
                {
                    [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                    [Key(0), NmdbxIndex(Unique = true)] public string? Name { get; set; }
                    [Key(1), NmdbxIndex] private long @checked;
                }

                internal static class Usage
                {
                    public static void Use(Txn txn)
                    {
                        var table = txn.Table<A>();
                        A? a = table.ByName.Get("x");
                        table.ByChecked.Find(1L);
                    }
                }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        var source = result.GeneratedSources.Single();
        await Assert.That(source).Contains("public static class ANmdbxIndexExtensions");
        await Assert.That(source).Contains("extension(global::nmdbx.Orm.EntityTable<global::App.A> table)");
        await Assert.That(source).Contains(
            "public global::nmdbx.Orm.EntityIndex<global::App.A, string?> ByName => table.Index(global::App.A.__NmdbxIndexes.Name);");
        // A private member gets an internal member of the table.
        await Assert.That(source).Contains(
            "internal global::nmdbx.Orm.EntityIndex<global::App.A, long> ByChecked => table.Index(global::App.A.__NmdbxIndexes.@checked);");
    }

    [Test]
    public async Task TableMembers_BeforeCSharp14_AreExtensionMethods()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0), NmdbxIndex] public string Name { get; set; } = "";
            }

            public static class Usage
            {
                public static void Use(Txn txn) => txn.Table<A>().ByName().Find("x");
            }
            """, LanguageVersion.CSharp12);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.GeneratedSources.Single()).Contains(
            "public static global::nmdbx.Orm.EntityIndex<global::A, string> ByName(this global::nmdbx.Orm.EntityTable<global::A> table)");
    }

    [Test]
    public async Task TableMembers_FollowTheAccessibilityOfTheEntity()
    {
        var result = Run("""
            internal static partial class Outer
            {
                [NmdbxEntity("a")]
                [MessagePackObject]
                public partial class A
                {
                    [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                    [Key(0), NmdbxIndex] public string Name { get; set; } = "";
                }

                // Not accessible outside Outer: no members of the table.
                [NmdbxEntity("b")]
                [MessagePackObject]
                private partial class B
                {
                    [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                    [Key(0), NmdbxIndex] public string Name { get; set; } = "";

                    public static void Use(Txn txn) => txn.Table<B>().Index(b => b.Name).Find("x");
                }

                public static void Use(Txn txn) => txn.Table<A>().ByName.Find("x");
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::Outer.A>")))
            .Contains("internal static class Outer_ANmdbxIndexExtensions");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::Outer.B>")))
            .DoesNotContain("NmdbxIndexExtensions");
    }

    [Test]
    public async Task TableMembersWithTheSameName_ReportNmdbx015()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject(AllowPrivate = true)]
            public partial class A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0), NmdbxIndex] public int Code { get; set; }
                [Key(1), NmdbxIndex] private int code;
            }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX015"]);
        await Assert.That(result.Messages[0]).Contains("ByCode");
    }

    [Test]
    public async Task IndexedMembersWithTheSameName_ReportNmdbx015()
    {
        var result = Run("""
            [MessagePackObject]
            public class Base { [Key(0), NmdbxIndex("a.base_code")] public int Code { get; set; } }

            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A : Base
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(1), NmdbxIndex] public new long Code { get; set; }
            }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX015"]);
    }

    [Test]
    public async Task SetKeyValue_OnlyForStringKeysNotInTheValue()
    {
        var result = Run("""
            [NmdbxEntity("s")]
            [MessagePackObject]
            public partial class S { [IgnoreMember, NmdbxPrimaryKey] public string Id { get; set; } = ""; }

            [NmdbxEntity("i")]
            [MessagePackObject]
            public partial class I { [IgnoreMember, NmdbxPrimaryKey] public long Id { get; set; } }

            [NmdbxEntity("v")]
            [MessagePackObject]
            public partial class V { [Key(0), NmdbxPrimaryKey(StoreInValue = true)] public string Id { get; set; } = ""; }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        string Source(string name) => result.GeneratedSources.Single(source => source.Contains($"<global::{name}>"));
        await Assert.That(Source("S")).Contains("SetKeyValue<TKey>(ref global::S entity, TKey key");
        await Assert.That(Source("S")).Contains("entity.Id = (string)(object)key!;");
        await Assert.That(Source("I")).DoesNotContain("SetKeyValue");
        await Assert.That(Source("V")).DoesNotContain("SetKeyValue");
    }

    [Test]
    public async Task CollectionIndexes_AreIndexedByTheirElements()
    {
        var result = Run("""
            using System.Collections.Generic;
            using System.Collections.Immutable;

            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0), NmdbxIndex] public List<string> Tags { get; set; } = [];
                [Key(1), NmdbxIndex(Unique = true)] public System.Guid[]? Aliases { get; set; }
                [Key(2), NmdbxIndex] public IReadOnlyList<long?> Scores { get; set; } = [];
                [Key(3), NmdbxIndex] public ImmutableArray<int> Codes { get; set; }
                [Key(4), NmdbxIndex] public HashSet<byte[]> Hashes { get; set; } = [];
                [Key(5), NmdbxIndex] public IEnumerable<uint>? Ranks { get; set; }
                [Key(6), NmdbxIndex] public byte[] Blob { get; set; } = [];
            }

            public static class Usage
            {
                public static void Use(Txn txn)
                {
                    var table = txn.Table<A>();
                    table.ByTags.Find("x");
                    table.ByAliases.Get(System.Guid.Empty);
                    table.ByScores.Range(1, null);
                    table.ByCodes.Find(1);
                    table.ByHashes.Find(new byte[] { 1 });
                    table.ByRanks.Find(1U);
                    table.ByBlob.Get(new byte[] { 1 });
                }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.CompilationWarnings.Where(warning => warning.Location.SourceTree?.FilePath.EndsWith(".g.cs") == true))
            .IsEmpty();
        var source = result.GeneratedSources.Single();
        await Assert.That(source).Contains("EntityIndexInfo<global::A, string> Tags { get; } = global::nmdbx.Orm.EntityIndexInfo<global::A, string>.ForCollection(");
        await Assert.That(source).Contains("EntityIndexInfo<global::A, long?>.ForCollection(");
        await Assert.That(source).Contains("EntityIndexInfo<global::A, int>.ForCollection(");
        await Assert.That(source).Contains("EntityIndexInfo<global::A, byte[]>.ForCollection(");
        await Assert.That(source).Contains("EntityIndexInfo<global::A, byte[]> Blob { get; } = new(");
        await Assert.That(source).Contains("public global::nmdbx.Orm.EntityIndex<global::A, string> ByTags => ");
        // The collections are enumerated by their own types, checked for null when they can be.
        await Assert.That(source).Contains("ref global::nmdbx.Orm.EntityIndexWriter<string> writer) =>");
        await Assert.That(source).Contains("if (entity.Tags is { } elements)");
        await Assert.That(source).Contains("foreach (var element in entity.Codes)");
        await Assert.That(source).Contains("if (entity.Ranks is { } elements)");

        // The elements are enumerated by the type of the member, with a null check unless it's a struct.
        await Assert.That(source).Contains("ref global::nmdbx.Orm.EntityIndexWriter<string> writer) =>");
        await Assert.That(source).Contains("if (entity.Tags is { } elements)");
        await Assert.That(source).Contains("if (entity.Aliases is { } elements)");
        await Assert.That(source).Contains("foreach (var element in entity.Codes)");
    }

    [Test]
    public async Task IndexInBaseClass_IsFound()
    {
        var result = Run("""
            [MessagePackObject]
            public class Base { [Key(0), NmdbxIndex] public string Name { get; set; } = ""; }

            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A : Base { [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; } }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.GeneratedSources.Single()).Contains("\"a.Name\"");
    }

    [Test]
    [Arguments("[NmdbxIndex] public static int Code { get; set; }")]
    [Arguments("[NmdbxIndex] public int Code { set { } }")]
    public async Task UnreadableIndex_ReportsNmdbx011(string member)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; } {{member}} }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX011"]);
        await Assert.That(result.GeneratedSources).IsEmpty();
    }

    [Test]
    [Arguments("double")]
    [Arguments("short?")]
    [Arguments("System.DateTime")]
    [Arguments("double[]")]
    [Arguments("System.Collections.Generic.List<byte>")]
    [Arguments("System.Collections.Generic.Dictionary<string, int>")]
    [Arguments("int[,]")]
    public async Task UnsupportedIndexType_ReportsNmdbx012(string type)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0), NmdbxIndex] public {{type}} Value { get; set; } = default!;
            }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX012"]);
    }

    [Test]
    public async Task IndexOnPrimaryKey_ReportsNmdbx013()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey, NmdbxIndex] public int Id { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX013"]);
    }

    [Test]
    [Arguments("[NmdbxIndex(\"a\")]", "")]
    [Arguments("[NmdbxIndex(\"\")]", "")]
    [Arguments("[NmdbxIndex(\"same\")]", "[NmdbxIndex(\"same\")]")]
    [Arguments("[NmdbxIndex(\"a.Second\")]", "[NmdbxIndex]")]
    public async Task InvalidIndexMapName_ReportsNmdbx014(string first, string second)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A
            {
                [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; }
                [Key(0)] {{first}} public int First { get; set; }
                [Key(1)] {{second}} public int Second { get; set; }
            }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX014"]);
    }

    [Test]
    public async Task AutoIncrement_GeneratesTheSequenceMembers()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)] public uint Id { get; private set; } }

            [NmdbxEntity("b")]
            [MessagePackObject]
            public partial class B { [IgnoreMember, NmdbxPrimaryKey] public long Id { get; set; } }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        var a = result.GeneratedSources.Single(source => source.Contains("<global::A>"));
        await Assert.That(a).Contains("AutoIncrement => true;");
        await Assert.That(a).Contains("IsKeyUnassigned(global::A entity) => entity.Id == 0;");
        await Assert.That(a).Contains("SetSequenceKey(ref global::A entity, ulong key) => entity.Id = checked((uint)key);");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::B>"))).DoesNotContain("AutoIncrement");
    }

    [Test]
    [Arguments("string")]
    [Arguments("System.Guid")]
    public async Task AutoIncrement_NotAnInteger_ReportsNmdbx016(string type)
    {
        var result = Run($$"""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)] public {{type}} Id { get; set; } = default!; }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX016"]);
    }

    [Test]
    public async Task AutoIncrement_Unwritable_ReportsNmdbx017()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial record A([property: Key(0), NmdbxPrimaryKey(AutoIncrement = true, StoreInValue = true)] int Id);
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX017"]);
    }

    [Test]
    public async Task AutoIncrement_Struct_ReportsNmdbx018()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial struct A { [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)] public int Id; }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX018"]);
    }

    [Test]
    public async Task MultiEntity_ImplementsTheMultiInterface()
    {
        var result = Run("""
            [NmdbxEntity("m")]
            [MessagePackObject]
            public partial class M { [IgnoreMember, NmdbxPrimaryKey(Unique = false)] public int Id { get; set; } }

            [NmdbxEntity("u")]
            [MessagePackObject]
            public partial class U { [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; } }

            public static class Usage
            {
                public static void Use(Txn txn)
                {
                    txn.MultiTable<M>().Find(1);
                    txn.Table<U>().Get(1);
                }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        var m = result.GeneratedSources.Single(source => source.Contains("<global::M>"));
        await Assert.That(m).Contains("partial class M : global::nmdbx.Orm.INmdbxMultiEntity<global::M>");
        await Assert.That(m).Contains("static string global::nmdbx.Orm.INmdbxEntityMapping<global::M>.MapName => \"m\";");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::U>")))
            .Contains("partial class U : global::nmdbx.Orm.INmdbxEntity<global::U>");
    }

    [Test]
    public async Task MultiAndUniqueTables_DontMix()
    {
        var result = Run("""
            [NmdbxEntity("m")]
            [MessagePackObject]
            public partial class M { [IgnoreMember, NmdbxPrimaryKey(Unique = false)] public int Id { get; set; } }

            [NmdbxEntity("u")]
            [MessagePackObject]
            public partial class U { [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; } }

            public static class Usage
            {
                public static void Use(Txn txn)
                {
                    txn.Table<M>();
                    txn.MultiTable<U>();
                }
            }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors.Select(error => error.Id)).IsEquivalentTo(["CS0311", "CS0311"]);
    }

    [Test]
    public async Task MultiEntity_AutoIncrement_ReportsNmdbx019()
    {
        var result = Run("""
            [NmdbxEntity("m")]
            [MessagePackObject]
            public partial class M { [IgnoreMember, NmdbxPrimaryKey(Unique = false, AutoIncrement = true)] public int Id { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX019"]);
    }

    [Test]
    public async Task MultiEntity_Indexes_ReportsNmdbx020()
    {
        var result = Run("""
            [NmdbxEntity("m")]
            [MessagePackObject]
            public partial class M
            {
                [IgnoreMember, NmdbxPrimaryKey(Unique = false)] public int Id { get; set; }
                [Key(0), NmdbxIndex] public string Name { get; set; } = "";
            }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX020"]);
    }

    [Test]
    public async Task Compressed_IsGenerated()
    {
        var result = Run("""
            [NmdbxEntity("c", Compressed = true)]
            [MessagePackObject]
            public partial class C { [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; } }

            [NmdbxEntity("p")]
            [MessagePackObject]
            public partial class P { [IgnoreMember, NmdbxPrimaryKey] public int Id { get; set; } }
            """);

        await Assert.That(result.GeneratorDiagnostics).IsEmpty();
        await Assert.That(result.CompilationErrors).IsEmpty();
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::C>"))).Contains("Compressed => true");
        await Assert.That(result.GeneratedSources.Single(source => source.Contains("<global::P>"))).DoesNotContain("Compressed");
    }

    [Test]
    public async Task MultiEntity_Compressed_ReportsNmdbx021()
    {
        var result = Run("""
            [NmdbxEntity("m", Compressed = true)]
            [MessagePackObject]
            public partial class M { [IgnoreMember, NmdbxPrimaryKey(Unique = false)] public int Id { get; set; } }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX021"]);
    }

    [Test]
    public async Task GenericEntity_ReportsNmdbx007()
    {
        var result = Run("""
            [NmdbxEntity("a")]
            [MessagePackObject]
            public partial class A<T> { [IgnoreMember, NmdbxPrimaryKey] public int Id; }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX007"]);
    }

    [Test]
    public async Task EmptyMapName_ReportsNmdbx008()
    {
        var result = Run("""
            [NmdbxEntity("")]
            [MessagePackObject]
            public partial class A { [IgnoreMember, NmdbxPrimaryKey] public int Id; }
            """);

        await Assert.That(result.Ids).IsEquivalentTo(["NMDBX008"]);
    }

    [Test]
    public async Task TableOfNonEntity_DoesNotCompile()
    {
        var result = Run("""
            [MessagePackObject]
            public class NotAnEntity { [Key(0)] public int Id; }

            public static class Usage
            {
                public static void Use(Txn txn) => txn.Table<NotAnEntity>();
            }
            """);

        await Assert.That(result.CompilationErrors.Select(error => error.Id)).IsEquivalentTo(["CS0311"]);
    }

    private static GeneratorResult Run(string source, LanguageVersion languageVersion = LanguageVersion.Latest)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(path => MetadataReference.CreateFromFile(path));

        var compilation = CSharpCompilation.Create(
            "Entities",
            [CSharpSyntaxTree.ParseText(Usings + source, parseOptions)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create([new EntityGenerator().AsSourceGenerator()], parseOptions: parseOptions)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

        return new GeneratorResult(
            diagnostics,
            output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray(),
            output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning).ToArray(),
            driver.GetRunResult().GeneratedTrees.Select(tree => tree.ToString()).ToArray());
    }

    private sealed record GeneratorResult(
        IReadOnlyList<Diagnostic> GeneratorDiagnostics,
        IReadOnlyList<Diagnostic> CompilationErrors,
        IReadOnlyList<Diagnostic> CompilationWarnings,
        string[] GeneratedSources)
    {
        public string[] Ids => this.GeneratorDiagnostics.Select(diagnostic => diagnostic.Id).ToArray();

        public string[] Messages => this.GeneratorDiagnostics.Select(diagnostic => diagnostic.GetMessage()).ToArray();
    }
}
