using Erp.MediaWorker.Processing;
using Xunit;

namespace Erp.Tests.Helpers;

// Skips the test, with the reason shown in the test report, when a local tool it needs (ffmpeg, ffprobe, heif-convert,
// pdftoppm) is not installed. Everything else in the media pipeline is tested with fakes.
public sealed class RequiresToolsFactAttribute : FactAttribute
{
    public RequiresToolsFactAttribute(params string[] tools)
    {
        var missing = tools.Where(t => !ExternalTool.IsAvailable(t)).ToList();
        if (missing.Count > 0)
            Skip = $"Skipped: the local tool(s) {string.Join(", ", missing)} are not installed.";
    }
}

// Skips the test when the external service it talks to is not configured through the given environment variable.
public sealed class RequiresServiceFactAttribute : FactAttribute
{
    public RequiresServiceFactAttribute(string environmentVariable, string service)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(environmentVariable)))
            Skip = $"Skipped: {service} is not available (set {environmentVariable} to run it).";
    }
}
