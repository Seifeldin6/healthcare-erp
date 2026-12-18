using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Erp.MediaWorker.Processing;

public sealed record ToolResult(int ExitCode, string StandardOutput, string StandardError);

public sealed class ToolMissingException : Exception
{
    public ToolMissingException(string tool, Exception? innerException = null)
        : base($"The media tool '{tool}' is not installed or not on PATH.", innerException)
    {
    }
}

// Runs ffprobe, ffmpeg, heif-convert and pdftoppm as separate processes: arguments are passed as a list (never through
// a shell), output is capped, and a hung tool is killed at the timeout, so a crafted file cannot take the worker down.
public static class ExternalTool
{
    private const int MaxCapturedChars = 1024 * 1024;

    public static async Task<ToolResult> RunAsync(string fileName, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new ToolMissingException(fileName, ex);
        }

        var output = ReadCappedAsync(process.StandardOutput);
        var error = ReadCappedAsync(process.StandardError);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
            }

            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"The media tool '{fileName}' did not finish within {timeout.TotalSeconds:0} seconds.");
        }

        return new ToolResult(process.ExitCode, await output, await error);
    }

    public static bool IsAvailable(string fileName)
    {
        if (Path.IsPathRooted(fileName))
            return File.Exists(fileName);

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(directory => File.Exists(Path.Combine(directory, fileName)));
    }

    private static async Task<string> ReadCappedAsync(StreamReader reader)
    {
        var builder = new StringBuilder();
        var buffer = new char[8192];
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0)
        {
            if (builder.Length < MaxCapturedChars)
                builder.Append(buffer, 0, Math.Min(read, MaxCapturedChars - builder.Length));
        }

        return builder.ToString();
    }
}
