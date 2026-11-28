using System.Text;
using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// An inverted index "word - list of document IDs" over a DUPSORT table.
/// Port of examples/c++/08-inverted-index.c++ from libmdbx.
/// </summary>
internal static class InvertedIndex
{
    public static void Run()
    {
        using var env = EnvOpen(NewPath("08-inverted-index"));

        using (var txn = env.StartWrite())
        {
            var docs = txn.CreateMap("docs", KeyMode.Usual, ValueMode.Single);

            // The index: the key is a word, the values are document IDs.
            var index = txn.CreateMap("words", KeyMode.Usual, ValueMode.Multi);

            (string Id, string Text)[] entries =
                [("doc0", "the quick brown fox"), ("doc1", "quick red fox"), ("doc2", "lazy brown dog")];

            foreach (var (id, text) in entries)
            {
                txn.Insert(docs, id, Bytes(text));

                foreach (var word in text.Split(' '))
                {
                    // Adds the ID to the word.
                    txn.Upsert(index, word, Bytes(id));
                }
            }

            txn.Commit();
        }

        using var rtxn = env.StartRead();
        var words = rtxn.OpenMap("words", KeyMode.Usual, ValueMode.Multi);
        using var cursor = rtxn.OpenCursor(words);

        // Prints the list of documents of each word.
        foreach (var word in (string[])["fox", "brown", "lazy"])
        {
            var ids = new StringBuilder();

            for (var found = cursor.ToKeyExact(word, out _, out var id);
                 found;
                 found = cursor.ToCurrentNextMulti(out _, out id))
            {
                ids.Append(id.AsString()).Append(' ');
            }

            Console.WriteLine($"word[{word}] -> {ids}");
        }

        Console.WriteLine("ok: inverted index built and queried");
    }
}
