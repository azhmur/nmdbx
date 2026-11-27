using static libmdbx.Examples.Example;

namespace libmdbx.Examples;

/// <summary>
/// Robust handling of geometry errors, which are platform specific:
/// <list type="bullet">
/// <item>tmpfs is limited by memory, so growing a file with a large upper bound may fail with ENOSPC or EDQUOT;</item>
/// <item>old versions of WSL1 may fail with MDBX_ENOLCK, so the database should be stored on ext4 inside WSL;</item>
/// <item>32-bit Windows builds need the LARGEADDRESSAWARE flag for databases larger than 2 GB.</item>
/// </list>
/// Port of examples/c++/35-platform-notes.c++ from libmdbx.
/// </summary>
internal static class PlatformNotes
{
    public static void Run()
    {
        using var env = Open(NewPath("35-platform-notes"));

        // Requests an absurd upper bound, and handles the result carefully.
        var upper = nint.Size == 8 ? unchecked((nint)8_000_000_000_000) : nint.MaxValue;

        try
        {
            env.SetGeometry(sizeUpper: upper);
            Console.WriteLine("geometry probe: accepted");
        }
        catch (MdbxException ex)
        {
            Console.WriteLine($"geometry probe: rejected ({ex.Message})");
        }

        Console.WriteLine("ok: platform error handling shown");
    }
}
