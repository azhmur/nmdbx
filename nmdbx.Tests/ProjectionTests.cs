using MessagePack;
using nmdbx.Orm;

namespace nmdbx.Tests;

// A compressed entity with a large member between small ones, and projections of some of its members.

[NmdbxEntity("dossiers", Compressed = true)]
[MessagePackObject]
public partial class Dossier
{
    [IgnoreMember, NmdbxPrimaryKey(AutoIncrement = true)]
    public long Id { get; set; }

    [Key(0), NmdbxIndex(Unique = true)]
    public string Slug { get; set; } = "";

    [Key(1)]
    public byte[] Body { get; set; } = [];

    [Key(2)]
    public long Score { get; set; }

    [Key(3)]
    public string[] Tags { get; set; } = [];
}

[MessagePackObject]
public struct DossierScore
{
    [Key(2)]
    public long Score { get; set; }
}

[MessagePackObject]
public sealed class DossierSlug
{
    [Key(0)]
    public string Slug { get; set; } = "";
}

public class ProjectionTests
{
    [Test]
    public async Task TryGetAs_ReadsSomeMembers_AndSkipsTheOthers()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var articles = txn.Table<Dossier>();
            for (var i = 1; i <= 100; i++)
            {
                articles.Insert(new Dossier { Slug = $"dossier-{i}", Body = new byte[2000 + i], Score = i * 7, Tags = ["a", "b"] });
            }

            txn.Commit();
        }

        using (var txn = db.Read())
        {
            var bySlug = txn.Table<Dossier>().BySlug;

            // A member after the large one, and the members before and after it skipped.
            await Assert.That(bySlug.TryGetAs<DossierScore>("dossier-42", out var score)).IsTrue();
            await Assert.That(score.Score).IsEqualTo(42L * 7);

            // The first member only.
            await Assert.That(bySlug.TryGetAs<DossierSlug>("dossier-9", out var slug)).IsTrue();
            await Assert.That(slug!.Slug).IsEqualTo("dossier-9");

            await Assert.That(bySlug.TryGetAs<DossierScore>("missing", out _)).IsFalse();

            // The whole entity reads as before.
            await Assert.That(bySlug.Get("dossier-42").Body.Length).IsEqualTo(2042);
        }
    }

    [Test]
    public async Task TryGetAs_ByPrimaryKey_ReadsSomeMembers()
    {
        using var db = new TestDatabase();
        using (var txn = db.Write())
        {
            var dossiers = txn.Table<Dossier>();
            for (var i = 1; i <= 10; i++)
            {
                dossiers.Insert(new Dossier { Slug = $"dossier-{i}", Body = new byte[2000 + i], Score = i * 7 });
            }

            txn.Commit();
        }

        using (var txn = db.Read())
        {
            var dossiers = txn.Table<Dossier>();
            await Assert.That(dossiers.TryGetAs<long, DossierScore>(4L, out var score)).IsTrue();
            await Assert.That(score.Score).IsEqualTo(28L);
            await Assert.That(dossiers.TryGetAs<long, DossierScore>(11L, out _)).IsFalse();
            await Assert.That(() => dossiers.TryGetAs<int, DossierScore>(4, out _)).Throws<ArgumentException>();
        }
    }
}
