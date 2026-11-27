namespace libmdbx.Examples;

/// <summary>
/// Port of examples/c++/15-fork-resurrect.c++ from libmdbx, which continues to use an environment in a child
/// process after fork(). This can't be ported: the .NET runtime doesn't support fork() without exec().
/// See the example 26 for the access from two processes.
/// </summary>
internal static class ForkResurrect
{
    public static void Run() => Console.WriteLine("skipped: fork() is not available in .NET");
}
