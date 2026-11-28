using System.Diagnostics;
using System.Text;

namespace libmdbx.Examples;

/// <summary>Common helpers of the examples.</summary>
internal static class Example
{
    /// <summary>Returns the path of the database of an example in the temporary directory.</summary>
    public static string PathOf(string name) => Path.Combine(Path.GetTempPath(), $"mdbx-{name}.mdbx");

    /// <summary>Same as <see cref="PathOf"/>, but also removes leftovers of the previous run.</summary>
    public static string NewPath(string name)
    {
        var path = PathOf(name);
        Env.Remove(path);
        return path;
    }

    /// <summary>
    /// Opens (creating if needed) the environment, allowing enough named maps for all the examples.
    /// Same as <c>example::env_open()</c> of the C++ examples.
    /// </summary>
    public static Env EnvOpen(string path, OperateParameters? parameters = null)
        => EnvOpen(path, new Geometry(), parameters);

    /// <inheritdoc cref="EnvOpen(string, OperateParameters?)"/>
    public static Env EnvOpen(string path, Geometry geometry, OperateParameters? parameters = null)
    {
        parameters ??= new OperateParameters();

        if (parameters.MaxMaps == 0)
        {
            parameters.MaxMaps = 64;
        }

        return new Env(path, new CreateParameters().SetGeometry(geometry), parameters);
    }

    public static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    public static void Check(bool condition, string failure)
    {
        if (!condition)
        {
            throw new InvalidOperationException("FAIL: " + failure);
        }
    }

    /// <summary>Checks that the action throws the given exception of libmdbx, and returns it.</summary>
    public static TException Expect<TException>(Action action)
        where TException : MdbxException
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }

        throw new InvalidOperationException($"FAIL: {typeof(TException).Name} was expected");
    }

    /// <summary>Runs the example in a child process, passing it the arguments, and returns the exit code.</summary>
    public static int RunChild(string example, params string[] args)
    {
        var executable = Environment.ProcessPath!;
        var start = new ProcessStartInfo(executable);

        // Started as "dotnet nmdbx.Examples.dll".
        if (Path.GetFileNameWithoutExtension(executable) == "dotnet")
        {
            start.ArgumentList.Add(typeof(Example).Assembly.Location);
        }

        start.ArgumentList.Add(example);

        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        Console.Out.Flush();

        using var child = Process.Start(start)!;
        child.WaitForExit();
        return child.ExitCode;
    }
}

/// <summary>
/// A thread which takes turns with the main one. A failure of either side doesn't leave the other one waiting forever.
/// </summary>
internal sealed class Worker : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly Thread thread;
    private Exception? failure;
    private volatile int stage;

    public Worker(Action<Worker> body)
    {
        this.thread = new Thread(() =>
        {
            try
            {
                body(this);
            }
            catch (Exception ex)
            {
                this.failure = ex;
            }
        }) { IsBackground = true };

        this.thread.Start();
    }

    /// <summary>Announces that the given stage is reached.</summary>
    public void Signal(int reached) => this.stage = reached;

    /// <summary>Waits until the other side reaches the given stage.</summary>
    public void WaitFor(int expected)
    {
        Example.Check(SpinWait.SpinUntil(() => this.stage >= expected || this.failure is not null, Timeout),
            "timed out waiting for a thread");

        this.ThrowOnFailure();
    }

    public void Join()
    {
        Example.Check(this.thread.Join(Timeout), "timed out waiting for a thread");

        this.ThrowOnFailure();
    }

    public void Dispose() => this.thread.Join(Timeout);

    private void ThrowOnFailure()
    {
        if (this.failure is not null)
        {
            throw new InvalidOperationException("A thread failed: " + this.failure.Message, this.failure);
        }
    }
}
